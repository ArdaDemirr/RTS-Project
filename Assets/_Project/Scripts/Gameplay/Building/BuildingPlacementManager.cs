using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    [Serializable]
    public class BuildingPlacementEntry
    {
        public string buildingId = "barracks";
        public string displayName = "Barracks";
        public GameObject prefab;
        public Key hotkey = Key.B;
        public int woodCost = 150;
        public Vector2Int size = new Vector2Int(5, 5);
        public string category = "Main";
    }

    /// <summary>
    /// Handles RTS building placement mode, ghost preview, collision validation,
    /// and instantiating buildings in the world.
    /// Uses mathematical ground plane raycasting so hovering over existing buildings/roofs
    /// does not deflect the placement target point.
    /// </summary>
    public class BuildingPlacementManager : MonoBehaviour
    {
        public static BuildingPlacementManager Instance { get; private set; }

        private static readonly string[] Categories = new string[] { "Main (AoE)", "KayKit", "Village", "Fantasy RTS", "Nature" };
        private static readonly string[] CategoryKeys = new string[] { "Main", "KayKit", "Village", "Fantasy", "Nature" };
        private int _selectedCategoryIndex = 0;
        private Vector2 _scrollPosition = Vector2.zero;

        [Header("Building Catalog")]
        [SerializeField] private List<BuildingPlacementEntry> availableBuildings = new List<BuildingPlacementEntry>();

        [Header("Placement Settings")]
        [SerializeField] private LayerMask groundLayerMask;
        [SerializeField] private LayerMask obstacleLayerMask;
        [SerializeField] private bool snapToGrid = true;
        [SerializeField] private float gridSize = 1f;

        [Header("Placement Orientation")]
        [Tooltip("Fixed world Y rotation angle for placed buildings (Age of Empires isometric 3/4 angle, front angled right)")]
        [SerializeField] private float fixedPlacementYAngle = -45.0f;

        [Header("Ghost Visuals")]
        [SerializeField] private Color validColor = new Color(0.2f, 1f, 0.3f, 0.6f);
        [SerializeField] private Color invalidColor = new Color(1f, 0.2f, 0.2f, 0.7f);

        [Header("Debug UI")]
        [SerializeField] private bool showDebugUI = true;
        [SerializeField] private bool isMenuCollapsed = false;

        public bool IsMenuVisible { get; private set; }
        public Rect MenuRect { get; private set; }

        public float FixedPlacementYAngle => fixedPlacementYAngle;
        public Quaternion PlacementRotation => Quaternion.Euler(0f, fixedPlacementYAngle, 0f);

        private BuildingPlacementEntry _activeEntry;
        private GameObject _ghostInstance;
        private readonly List<Renderer> _ghostRenderers = new List<Renderer>();
        private readonly List<Material> _ghostMaterials = new List<Material>();
        private bool _isCurrentPositionValid;
        private Vector3 _currentPlacementPosition;
        private Camera _mainCamera;
        private Plane _groundMathPlane;

        public bool IsPlacing => _activeEntry != null && _ghostInstance != null;
        public IReadOnlyList<BuildingPlacementEntry> AvailableBuildings => availableBuildings;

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

            for (int i = 0; i < availableBuildings.Count; i++)
            {
                var entry = availableBuildings[i];
                if (entry.hotkey != Key.None && keyboard[entry.hotkey].wasPressedThisFrame)
                {
                    StartPlacement(entry.buildingId);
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

            // Sync active tab to entry's category
            for (int i = 0; i < CategoryKeys.Length; i++)
            {
                if (string.Equals(entry.category, CategoryKeys[i], StringComparison.OrdinalIgnoreCase))
                {
                    _selectedCategoryIndex = i;
                    break;
                }
            }

            CancelPlacement();

            _activeEntry = entry;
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
            if (!NavMesh.SamplePosition(position, out _, 2.5f, NavMesh.AllAreas))
            {
                return false;
            }

            // Margin check (0.42f) ensures buildings can be placed closely side-by-side without false collisions
            Vector3 halfExtents = new Vector3(size.x * 0.42f, 1.5f, size.y * 0.42f);
            Vector3 center = position + Vector3.up * 1.5f;

            Collider[] hits = Physics.OverlapBox(center, halfExtents, PlacementRotation, obstacleLayerMask, QueryTriggerInteraction.Ignore);
            return hits.Length == 0;
        }

        private void HandlePlacementInput()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (IsPointerOverBuildMenu(mousePos)) return;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (_isCurrentPositionValid)
                {
                    PlaceBuilding();
                }
            }

            if (mouse.rightButton.wasPressedThisFrame)
            {
                CancelPlacement();
            }
        }

        private bool IsPointerOverBuildMenu(Vector2 mouseScreenPos)
        {
            if (!showDebugUI) return false;

            string currentCategoryKey = CategoryKeys[_selectedCategoryIndex];
            var filtered = availableBuildings.FindAll(b => 
                string.Equals(b.category, currentCategoryKey, StringComparison.OrdinalIgnoreCase) ||
                (currentCategoryKey == "Main" && string.IsNullOrEmpty(b.category)));

            int cols = 4;
            int buttonWidth = 115;
            int margin = 8;
            int startX = 15;
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)filtered.Count / cols));
            int visibleRows = Mathf.Min(rows, 4);
            int boxWidth = (cols * (buttonWidth + 5)) + margin * 2;
            int toolbarHeight = 28;
            int viewHeight = visibleRows * (32 + 5) + 6;
            int boxHeight = viewHeight + 40 + toolbarHeight;
            float maxScreenY = boxHeight + 125;
            float maxScreenX = startX + boxWidth + 10;

            return mouseScreenPos.x >= 0 && mouseScreenPos.x <= maxScreenX &&
                   mouseScreenPos.y >= 0 && mouseScreenPos.y <= maxScreenY;
        }

        private void PlaceBuilding()
        {
            if (_activeEntry == null || _activeEntry.prefab == null) return;

            GameObject spawned = Instantiate(_activeEntry.prefab, _currentPlacementPosition, PlacementRotation);
            Building buildingComp = spawned.GetComponent<Building>();

            if (buildingComp != null)
            {
                int hp = _activeEntry.prefab.GetComponent<Building>() != null 
                    ? _activeEntry.prefab.GetComponent<Building>().MaxHp 
                    : 700;
                buildingComp.SetOwner(PlayerSlot.P1);
                buildingComp.Initialize(_activeEntry.buildingId, _activeEntry.displayName, hp, _activeEntry.size);

                // Start building construction process
                var site = buildingComp.StartConstruction();

                // If player had worker units selected, auto-assign them to build the new structure
                bool workerAssigned = false;
                if (SelectionManager.Instance != null && site != null)
                {
                    foreach (var sel in SelectionManager.Instance.SelectedUnits)
                    {
                        if (sel == null) continue;
                        var unit = sel.GetComponent<Unit>();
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
                    var allUnits = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None);
                    Unit closestWorker = null;
                    float closestDistSqr = 50f * 50f;

                    for (int i = 0; i < allUnits.Length; i++)
                    {
                        var u = allUnits[i];
                        if (u != null && u.Role == UnitRole.Worker && u.Owner == PlayerSlot.P1 && !u.IsDead)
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

            var keyboard = Keyboard.current;
            bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

            if (!shiftHeld)
            {
                CancelPlacement();
            }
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

        private void OnGUI()
        {
            if (!showDebugUI)
            {
                IsMenuVisible = false;
                return;
            }

            // Building menu is strictly visible only when a worker unit is selected, or when actively placing
            var selection = SelectionManager.Instance;
            bool hasWorker = selection != null && selection.HasWorkerSelected;
            if (!hasWorker && !IsPlacing)
            {
                IsMenuVisible = false;
                return;
            }

            // If a building is selected and we are not currently placing, yield the area to building production
            bool isBuildingSelected = selection != null && selection.HasBuildingSelected;
            if (isBuildingSelected && !IsPlacing)
            {
                IsMenuVisible = false;
                return;
            }

            // If collapsed by player, show a neat compact toggle bar
            if (isMenuCollapsed && !IsPlacing)
            {
                float miniW = 180f;
                float miniH = 26f;
                float miniX = 14f;
                float miniY = Screen.height - miniH - 12f;
                Rect miniRect = new Rect(miniX, miniY, miniW, miniH);
                MenuRect = miniRect;
                IsMenuVisible = true;

                if (GUI.Button(miniRect, "▲ 🔨 Insaat Menusu"))
                {
                    isMenuCollapsed = false;
                }
                return;
            }

            string currentCategoryKey = CategoryKeys[_selectedCategoryIndex];
            var filtered = availableBuildings.FindAll(b => 
                string.Equals(b.category, currentCategoryKey, StringComparison.OrdinalIgnoreCase) ||
                (currentCategoryKey == "Main" && string.IsNullOrEmpty(b.category)));

            int cols = 4;
            int buttonWidth = 115;
            int buttonHeight = 32;
            int margin = 8;
            int startX = 15;
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)filtered.Count / cols));
            int visibleRows = Mathf.Min(rows, 4);
            int boxWidth = (cols * (buttonWidth + 5)) + margin * 2;
            int toolbarHeight = 28;
            int viewHeight = visibleRows * (buttonHeight + 5) + 6;
            int boxHeight = viewHeight + 40 + toolbarHeight;
            int startY = Screen.height - boxHeight - 20;

            Rect fullRect = new Rect(startX - margin, startY - 20, boxWidth, boxHeight);
            MenuRect = fullRect;
            IsMenuVisible = true;

            GUI.Box(fullRect, "Insaat Menusu (Build)");

            // Collapse Button in top right of header
            if (GUI.Button(new Rect(startX + boxWidth - margin - 28, startY - 18, 24, 16), "▼"))
            {
                isMenuCollapsed = true;
            }

            // Category Tab Toolbar
            int prevCat = _selectedCategoryIndex;
            _selectedCategoryIndex = GUI.Toolbar(new Rect(startX, startY + 5, boxWidth - margin * 2, toolbarHeight), _selectedCategoryIndex, Categories);
            if (_selectedCategoryIndex != prevCat)
            {
                _scrollPosition = Vector2.zero;
            }

            // Buildings grid for selected category (scrollable if rows > 4)
            int scrollAreaWidth = boxWidth - margin * 2;
            Rect viewRect = new Rect(startX, startY + 5 + toolbarHeight + 6, scrollAreaWidth, viewHeight);
            float totalContentHeight = rows * (buttonHeight + 5) + 4;
            Rect contentRect = new Rect(0, 0, scrollAreaWidth - (rows > visibleRows ? 18 : 0), totalContentHeight);

            _scrollPosition = GUI.BeginScrollView(viewRect, _scrollPosition, contentRect);
            for (int i = 0; i < filtered.Count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float x = c * (buttonWidth + 5);
                float y = r * (buttonHeight + 5);

                var b = filtered[i];
                string label = b.hotkey != Key.None ? $"{b.displayName} [{b.hotkey}]" : b.displayName;
                bool isSelected = IsPlacing && _activeEntry != null && _activeEntry.buildingId == b.buildingId;

                GUI.backgroundColor = isSelected ? Color.cyan : Color.white;

                if (GUI.Button(new Rect(x, y, buttonWidth, buttonHeight), label))
                {
                    if (isSelected) CancelPlacement();
                    else StartPlacement(b.buildingId);
                }
            }
            GUI.EndScrollView();

            GUI.backgroundColor = Color.white;

            if (IsPlacing)
            {
                string statusText = _isCurrentPositionValid 
                    ? "✓ Sol Tik: Yerlestir | Sag Tik: Iptal" 
                    : "✗ Gecersiz Konum (Baska bir bina, birim veya NavMesh disi)";

                GUI.color = _isCurrentPositionValid ? Color.green : Color.red;
                GUI.Label(new Rect(startX + boxWidth + 15, startY + 15, 380, 30), statusText);
                GUI.color = Color.white;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
