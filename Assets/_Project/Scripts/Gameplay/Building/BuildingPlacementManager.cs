using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Emberfront.Gameplay
{
    [Serializable]
    public class BuildingPlacementEntry
    {
        public string buildingId = "house";
        public string displayName = "Ev";
        public GameObject prefab;
        public Key hotkey = Key.Q;
        public int woodCost = 50;
        public int foodCost = 0;
        public int goldCost = 0;
        public Vector2Int size = new Vector2Int(3, 3);
        public string category = "Main";

        /// <summary>Catalog price kept in the scene; only used when buildings.json has no price for this building.</summary>
        public ResourceBag CatalogCostBag => new ResourceBag(woodCost, foodCost, goldCost);

        /// <summary>
        /// The price the game shows, checks and charges: buildings.json (GameDatabase, matched by
        /// normalized id) so the game and the AI always agree. Falls back to the catalog fields only
        /// when the building has no json entry or an empty json cost (warns once per id).
        /// </summary>
        public ResourceBag CostBag => BuildingCostLookup.Resolve(buildingId, CatalogCostBag);

        /// <summary>Short Turkish cost line, e.g. "75 Odun | 100 Altın".</summary>
        public string CostText => BuildingCostLookup.Format(CostBag);
    }

    /// <summary>Single source of truth for building prices: GameData/buildings.json.</summary>
    public static class BuildingCostLookup
    {
        static readonly HashSet<string> _warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static ResourceBag Resolve(string buildingId, ResourceBag catalogFallback)
        {
            if (GameDatabase.TryGetBuilding(buildingId, out var def) && def != null)
            {
                var bag = def.CostBag;
                if (!bag.IsZero) return bag;
                if (def.starter) return catalogFallback;
            }
            if (_warned.Add(buildingId ?? string.Empty))
                Debug.LogWarning($"[BuildingCost] '{buildingId}' has no price in buildings.json; using the scene catalog price {catalogFallback}.");
            return catalogFallback;
        }

        public static string Format(ResourceBag bag)
        {
            var parts = new List<string>(4);
            if (bag.Food > 0) parts.Add($"{bag.Food} Gıda");
            if (bag.Wood > 0) parts.Add($"{bag.Wood} Odun");
            if (bag.Gold > 0) parts.Add($"{bag.Gold} Altın");
            if (bag.Stone > 0) parts.Add($"{bag.Stone} Taş");
            return parts.Count == 0 ? "Ücretsiz" : string.Join(" | ", parts);
        }
    }

    /// <summary>
    /// Handles RTS building placement mode, ghost preview, collision validation,
    /// and instantiating buildings in the world.
    /// Uses mathematical ground plane raycasting so hovering over existing buildings/roofs
    /// does not deflect the placement target point.
    /// Provides an Age of Empires DE style 5x3 command grid (Q-W-E-R-T / A-S-D-F-G / Z-X-C-V-B).
    /// </summary>
    public class BuildingPlacementManager : MonoBehaviour
    {
        public static BuildingPlacementManager Instance { get; private set; }
        public static bool SuppressLegacyOnGui = false;

        public const string FinalBuildingsFolder = "Assets/_Project/Prefabs/Final Prefabs/Buildings";

        [Header("Building Catalog (5x3 AoE Grid Layout)")]
        [SerializeField] private List<BuildingPlacementEntry> availableBuildings = new List<BuildingPlacementEntry>();

        [Header("Placement Settings")]
        [SerializeField] private LayerMask groundLayerMask;
        [SerializeField] private LayerMask obstacleLayerMask;
        [SerializeField] private bool snapToGrid = true;
        [SerializeField] private float gridSize = 1f;
        [SerializeField] private bool deductResourcesOnPlace = true;

        [Header("Placement Orientation")]
        [Tooltip("Fixed world Y rotation angle for placed buildings (Age of Empires isometric 3/4 angle, front angled right)")]
        [SerializeField] private float fixedPlacementYAngle = -45.0f;

        [Header("Ghost Visuals")]
        [SerializeField] private Color validColor = new Color(0.2f, 1f, 0.3f, 0.6f);
        [SerializeField] private Color invalidColor = new Color(1f, 0.2f, 0.2f, 0.7f);

        [Header("UI Settings")]
        [SerializeField] private bool showDebugUI = true;
        [SerializeField] private bool onlyShowWhenWorkerSelected = true;
        [SerializeField] private bool isMenuCollapsed = false;

        private int _activeCategoryIndex = 0; // 0 = Economy, 1 = Military

        public bool IsMenuVisible { get; private set; }
        public Rect MenuRect { get; private set; }

        public float FixedPlacementYAngle => fixedPlacementYAngle;
        public float CurrentYAngle => (fixedPlacementYAngle + _extraRotationAngle) % 360f;
        public Quaternion PlacementRotation => Quaternion.Euler(0f, CurrentYAngle, 0f);

        private BuildingPlacementEntry _activeEntry;
        private GameObject _ghostInstance;
        private readonly List<Renderer> _ghostRenderers = new List<Renderer>();
        private readonly List<Material> _ghostMaterials = new List<Material>();
        private bool _isCurrentPositionValid;
        /// <summary>Read-only: is the ghost currently on a placeable spot (CursorService reads this).</summary>
        public bool IsCurrentPositionValid => _isCurrentPositionValid;
        private Vector3 _currentPlacementPosition;
        private bool _isSpotFree;      // footprint free (affordability aside): a click here is a real placement attempt
        private bool _shiftChain;      // TASKS 3.2: a Shift placement happened; releasing Shift ends placement mode
        private Building _gateSnapWall;  // TASKS 5.2: gate ghost snapped onto this own wall segment (placing converts it)

        /// <summary>TASKS 5.2: the own wall segment the gate ghost is snapped onto, or null.</summary>
        public Building GateSnapWall => _gateSnapWall;

        // TASKS 5.1 wall drag
        private bool _wallDragging;
        private Vector3 _wallStart;
        private BuildingPlacementEntry _wallGateEntry;
        private float _wallYaw;
        private readonly List<WallPiece> _wallPieces = new List<WallPiece>();
        private readonly List<bool> _wallValid = new List<bool>();
        private List<int> _wallTake = new List<int>();
        private ResourceBag _wallTakeCost;
        private readonly List<WallGhost> _wallGhosts = new List<WallGhost>();

        class WallGhost
        {
            public GameObject Go;
            public bool IsGate;
            public readonly List<Material> Materials = new List<Material>();
        }

        /// <summary>True while a wall line is being dragged (left button held).</summary>
        public bool IsDraggingWall => _wallDragging;
        /// <summary>Pieces of the current wall drag preview, in line order.</summary>
        public IReadOnlyList<WallPiece> WallPreviewPieces => _wallPieces;
        /// <summary>True when a Shift placement keeps placement mode on until Shift is released.</summary>
        public bool IsShiftChaining => _shiftChain;

        // TASKS 7.36 endpoint snap + Shift polyline
        private bool _wallStartSnapped, _wallEndSnapped;
        private bool _cursorSnapped;          // idle wall ghost: cursor sits on an own wall end / gate post / tower
        private Vector3 _cursorSnapPoint;
        private bool _chainActive;            // Shift polyline: the next line starts at _chainAnchor (rubber band)
        private Vector3 _chainAnchor, _chainOrigin;
        private bool _chainHasOrigin;
        private GameObject _snapRingA, _snapRingB;
        private readonly List<Vector3> _snapPoints = new List<Vector3>();
        private readonly List<Building> _snapOwners = new List<Building>();

        /// <summary>TASKS 7.36: a Shift polyline is waiting for its next corner (the line rubber-bands from the last end).</summary>
        public bool IsWallChaining => _chainActive;
        /// <summary>TASKS 7.36: where the next chained line starts (the last committed line's end).</summary>
        public Vector3 WallChainAnchor => _chainAnchor;
        /// <summary>TASKS 7.36: the current wall line's start / end sit on an existing own joint.</summary>
        public bool WallStartSnapped => _wallStartSnapped;
        public bool WallEndSnapped => _wallEndSnapped;
        /// <summary>TASKS 7.36: start of the current wall line (snapped joint or press point).</summary>
        public Vector3 WallLineStart => _wallStart;
        private float _extraRotationAngle = 0f;
        private Camera _mainCamera;
        private Plane _groundMathPlane;

        // Custom GUI styles
        private GUIStyle _boxStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _collapseBtnStyle;
        private GUIStyle _gridButtonStyle;
        private GUIStyle _gridButtonSelectedStyle;
        private GUIStyle _bannerBoxStyle;
        private GUIStyle _bannerValidStyle;
        private GUIStyle _bannerInvalidStyle;
        private Texture2D _darkTex;
        private Texture2D _bannerTex;

        public bool IsPlacing => _activeEntry != null && _ghostInstance != null;
        public string ActiveBuildingId => _activeEntry != null ? _activeEntry.buildingId : null;
        public IReadOnlyList<BuildingPlacementEntry> AvailableBuildings => availableBuildings;
        public List<BuildingPlacementEntry> AvailableBuildingsList => availableBuildings;

        public event Action<Building> OnBuildingPlaced;
        public event Action OnPlacementCancelled;

        /// <summary>Raised when placement is refused locally (prereq/age missing): (buildingId, Turkish reason for the HUD).</summary>
        public static event Action<string, string> PlacementRefused;
        /// <summary>The last local refusal reason (Turkish), or null. Cleared when a placement starts successfully.</summary>
        public static string LastRefusalReason { get; private set; }

        // Domain reload is disabled in this project: drop stale listeners/state at every play start.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRefusalState() { PlacementRefused = null; LastRefusalReason = null; }

        // ── Prerequisites (buildings.json "requires" + "age"; only COMPLETED own buildings count) ──

        /// <summary>
        /// True when the local player may NOT place buildingId yet. missingId is the missing building id
        /// (e.g. "barracks") or "age_N" when the age is too low. Buildings unknown to buildings.json are never blocked.
        /// </summary>
        public static bool PrereqMissing(string buildingId, out string missingId) => PrereqMissing(PlayerState.Local, buildingId, out missingId, out _);

        /// <summary>Same check for any player; errorCode is ErrorCodes.MissingPrerequisite or ErrorCodes.AgeTooLow.</summary>
        public static bool PrereqMissing(IPlayerStateView player, string buildingId, out string missingId, out string errorCode)
        {
            missingId = null; errorCode = null;
            if (player == null || string.IsNullOrEmpty(buildingId)) return false;
            if (!GameDatabase.TryGetBuilding(buildingId, out var def) || def == null) return false;
            if (def.build_limit > 0 && player is PlayerState ps)
            {
                int currentCount = ps.CompletedCount(def.id);
                var sites = ConstructionSite.AllSites;
                for (int s = 0; s < sites.Count; s++)
                {
                    if (sites[s] != null && sites[s].Building != null && sites[s].Building.Owner == player.Slot &&
                        BuildingDef.NormalizeId(sites[s].Building.CanonicalBuildingId) == def.id)
                    {
                        currentCount++;
                    }
                }
                if (currentCount >= def.build_limit)
                {
                    missingId = "limit_" + def.build_limit;
                    errorCode = "build_limit";
                    return true;
                }
            }
            errorCode = GameRules.BuildPrereqProblem(player, def, out missingId);
            return errorCode != null;
        }

        /// <summary>
        /// TASKS 5.2: prerequisite check for a gate that goes into a wall (dragged line with walls, gate snapped onto a
        /// wall, wall converted to a gate). The gate's own "requires: wall" is met by that wall (so the very first wall
        /// line can get a gate); age and any other missing building still refuse. Same outputs as PrereqMissing.
        /// </summary>
        public static bool GatePrereqMissingOnWall(IPlayerStateView player, string gateId, out string missingId, out string errorCode)
        {
            if (!PrereqMissing(player, gateId, out missingId, out errorCode)) return false;
            if (!WallLineLayout.GateAllowedOnWall(errorCode, missingId)) return true;
            missingId = null; errorCode = null;
            return false;
        }

        /// <summary>Turkish HUD text for a missing prerequisite id from <see cref="PrereqMissing(string, out string)"/>.</summary>
        public static string PrereqReasonText(string missingId, string buildingId = null)
        {
            if (string.IsNullOrEmpty(missingId)) return "Gereksinim eksik";
            if (missingId.StartsWith("limit_", StringComparison.OrdinalIgnoreCase))
            {
                string bName = !string.IsNullOrEmpty(buildingId) ? DisplayNameOf(buildingId) : "Bu binadan";
                return $"{bName} inşa sınırına ulaşıldı.";
            }
            string need = DisplayNameOf(missingId);
            // same wording as the tooltip line (TooltipText.MissingText): "Ahır için gerekli: Kışla."
            return string.IsNullOrEmpty(buildingId) ? "Gerekli: " + need : DisplayNameOf(buildingId) + " için gerekli: " + need + ".";
        }

        /// <summary>Full Turkish building name source (set by the UI's UiNames, the single name table); null = unknown id.</summary>
        public static Func<string, string> DisplayNameProvider;
        public static Func<string, string> AgeNameProvider;

        static string DisplayNameOf(string buildingId)
        {
            if (!string.IsNullOrEmpty(buildingId) && buildingId.StartsWith("age_", StringComparison.Ordinal))
            {
                string age = AgeNameProvider?.Invoke(buildingId);   // UiNames.AgeName; roman fallback when the UI is not loaded (EditMode)
                if (!string.IsNullOrEmpty(age)) return age;
                return int.TryParse(buildingId.Substring(4), out int n) && n >= 1 && n <= 4 ? "Çağ " + new[] { "I", "II", "III", "IV" }[n - 1] : "Çağ " + buildingId.Substring(4);
            }
            string fromUi = DisplayNameProvider?.Invoke(buildingId);
            if (!string.IsNullOrEmpty(fromUi)) return fromUi;
            var entry = Instance != null ? Instance.FindEntry(buildingId) : null;
            if (entry != null && !string.IsNullOrEmpty(entry.displayName)) return entry.displayName;
            if (GameDatabase.TryGetBuilding(buildingId, out var def) && def != null && !string.IsNullOrEmpty(def.name)) return def.name;
            return buildingId;
        }

        /// <summary>Checks the local player's prerequisites; on failure records + raises the refusal and returns false.</summary>
        bool CheckPrereqOrRefuse(string buildingId)
        {
            if (!PrereqMissing(buildingId, out string missing)) return true;
            LastRefusalReason = PrereqReasonText(missing, buildingId);
            Debug.LogWarning($"[BuildingPlacementManager] {buildingId}: {LastRefusalReason}");
            PlacementRefused?.Invoke(buildingId, LastRefusalReason);
            return false;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _mainCamera = Camera.main;
            _groundMathPlane = new Plane(Vector3.up, Vector3.zero);

            if (groundLayerMask == 0)
            {
                int groundLayer = LayerMask.NameToLayer("Ground");
                groundLayerMask = groundLayer != -1 ? (1 << groundLayer) : ~0;
            }

            if (obstacleLayerMask == 0)
            {
                int buildingLayer = LayerMask.NameToLayer("Building");
                int unitLayer = LayerMask.NameToLayer("Unit");
                int resourceLayer = LayerMask.NameToLayer("ResourceNode");

                int mask = 0;
                if (buildingLayer != -1) mask |= (1 << buildingLayer);
                if (unitLayer != -1) mask |= (1 << unitLayer);
                if (resourceLayer != -1) mask |= (1 << resourceLayer);

                obstacleLayerMask = mask != 0 ? mask : ~0;
            }

            // Auto-heal catalog if empty or has null entries in editor
#if UNITY_EDITOR
            if (availableBuildings == null || availableBuildings.Count == 0 || availableBuildings.Exists(b => b.prefab == null))
            {
                SetupFinalBuildingCatalog();
            }
#endif
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        [Tooltip("Debug only: spawn the showcase test_buildings rows on Start. Off for normal play/demo.")]
        [SerializeField] private bool spawnShowcaseRowOnStart = false;

        private void Start()
        {
            if (spawnShowcaseRowOnStart) SpawnShowcaseBuildingsRow();
        }

        [ContextMenu("Spawn Showcase Buildings Row")]
        public void SpawnShowcaseBuildingsRow()
        {
            if (GameObject.Find("test_buildings") != null) return;

            var root = new GameObject("test_buildings");
            root.transform.position = Vector3.zero;

            // Row 1: Civilian & Economy (Small to Medium, sorted by vision radius: 12m to 16m)
            var row1 = new string[] { "house", "house_b", "lumbermill", "minecamp", "windmill", "market", "church" };
            // Row 2: Military, Defense & Citadel (Medium to Huge, sorted by vision radius: 12m, 20m, 28m, 34m, 40m)
            var row2 = new string[] { "blacksmith", "barracks", "archery", "watchtower", "watchtower_b", "town_center", "castle" };

            // Tangent layout: each building's vision circle touches the next without overlapping
            SpawnTangentRow(row1, startX: 40.0f, z: 250.0f, root.transform);
            SpawnTangentRow(row2, startX: 25.0f, z: 160.0f, root.transform);

            Debug.Log("[BuildingPlacementManager] Showcase test_buildings rows spawned with non-overlapping tangent vision circles.");
        }

        private GameObject GetShowcasePrefab(string id)
        {
            var entry = availableBuildings.Find(b => b.buildingId == id);
            if (entry != null && entry.prefab != null)
            {
                return entry.prefab;
            }
            // Build-safe: B variants are not in the placement catalog; Resources/RuntimeAssetCatalog references them.
            var catalog = RuntimeAssetCatalog.Instance;
            if (catalog != null)
            {
                if (id == "house_b") return catalog.showcaseHouseB;
                if (id == "watchtower_b") return catalog.showcaseWatchtowerB;
            }
            return null;
        }

        private void SpawnTangentRow(string[] buildingIds, float startX, float z, Transform parent)
        {
            float currentX = startX;
            float prevRadius = 0f;

            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();

            for (int i = 0; i < buildingIds.Length; i++)
            {
                string id = buildingIds[i];
                GameObject prefab = GetShowcasePrefab(id);
                if (prefab == null) continue;

                // Determine effective vision radius (AoE standard Line of Sight)
                float vision = 12f;
                string cId = BuildingDef.NormalizeId(id);
                if (GameDatabase.TryGetBuilding(cId, out var def))
                {
                    vision = def.vision > 0f ? def.vision : 12f;
                }
                float radius = vision;

                if (i > 0)
                {
                    // Tangent placement: next center is prevRadius + current radius away (zero overlap)
                    currentX += prevRadius + radius;
                }

                prevRadius = radius;

                var inst = Instantiate(prefab, new Vector3(currentX, 0f, z), Quaternion.Euler(0f, 180f, 0f), parent);
                inst.name = id;
                var b = inst.GetComponent<Building>();
                if (b != null)
                {
                    b.SetOwner(PlayerSlot.P1);
                }
            }
        }

        private void Update()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            HandleHotkeyInputs();

            if (IsPlacing)
            {
                // the prerequisite can be lost while the ghost is up (barracks destroyed): re-check a few times a second
                _prereqRecheckTimer -= Time.unscaledDeltaTime;
                if (_prereqRecheckTimer <= 0f)
                {
                    _prereqRecheckTimer = 0.25f;
                    if (!RevalidatePrereq()) return;
                }
                if (ShouldEndShiftChain(_shiftChain, IsShiftHeld(), _wallDragging))
                {
                    CancelPlacement();
                    return;
                }
                UpdateGhostPositionAndValidation();
                HandlePlacementInput();
            }
            UpdateSnapRings();
        }

        private float _prereqRecheckTimer;

        /// <summary>
        /// While placing: if the local player lost the prerequisite (e.g. the barracks was destroyed), refuse with a reason
        /// and cancel the ghost. Returns false when placement was cancelled.
        /// </summary>
        public bool RevalidatePrereq()
        {
            if (_activeEntry == null) return true;
            if (CheckPrereqOrRefuse(_activeEntry.buildingId)) return true;
            CancelPlacement();
            return false;
        }

        private void HandleHotkeyInputs()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (TextInputFocus.IsTyping) return;   // Esc/letters belong to the focused text field

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (_wallDragging)
                {
                    CancelWallDrag(Mouse.current != null && Mouse.current.leftButton.isPressed);
                    return;
                }
                if (IsPlacing)
                {
                    CancelPlacement();
                    return;
                }
            }

            // With the Tactical HUD active, ActionGridUI owns Tab + the Q..V build hotkeys. Handling them here too
            // fired every hotkey twice in one frame (StartPlacement, then the grid's toggle cancelled it).
            if (SuppressLegacyOnGui) return;

            var selection = SelectionManager.Instance;
            bool hasWorker = selection != null && selection.HasWorkerSelected;

            // Only allow building hotkeys when worker is selected (or when already placing)
            if (!IsPlacing && !hasWorker)
            {
                return;
            }

            // Tab key toggles between Economy and Military pages
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                _activeCategoryIndex = (_activeCategoryIndex == 0) ? 1 : 0;
            }

            string activeCat = _activeCategoryIndex == 0 ? "Economy" : "Military";

            for (int i = 0; i < availableBuildings.Count; i++)
            {
                var entry = availableBuildings[i];
                if (entry.category != activeCat) continue;

                if (entry.hotkey != Key.None && keyboard[entry.hotkey].wasPressedThisFrame)
                {
                    if (IsPlacing && _activeEntry != null && _activeEntry.buildingId == entry.buildingId)
                    {
                        CancelPlacement();
                    }
                    else
                    {
                        StartPlacement(entry.buildingId);
                    }
                    break;
                }
            }

        }

        public void RegisterBuilding(BuildingPlacementEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.buildingId)) return;

            int existingIndex = availableBuildings.FindIndex(b => b.buildingId == entry.buildingId);
            if (existingIndex >= 0)
            {
                availableBuildings[existingIndex] = entry;
            }
            else
            {
                availableBuildings.Add(entry);
            }
        }

        public void StartPlacement(string buildingId)
        {
            var entry = availableBuildings.Find(b => b.buildingId == buildingId);
            if (entry == null || entry.prefab == null)
            {
                Debug.LogWarning($"[BuildingPlacementManager] No prefab found for building id: {buildingId}");
                return;
            }

            if (deductResourcesOnPlace && PlayerState.Local != null)
            {
                if (!PlayerState.Local.CanAfford(entry.CostBag))
                {
                    Debug.LogWarning($"[BuildingPlacementManager] Yetersiz kaynak! {entry.displayName} için gereken: {entry.CostText}");
                    return;
                }
            }

            if (!CheckPrereqOrRefuse(entry.buildingId)) return;
            LastRefusalReason = null;

            CancelPlacement();

            _activeEntry = entry;
            _extraRotationAngle = 0f;
            CreateGhost(entry.prefab);
        }

        public void CancelPlacement()
        {
            if (_ghostInstance != null)
            {
                if (Application.isPlaying) Destroy(_ghostInstance); else DestroyImmediate(_ghostInstance);
                _ghostInstance = null;
            }

            _ghostRenderers.Clear();
            _ghostMaterials.Clear();
            _activeEntry = null;
            _isCurrentPositionValid = false;
            _isSpotFree = false;
            _extraRotationAngle = 0f;
            _shiftChain = false;
            _gateSnapWall = null;
            _wallSwallowRelease = false;
            _cursorSnapped = false;
            EndWallChain();
            EndWallDrag();

            OnPlacementCancelled?.Invoke();
        }

        static bool IsShiftHeld()
        {
            var keyboard = Keyboard.current;
            return keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        }

        /// <summary>TASKS 3.2: after a Shift placement, letting go of Shift ends placement mode (not mid wall drag).</summary>
        public static bool ShouldEndShiftChain(bool chainActive, bool shiftHeld, bool draggingWall)
            => chainActive && !shiftHeld && !draggingWall;

        /// <summary>TASKS 3.2: a confirmed placement keeps placement mode on only while Shift is held and the price was paid.</summary>
        public static bool KeepPlacingAfterConfirm(bool shiftHeld, bool affordable) => shiftHeld && affordable;

        private void CreateGhost(GameObject sourcePrefab)
        {
            _ghostInstance = MakeGhost(sourcePrefab, _currentPlacementPosition, PlacementRotation, _ghostRenderers, _ghostMaterials);
        }

        /// <summary>A see-through copy of the prefab with every behaviour, collider and obstacle off.</summary>
        private GameObject MakeGhost(GameObject sourcePrefab, Vector3 position, Quaternion rotation, List<Renderer> rendererList, List<Material> materialList)
        {
            var ghost = Instantiate(sourcePrefab, position, rotation);
            ghost.name = "Ghost_" + sourcePrefab.name;

            var componentsToDisable = ghost.GetComponentsInChildren<MonoBehaviour>();
            foreach (var comp in componentsToDisable)
            {
                comp.enabled = false;
            }

            var colliders = ghost.GetComponentsInChildren<Collider>();
            foreach (var col in colliders)
            {
                col.enabled = false;
            }

            var obstacles = ghost.GetComponentsInChildren<NavMeshObstacle>();
            foreach (var obs in obstacles)
            {
                obs.enabled = false;
            }

            int ghostLayer = LayerMask.NameToLayer("PlacementGhost");
            if (ghostLayer != -1)
            {
                SetLayerRecursively(ghost, ghostLayer);
            }

            rendererList?.Clear();
            materialList.Clear();

            var renderers = ghost.GetComponentsInChildren<Renderer>();
            Shader ghostShader = RuntimeShaders.Unlit;

            foreach (var r in renderers)
            {
                rendererList?.Add(r);
                Material ghostMat = new Material(ghostShader);
                ghostMat.SetFloat("_Surface", 1.0f);
                ghostMat.SetFloat("_Blend", 0.0f);
                ghostMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                ghostMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                ghostMat.SetInt("_ZWrite", 0);
                ghostMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                ghostMat.renderQueue = 3000;
                ghostMat.color = validColor;
                if (ghostMat.HasProperty("_BaseColor")) ghostMat.SetColor("_BaseColor", validColor);

                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++) mats[m] = ghostMat;
                r.materials = mats;

                materialList.Add(ghostMat);
            }
            return ghost;
        }

        private void UpdateGhostPositionAndValidation()
        {
            var mouse = Mouse.current;
            if (mouse == null || _mainCamera == null || _ghostInstance == null) return;

            Ray ray = _mainCamera.ScreenPointToRay(mouse.position.ReadValue());

            // Mathematical ground plane raycast ensures existing building roofs/walls do NOT block or deflect the ground point
            Vector3 worldTarget = Vector3.zero;
            bool hitGround = false;

            if (Physics.Raycast(ray, out RaycastHit hit, 500f, groundLayerMask))
            {
                worldTarget = hit.point;
                hitGround = true;
            }
            else if (_groundMathPlane.Raycast(ray, out float enter))
            {
                worldTarget = ray.GetPoint(enter);
                if (Terrain.activeTerrain != null)
                {
                    worldTarget.y = Terrain.activeTerrain.SampleHeight(worldTarget);
                }
                hitGround = true;
            }

            if (hitGround)
            {
                _currentPlacementPosition = worldTarget;
                if (snapToGrid)
                {
                    _currentPlacementPosition.x = Mathf.Round(_currentPlacementPosition.x / gridSize) * gridSize;
                    _currentPlacementPosition.z = Mathf.Round(_currentPlacementPosition.z / gridSize) * gridSize;
                }

                // TASKS 5.2: a gate over an own wall line snaps onto that segment and replaces it (no overlap error)
                _gateSnapWall = WallGate.IsGateId(_activeEntry.buildingId) ? FindWallToSnap(worldTarget, GameAuthority.LocalSlot) : null;
                if (_gateSnapWall != null)
                {
                    _currentPlacementPosition = _gateSnapWall.transform.position;
                    _ghostInstance.transform.SetPositionAndRotation(_currentPlacementPosition, WallYawRotation(_gateSnapWall));
                    _ghostInstance.SetActive(true);
                    _isSpotFree = true;   // the wall itself is the spot; the host re-checks owner, prereq and price
                    _isCurrentPositionValid = CanAffordLocal(_activeEntry.CostBag);
                    SetGhostColor(_isCurrentPositionValid ? validColor : invalidColor);
                    return;
                }

                // TASKS 7.36: a wall cursor near an own wall end / gate post / tower snaps onto that joint; the idle
                // ghost then starts there (one segment along the placement angle), exactly like the line will
                _cursorSnapped = false;
                if (WallLineLayout.IsWallId(_activeEntry.buildingId) && TrySnapWallPoint(worldTarget, GameAuthority.LocalSlot, out var joint))
                {
                    _cursorSnapped = true;
                    _cursorSnapPoint = joint;
                    _currentPlacementPosition = joint;
                    var one = WallLineLayout.LayoutAnchored(joint, joint, FootprintLength(_activeEntry), 0f, false, false, CurrentYAngle);
                    var centre = one[0].Position;
                    if (Terrain.activeTerrain != null) centre.y = Terrain.activeTerrain.SampleHeight(centre);
                    _ghostInstance.transform.SetPositionAndRotation(centre, PlacementRotation);
                    _ghostInstance.SetActive(!_wallDragging && !_chainActive);
                    var ignore = JointNeighbours(GameAuthority.LocalSlot, joint, joint);
                    _isSpotFree = CommandExecutor.GroundExploredBy(GameAuthority.LocalSlot, centre)
                                  && IsSpotFree(centre, _activeEntry.size, PlacementRotation, ignore);
                    _isCurrentPositionValid = _isSpotFree && CanAffordLocal(_activeEntry.CostBag);
                    SetGhostColor(_isCurrentPositionValid ? validColor : invalidColor);
                    return;
                }

                _ghostInstance.transform.position = _currentPlacementPosition;
                _ghostInstance.transform.rotation = PlacementRotation;
                _ghostInstance.SetActive(!_wallDragging && !_chainActive);

                _isSpotFree = CommandExecutor.GroundExploredBy(GameAuthority.LocalSlot, _currentPlacementPosition)
                              && IsSpotFree(_currentPlacementPosition, _activeEntry.size, PlacementRotation);
                _isCurrentPositionValid = _isSpotFree && CanAffordLocal(_activeEntry.CostBag);
                SetGhostColor(_isCurrentPositionValid ? validColor : invalidColor);
            }
            else
            {
                _ghostInstance.SetActive(false);
                _isCurrentPositionValid = false;
                _isSpotFree = false;
                _gateSnapWall = null;
            }
        }

        static readonly List<Building> _snapWalls = new List<Building>();
        static readonly List<Vector3> _snapCenters = new List<Vector3>();
        static readonly List<float> _snapYaws = new List<float>();

        /// <summary>TASKS 5.2: true for a standing wall segment of owner (finished or under construction).</summary>
        public static bool IsConvertibleWall(Building b, PlayerSlot owner)
            => b != null && !b.IsDead && b.Owner == owner && WallLineLayout.IsWallId(b.BuildingId);

        static Quaternion WallYawRotation(Building wall) => Quaternion.Euler(0f, wall.transform.eulerAngles.y, 0f);

        /// <summary>TASKS 5.2: the own wall segment under point (see WallLineLayout.SnapToWall), or null.</summary>
        public Building FindWallToSnap(Vector3 point, PlayerSlot owner)
        {
            _snapWalls.Clear(); _snapCenters.Clear(); _snapYaws.Clear();
            var all = Building.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (!IsConvertibleWall(b, owner)) continue;
                _snapWalls.Add(b);
                _snapCenters.Add(b.transform.position);
                _snapYaws.Add(b.transform.eulerAngles.y);
            }
            if (_snapWalls.Count == 0) return null;
            float len = FootprintLength(FindEntry("wall"));
            int idx = WallLineLayout.SnapToWall(point, _snapCenters, _snapYaws, len, WallLineLayout.GateSnapTolerance);
            return idx >= 0 ? _snapWalls[idx] : null;
        }

        // ── TASKS 7.36 wall endpoint snap ──────────────────────────────────

        /// <summary>True for an own standing building a wall can join: wall segment, gate (its posts) or watch tower.</summary>
        public static bool IsWallJoinable(Building b, PlayerSlot owner)
        {
            if (b == null || b.IsDead || b.Owner != owner) return false;
            string id = BuildingDef.NormalizeId(b.BuildingId);
            return id == "wall" || id == "wall_door" || id == "watch_tower";
        }

        /// <summary>
        /// Every joint a wall can snap to for owner: both ends of each own wall segment and gate (gate posts) and the
        /// centre of each own watch tower. owners[i] is the building of points[i].
        /// </summary>
        public void CollectWallSnapPoints(PlayerSlot owner, List<Vector3> points, List<Building> owners)
        {
            points.Clear(); owners?.Clear();
            float wallLen = FootprintLength(FindEntry("wall"));
            var gateEntry = FindEntry("wall_door");
            float gateLen = gateEntry != null ? FootprintLength(gateEntry) : wallLen;
            var all = Building.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (!IsWallJoinable(b, owner)) continue;
                var t = b.transform;
                string id = BuildingDef.NormalizeId(b.BuildingId);
                if (id == "watch_tower")
                {
                    points.Add(t.position); owners?.Add(b);
                    continue;
                }
                WallLineLayout.PieceEnds(t.position, t.eulerAngles.y, id == "wall_door" ? gateLen : wallLen, out var a, out var e);
                points.Add(a); owners?.Add(b);
                points.Add(e); owners?.Add(b);
            }
        }

        /// <summary>
        /// Snaps point onto the nearest own joint within <see cref="WallLineLayout.EndpointSnapRadius"/> (y = terrain).
        /// exclude (optional): a joint never snapped to (the line's own start, so the end cannot collapse onto it).
        /// While a Shift polyline runs, its first corner is a snap point even before the host's sites replicate.
        /// </summary>
        public bool TrySnapWallPoint(Vector3 point, PlayerSlot owner, out Vector3 snapped, Vector3? exclude = null)
        {
            snapped = point;
            CollectWallSnapPoints(owner, _snapPoints, null);
            if (_chainActive && _chainHasOrigin) _snapPoints.Add(_chainOrigin);
            if (exclude.HasValue)
                for (int i = _snapPoints.Count - 1; i >= 0; i--)
                    if (WallLineLayout.SameJoint(_snapPoints[i], exclude.Value)) _snapPoints.RemoveAt(i);
            int idx = WallLineLayout.NearestSnap(point, _snapPoints, WallLineLayout.EndpointSnapRadius);
            if (idx < 0) return false;
            snapped = _snapPoints[idx];
            if (Terrain.activeTerrain != null) snapped.y = Terrain.activeTerrain.SampleHeight(snapped);
            return true;
        }

        /// <summary>
        /// The own wall pieces / gates / towers that share a joint with a new line's start or end. Their colliders touch
        /// the new line's first/last piece by design (corner, T, tower), so the free-spot check ignores them; the host
        /// derives the same set from the BuildLineCommand alone (no extra data on the wire).
        /// </summary>
        public HashSet<Building> JointNeighbours(PlayerSlot owner, Vector3 lineStart, Vector3 lineEnd)
        {
            var set = new HashSet<Building>();
            var pts = new List<Vector3>();
            var owners = new List<Building>();
            CollectWallSnapPoints(owner, pts, owners);
            for (int i = 0; i < pts.Count; i++)
                if (WallLineLayout.SameJoint(pts[i], lineStart) || WallLineLayout.SameJoint(pts[i], lineEnd)) set.Add(owners[i]);
            return set;
        }

        /// <summary>Host side: joint neighbours of a BuildLineCommand's run (ends rebuilt from its pieces and yaw).</summary>
        public HashSet<Building> JointNeighboursOfLine(PlayerSlot owner, IReadOnlyList<string> defIds, IReadOnlyList<Vector3> positions, float yaw)
        {
            int n = Mathf.Min(defIds?.Count ?? 0, positions?.Count ?? 0);
            if (n == 0) return new HashSet<Building>();
            var pieces = new List<WallPiece>(n);
            for (int i = 0; i < n; i++) pieces.Add(new WallPiece { Position = positions[i], IsGate = WallGate.IsGateId(defIds[i]) });
            float segLen = FootprintLength(FindEntry("wall"));
            var gate = FindEntry("wall_door");
            WallLineLayout.LineEnds(pieces, yaw, segLen, gate != null ? FootprintLength(gate) : segLen, out var a, out var b);
            return JointNeighbours(owner, a, b);
        }

        private GameObject MakeSnapRing(string name)
        {
            var go = new GameObject(name);
            var lr = go.AddComponent<LineRenderer>();
            const int n = 40;
            lr.positionCount = n;
            lr.loop = true;
            lr.useWorldSpace = false;
            lr.widthMultiplier = 0.16f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            var mat = new Material(RuntimeShaders.Unlit);
            var c = new Color(1f, 0.82f, 0.15f, 1f);
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            lr.sharedMaterial = mat;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.9f);
            }
            // centre pin: a short upright post so the joint reads from a low camera too
            var pin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pin.name = "Pin";
            var col = pin.GetComponent<Collider>(); if (col != null) Destroy(col);
            pin.transform.SetParent(go.transform, false);
            pin.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            pin.transform.localScale = new Vector3(0.18f, 1.6f, 0.18f);
            var pr = pin.GetComponent<Renderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            int ghostLayer = LayerMask.NameToLayer("PlacementGhost");
            if (ghostLayer != -1) SetLayerRecursively(go, ghostLayer);
            go.SetActive(false);
            return go;
        }

        private void PlaceRing(ref GameObject ring, string name, bool show, Vector3 at)
        {
            if (!show) { if (ring != null && ring.activeSelf) ring.SetActive(false); return; }
            if (ring == null) ring = MakeSnapRing(name);
            if (Terrain.activeTerrain != null) at.y = Terrain.activeTerrain.SampleHeight(at);
            ring.transform.position = at + Vector3.up * 0.12f;
            float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 6f);
            ring.transform.localScale = new Vector3(pulse, 1f, pulse);
            if (!ring.activeSelf) ring.SetActive(true);
        }

        /// <summary>Snap indicators: ring A on the start joint (or the hovered joint), ring B on the snapped end.</summary>
        private void UpdateSnapRings()
        {
            if (!Application.isPlaying) return;
            bool wallMode = IsPlacing && _activeEntry != null && WallLineLayout.IsWallId(_activeEntry.buildingId);
            bool lineUp = _wallDragging || _chainActive;
            bool showA = wallMode && (lineUp ? _wallStartSnapped : _cursorSnapped);
            Vector3 a = lineUp ? _wallStart : _cursorSnapPoint;
            bool showB = wallMode && lineUp && _wallEndSnapped && _wallPieces.Count > 0;
            Vector3 b = Vector3.zero;
            if (showB)
            {
                float segLen = FootprintLength(_activeEntry);
                float gateLen = _wallGateEntry != null ? FootprintLength(_wallGateEntry) : segLen;
                WallLineLayout.LineEnds(_wallPieces, _wallYaw, segLen, gateLen, out _, out b);
            }
            PlaceRing(ref _snapRingA, "WallSnapRing_Start", showA, a);
            PlaceRing(ref _snapRingB, "WallSnapRing_End", showB, b);
        }

        private bool CanAffordLocal(ResourceBag cost)
        {
            return !deductResourcesOnPlace || PlayerState.Local == null || PlayerState.Local.CanAfford(cost);
        }

        /// <summary>Ground is walkable and nothing blocks the footprint. The host re-checks this for every BuildCommand.</summary>
        public bool IsSpotFree(Vector3 position, Vector2Int size, Quaternion rotation) => IsSpotFree(position, size, rotation, null);

        /// <summary>
        /// Same check, but hits on the buildings in <paramref name="ignore"/> do not count (TASKS 5.1: pieces of the same
        /// wall line touch their neighbours by design).
        /// </summary>
        public bool IsSpotFree(Vector3 position, Vector2Int size, Quaternion rotation, ICollection<Building> ignore)
        {
            if (!NavMesh.SamplePosition(position, out _, 2.5f, NavMesh.AllAreas))
            {
                return false;
            }

            // Margin check (0.42f) ensures buildings can be placed closely side-by-side without false collisions
            Vector3 halfExtents = new Vector3(size.x * 0.42f, 1.5f, size.y * 0.42f);
            Vector3 center = position + Vector3.up * 1.5f;
            Collider[] hits = Physics.OverlapBox(center, halfExtents, rotation, obstacleLayerMask, QueryTriggerInteraction.Ignore);
            if (ignore == null || ignore.Count == 0) return hits.Length == 0;
            foreach (var hit in hits)
            {
                var b = hit != null ? hit.GetComponentInParent<Building>() : null;
                if (b == null || !ignore.Contains(b)) return false;
            }
            return true;
        }

        /// <summary>
        /// TASKS 5.1: real length (m) of a building along its local X, from the root BoxCollider the spawned building
        /// keeps (the catalog size is only a rough grid footprint: the gate is 8 there but 9.7 m in the prefab).
        /// </summary>
        public static float FootprintLength(BuildingPlacementEntry entry)
        {
            if (entry == null) return 1f;
            if (entry.prefab != null)
            {
                var box = entry.prefab.GetComponent<BoxCollider>();
                if (box != null)
                {
                    float len = Mathf.Abs(box.size.x * entry.prefab.transform.localScale.x);
                    if (len > 0.1f) return len;
                }
            }
            return Mathf.Max(1f, entry.size.x);
        }

        public bool DeductsResources => deductResourcesOnPlace;

        public BuildingPlacementEntry FindEntry(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId)) return null;
            string norm = Building.NormalizeBuildingId(buildingId);
            foreach (var e in availableBuildings)
            {
                if (e != null && e.prefab != null)
                {
                    if (string.Equals(e.buildingId, buildingId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Building.NormalizeBuildingId(e.buildingId), norm, StringComparison.OrdinalIgnoreCase))
                    {
                        return e;
                    }
                }
            }
            return null;
        }

        private void HandlePlacementInput()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            // Any HUD (uGUI canvas, legacy IMGUI panels) swallows the click: it must not place/cancel on the map behind it
            bool overUi = IsPointerOverBuildMenu(mousePos) || SelectionManager.IsPointerOverUI(mousePos);

            if (_activeEntry != null && WallLineLayout.IsWallId(_activeEntry.buildingId))
            {
                HandleWallInput(mouse, overUi);
                return;
            }

            // a free spot is a real attempt even when the price is short: the order is refused with the usual message
            switch (DecideClick(overUi, mouse.leftButton.wasPressedThisFrame, mouse.rightButton.wasPressedThisFrame, _isSpotFree))
            {
                case PlacementClickAction.Place: ConfirmPlacement(IsShiftHeld()); break;
                case PlacementClickAction.Cancel: CancelPlacement(); break;
            }
        }

        public enum PlacementClickAction { None, Place, Cancel }

        /// <summary>Pure decision: a click while the pointer is over UI does nothing; left places only on a valid spot.</summary>
        public static PlacementClickAction DecideClick(bool pointerOverUi, bool leftPressed, bool rightPressed, bool positionValid)
        {
            if (pointerOverUi) return PlacementClickAction.None;
            if (leftPressed && positionValid) return PlacementClickAction.Place;
            if (rightPressed) return PlacementClickAction.Cancel;
            return PlacementClickAction.None;
        }

        private bool IsPointerOverBuildMenu(Vector2 mouseScreenPos)
        {
            if (!showDebugUI || !IsMenuVisible) return false;
            Vector2 guiPos = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
            Rect testRect = MenuRect;
            if (IsPlacing)
            {
                testRect.yMin -= 32f;
            }
            return testRect.Contains(guiPos);
        }

        private static List<Unit> SelectedLocalWorkers()
        {
            var selectedWorkers = new List<Unit>();
            if (SelectionManager.Instance != null)
            {
                foreach (var sel in SelectionManager.Instance.SelectedUnits)
                {
                    var unit = sel != null ? sel.GetComponent<Unit>() : null;
                    if (unit != null && unit.Role == UnitRole.Worker && unit.Owner == GameAuthority.LocalSlot) selectedWorkers.Add(unit);
                }
            }
            return selectedWorkers;
        }

        /// <summary>Records + raises a local "not enough resources" refusal (Turkish reason for the HUD).</summary>
        private void RefuseNoResources(string buildingId, ResourceBag cost)
        {
            LastRefusalReason = $"Yetersiz kaynak! {BuildingCostLookup.Format(cost)} gerekli";
            Debug.LogWarning($"[BuildingPlacementManager] {buildingId}: {LastRefusalReason}");
            PlacementRefused?.Invoke(buildingId, LastRefusalReason);
        }

        /// <summary>
        /// Places the active building at the ghost position (the caller checked the spot). TASKS 3.2: with Shift held the
        /// site is appended to the workers' build queue and placement mode stays on; every placement is charged and
        /// validated on its own. Out of resources: the order still goes to the host, which refuses it with the usual
        /// shortage message, and placement mode ends.
        /// </summary>
        public void ConfirmPlacement(bool shiftHeld)
        {
            if (_activeEntry == null || _activeEntry.prefab == null) return;

            // Prerequisite can be lost while the ghost is up (e.g. the barracks was destroyed); the host re-checks too
            if (!CheckPrereqOrRefuse(_activeEntry.buildingId)) { CancelPlacement(); return; }

            var entry = _activeEntry;
            bool affordable = CanAffordLocal(entry.CostBag);
            if (!affordable) RefuseNoResources(entry.buildingId, entry.CostBag);

            var selectedWorkers = SelectedLocalWorkers();
            if (_gateSnapWall != null && WallGate.IsGateId(entry.buildingId))
            {
                // TASKS 5.2: the gate replaces the wall segment it is snapped onto (host: ConvertToGateCommand)
                var wall = _gateSnapWall;
                if (GameServices.Commands != null)
                    CommandBus.Submit(new ConvertToGateCommand { Wall = EntityRegistry.IdOf(wall), Workers = EntityRegistry.IdsOf(selectedWorkers), Queue = shiftHeld });
                else if (affordable)
                {
                    if (deductResourcesOnPlace && PlayerState.Local != null) PlayerState.Local.TrySpendResources(entry.CostBag);
                    ReplaceWallWithGate(wall, entry, GameAuthority.LocalSlot, selectedWorkers, shiftHeld);
                }
                _gateSnapWall = null;
            }
            else if (GameServices.Commands != null)
            {
                // single command path (plan 6.6): the host validates, spends and places
                CommandBus.Submit(new BuildCommand
                {
                    Workers = EntityRegistry.IdsOf(selectedWorkers),
                    BuildingDefId = entry.buildingId,
                    Position = _currentPlacementPosition,
                    Yaw = CurrentYAngle,
                    Queue = shiftHeld
                });
            }
            else if (affordable)
            {
                // no command transport (isolated tests): place directly
                if (deductResourcesOnPlace && PlayerState.Local != null) PlayerState.Local.TrySpendResources(entry.CostBag);
                SpawnSite(entry, _currentPlacementPosition, PlacementRotation, GameAuthority.LocalSlot, selectedWorkers, shiftHeld);
            }

            if (KeepPlacingAfterConfirm(shiftHeld, affordable)) _shiftChain = true;
            else CancelPlacement();
        }

        // ── TASKS 5.1 wall drag ────────────────────────────────────────────

        private void HandleWallInput(Mouse mouse, bool overUi)
        {
            if (_chainActive && !_wallDragging)
            {
                HandleWallChainInput(mouse, overUi);
                return;
            }
            var phase = _wallDragging ? WallDragPhase.Dragging : _wallSwallowRelease ? WallDragPhase.CancelledHeld : WallDragPhase.Idle;
            bool left = mouse.leftButton.wasPressedThisFrame;
            if (phase == WallDragPhase.Idle && overUi) return;
            switch (WallDragMachine.Step(phase, left, mouse.leftButton.isPressed, mouse.rightButton.wasPressedThisFrame, out var next))
            {
                case WallDragEvent.Begin: BeginWallDrag(_currentPlacementPosition); break;
                case WallDragEvent.Update: UpdateWallDrag(_currentPlacementPosition); break;
                case WallDragEvent.Commit: UpdateWallDrag(_currentPlacementPosition); CommitWallLine(IsShiftHeld()); break;
                case WallDragEvent.CancelDrag: CancelWallDrag(next == WallDragPhase.CancelledHeld); break;
                case WallDragEvent.CancelPlacement: CancelPlacement(); break;
            }
            if (phase == WallDragPhase.CancelledHeld) _wallSwallowRelease = next == WallDragPhase.CancelledHeld;
        }

        private bool _wallSwallowRelease;   // a cancelled drag's left button is still down: ignore it until released

        public enum WallChainClick { None, Commit, End }

        /// <summary>
        /// TASKS 7.36 pure rule for a Shift polyline click: right click ends the chain; a left click on the last corner
        /// (double click / zero-length line) ends it; any other left click commits the rubber-band line to the cursor.
        /// </summary>
        public static WallChainClick DecideChainClick(bool pointerOverUi, bool leftPressed, bool rightPressed, Vector3 anchor, Vector3 cursor)
        {
            if (pointerOverUi) return WallChainClick.None;
            if (rightPressed) return WallChainClick.End;
            if (!leftPressed) return WallChainClick.None;
            return WallLineLayout.SameJoint(anchor, cursor) ? WallChainClick.End : WallChainClick.Commit;
        }

        /// <summary>Shift polyline: the line rubber-bands from the last corner; each left click lays it and starts the next.</summary>
        private void HandleWallChainInput(Mouse mouse, bool overUi)
        {
            if (_wallSwallowRelease)
            {
                if (!mouse.leftButton.isPressed) _wallSwallowRelease = false;
                UpdateWallDrag(_currentPlacementPosition);
                return;
            }
            UpdateWallDrag(_currentPlacementPosition);
            switch (DecideChainClick(overUi, mouse.leftButton.wasPressedThisFrame, mouse.rightButton.wasPressedThisFrame, _chainAnchor, _currentPlacementPosition))
            {
                case WallChainClick.End:
                    CancelPlacement();
                    break;
                case WallChainClick.Commit:
                    CommitWallLine(true);
                    _wallSwallowRelease = mouse.leftButton.isPressed;   // this press is spent: its release must not start a drag
                    break;
            }
        }

        /// <summary>TASKS 7.36: starts a Shift polyline at anchor (the end of the line just committed).</summary>
        public void BeginWallChain(Vector3 anchor, Vector3 origin)
        {
            if (_activeEntry == null) return;
            _chainActive = true;
            _chainAnchor = anchor;
            if (!_chainHasOrigin) { _chainOrigin = origin; _chainHasOrigin = true; }
            _wallGateEntry = ResolveWallGateEntry();
        }

        /// <summary>Drops the Shift polyline (its ghosts too); placement mode itself is left to the caller.</summary>
        public void EndWallChain()
        {
            bool was = _chainActive;
            _chainActive = false;
            _chainHasOrigin = false;
            if (was && !_wallDragging) EndWallDrag();
        }

        private BuildingPlacementEntry ResolveWallGateEntry()
        {
            var gate = FindEntry("wall_door");
            // the line's own walls meet the gate's "requires: wall" (TASKS 5.2: the first wall line gets a gate too)
            return gate != null && !GatePrereqMissingOnWall(PlayerState.Local, gate.buildingId, out _, out _) ? gate : null;
        }

        /// <summary>Drops the whole wall line (no placement, ghosts gone) but stays in wall mode; the held button is ignored until released.</summary>
        public void CancelWallDrag(bool leftStillHeld)
        {
            EndWallDrag();
            _wallSwallowRelease = leftStillHeld;
            if (_ghostInstance != null) _ghostInstance.SetActive(true);
        }

        /// <summary>Starts a wall line at start (left press). The gate is offered only when its prerequisite is met.</summary>
        public void BeginWallDrag(Vector3 start)
        {
            if (_activeEntry == null) return;
            if (_chainActive) EndWallChain();   // a fresh drag replaces a waiting polyline
            _wallDragging = true;
            // TASKS 7.36: a press near an own wall end / gate post / tower starts the line exactly on that joint
            _wallStartSnapped = TrySnapWallPoint(start, GameAuthority.LocalSlot, out var snapped);
            _wallStart = _wallStartSnapped ? snapped : start;
            _wallGateEntry = ResolveWallGateEntry();
            UpdateWallDrag(start);
        }

        /// <summary>Re-lays the pieces from the drag start to end, checks each spot and the running price, recolours the ghosts.</summary>
        public void UpdateWallDrag(Vector3 end)
        {
            if ((!_wallDragging && !_chainActive) || _activeEntry == null) return;
            if (_ghostInstance != null) _ghostInstance.SetActive(false);
            if (_chainActive && !_wallDragging) { _wallStart = _chainAnchor; _wallStartSnapped = true; }

            // TASKS 7.36: the end snaps onto another own joint (never back onto the line's own start)
            Vector3 endSnap = end;
            _wallEndSnapped = !WallLineLayout.SameJoint(end, _wallStart)
                              && TrySnapWallPoint(end, GameAuthority.LocalSlot, out endSnap, _wallStart);
            if (_wallEndSnapped) end = endSnap;

            // real prefab lengths (not the catalog grid size) so the gate and its neighbours touch: no gap, no overlap
            float segLen = FootprintLength(_activeEntry);
            float gateLen = _wallGateEntry != null ? FootprintLength(_wallGateEntry) : segLen;
            _wallYaw = WallLineLayout.YawFor(_wallStart, end, CurrentYAngle);
            var rotation = Quaternion.Euler(0f, _wallYaw, 0f);

            _wallPieces.Clear();
            _wallPieces.AddRange(WallLineLayout.LayoutFor(_wallStart, end, segLen, gateLen, _wallGateEntry != null,
                _wallStartSnapped, _wallEndSnapped, _chainActive, CurrentYAngle));
            var terrain = Terrain.activeTerrain;

            // pieces touching an own joint (corner / T / tower) may overlap that neighbour: same rule as the host
            HashSet<Building> neighbours = null;
            if (Application.isPlaying && _wallPieces.Count > 0)
            {
                WallLineLayout.LineEnds(_wallPieces, _wallYaw, segLen, gateLen, out var ls, out var le);
                neighbours = JointNeighbours(GameAuthority.LocalSlot, ls, le);
            }
            _wallValid.Clear();
            for (int i = 0; i < _wallPieces.Count; i++)
            {
                var piece = _wallPieces[i];
                if (terrain != null) { piece.Position.y = terrain.SampleHeight(piece.Position); _wallPieces[i] = piece; }
                var size = piece.IsGate ? _wallGateEntry.size : _activeEntry.size;
                // same rules as the host's PlaceOne: explored ground + free footprint (prereq: gate offered only if met)
                bool ok = CommandExecutor.GroundExploredBy(GameAuthority.LocalSlot, piece.Position)
                          && (!Application.isPlaying || IsSpotFree(piece.Position, size, rotation, neighbours));
                _wallValid.Add(ok);
            }

            var wallCost = _activeEntry.CostBag;
            var gateCost = _wallGateEntry != null ? _wallGateEntry.CostBag : wallCost;
            var have = deductResourcesOnPlace && PlayerState.Local != null ? PlayerState.Local.Resources : new ResourceBag(int.MaxValue / 4, int.MaxValue / 4, int.MaxValue / 4, int.MaxValue / 4);
            _wallTake = WallLineLayout.AffordablePrefix(_wallPieces, _wallValid, have, wallCost, gateCost);
            _wallTakeCost = ResourceBag.Zero;
            foreach (int i in _wallTake) _wallTakeCost = _wallTakeCost + (_wallPieces[i].IsGate ? gateCost : wallCost);

            if (Application.isPlaying) SyncWallGhosts(rotation);
        }

        private void SyncWallGhosts(Quaternion rotation)
        {
            for (int i = 0; i < _wallPieces.Count; i++)
            {
                bool isGate = _wallPieces[i].IsGate;
                if (i < _wallGhosts.Count && (_wallGhosts[i].IsGate != isGate || _wallGhosts[i].Go == null))
                {
                    if (_wallGhosts[i].Go != null) Destroy(_wallGhosts[i].Go);
                    _wallGhosts.RemoveAt(i);
                }
                if (i >= _wallGhosts.Count || _wallGhosts[i].IsGate != isGate)
                {
                    var prefab = isGate ? _wallGateEntry.prefab : _activeEntry.prefab;
                    var wg = new WallGhost { IsGate = isGate };
                    wg.Go = MakeGhost(prefab, _wallPieces[i].Position, rotation, null, wg.Materials);
                    _wallGhosts.Insert(i, wg);
                }

                var g = _wallGhosts[i];
                g.Go.transform.SetPositionAndRotation(_wallPieces[i].Position, rotation);
                g.Go.SetActive(true);
                var color = _wallTake.Contains(i) ? validColor : invalidColor;
                foreach (var mat in g.Materials)
                {
                    if (mat == null) continue;
                    mat.color = color;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                }
            }
            while (_wallGhosts.Count > _wallPieces.Count)
            {
                int last = _wallGhosts.Count - 1;
                if (_wallGhosts[last].Go != null) Destroy(_wallGhosts[last].Go);
                _wallGhosts.RemoveAt(last);
            }
        }

        private void EndWallDrag()
        {
            _wallDragging = false;
            _wallStartSnapped = _wallEndSnapped = false;
            _wallPieces.Clear();
            _wallValid.Clear();
            _wallTake.Clear();
            _wallTakeCost = ResourceBag.Zero;
            foreach (var g in _wallGhosts)
            {
                if (g.Go == null) continue;
                if (Application.isPlaying) Destroy(g.Go); else DestroyImmediate(g.Go);
            }
            _wallGhosts.Clear();
        }

        /// <summary>
        /// Left release: every valid, affordable piece goes to the host as one BuildLineCommand (the host checks and
        /// charges each piece again). Nothing affordable: the first free piece is sent as a plain order so the host
        /// refuses it with the usual shortage message. Shift keeps wall placement on.
        /// </summary>
        public void CommitWallLine(bool shiftHeld)
        {
            if ((!_wallDragging && !_chainActive) || _activeEntry == null) { EndWallDrag(); return; }

            // TASKS 7.36: where this run really ends (the next Shift corner starts there) and whether it closes a loop
            float segLenC = FootprintLength(_activeEntry);
            float gateLenC = _wallGateEntry != null ? FootprintLength(_wallGateEntry) : segLenC;
            WallLineLayout.LineEnds(_wallPieces, _wallYaw, segLenC, gateLenC, out var runStart, out var runEnd);
            bool closesLoop = _chainHasOrigin && _wallEndSnapped && WallLineLayout.SameJoint(runEnd, _chainOrigin);

            var wallEntry = _activeEntry;
            var gateEntry = _wallGateEntry;
            var rotation = Quaternion.Euler(0f, _wallYaw, 0f);
            var workers = SelectedLocalWorkers();
            bool placedAny = _wallTake.Count > 0;

            if (placedAny)
            {
                if (GameServices.Commands != null)
                {
                    var ids = new string[_wallTake.Count];
                    var positions = new Vector3[_wallTake.Count];
                    for (int k = 0; k < _wallTake.Count; k++)
                    {
                        var piece = _wallPieces[_wallTake[k]];
                        ids[k] = piece.IsGate ? gateEntry.buildingId : wallEntry.buildingId;
                        positions[k] = piece.Position;
                    }
                    CommandBus.Submit(new BuildLineCommand
                    {
                        Workers = EntityRegistry.IdsOf(workers),
                        DefIds = ids,
                        Positions = positions,
                        Yaw = _wallYaw,
                        Queue = shiftHeld
                    });
                }
                else
                {
                    int placed = 0;
                    foreach (int i in _wallTake)
                    {
                        var e = _wallPieces[i].IsGate ? gateEntry : wallEntry;
                        if (deductResourcesOnPlace && PlayerState.Local != null && !PlayerState.Local.TrySpendResources(e.CostBag)) continue;
                        SpawnSite(e, _wallPieces[i].Position, rotation, GameAuthority.LocalSlot, workers, shiftHeld || placed > 0);
                        placed++;
                    }
                }
            }
            else
            {
                int firstFree = _wallValid.IndexOf(true);
                if (firstFree >= 0)
                {
                    var e = _wallPieces[firstFree].IsGate ? gateEntry : wallEntry;
                    RefuseNoResources(e.buildingId, e.CostBag);
                    if (GameServices.Commands != null)
                        CommandBus.Submit(new BuildCommand { Workers = EntityRegistry.IdsOf(workers), BuildingDefId = e.buildingId, Position = _wallPieces[firstFree].Position, Yaw = _wallYaw, Queue = shiftHeld });
                }
                else
                {
                    EndWallDrag();   // nothing free under the line: stay in wall mode, like a click on a blocked spot
                    return;
                }
            }

            EndWallDrag();
            if (KeepPlacingAfterConfirm(shiftHeld, placedAny))
            {
                _shiftChain = true;
                // Shift polyline: the next line rubber-bands from this run's end; closing the loop finishes the chain
                if (closesLoop) EndWallChain();
                else BeginWallChain(runEnd, runStart);
            }
            else CancelPlacement();
        }

        /// <summary>
        /// TASKS 5.2 (authority side; the caller checked and charged): removes the wall segment quietly (no collapse, no
        /// destroyed alert; online the despawn replicates) and starts a gate site at its position and yaw. The gate is
        /// longer and thicker than a wall, so the neighbouring segments' ends disappear inside it (no gap).
        /// </summary>
        public Building ReplaceWallWithGate(Building wall, BuildingPlacementEntry gateEntry, PlayerSlot owner, IReadOnlyList<Unit> workers, bool queue)
        {
            if (wall == null || gateEntry == null) return null;
            var pos = wall.transform.position;
            var rot = WallYawRotation(wall);
            wall.RemoveForUpgrade();   // quiet removal: no collapse, no destroyed alert; online the despawn replicates
            return SpawnSite(gateEntry, pos, rot, owner, workers, queue);
        }

        /// <summary>
        /// Creates a construction site for owner (on the host this replicates through EntitySpawner) and puts the given
        /// workers on it, or the owner's nearest free worker when none were given.
        /// </summary>
        public Building SpawnSite(BuildingPlacementEntry entry, Vector3 position, Quaternion rotation, PlayerSlot owner, IReadOnlyList<Unit> workers)
            => SpawnSite(entry, position, rotation, owner, workers, false);

        /// <summary>
        /// queue (TASKS 3.2 / 5.1): busy workers append the site to their build queue (built in placement order)
        /// instead of dropping their current site for it.
        /// </summary>
        public Building SpawnSite(BuildingPlacementEntry entry, Vector3 position, Quaternion rotation, PlayerSlot owner, IReadOnlyList<Unit> workers, bool queue)
        {
            GameObject spawned = EntitySpawner.Instantiate(entry.prefab, position, rotation);
            Building buildingComp = spawned.GetComponent<Building>();

            if (buildingComp != null)
            {
                int hp = buildingComp.MaxHp > 0 ? buildingComp.MaxHp : 500;
                buildingComp.SetOwner(owner);
                buildingComp.Initialize(entry.buildingId, entry.displayName, hp, entry.size);

                // TASKS 5.1: a gate opens its NavMesh carve for its owner's units (the host does the pathing)
                if (WallGate.IsGateId(entry.buildingId) && spawned.GetComponent<WallGate>() == null) spawned.AddComponent<WallGate>();

                // Start building construction process
                var site = buildingComp.StartConstruction();
                VisibilityService.Instance?.Refresh();

                bool workerAssigned = false;
                if (site != null && workers != null)
                {
                    foreach (var unit in workers)
                    {
                        if (unit != null && unit.Role == UnitRole.Worker)
                        {
                            var builder = unit.GetComponent<WorkerBuilder>() ?? unit.gameObject.AddComponent<WorkerBuilder>();
                            if (queue) builder.QueueBuild(site); else builder.CommandBuild(site);
                            workerAssigned = true;
                        }
                    }
                }

                // If no selected worker was tasked, auto-task the nearest available player worker
                if (!workerAssigned && site != null)
                {
                    var allUnits = UnityEngine.Object.FindObjectsByType<Unit>();
                    Unit closestWorker = null;
                    float closestDistSqr = 50f * 50f;

                    for (int i = 0; i < allUnits.Length; i++)
                    {
                        var u = allUnits[i];
                        if (u != null && u.Role == UnitRole.Worker && u.Owner == owner && !u.IsDead)
                        {
                            float dSqr = (u.transform.position - spawned.transform.position).sqrMagnitude;
                            if (dSqr < closestDistSqr)
                            {
                                closestDistSqr = dSqr;
                                closestWorker = u;
                            }
                        }
                    }

                    if (closestWorker != null)
                    {
                        var builder = closestWorker.GetComponent<WorkerBuilder>() ?? closestWorker.gameObject.AddComponent<WorkerBuilder>();
                        if (queue) builder.QueueBuild(site); else builder.CommandBuild(site);
                    }
                }
            }

            OnBuildingPlaced?.Invoke(buildingComp);
            return buildingComp;
        }

        private void SetGhostColor(Color color)
        {
            foreach (var mat in _ghostMaterials)
            {
                if (mat != null)
                {
                    mat.color = color;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                }
            }
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private void InitStyles()
        {
            if (_boxStyle != null) return;

            _darkTex = new Texture2D(1, 1);
            _darkTex.SetPixel(0, 0, new Color(0.10f, 0.12f, 0.16f, 0.95f));
            _darkTex.Apply();

            _bannerTex = new Texture2D(1, 1);
            _bannerTex.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.11f, 0.95f));
            _bannerTex.Apply();

            _boxStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _darkTex }
            };

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            _headerStyle.normal.textColor = new Color(0.95f, 0.85f, 0.45f);

            _collapseBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            _gridButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            _gridButtonStyle.normal.textColor = Color.white;

            _bannerBoxStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _bannerTex }
            };

            _bannerValidStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            _bannerValidStyle.normal.textColor = new Color(0.25f, 1.0f, 0.4f);

            _bannerInvalidStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            _bannerInvalidStyle.normal.textColor = new Color(1.0f, 0.35f, 0.35f);
        }

        private void OnGUI()
        {
            DrawWallDragLabel();   // shown with the Tactical HUD too (it has no wall readout of its own)

            if (!showDebugUI || SuppressLegacyOnGui)
            {
                IsMenuVisible = false;
                return;
            }

            var selection = SelectionManager.Instance;
            bool hasWorker = selection != null && selection.HasWorkerSelected;

            // Only show building menu when player has a worker selected (or while actively placing)
            if (!IsPlacing && (!onlyShowWhenWorkerSelected ? false : !hasWorker))
            {
                IsMenuVisible = false;
                return;
            }

            InitStyles();

            const int cols = 4;
            const int rows = 3;
            const float btnW = 96f;
            const float btnH = 46f;
            const float spacing = 4f;
            const float margin = 8f;
            const float tabHeaderH = 26f;
            const float headerH = 20f;

            float boxW = cols * btnW + (cols - 1) * spacing + margin * 2; // ~412px
            float boxH = tabHeaderH + headerH + rows * btnH + (rows - 1) * spacing + margin * 2; // ~210px

            // Command grid sits at the bottom-left corner (startX = 15f), Info card is placed to its right
            float startX = 15f;
            float startY = Screen.height - boxH - 20f;

            // If collapsed by player, show a compact toggle bar
            if (isMenuCollapsed && !IsPlacing)
            {
                float miniW = 190f;
                float miniH = 26f;
                Rect miniRect = new Rect(startX, Screen.height - miniH - 20f, miniW, miniH);
                MenuRect = miniRect;
                IsMenuVisible = true;

                if (GUI.Button(miniRect, "▲ 🔨 İnşaat Menüsü [Q-V]"))
                {
                    isMenuCollapsed = false;
                }
                return;
            }

            Rect fullRect = new Rect(startX, startY, boxW, boxH);
            MenuRect = fullRect;
            IsMenuVisible = true;

            // Draw Background Box
            GUI.Box(fullRect, GUIContent.none, _boxStyle);

            // Tab Headers (Ekonomi vs Askeri)
            float tabW = (boxW - margin * 2 - spacing) * 0.5f;
            Rect tab1Rect = new Rect(startX + margin, startY + margin, tabW, tabHeaderH);
            Rect tab2Rect = new Rect(tab1Rect.xMax + spacing, startY + margin, tabW, tabHeaderH);

            GUI.backgroundColor = _activeCategoryIndex == 0 ? new Color(0.35f, 0.85f, 1f, 1f) : new Color(0.45f, 0.45f, 0.45f, 0.85f);
            if (GUI.Button(tab1Rect, "🌾 Ekonomi [Tab]"))
            {
                _activeCategoryIndex = 0;
            }

            GUI.backgroundColor = _activeCategoryIndex == 1 ? new Color(1f, 0.45f, 0.45f, 1f) : new Color(0.45f, 0.45f, 0.45f, 0.85f);
            if (GUI.Button(tab2Rect, "⚔️ Askeri [Tab]"))
            {
                _activeCategoryIndex = 1;
            }
            GUI.backgroundColor = Color.white;

            // Header Title & Collapse Button
            string catLabel = _activeCategoryIndex == 0 ? "🌾 <b>EKONOMİ & SİVİL (Q-V)</b>" : "⚔️ <b>ASKERİ & SAVUNMA (Q-V)</b>";
            GUI.Label(new Rect(startX + margin, startY + margin + tabHeaderH + 2f, boxW - 50f, headerH), catLabel, _headerStyle);
            if (GUI.Button(new Rect(startX + boxW - margin - 22f, startY + margin + tabHeaderH + 2f, 22f, 18f), "▼", _collapseBtnStyle))
            {
                isMenuCollapsed = true;
            }

            // Status Banner while placing
            if (IsPlacing)
            {
                Rect bannerRect = new Rect(startX, startY - 26f, boxW, 22f);
                bool canAfford = PlayerState.Local == null || PlayerState.Local.CanAfford(_activeEntry.CostBag);
                string bannerText;
                if (!canAfford)
                {
                    bannerText = $"Yetersiz Kaynak! ({_activeEntry.CostText} gerekli)";
                }
                else if (_isCurrentPositionValid)
                {
                    bannerText = "[Sol Tık] İnşa Et  |  [Sağ Tık / Esc] İptal  |  [Shift] Seri İnşa";
                }
                else
                {
                    bannerText = "Geçersiz Konum (Engel var veya alan uygun değil)";
                }
                GUI.Box(bannerRect, GUIContent.none, _bannerBoxStyle);
                GUI.Label(bannerRect, bannerText, _isCurrentPositionValid && canAfford ? _bannerValidStyle : _bannerInvalidStyle);
            }

            // Active Category Grid Buttons (4 cols x 3 rows)
            string currentCat = _activeCategoryIndex == 0 ? "Economy" : "Military";
            var activeBuildings = availableBuildings.FindAll(b => b.category == currentCat);

            float gridStartY = startY + margin + tabHeaderH + headerH + 2f;
            for (int i = 0; i < activeBuildings.Count && i < 12; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float bx = startX + margin + c * (btnW + spacing);
                float by = gridStartY + r * (btnH + spacing);
                Rect btnRect = new Rect(bx, by, btnW, btnH);

                var b = activeBuildings[i];
                bool isSelected = IsPlacing && _activeEntry != null && _activeEntry.buildingId == b.buildingId;
                bool canAfford = PlayerState.Local == null || PlayerState.Local.CanAfford(b.CostBag);

                string hotkeyStr = b.hotkey != Key.None ? $"[{b.hotkey}]" : "";
                string costColor = canAfford ? "#ffdd44" : "#ff5555";
                string costText = b.CostText;

                string nameColor = canAfford ? "#ffffff" : "#aaaaaa";
                string btnContent = $"<color={nameColor}><b>{hotkeyStr} {b.displayName}</b></color>\n<color={costColor}>{costText}</color>";

                if (isSelected)
                {
                    GUI.backgroundColor = new Color(0.2f, 0.95f, 1f, 1f);
                }
                else if (!canAfford)
                {
                    GUI.backgroundColor = new Color(0.45f, 0.35f, 0.35f, 0.65f);
                }
                else
                {
                    GUI.backgroundColor = Color.white;
                }

                if (GUI.Button(btnRect, btnContent, _gridButtonStyle))
                {
                    if (isSelected) CancelPlacement();
                    else if (canAfford) StartPlacement(b.buildingId);
                }
            }

            GUI.backgroundColor = Color.white;
        }

        /// <summary>Turkish readout of the current wall drag, e.g. "Sur: 6/7 parça (+ kapı) | 40 Taş".</summary>
        public string WallDragSummary()
        {
            if ((!_wallDragging && !_chainActive) || _wallPieces.Count == 0) return null;
            bool gatePlaced = false;
            foreach (int i in _wallTake) if (_wallPieces[i].IsGate) gatePlaced = true;
            string text = $"Sur: {_wallTake.Count}/{_wallPieces.Count} parça{(gatePlaced ? " (+ kapı)" : "")} | {BuildingCostLookup.Format(_wallTakeCost)}";
            if (_wallTake.Count < _wallPieces.Count) text += "  (kırmızılar konmaz)";
            if (_wallStartSnapped || _wallEndSnapped) text += "  (bağlandı)";
            if (_chainActive) text += "  [Sol Tık] köşe  [Sağ Tık] bitir";
            return text;
        }

        private void DrawWallDragLabel()
        {
            if ((!_wallDragging && !_chainActive) || Event.current == null || Event.current.type != EventType.Repaint) return;
            var mouse = Mouse.current;
            if (mouse == null) return;
            string text = WallDragSummary();
            if (string.IsNullOrEmpty(text)) return;
            Vector2 m = mouse.position.ReadValue();
            var rect = new Rect(m.x + 18f, Screen.height - m.y + 12f, _chainActive ? 480f : 360f, 24f);
            rect.x = Mathf.Clamp(rect.x, 4f, Mathf.Max(4f, Screen.width - rect.width - 4f));
            if (rect.x > m.x - 4f && m.x + 18f + rect.width > Screen.width - 4f) rect.x = Mathf.Max(4f, m.x - 18f - rect.width);   // flip left of the cursor instead of covering it
            rect.y = Mathf.Clamp(rect.y, 4f, Mathf.Max(4f, Screen.height - rect.height - 4f));
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = _wallTake.Count > 0 ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.5f);
            GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, rect.width - 12f, rect.height), text);
            GUI.color = old;
        }

        private void OnDestroy()
        {
            EndWallDrag();
            if (_snapRingA != null) Destroy(_snapRingA);
            if (_snapRingB != null) Destroy(_snapRingB);
            if (Instance == this) Instance = null;
        }

