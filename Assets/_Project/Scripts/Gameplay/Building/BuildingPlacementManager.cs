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

        private void Start()
        {
            SpawnShowcaseBuildingsRow();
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
#if UNITY_EDITOR
            if (id == "house_b")
            {
                return AssetDatabase.LoadAssetAtPath<GameObject>($"{FinalBuildingsFolder}/red/home_B_red.prefab");
            }
            if (id == "watchtower_b")
            {
                return AssetDatabase.LoadAssetAtPath<GameObject>($"{FinalBuildingsFolder}/red/watchtower_B_red.prefab");
            }
#endif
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
                UpdateGhostPositionAndValidation();
                HandlePlacementInput();
            }
        }

        private void HandleHotkeyInputs()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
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

            CancelPlacement();

            _activeEntry = entry;
            _extraRotationAngle = 0f;
            CreateGhost(entry.prefab);
        }

        public void CancelPlacement()
        {
            if (_ghostInstance != null)
            {
                Destroy(_ghostInstance);
                _ghostInstance = null;
            }

            _ghostRenderers.Clear();
            _ghostMaterials.Clear();
            _activeEntry = null;
            _isCurrentPositionValid = false;
            _extraRotationAngle = 0f;

            OnPlacementCancelled?.Invoke();
        }

        private void CreateGhost(GameObject sourcePrefab)
        {
            _ghostInstance = Instantiate(sourcePrefab, _currentPlacementPosition, PlacementRotation);
            _ghostInstance.name = "Ghost_" + sourcePrefab.name;

            var componentsToDisable = _ghostInstance.GetComponentsInChildren<MonoBehaviour>();
            foreach (var comp in componentsToDisable)
            {
                comp.enabled = false;
            }

            var colliders = _ghostInstance.GetComponentsInChildren<Collider>();
            foreach (var col in colliders)
            {
                col.enabled = false;
            }

            var obstacles = _ghostInstance.GetComponentsInChildren<NavMeshObstacle>();
            foreach (var obs in obstacles)
            {
                obs.enabled = false;
            }

            int ghostLayer = LayerMask.NameToLayer("PlacementGhost");
            if (ghostLayer != -1)
            {
                SetLayerRecursively(_ghostInstance, ghostLayer);
            }

            _ghostRenderers.Clear();
            _ghostMaterials.Clear();

            var renderers = _ghostInstance.GetComponentsInChildren<Renderer>();
            Shader ghostShader = Shader.Find("Universal Render Pipeline/Unlit") 
                                 ?? Shader.Find("Universal Render Pipeline/Lit") 
                                 ?? Shader.Find("Standard");

            foreach (var r in renderers)
            {
                _ghostRenderers.Add(r);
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

                _ghostMaterials.Add(ghostMat);
            }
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

                _ghostInstance.transform.position = _currentPlacementPosition;
                _ghostInstance.transform.rotation = PlacementRotation;
                _ghostInstance.SetActive(true);

                _isCurrentPositionValid = CheckPlacementValidity(_currentPlacementPosition, _activeEntry.size);
                SetGhostColor(_isCurrentPositionValid ? validColor : invalidColor);
            }
            else
            {
                _ghostInstance.SetActive(false);
                _isCurrentPositionValid = false;
            }
        }

        private bool CheckPlacementValidity(Vector3 position, Vector2Int size)
        {
            if (deductResourcesOnPlace && PlayerState.Local != null && _activeEntry != null)
            {
                if (!PlayerState.Local.CanAfford(_activeEntry.CostBag))
                {
                    return false;
                }
            }

            return IsSpotFree(position, size, PlacementRotation);
        }

        /// <summary>Ground is walkable and nothing blocks the footprint. The host re-checks this for every BuildCommand.</summary>
        public bool IsSpotFree(Vector3 position, Vector2Int size, Quaternion rotation)
        {
            if (!NavMesh.SamplePosition(position, out _, 2.5f, NavMesh.AllAreas))
            {
                return false;
            }

            // Margin check (0.42f) ensures buildings can be placed closely side-by-side without false collisions
            Vector3 halfExtents = new Vector3(size.x * 0.42f, 1.5f, size.y * 0.42f);
            Vector3 center = position + Vector3.up * 1.5f;

            Collider[] hits = Physics.OverlapBox(center, halfExtents, rotation, obstacleLayerMask, QueryTriggerInteraction.Ignore);
            return hits.Length == 0;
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

            switch (DecideClick(overUi, mouse.leftButton.wasPressedThisFrame, mouse.rightButton.wasPressedThisFrame, _isCurrentPositionValid))
            {
                case PlacementClickAction.Place: PlaceBuilding(); break;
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

        private void PlaceBuilding()
        {
            if (_activeEntry == null || _activeEntry.prefab == null) return;

            // Affordability is checked here for quick feedback; the host checks and spends again when it runs the order
            if (deductResourcesOnPlace && PlayerState.Local != null && !PlayerState.Local.CanAfford(_activeEntry.CostBag))
            {
                Debug.LogWarning($"[BuildingPlacementManager] Yetersiz kaynak! {_activeEntry.CostText} gerekli.");
                return;
            }

            var selectedWorkers = new List<Unit>();
            if (SelectionManager.Instance != null)
            {
                foreach (var sel in SelectionManager.Instance.SelectedUnits)
                {
                    var unit = sel != null ? sel.GetComponent<Unit>() : null;
                    if (unit != null && unit.Role == UnitRole.Worker && unit.Owner == GameAuthority.LocalSlot) selectedWorkers.Add(unit);
                }
            }

            if (GameServices.Commands != null)
            {
                // single command path (plan 6.6): the host validates, spends and places
                CommandBus.Submit(new BuildCommand
                {
                    Workers = EntityRegistry.IdsOf(selectedWorkers),
                    BuildingDefId = _activeEntry.buildingId,
                    Position = _currentPlacementPosition,
                    Yaw = CurrentYAngle
                });
            }
            else
            {
                // no command transport (isolated tests): place directly
                if (deductResourcesOnPlace && PlayerState.Local != null) PlayerState.Local.TrySpendResources(_activeEntry.CostBag);
                SpawnSite(_activeEntry, _currentPlacementPosition, PlacementRotation, GameAuthority.LocalSlot, selectedWorkers);
            }

            var keyboard = Keyboard.current;
            bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

            if (!shiftHeld)
            {
                CancelPlacement();
            }
        }

        /// <summary>
        /// Creates a construction site for owner (on the host this replicates through EntitySpawner) and puts the given
        /// workers on it, or the owner's nearest free worker when none were given.
        /// </summary>
        public Building SpawnSite(BuildingPlacementEntry entry, Vector3 position, Quaternion rotation, PlayerSlot owner, IReadOnlyList<Unit> workers)
        {
            GameObject spawned = EntitySpawner.Instantiate(entry.prefab, position, rotation);
            Building buildingComp = spawned.GetComponent<Building>();

            if (buildingComp != null)
            {
                int hp = buildingComp.MaxHp > 0 ? buildingComp.MaxHp : 500;
                buildingComp.SetOwner(owner);
                buildingComp.Initialize(entry.buildingId, entry.displayName, hp, entry.size);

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
                            builder.CommandBuild(site);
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
                        builder.CommandBuild(site);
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

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

#if UNITY_EDITOR
        [ContextMenu("Setup Final Buildings Catalog (4-Column AoE Grid)")]
        public void SetupFinalBuildingCatalog()
        {
            availableBuildings.Clear();

            // Category: Economy (Civilian)
            // Row 1: house (Q), market (W), minecamp (E), lumbermill (R)
            AddCatalogEntry("house", "Ev", $"{FinalBuildingsFolder}/red/home_A_red.prefab", Key.Q, 50, new Vector2Int(3, 3), "Economy");
            AddCatalogEntry("market", "Pazar", $"{FinalBuildingsFolder}/red/market_red.prefab", Key.W, 100, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("minecamp", "Maden Kampı", $"{FinalBuildingsFolder}/red/minecamp_red.prefab", Key.E, 100, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("lumbermill", "Kereste", $"{FinalBuildingsFolder}/red/lumbermill_red.prefab", Key.R, 100, new Vector2Int(5, 5), "Economy");

            // Row 2: windmill (A), church (S), towncenter (D), wonder (F)
            AddCatalogEntry("windmill", "Değirmen", $"{FinalBuildingsFolder}/red/windmill_red.prefab", Key.A, 100, new Vector2Int(5, 4), "Economy");
            AddCatalogEntry("church", "Kilise", $"{FinalBuildingsFolder}/red/church_red.prefab", Key.S, 150, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("town_center", "Şehir Mrkz", $"{FinalBuildingsFolder}/home tower.prefab", Key.D, 350, new Vector2Int(4, 4), "Economy");
            AddCatalogEntry("wonder", "Harika", $"{FinalBuildingsFolder}/Wonder.prefab", Key.F, 1000, new Vector2Int(8, 8), "Economy");

            // Row 3: wall (Z), walldoor (X)
            AddCatalogEntry("wall", "Sur", $"{FinalBuildingsFolder}/Walls/Wall_Age_1.prefab", Key.Z, 10, new Vector2Int(6, 2), "Economy");
            AddCatalogEntry("walldoor", "Sur Kapısı", $"{FinalBuildingsFolder}/Walls/Wall_Door_Age_1.prefab", Key.X, 50, new Vector2Int(8, 3), "Economy");
            // farm (C): infinite food field for its owner's workers (FarmField child = ResourceNode farm_field)
            AddCatalogEntry("farm", "Çiftlik", $"{FinalBuildingsFolder}/red/farm_red.prefab", Key.C, 60, new Vector2Int(5, 4), "Economy");

            // Category: Military
            // Row 1: barracks (Q), archery (W), blacksmith (E), watchtower (R)
            AddCatalogEntry("barracks", "Kışla", $"{FinalBuildingsFolder}/red/barracks_red.prefab", Key.Q, 150, new Vector2Int(5, 5), "Military");
            AddCatalogEntry("archery", "Okçu Alanı", $"{FinalBuildingsFolder}/red/archery_red.prefab", Key.W, 150, new Vector2Int(5, 5), "Military");
            AddCatalogEntry("blacksmith", "Demirci", $"{FinalBuildingsFolder}/red/blacksmith_red.prefab", Key.E, 150, new Vector2Int(5, 5), "Military");
            AddCatalogEntry("watchtower", "Gözetleme", $"{FinalBuildingsFolder}/red/watchtower_A_red.prefab", Key.R, 125, new Vector2Int(4, 4), "Military");

            // Row 2: castle (A)
            AddCatalogEntry("castle", "Kale", $"{FinalBuildingsFolder}/red/castle_red.prefab", Key.A, 350, new Vector2Int(6, 6), "Military");
            // stable (S): trains the cavalry line from units.json (trained_at = stable)
            AddCatalogEntry("stable", "Ahır", $"{FinalBuildingsFolder}/red/stable_red.prefab", Key.S, 175, new Vector2Int(6, 4), "Military");

            EditorUtility.SetDirty(this);
            Debug.Log($"[BuildingPlacementManager] Setup final building catalog completed with {availableBuildings.Count} entries.");
        }

        private void AddCatalogEntry(string id, string displayName, string prefabPath, Key hotkey, int woodCost, Vector2Int size, string category = "Economy")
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
                size = size,
                category = category
            });
        }
#endif
    }
}
