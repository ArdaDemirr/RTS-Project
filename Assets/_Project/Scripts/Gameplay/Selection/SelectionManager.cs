using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Central manager for RTS unit selection and group movement orders.
    /// Handles single-click, Shift multi-selection, Age of Empires style drag box,
    /// and right-click movement with tactical formations and visual feedback.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SelectionManager : MonoBehaviour
    {
        public static SelectionManager Instance { get; private set; }

        [Header("Layers")]
        [Tooltip("Layer mask for selectable units")]
        [SerializeField] private LayerMask unitLayerMask;
        [Tooltip("Layer mask for clickable ground")]
        [SerializeField] private LayerMask groundLayerMask;

        [Header("Selection Box UI Styling (Age of Empires Style)")]
        [SerializeField] private Color boxFillColor = new Color(0.2f, 0.75f, 1.0f, 0.16f);
        [SerializeField] private Color boxBorderColor = new Color(0.35f, 0.88f, 1.0f, 0.95f);
        [SerializeField] private float boxBorderThickness = 1.5f;
        [SerializeField] private float dragThreshold = 8f; // pixels to distinguish click vs drag

        [Header("Movement & Formation")]
        [SerializeField] private float unitFormationSpacing = 1.3f;
        [SerializeField] private Color movePingColor = new Color(0.25f, 1.0f, 0.55f, 0.9f);

        private static readonly List<Selectable> _allSelectables = new List<Selectable>();
        private readonly List<Selectable> _selectedUnits = new List<Selectable>();

        private Camera _mainCam;
        private Vector2 _dragStartMousePos;
        private bool _isDragging;
        private bool _isClickBlockedByUI;
        private Texture2D _whiteTexture;

        public IReadOnlyList<Selectable> SelectedUnits => _selectedUnits;
        public int SelectedCount => _selectedUnits.Count;

        public static void Register(Selectable selectable)
        {
            if (selectable != null && !_allSelectables.Contains(selectable))
            {
                _allSelectables.Add(selectable);
            }
        }

        public static void Unregister(Selectable selectable)
        {
            if (selectable != null)
            {
                _allSelectables.Remove(selectable);
                if (Instance != null && Instance._selectedUnits.Contains(selectable))
                {
                    Instance._selectedUnits.Remove(selectable);
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _mainCam = Camera.main;

            // Auto-detect layers if unassigned
            if (unitLayerMask == 0)
            {
                int unitLayer = LayerMask.NameToLayer("Unit");
                unitLayerMask = unitLayer != -1 ? (1 << unitLayer) : ~0;
            }

            if (groundLayerMask == 0)
            {
                int groundLayer = LayerMask.NameToLayer("Ground");
                groundLayerMask = groundLayer != -1 ? (1 << groundLayer) : ~0;
            }

            CreateWhiteTexture();
            ProductionUI.EnsureExists();
        }

        /// <summary>
        /// Checks whether the given mouse screen position falls over any active UI element
        /// (uGUI EventSystem, ProductionUI, BuildingPlacementManager, or ResourceHUD).
        /// </summary>
        public static bool IsPointerOverUI(Vector2 mouseScreenPos)
        {
            // 1. Check uGUI EventSystem
            if (UnityEngine.EventSystems.EventSystem.current != null &&
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                return true;
            }

            // 2. Check IMGUI Y (IMGUI (0,0) is top-left, Input System (0,0) is bottom-left)
            Vector2 guiMousePos = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);

            // Check ProductionUI
            if (ProductionUI.Instance != null && ProductionUI.Instance.IsVisible &&
                ProductionUI.Instance.PanelRect.Contains(guiMousePos))
            {
                return true;
            }

            // Check BuildingPlacementManager
            if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsMenuVisible &&
                BuildingPlacementManager.Instance.MenuRect.Contains(guiMousePos))
            {
                return true;
            }

            // Check ResourceHUD
            if (ResourceHUD.Instance != null && ResourceHUD.Instance.ShowOnGuiBar &&
                ResourceHUD.Instance.BarRect.Contains(guiMousePos))
            {
                return true;
            }

            return false;
        }

        private void Update()
        {
            if (_mainCam == null)
            {
                _mainCam = Camera.main;
                if (_mainCam == null) return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;

            // If building placement mode is active, yield input to BuildingPlacementManager
            if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing)
            {
                return;
            }

            var keyboard = Keyboard.current;
            bool isShiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

            HandleLeftClickAndDrag(mouse, isShiftHeld);
            HandleRightClickMovement(mouse);
        }

        private void HandleLeftClickAndDrag(Mouse mouse, bool isShiftHeld)
        {
            Vector2 mousePos = mouse.position.ReadValue();

            // 1. Mouse Button Down -> Start tracking drag unless over UI
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (IsPointerOverUI(mousePos))
                {
                    _isClickBlockedByUI = true;
                    return;
                }
                _isClickBlockedByUI = false;
                _dragStartMousePos = mousePos;
                _isDragging = false;
            }

            if (_isClickBlockedByUI)
            {
                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    _isClickBlockedByUI = false;
                }
                return;
            }

            // 2. Mouse Held -> Check drag threshold
            if (mouse.leftButton.isPressed)
            {
                if (!_isDragging && Vector2.Distance(_dragStartMousePos, mousePos) > dragThreshold)
                {
                    _isDragging = true;
                }
            }

            // 3. Mouse Released -> Apply selection
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (_isDragging)
                {
                    ApplyBoxSelection(_dragStartMousePos, mousePos, isShiftHeld);
                    _isDragging = false;
                }
                else
                {
                    ApplySingleClickSelection(mousePos, isShiftHeld);
                }
            }
        }

        private void ApplySingleClickSelection(Vector2 mouseScreenPos, bool isShiftHeld)
        {
            Ray ray = _mainCam.ScreenPointToRay(mouseScreenPos);

            // Raycast against all colliders
            if (Physics.Raycast(ray, out RaycastHit hit, 1000f))
            {
                var selectable = hit.collider.GetComponentInParent<Selectable>();
                if (selectable != null)
                {
                    if (isShiftHeld)
                    {
                        // Toggle individual unit
                        if (selectable.IsSelected)
                        {
                            DeselectUnit(selectable);
                        }
                        else
                        {
                            SelectUnit(selectable);
                        }
                    }
                    else
                    {
                        // Select single unit, deselect others
                        DeselectAll();
                        SelectUnit(selectable);
                    }
                    return;
                }
            }

            // Clicked empty ground / air
            if (!isShiftHeld)
            {
                DeselectAll();
            }
        }

        private void ApplyBoxSelection(Vector2 startPos, Vector2 endPos, bool isShiftHeld)
        {
            Rect screenRect = GetScreenRect(startPos, endPos);
            var unitsInBox = new List<Selectable>();

            for (int i = 0; i < _allSelectables.Count; i++)
            {
                var unit = _allSelectables[i];
                if (unit == null || !unit.gameObject.activeInHierarchy) continue;

                Vector3 screenPoint = _mainCam.WorldToScreenPoint(unit.transform.position);

                // Make sure unit is in front of camera
                if (screenPoint.z > 0f && screenRect.Contains(screenPoint))
                {
                    unitsInBox.Add(unit);
                }
            }

            if (!isShiftHeld)
            {
                DeselectAll();
            }

            for (int i = 0; i < unitsInBox.Count; i++)
            {
                SelectUnit(unitsInBox[i]);
            }
        }

        private void HandleRightClickMovement(Mouse mouse)
        {
            if (!mouse.rightButton.wasPressedThisFrame) return;
            if (_selectedUnits.Count == 0) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (IsPointerOverUI(mousePos)) return;

            Ray ray = _mainCam.ScreenPointToRay(mousePos);

            // 0. Check if a single building is selected and set its Rally Point
            if (_selectedUnits.Count == 1)
            {
                var building = _selectedUnits[0].GetComponent<Building>();
                var rally = building != null ? building.GetComponent<RallyPoint>() : null;
                if (rally != null)
                {
                    if (Physics.Raycast(ray, out RaycastHit rHit, 1000f))
                    {
                        var nodeTarget = rHit.collider.GetComponentInParent<ResourceNode>();
                        if (nodeTarget != null)
                        {
                            rally.SetRallyNode(nodeTarget);
                            GroundMarker.Spawn(nodeTarget.transform.position, Color.yellow);
                            return;
                        }
                    }

                    if (Physics.Raycast(ray, out RaycastHit gHit, 1000f, groundLayerMask))
                    {
                        rally.SetRallyPoint(gHit.point);
                        GroundMarker.Spawn(gHit.point, Color.yellow);
                        return;
                    }
                }
            }

            // 1. Check if clicked an under-construction building
            if (Physics.Raycast(ray, out RaycastHit objectHit, 1000f))
            {
                var site = objectHit.collider.GetComponentInParent<ConstructionSite>();
                if (site != null && !site.IsComplete)
                {
                    bool anyWorkerAssigned = false;
                    for (int i = 0; i < _selectedUnits.Count; i++)
                    {
                        var sel = _selectedUnits[i];
                        if (sel == null) continue;

                        var unit = sel.GetComponent<Unit>();
                        if (unit != null && unit.Role == UnitRole.Worker)
                        {
                            var builder = unit.GetComponent<WorkerBuilder>() ?? unit.gameObject.AddComponent<WorkerBuilder>();
                            builder.CommandBuild(site);
                            anyWorkerAssigned = true;
                        }
                        else if (sel.Movement != null)
                        {
                            Vector3 dest = site.GetClosestBuildPosition(sel.transform.position);
                            sel.Movement.MoveTo(dest);
                        }
                    }

                    if (anyWorkerAssigned)
                    {
                        // Golden construction order marker
                        GroundMarker.Spawn(site.transform.position, new Color(1.0f, 0.78f, 0.15f, 0.95f));
                        return;
                    }
                }

                // 1b. Check if clicked a resource node
                var node = objectHit.collider.GetComponentInParent<ResourceNode>();
                if (node != null && !node.IsDepleted)
                {
                    bool anyWorkerAssigned = false;
                    for (int i = 0; i < _selectedUnits.Count; i++)
                    {
                        var sel = _selectedUnits[i];
                        if (sel == null) continue;

                        var unit = sel.GetComponent<Unit>();
                        if (unit != null && unit.Role == UnitRole.Worker)
                        {
                            var gatherer = unit.GetComponent<Gatherer>() ?? unit.gameObject.AddComponent<Gatherer>();
                            gatherer.CommandGather(node);
                            anyWorkerAssigned = true;
                        }
                    }

                    if (anyWorkerAssigned)
                    {
                        Color nodeColor = node.ResourceType == ResourceType.Wood ? new Color(0.25f, 0.9f, 0.35f, 0.95f) :
                                          node.ResourceType == ResourceType.Food ? new Color(1.0f, 0.85f, 0.2f, 0.95f) :
                                          new Color(1.0f, 0.65f, 0.1f, 0.95f);
                        GroundMarker.Spawn(node.transform.position, nodeColor);
                        return;
                    }
                }
            }

            // 2. Otherwise, ground movement
            if (Physics.Raycast(ray, out RaycastHit hit, 1000f, groundLayerMask))
            {
                Vector3 targetPos = hit.point;

                // Cancel building and gathering tasks for any selected workers ordered to move
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    var sel = _selectedUnits[i];
                    if (sel != null)
                    {
                        var builder = sel.GetComponent<WorkerBuilder>();
                        if (builder != null)
                        {
                            builder.CancelTask();
                        }

                        var gatherer = sel.GetComponent<Gatherer>();
                        if (gatherer != null)
                        {
                            gatherer.CancelGathering();
                        }
                    }
                }

                // Spawn tactical feedback ground marker
                GroundMarker.Spawn(targetPos, movePingColor);

                // Move units in formation
                int count = _selectedUnits.Count;
                for (int i = 0; i < count; i++)
                {
                    var unit = _selectedUnits[i];
                    if (unit == null || unit.Movement == null) continue;

                    Vector3 destination = CalculateFormationOffset(i, count, targetPos, unitFormationSpacing);

                    // Ensure target is on valid NavMesh
                    if (NavMesh.SamplePosition(destination, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
                    {
                        destination = navHit.position;
                    }

                    unit.Movement.MoveTo(destination);
                }
            }
        }

        private Vector3 CalculateFormationOffset(int index, int total, Vector3 center, float spacing)
        {
            if (total <= 1) return center;

            // Neat concentric circle / grid formation
            if (total <= 6)
            {
                // Ring around center
                float angle = (index * 360f / total) * Mathf.Deg2Rad;
                float r = spacing * 0.9f;
                return center + new Vector3(Mathf.Cos(angle) * r, 0, Mathf.Sin(angle) * r);
            }
            else
            {
                // 2-row / rank grid
                int columns = Mathf.CeilToInt(Mathf.Sqrt(total));
                int row = index / columns;
                int col = index % columns;

                float xOffset = (col - (columns - 1) * 0.5f) * spacing;
                float zOffset = (row - (total / columns) * 0.5f) * spacing;

                return center + new Vector3(xOffset, 0, zOffset);
            }
        }

        public void SelectUnit(Selectable unit)
        {
            if (unit == null || _selectedUnits.Contains(unit)) return;

            _selectedUnits.Add(unit);
            unit.Select();
        }

        public void DeselectUnit(Selectable unit)
        {
            if (unit == null || !_selectedUnits.Contains(unit)) return;

            _selectedUnits.Remove(unit);
            unit.Deselect();
        }

        public void DeselectAll()
        {
            for (int i = _selectedUnits.Count - 1; i >= 0; i--)
            {
                var unit = _selectedUnits[i];
                if (unit != null)
                {
                    unit.Deselect();
                }
            }
            _selectedUnits.Clear();
        }

        private void OnGUI()
        {
            if (!_isDragging) return;

            Rect guiRect = GetGuiRect(_dragStartMousePos, Mouse.current.position.ReadValue());

            // 1. Draw translucent box fill
            DrawBox(guiRect, boxFillColor);

            // 2. Draw crisp bounding border
            DrawBorder(guiRect, boxBorderColor, boxBorderThickness);
        }

        private void CreateWhiteTexture()
        {
            _whiteTexture = new Texture2D(1, 1);
            _whiteTexture.SetPixel(0, 0, Color.white);
            _whiteTexture.Apply();
        }

        private void DrawBox(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTexture);
            GUI.color = prev;
        }

        private void DrawBorder(Rect rect, Color color, float thickness)
        {
            // Top
            DrawBox(new Rect(rect.xMin, rect.yMin, rect.width, thickness), color);
            // Bottom
            DrawBox(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), color);
            // Left
            DrawBox(new Rect(rect.xMin, rect.yMin, thickness, rect.height), color);
            // Right
            DrawBox(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), color);
        }

        private Rect GetScreenRect(Vector2 start, Vector2 end)
        {
            float minX = Mathf.Min(start.x, end.x);
            float maxX = Mathf.Max(start.x, end.x);
            float minY = Mathf.Min(start.y, end.y);
            float maxY = Mathf.Max(start.y, end.y);

            return new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        private Rect GetGuiRect(Vector2 start, Vector2 end)
        {
            // OnGUI has Y origin at top
            Vector2 guiStart = new Vector2(start.x, Screen.height - start.y);
            Vector2 guiEnd = new Vector2(end.x, Screen.height - end.y);

            float minX = Mathf.Min(guiStart.x, guiEnd.x);
            float maxX = Mathf.Max(guiStart.x, guiEnd.x);
            float minY = Mathf.Min(guiStart.y, guiEnd.y);
            float maxY = Mathf.Max(guiStart.y, guiEnd.y);

            return new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        private void OnDestroy()
        {
            if (_whiteTexture != null)
            {
                Destroy(_whiteTexture);
            }
        }
    }
}