#if UNITY_EDITOR
        [ContextMenu("Setup Final Buildings Catalog (4-Column AoE Grid)")]
        public void SetupFinalBuildingCatalog()
        {
            availableBuildings.Clear();

            // Costs below are only the fallback (CostBag reads buildings.json). They mirror the json wood/gold
            // amounts; the entry has no stone field, so stone parts live only in buildings.json (noted per line).

            // Category: Economy (Civilian)
            // Row 1: house (Q), market (W), minecamp (E), lumbermill (R)
            AddCatalogEntry("house", "Ev", $"{FinalBuildingsFolder}/red/home_A_red.prefab", Key.Q, 50, new Vector2Int(3, 3), "Economy");
            AddCatalogEntry("market", "Pazar", $"{FinalBuildingsFolder}/red/market_red.prefab", Key.W, 125,new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("minecamp", "Maden Kampı", $"{FinalBuildingsFolder}/red/minecamp_red.prefab", Key.E, 100, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("lumbermill", "Kereste", $"{FinalBuildingsFolder}/red/lumbermill_red.prefab", Key.R, 100, new Vector2Int(5, 5), "Economy");

            // Row 2: windmill (A), church (S), towncenter (D), wonder (F)
            AddCatalogEntry("windmill", "Değirmen", $"{FinalBuildingsFolder}/red/windmill_red.prefab", Key.A, 100, new Vector2Int(5, 4), "Economy");
            AddCatalogEntry("church", "Cami", $"{FinalBuildingsFolder}/red/church_red.prefab", Key.S, 175, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("town_center", "Şehir Mrkz", $"{FinalBuildingsFolder}/home tower.prefab", Key.D, 275, new Vector2Int(4, 4), "Economy");   // + 100 stone (json only)
            AddCatalogEntry("wonder", "Harika", $"{FinalBuildingsFolder}/Wonder.prefab", Key.F, 1000, new Vector2Int(8, 8), "Economy", goldCost: 1000);   // + 1000 stone (json only)

            // Row 3: wall (Z), walldoor (X)
            AddCatalogEntry("wall", "Sur", $"{FinalBuildingsFolder}/Walls/Wall_Age_1.prefab", Key.Z, 0, new Vector2Int(6, 2), "Economy");   // 5 stone (json only)
            AddCatalogEntry("walldoor", "Sur Kapısı", $"{FinalBuildingsFolder}/Walls/Wall_Door_Age_1.prefab", Key.X, 0, new Vector2Int(8, 3), "Economy");   // 30 stone (json only)
            // farm (C): infinite food field for its owner's workers (FarmField child = ResourceNode farm_field)
            AddCatalogEntry("farm", "Çiftlik", $"{FinalBuildingsFolder}/red/farm_red.prefab", Key.C, 60, new Vector2Int(5, 4), "Economy");

            // Category: Military
            // Row 1: barracks (Q), archery (W), blacksmith (E), watchtower (R)
            AddCatalogEntry("barracks", "Kışla", $"{FinalBuildingsFolder}/red/barracks_red.prefab", Key.Q, 175, new Vector2Int(5, 5), "Military");
            AddCatalogEntry("archery", "Okçu Alanı", $"{FinalBuildingsFolder}/red/archery_red.prefab", Key.W, 175,new Vector2Int(5, 5), "Military");
            AddCatalogEntry("blacksmith", "Demirci", $"{FinalBuildingsFolder}/red/blacksmith_red.prefab", Key.E, 150, new Vector2Int(5, 5), "Military");
            AddCatalogEntry("watchtower", "Gözetleme", $"{FinalBuildingsFolder}/red/watchtower_A_red.prefab", Key.R, 50, new Vector2Int(4, 4), "Military");   // + 125 stone (json only)

            // Row 2: castle (A)
            AddCatalogEntry("castle", "Kale", $"{FinalBuildingsFolder}/red/castle_red.prefab", Key.A, 0, new Vector2Int(6, 6), "Military");   // 650 stone (json only)
            // stable (S): trains the cavalry line from units.json (trained_at = stable)
            AddCatalogEntry("stable", "Ahır", $"{FinalBuildingsFolder}/red/stable_red.prefab", Key.S, 175, new Vector2Int(6, 4), "Military");

            EditorUtility.SetDirty(this);
            Debug.Log($"[BuildingPlacementManager] Setup final building catalog completed with {availableBuildings.Count} entries.");
        }

        private void AddCatalogEntry(string id, string displayName, string prefabPath, Key hotkey, int woodCost, Vector2Int size, string category = "Economy", int goldCost = 0)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[BuildingPlacementManager] Could not find prefab at: {prefabPath}");
            }

            availableBuildings.Add(new BuildingPlacementEntry
            {
                buildingId = id,
                displayName = displayName,
                prefab = prefab,
                hotkey = hotkey,
                woodCost = woodCost,
                goldCost = goldCost,
                size = size,
                category = category
            });
        }
#endif
    }
}
