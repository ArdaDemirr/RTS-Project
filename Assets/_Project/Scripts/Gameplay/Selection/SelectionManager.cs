using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using EntityId = Emberfront.Core.EntityId;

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
        private static SelectionManager _instance;
        public static SelectionManager Instance
        {
            get
            {
                if (_instance == null) _instance = FindAnyObjectByType<SelectionManager>();
                return _instance;
            }
            private set => _instance = value;
        }
        public static bool SuppressLegacyOnGui = false;

        [Header("Layers")]
        [Tooltip("Layer mask for selectable units")]
        [SerializeField] private LayerMask unitLayerMask;
        [Tooltip("Layer mask for clickable ground")]
        [SerializeField] private LayerMask groundLayerMask;

        [Header("Selection Box UI Styling (Age of Empires Style)")]
        [SerializeField] private Color boxFillColor = new Color(0.2f, 0.75f, 1.0f, 0.16f);
        [SerializeField] private Color boxBorderColor = new Color(0.35f, 0.88f, 1.0f, 0.95f);
        [SerializeField] private float boxBorderThickness = 1.5f;
        [SerializeField] private float dragThreshold = 12f; // pixels to distinguish click vs drag

        [Header("Movement & Formation")]
        [SerializeField] private float unitFormationSpacing = 1.65f;
        [SerializeField] private Color movePingColor = new Color(0.25f, 1.0f, 0.55f, 0.9f);
        [SerializeField] private MilitaryFormation currentFormation = MilitaryFormation.Default;

        [Header("Tactical Stances")]
        [SerializeField] private UnitStance currentStance = UnitStance.Aggressive;

        public MilitaryFormation CurrentFormation
        {
            get => currentFormation;
            set
            {
                currentFormation = value;
                ApplyCurrentFormationToSelectedUnits();
            }
        }

        /// <summary>
        /// AoE-style formation toggle: clicking an explicit formation activates it;
        /// clicking the already-active formation turns it off and returns to Default tiered formation.
        /// </summary>
        public void ToggleFormation(MilitaryFormation formation)
        {
            CurrentFormation = (currentFormation == formation) ? MilitaryFormation.Default : formation;
        }

        public UnitStance CurrentStance
        {
            get => currentStance;
            set => SetSelectedUnitsStance(value);
        }

        /// <summary>Raised whenever the selection set changes (select / deselect / clear / selected object destroyed).</summary>
        public static event Action SelectionChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            SelectionChanged = null;
        }

        public event Action OnStanceChanged;
        public static event Action OnStanceChangedStatic;

        public void SetSelectedUnitsStance(UnitStance stance)
        {
            currentStance = stance;
            var controllable = GetControllableSelectedUnits();
            var ids = new List<EntityId>(controllable.Count);
            for (int i = 0; i < controllable.Count; i++)
            {
                var sel = controllable[i];
                if (sel != null && sel.TryGetComponent<Unit>(out var u) && sel.GetComponent<UnitCombat>() != null)
                    ids.Add(EntityRegistry.IdOf(u));
            }

            // the authority (host/offline executor) applies the stance; a client sees it through UnitNetSync.Stance
            for (int i = 0; i < ids.Count; i += CommandBus.MaxEntitiesPerCommand)
            {
                int n = Math.Min(CommandBus.MaxEntitiesPerCommand, ids.Count - i);
                CommandBus.Submit(new SetStanceCommand { Units = ids.GetRange(i, n).ToArray(), Stance = (byte)stance });
            }

            RaiseStanceChanged();
        }

        private void RaiseStanceChanged()
        {
            OnStanceChanged?.Invoke();
            OnStanceChangedStatic?.Invoke();
        }

        // client: the host's stance arrived for one of our units -> refresh the stance buttons
        private void HandleNetworkStanceApplied(UnitCombat combat)
        {
            if (combat != null && combat.TryGetComponent<Selectable>(out var sel) && _selectedUnits.Contains(sel))
                RaiseStanceChanged();
        }

        private void OnEnable()
        {
            UnitCombat.OnNetworkStanceApplied -= HandleNetworkStanceApplied;
            UnitCombat.OnNetworkStanceApplied += HandleNetworkStanceApplied;
        }

        private void OnDisable()
        {
            UnitCombat.OnNetworkStanceApplied -= HandleNetworkStanceApplied;
        }

        public UnitStance GetSelectedUnitsPrimaryStance()
        {
            var controllable = GetControllableSelectedUnits();
            for (int i = 0; i < controllable.Count; i++)
            {
                var combat = controllable[i]?.GetComponent<UnitCombat>();
                if (combat != null)
                {
                    return combat.Stance;
                }
            }
            return currentStance;
        }

        private static readonly List<Selectable> _allSelectables = new List<Selectable>();
        private readonly List<Selectable> _selectedUnits = new List<Selectable>();

        private float _lastClickTime = -1f;
        private Selectable _lastClickedSelectable = null;
        private Vector3 _lastMoveTargetPos = Vector3.zero;
        private bool _hasActiveMoveTarget = false;

        private Camera _mainCam;
        private Vector2 _dragStartMousePos;
        private bool _isDragging;
        private bool _isClickBlockedByUI;
        private Texture2D _whiteTexture;

        private Rect _entityCardRect;
        private bool _isEntityCardVisible;
        private Rect _formationMenuRect;
        private bool _isFormationMenuVisible;

        public IReadOnlyList<Selectable> SelectedUnits => _selectedUnits;
        public int SelectedCount => _selectedUnits.Count;
        public Selectable PrimarySelected => _selectedUnits.Count > 0 ? _selectedUnits[0] : null;

        private string _activeUnitTypeId = null;
        public string ActiveUnitTypeId => _activeUnitTypeId;
        public event Action OnActiveSubGroupChanged;
        public event Action OnControlGroupsChanged;
        public event Action OnIdleWorkersChanged;

        private readonly Dictionary<int, List<Selectable>> _controlGroups = new Dictionary<int, List<Selectable>>();
        private float _lastGroupSelectTime = 0f;
        private int _lastSelectedGroupNum = -1;
        private int _lastIdleWorkerIdx = -1;

        /// <summary>
        /// Gets the currently active representative unit within the current selection.
        /// Age of Empires 3 style: in multi-selection, one unit type is active (focused),
        /// driving the detailed info panel and action grid commands while all units remain selected.
        /// </summary>
        public Selectable ActiveSelectedUnit
        {
            get
            {
                if (_selectedUnits.Count == 0) return null;

                if (!string.IsNullOrEmpty(_activeUnitTypeId))
                {
                    for (int i = 0; i < _selectedUnits.Count; i++)
                    {
                        var sel = _selectedUnits[i];
                        if (sel == null) continue;
                        var u = sel.GetComponent<Unit>();
                        if (u != null && !u.IsDead)
                        {
                            if (string.Equals(GetUnitTypeId(u), _activeUnitTypeId, StringComparison.OrdinalIgnoreCase))
                            {
                                return sel;
                            }
                        }
                    }
                }

                // Fallback: first living unit
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    var sel = _selectedUnits[i];
                    if (sel == null) continue;
                    var u = sel.GetComponent<Unit>();
                    if (u != null && !u.IsDead) return sel;
                }
                return _selectedUnits[0];
            }
        }

        public bool IsActiveUnitWorker
        {
            get
            {
                var active = ActiveSelectedUnit;
                if (active == null) return false;
                var u = active.GetComponent<Unit>();
                return u != null && u.Role == UnitRole.Worker && u.Owner == GameAuthority.LocalSlot;
            }
        }

        /// <summary>Z/X/C/V stance hotkeys are off while the worker build menu owns those letters (buttons still work by click).</summary>
        public bool StanceHotkeysEnabled => !IsActiveUnitWorker;

        public bool IsActiveUnitMilitary
        {
            get
            {
                var active = ActiveSelectedUnit;
                if (active == null) return false;
                var u = active.GetComponent<Unit>();
                return u != null && u.Role != UnitRole.Worker && u.Role != UnitRole.Animal && u.Owner == GameAuthority.LocalSlot;
            }
        }

        public bool IsActiveUnitBuilding
        {
            get
            {
                var active = ActiveSelectedUnit;
                if (active == null) return false;
                return active.GetComponent<Building>() != null;
            }
        }

        public static string GetUnitTypeId(Unit unit)
        {
            if (unit == null) return "unknown";
            if (!string.IsNullOrEmpty(unit.UnitId)) return unit.UnitId.ToLowerInvariant();
            return unit.Role.ToString().ToLowerInvariant();
        }

        public static string ResolveUnitDisplayName(Unit u)
        {
            if (u == null) return "Birim";
            if (!string.IsNullOrEmpty(u.UnitId))
            {
                switch (u.UnitId.ToLowerInvariant())
                {
                    case "worker": return "İşçi";
                    case "spearman": return "Mızrakçı";
                    case "archer": return "Okçu";
                    case "knight":
                    case "cavalry": return "Süvari";
                }
            }
            return u.Role switch
            {
                UnitRole.Worker => "İşçi",
                UnitRole.Melee => "Piyade",
                UnitRole.Ranged => "Okçu",
                UnitRole.Cavalry => "Süvari",
                UnitRole.Animal => "Doğal Hayvan",
                _ => u.Role.ToString()
            };
        }

        public struct SelectedUnitGroup
        {
            public string UnitId;
            public string DisplayName;
            public UnitRole Role;
            public int Count;
        }

        /// <summary>
        /// Returns all distinct living unit types present in the current selection with their counts and names.
        /// </summary>
        public List<SelectedUnitGroup> GetDistinctSelectedUnitTypes()
        {
            var result = new List<SelectedUnitGroup>();
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                var sel = _selectedUnits[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u == null || u.IsDead) continue;

                string uid = GetUnitTypeId(u);
                if (map.TryGetValue(uid, out int index))
                {
                    var g = result[index];
                    g.Count++;
                    result[index] = g;
                }
                else
                {
                    map[uid] = result.Count;
                    result.Add(new SelectedUnitGroup
                    {
                        UnitId = uid,
                        DisplayName = ResolveUnitDisplayName(u),
                        Role = u.Role,
                        Count = 1
                    });
                }
            }

            return result;
        }

        public void SetActiveSubGroup(string unitTypeId)
        {
            if (string.IsNullOrEmpty(unitTypeId)) return;
            string normalized = unitTypeId.ToLowerInvariant();
            if (string.Equals(_activeUnitTypeId, normalized, StringComparison.OrdinalIgnoreCase)) return;

            _activeUnitTypeId = normalized;
            OnActiveSubGroupChanged?.Invoke();
        }

        public void CycleActiveSubGroup(int direction)
        {
            var groups = GetDistinctSelectedUnitTypes();
            if (groups.Count <= 1) return;

            int currentIndex = -1;
            for (int i = 0; i < groups.Count; i++)
            {
                if (string.Equals(groups[i].UnitId, _activeUnitTypeId, StringComparison.OrdinalIgnoreCase))
                {
                    currentIndex = i;
                    break;
                }
            }

            if (currentIndex == -1) currentIndex = 0;

            int nextIndex = (currentIndex + direction) % groups.Count;
            if (nextIndex < 0) nextIndex += groups.Count;

            SetActiveSubGroup(groups[nextIndex].UnitId);
        }

        private void EnsureValidActiveSubGroup()
        {
            if (_selectedUnits.Count == 0)
            {
                if (_activeUnitTypeId != null)
                {
                    _activeUnitTypeId = null;
                    OnActiveSubGroupChanged?.Invoke();
                }
                return;
            }

            bool stillPresent = false;
            if (!string.IsNullOrEmpty(_activeUnitTypeId))
            {
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    var sel = _selectedUnits[i];
                    if (sel == null) continue;
                    var u = sel.GetComponent<Unit>();
                    if (u != null && !u.IsDead)
                    {
                        string uid = GetUnitTypeId(u);
                        if (string.Equals(uid, _activeUnitTypeId, StringComparison.OrdinalIgnoreCase))
                        {
                            stillPresent = true;
                            break;
                        }
                    }
                }
            }

            if (!stillPresent)
            {
                string newTypeId = null;
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    var sel = _selectedUnits[i];
                    if (sel == null) continue;
                    var u = sel.GetComponent<Unit>();
                    if (u != null && !u.IsDead)
                    {
                        newTypeId = GetUnitTypeId(u);
                        break;
                    }
                }

                if (_activeUnitTypeId != newTypeId)
                {
                    _activeUnitTypeId = newTypeId;
                    OnActiveSubGroupChanged?.Invoke();
                }
            }
        }

        public bool HasWorkerSelected
        {
            get
            {
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    if (_selectedUnits[i] == null) continue;
                    var u = _selectedUnits[i].GetComponent<Unit>();
                    if (u != null && u.Role == UnitRole.Worker && u.Owner == GameAuthority.LocalSlot) return true;
                }
                return false;
            }
        }

        public bool HasMilitarySelected
        {
            get
            {
                for (int i = 0; i < _selectedUnits.Count; i++)
                {
                    if (_selectedUnits[i] == null) continue;
                    var u = _selectedUnits[i].GetComponent<Unit>();
                    if (u != null && u.Role != UnitRole.Worker && u.Role != UnitRole.Animal && u.Owner == GameAuthority.LocalSlot) return true;
                }
                return false;
            }
        }

        public bool HasBuildingSelected
        {
            get
            {
                if (_selectedUnits.Count != 1 || _selectedUnits[0] == null) return false;
                return _selectedUnits[0].GetComponent<Building>() != null;
            }
        }

        public Rect EntityCardRect => _entityCardRect;
        public bool IsEntityCardVisible => _isEntityCardVisible;

        public static IReadOnlyList<Selectable> AllSelectables => _allSelectables;

        #region Control Groups & Idle Workers

        public List<Selectable> GetControlGroup(int groupNum)
        {
            if (!_controlGroups.TryGetValue(groupNum, out var list)) return new List<Selectable>();
            list.RemoveAll(s => s == null || (s.TryGetComponent<Unit>(out var u) && u.IsDead) || (s.TryGetComponent<Building>(out var b) && b.IsDead));
            return list;
        }

        public bool HasControlGroup(int groupNum) => GetControlGroup(groupNum).Count > 0;
        public int GetControlGroupCount(int groupNum) => GetControlGroup(groupNum).Count;

        public void AssignControlGroup(int groupNum, IReadOnlyList<Selectable> units)
        {
            var validUnits = new List<Selectable>();
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var s = units[i];
                    if (s == null) continue;
                    var u = s.GetComponent<Unit>();
                    var b = s.GetComponent<Building>();
                    if (u != null && u.Owner == GameAuthority.LocalSlot && !u.IsDead && u.Role != UnitRole.Animal)
                    {
                        validUnits.Add(s);
                    }
                    else if (b != null && b.Owner == GameAuthority.LocalSlot && !b.IsDead)
                    {
                        validUnits.Add(s);
                    }
                }
            }
            _controlGroups[groupNum] = validUnits;
            OnControlGroupsChanged?.Invoke();
        }

        public void AddToControlGroup(int groupNum, IReadOnlyList<Selectable> units)
        {
            var current = GetControlGroup(groupNum);
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var s = units[i];
                    if (s == null || current.Contains(s)) continue;
                    var u = s.GetComponent<Unit>();
                    var b = s.GetComponent<Building>();
                    if (u != null && u.Owner == GameAuthority.LocalSlot && !u.IsDead && u.Role != UnitRole.Animal)
                    {
                        current.Add(s);
                    }
                    else if (b != null && b.Owner == GameAuthority.LocalSlot && !b.IsDead)
                    {
                        current.Add(s);
                    }
                }
            }
            _controlGroups[groupNum] = current;
            OnControlGroupsChanged?.Invoke();
        }

        public void ClearControlGroup(int groupNum)
        {
            if (_controlGroups.ContainsKey(groupNum))
            {
                _controlGroups[groupNum].Clear();
                _controlGroups.Remove(groupNum);
            }
            if (_lastSelectedGroupNum == groupNum)
            {
                _lastSelectedGroupNum = -1;
            }
            OnControlGroupsChanged?.Invoke();
        }

        public bool IsGroupCurrentlySelected(int groupNum)
        {
            var group = GetControlGroup(groupNum);
            if (group.Count == 0 || _selectedUnits.Count != group.Count) return false;
            for (int i = 0; i < group.Count; i++)
            {
                if (!_selectedUnits.Contains(group[i])) return false;
            }
            return true;
        }

        public int GetActiveSelectedGroupNumber()
        {
            if (_selectedUnits.Count > 0)
            {
                for (int g = 4; g <= 9; g++)
                {
                    var group = GetControlGroup(g);
                    if (group.Count > 0 && group.Count == _selectedUnits.Count)
                    {
                        bool allMatch = true;
                        for (int i = 0; i < group.Count; i++)
                        {
                            if (!_selectedUnits.Contains(group[i]))
                            {
                                allMatch = false;
                                break;
                            }
                        }
                        if (allMatch) return g;
                    }
                }
            }

            if (_lastSelectedGroupNum >= 4 && _lastSelectedGroupNum <= 9 && GetControlGroupCount(_lastSelectedGroupNum) > 0)
            {
                return _lastSelectedGroupNum;
            }

            return -1;
        }

        public void SelectControlGroup(int groupNum)
        {
            var group = GetControlGroup(groupNum);
            if (group.Count == 0) return;

            bool isAlreadySelected = IsGroupCurrentlySelected(groupNum);
            SelectMultiple(group);

            float now = Time.unscaledTime;
            if (isAlreadySelected || (_lastSelectedGroupNum == groupNum && (now - _lastGroupSelectTime) < 0.55f))
            {
                FocusCameraOnGroup(groupNum);
            }
            _lastGroupSelectTime = now;
            _lastSelectedGroupNum = groupNum;

            OnControlGroupsChanged?.Invoke();
        }

        public void FocusCameraOnGroup(int groupNum)
        {
            var group = GetControlGroup(groupNum);
            if (group.Count == 0) return;

            Vector3 sum = Vector3.zero;
            int valid = 0;
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i] != null)
                {
                    sum += group[i].transform.position;
                    valid++;
                }
            }
            if (valid > 0)
            {
                Vector3 center = sum / valid;
                var cam = UnityEngine.Object.FindAnyObjectByType<RTSCameraController>();
                if (cam != null)
                {
                    cam.FocusOn(center);
                }
            }
        }

        public List<Unit> GetIdleWorkers()
        {
            var result = new List<Unit>();
            var activeUnits = Unit.Active;
            var mySlot = GameAuthority.LocalSlot;

            for (int i = 0; i < activeUnits.Count; i++)
            {
                var u = activeUnits[i];
                if (u == null || u.IsDead) continue;
                if (u.Role != UnitRole.Worker) continue;
                if (u.Owner != mySlot) continue;

                // Online client: Gatherer/WorkerBuilder are switched off (always Idle); the host's replicated job decides
                if (u.TryGetComponent<ReplicatedWorkerBusy>(out var remote) && remote.HasValue)
                {
                    if (!remote.IsBusy) result.Add(u);
                    continue;
                }

                var gatherer = u.GetComponent<Gatherer>();
                if (gatherer != null && gatherer.State != GatherState.Idle) continue;

                var builder = u.GetComponent<WorkerBuilder>();
                if (builder != null && (builder.IsActivelyBuilding || builder.IsActivelyRepairing || builder.State != WorkerBuildState.Idle)) continue;

                result.Add(u);
            }
            return result;
        }

        public int GetIdleWorkerCount() => GetIdleWorkers().Count;

        public void SelectNextIdleWorker()
        {
            var idleList = GetIdleWorkers();
            if (idleList.Count == 0) return;

            _lastIdleWorkerIdx = (_lastIdleWorkerIdx + 1) % idleList.Count;
            var worker = idleList[_lastIdleWorkerIdx];

            var sel = worker.GetComponent<Selectable>();
            if (sel != null)
            {
                DeselectAll();
                SelectUnit(sel);
                OnActiveSubGroupChanged?.Invoke();
                var cam = UnityEngine.Object.FindAnyObjectByType<RTSCameraController>();
                if (cam != null)
                {
                    cam.FocusOn(worker.transform.position);
                }
            }
            OnIdleWorkersChanged?.Invoke();
        }

        public void SelectMultiple(IReadOnlyList<Selectable> units)
        {
            DeselectAll();
            if (units == null) return;
            for (int i = 0; i < units.Count; i++)
            {
                var s = units[i];
                if (s != null && !_selectedUnits.Contains(s))
                {
                    _selectedUnits.Add(s);
                    s.Select();
                }
            }
            EnsureValidActiveSubGroup();
            OnActiveSubGroupChanged?.Invoke();
            SelectionChanged?.Invoke();
        }

        public void SelectAllIdleWorkers()
        {
            var idleList = GetIdleWorkers();
            if (idleList.Count == 0) return;

            var selectables = new List<Selectable>();
            for (int i = 0; i < idleList.Count; i++)
            {
                var s = idleList[i].GetComponent<Selectable>();
                if (s != null) selectables.Add(s);
            }
            SelectMultiple(selectables);
            OnIdleWorkersChanged?.Invoke();
        }

        private void HandleControlGroupInput(Keyboard keyboard)
        {
            if (keyboard == null) return;

            if (UnityEngine.EventSystems.EventSystem.current != null &&
                UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null)
            {
                var currentObj = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
                if (currentObj.GetComponent<UnityEngine.UI.InputField>() != null ||
                    currentObj.GetComponent("TMP_InputField") != null)
                {
                    return;
                }
            }

            // Delete / Ctrl+Delete: clears active control group
            if (keyboard.deleteKey.wasPressedThisFrame)
            {
                int activeGroup = GetActiveSelectedGroupNumber();
                if (activeGroup != -1)
                {
                    ClearControlGroup(activeGroup);
                    return;
                }
            }

            // 0 key / period key: Select next idle worker (shows/cycles idle workers only - no add/remove/delete)
            if (keyboard.digit0Key.wasPressedThisFrame || keyboard.numpad0Key.wasPressedThisFrame ||
                keyboard.periodKey.wasPressedThisFrame || keyboard.commaKey.wasPressedThisFrame || keyboard.backquoteKey.wasPressedThisFrame)
            {
                SelectNextIdleWorker();
                return;
            }

            bool isCtrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            bool isShift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

            int pressedGroup = -1;
            if (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame) pressedGroup = 4;
            else if (keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame) pressedGroup = 5;
            else if (keyboard.digit6Key.wasPressedThisFrame || keyboard.numpad6Key.wasPressedThisFrame) pressedGroup = 6;
            else if (keyboard.digit7Key.wasPressedThisFrame || keyboard.numpad7Key.wasPressedThisFrame) pressedGroup = 7;
            else if (keyboard.digit8Key.wasPressedThisFrame || keyboard.numpad8Key.wasPressedThisFrame) pressedGroup = 8;
            else if (keyboard.digit9Key.wasPressedThisFrame || keyboard.numpad9Key.wasPressedThisFrame) pressedGroup = 9;

            if (pressedGroup != -1)
            {
                if (isCtrl)
                {
                    AssignControlGroup(pressedGroup, _selectedUnits);
                }
                else if (isShift)
                {
                    AddToControlGroup(pressedGroup, _selectedUnits);
                }
                else
                {
                    SelectControlGroup(pressedGroup);
                }
            }
        }

        #endregion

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
                    Instance.EnsureValidActiveSubGroup();
                    SelectionChanged?.Invoke();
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

            // Check Selection Entity Card
            if (Instance != null && Instance._isEntityCardVisible && Instance._entityCardRect.Contains(guiMousePos))
            {
                return true;
            }

            // Check Formation Menu
            if (Instance != null && Instance._isFormationMenuVisible && Instance._formationMenuRect.Contains(guiMousePos))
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

            // If building placement mode or Cami ground-circle targeting is active, yield mouse input
            if ((BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) ||
                MosqueHealService.IsTargetingActive)
            {
                return;
            }

            var keyboard = Keyboard.current;
            bool isShiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

            // Hotkeys for Tactical Stance Modes (Z: Aggressive, X: Defensive, C: Stand Ground, V: Passive)
            if (keyboard != null)
            {
                if (!StanceHotkeysEnabled) { }
                else if (keyboard.zKey.wasPressedThisFrame)
                    SetSelectedUnitsStance(UnitStance.Aggressive);
                else if (keyboard.xKey.wasPressedThisFrame)
                    SetSelectedUnitsStance(UnitStance.Defensive);
                else if (keyboard.cKey.wasPressedThisFrame)
                    SetSelectedUnitsStance(UnitStance.StandGround);
                else if (keyboard.vKey.wasPressedThisFrame)
                    SetSelectedUnitsStance(UnitStance.Passive);

                // Hotkeys for Control Groups (Ctrl + 4..9, Shift + 4..9, 4..9) & Idle Worker (. or ,)
                HandleControlGroupInput(keyboard);

                // Hotkey to Demolish selected building (Delete key)
                if (keyboard.deleteKey.wasPressedThisFrame)
                {
                    for (int i = _selectedUnits.Count - 1; i >= 0; i--)
                    {
                        var bld = _selectedUnits[i]?.GetComponent<Building>();
                        if (bld != null)
                        {
                            bld.Demolish();
                        }
                    }
                }
            }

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
            Selectable chosenSelectable = null;

            // 1. Multi-Raycast against all colliders
            var hits = Physics.RaycastAll(ray, 1000f);
            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < hits.Length; i++)
                {
                    var sel = hits[i].collider.GetComponentInParent<Selectable>();
                    if (sel != null && sel.gameObject.activeInHierarchy && !VisibilityService.IsHiddenFromLocal(sel))
                    {
                        chosenSelectable = sel;
                        break;
                    }
                }
            }

            // 2. SphereCast fallback (0.45m radius) to easily pick heads, torsos, roofs
            if (chosenSelectable == null)
            {
                var sphereHits = Physics.SphereCastAll(ray, 0.45f, 1000f);
                if (sphereHits != null && sphereHits.Length > 0)
                {
                    System.Array.Sort(sphereHits, (a, b) => a.distance.CompareTo(b.distance));
                    for (int i = 0; i < sphereHits.Length; i++)
                    {
                        var sel = sphereHits[i].collider.GetComponentInParent<Selectable>();
                        if (sel != null && sel.gameObject.activeInHierarchy && !VisibilityService.IsHiddenFromLocal(sel))
                        {
                            chosenSelectable = sel;
                            break;
                        }
                    }
                }
            }

            // 3. Screen-space projected bounding box fallback
            if (chosenSelectable == null)
            {
                float closestCamDist = float.MaxValue;
                for (int i = 0; i < _allSelectables.Count; i++)
                {
                    var sel = _allSelectables[i];
                    if (sel == null || !sel.gameObject.activeInHierarchy || VisibilityService.IsHiddenFromLocal(sel)) continue;

                    Bounds b = sel.GetBounds();

                    Vector3 sp = _mainCam.WorldToScreenPoint(b.center);
                    if (sp.z > 0f)
                    {
                        Vector3 spTop = _mainCam.WorldToScreenPoint(b.center + Vector3.up * b.extents.y);
                        Vector3 spBot = _mainCam.WorldToScreenPoint(b.center - Vector3.up * b.extents.y);
                        float h = Mathf.Max(24f, Mathf.Abs(spTop.y - spBot.y) + 14f);
                        float w = Mathf.Max(24f, h * 0.75f + 14f);
                        Rect selRect = new Rect(sp.x - w * 0.5f, sp.y - h * 0.5f, w, h);

                        if (selRect.Contains(mouseScreenPos) && sp.z < closestCamDist)
                        {
                            closestCamDist = sp.z;
                            chosenSelectable = sel;
                        }
                    }
                }
            }

            if (chosenSelectable != null)
            {
                // Double Click Detection: Age of Empires style mass selection for same unit type
                float now = Time.time;
                bool isDoubleClick = (chosenSelectable == _lastClickedSelectable) && (now - _lastClickTime <= 0.35f);
                _lastClickTime = now;
                _lastClickedSelectable = chosenSelectable;

                if (isDoubleClick)
                {
                    ApplyDoubleClickSameTypeSelection(chosenSelectable);
                    return;
                }

                if (isShiftHeld)
                {
                    if (chosenSelectable.IsSelected) DeselectUnit(chosenSelectable);
                    else SelectUnit(chosenSelectable);
                }
                else
                {
                    DeselectAll();
                    SelectUnit(chosenSelectable);
                }
                return;
            }

            // Clicked empty ground / air
            _lastClickedSelectable = null;

            // Clicked empty ground / air
            if (!isShiftHeld)
            {
                DeselectAll();
            }
        }

        private void ApplyDoubleClickSameTypeSelection(Selectable target)
        {
            if (target == null) return;
            var targetUnit = target.GetComponent<Unit>();
            if (targetUnit == null) return; // Buildings/Resources are single select

            DeselectAll();
            SelectUnit(target);

            string targetDefId = targetUnit.UnitId?.ToLowerInvariant();
            UnitRole targetRole = targetUnit.Role;
            PlayerSlot targetOwner = targetUnit.Owner;
            Vector3 center = target.transform.position;
            float maxRadiusSq = 35f * 35f;

            for (int i = 0; i < _allSelectables.Count; i++)
            {
                var sel = _allSelectables[i];
                if (sel == null || sel == target || !sel.gameObject.activeInHierarchy || VisibilityService.IsHiddenFromLocal(sel)) continue;

                var u = sel.GetComponent<Unit>();
                if (u == null || u.Owner != targetOwner || u.IsDead) continue;

                bool isSameType = false;
                if (!string.IsNullOrEmpty(targetDefId) && !string.IsNullOrEmpty(u.UnitId))
                {
                    isSameType = (u.UnitId.ToLowerInvariant() == targetDefId);
                }
                else
                {
                    isSameType = (u.Role == targetRole);
                }

                if (isSameType)
                {
                    float distSq = (sel.transform.position - center).sqrMagnitude;
                    if (distSq <= maxRadiusSq)
                    {
                        SelectUnit(sel);
                    }
                }
            }
        }

        /// <summary>
        /// Filters the current multi-selection to only units matching the given unit definition ID
        /// (Age of Empires 3 style: clicking a unit type badge keeps only those units selected).
        /// </summary>
        public void FilterSelectionToType(string unitDefId)
        {
            if (string.IsNullOrEmpty(unitDefId) || _selectedUnits.Count == 0) return;

            string targetId = unitDefId.ToLowerInvariant();
            var matches = new List<Selectable>();

            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                var sel = _selectedUnits[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u != null && !u.IsDead && string.Equals(u.UnitId, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(sel);
                }
            }

            if (matches.Count > 0)
            {
                DeselectAll();
                for (int i = 0; i < matches.Count; i++)
                {
                    SelectUnit(matches[i]);
                }
            }
        }

        private void ApplyBoxSelection(Vector2 startPos, Vector2 endPos, bool isShiftHeld)
        {
            Rect screenRect = GetScreenRect(startPos, endPos);
            var unitsInBox = new List<Selectable>();

            for (int i = 0; i < _allSelectables.Count; i++)
            {
                var unit = _allSelectables[i];
                if (unit == null || !unit.gameObject.activeInHierarchy || VisibilityService.IsHiddenFromLocal(unit)) continue;

                // Age of Empires convention: Box select excludes neutral animals / beasts
                var unitComp = unit.GetComponent<Unit>();
                if (unitComp != null)
                {
                    if (unitComp.Owner == PlayerSlot.None || unitComp.Role == UnitRole.Beast)
                    {
                        continue;
                    }
                }

                if (IsSelectableInScreenRect(unit, screenRect))
                {
                    unitsInBox.Add(unit);
                }
            }

            // a box that holds units selects only units (walls/buildings only when there is no unit inside)
            KeepUnitsIfAny(unitsInBox, s => s.GetComponent<Unit>() != null);

            if (!isShiftHeld)
            {
                DeselectAll();
            }

            for (int i = 0; i < unitsInBox.Count; i++)
            {
                SelectUnit(unitsInBox[i]);
            }
        }

        /// <summary>Removes the non-units from the list when it contains at least one unit.</summary>
        public static void KeepUnitsIfAny<T>(List<T> items, System.Func<T, bool> isUnit)
        {
            bool any = false;
            for (int i = 0; i < items.Count; i++) if (isUnit(items[i])) { any = true; break; }
            if (any) items.RemoveAll(x => !isUnit(x));
        }

        private bool IsSelectableInScreenRect(Selectable selectable, Rect screenRect)
        {
            if (selectable == null || !selectable.gameObject.activeInHierarchy || VisibilityService.IsHiddenFromLocal(selectable)) return false;

            var col = selectable.GetCollider();
            if (col != null)
            {
                Bounds combinedBounds = selectable.GetBounds();
                Vector3 center = combinedBounds.center;
                Vector3 extents = combinedBounds.extents;

                Vector3[] testPoints = new Vector3[10]
                {
                    center,
                    center + new Vector3(0, extents.y, 0), // Head / Roof
                    center - new Vector3(0, extents.y, 0), // Feet / Ground
                    center + new Vector3(extents.x, extents.y, extents.z),
                    center + new Vector3(extents.x, extents.y, -extents.z),
                    center + new Vector3(-extents.x, extents.y, extents.z),
                    center + new Vector3(-extents.x, extents.y, -extents.z),
                    center + new Vector3(extents.x, -extents.y, extents.z),
                    center + new Vector3(-extents.x, -extents.y, extents.z),
                    center + new Vector3(-extents.x, -extents.y, -extents.z)
                };

                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                bool anyInFront = false;

                for (int i = 0; i < testPoints.Length; i++)
                {
                    Vector3 sp = _mainCam.WorldToScreenPoint(testPoints[i]);
                    if (sp.z > 0f)
                    {
                        anyInFront = true;
                        if (screenRect.Contains(sp)) return true;

                        minX = Mathf.Min(minX, sp.x);
                        maxX = Mathf.Max(maxX, sp.x);
                        minY = Mathf.Min(minY, sp.y);
                        maxY = Mathf.Max(maxY, sp.y);
                    }
                }

                if (anyInFront)
                {
                    Rect objectScreenRect = new Rect(minX, minY, Mathf.Max(1f, maxX - minX), Mathf.Max(1f, maxY - minY));
                    if (screenRect.Overlaps(objectScreenRect))
                    {
                        return true;
                    }
                }
            }
            else
            {
                Vector3 feet = selectable.transform.position;
                Vector3 head = feet + Vector3.up * 1.8f;
                Vector3 spFeet = _mainCam.WorldToScreenPoint(feet);
                Vector3 spHead = _mainCam.WorldToScreenPoint(head);

                if (spFeet.z > 0f && screenRect.Contains(spFeet)) return true;
                if (spHead.z > 0f && screenRect.Contains(spHead)) return true;
            }

            return false;
        }

        private void HandleRightClickMovement(Mouse mouse)
        {
            if (!mouse.rightButton.wasPressedThisFrame) return;
            if (_selectedUnits.Count == 0) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (IsPointerOverUI(mousePos)) return;

            // Separate controllable player units vs non-controllable (e.g. neutral animals)
            var controllableUnits = new List<Selectable>();
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                var sel = _selectedUnits[i];
                if (sel == null) continue;

                var u = sel.GetComponent<Unit>();
                if (u != null)
                {
                    if (u.Owner == PlayerSlot.None || u.Role == UnitRole.Beast)
                    {
                        continue; // Neutral animals cannot receive player move orders
                    }
                }
                controllableUnits.Add(sel);
            }

            if (controllableUnits.Count == 0 && _selectedUnits.Count > 0)
            {
                // Only neutral units selected; ignore order
                return;
            }

            // any plain (non-Shift) right-click order replaces the units' queued route; a ground move records a new one
            if (!IsShiftHeld()) _routes.Clear(controllableUnits);

            Ray ray = _mainCam.ScreenPointToRay(mousePos);

            // 0. Check if a single building is selected and set its Rally Point
            if (_selectedUnits.Count == 1)
            {
                var building = _selectedUnits[0].GetComponent<Building>();
                var rally = building != null ? building.GetComponent<RallyPoint>() : null;
                if (rally != null && building.Owner == GameAuthority.LocalSlot)
                {
                    if (Physics.Raycast(ray, out RaycastHit rHit, 1000f) && !VisibilityService.IsHiddenFromLocal(rHit.collider))
                    {
                        var nodeTarget = rHit.collider.GetComponentInParent<ResourceNode>() ??
                                         rHit.collider.GetComponentInChildren<ResourceNode>();
                        if (nodeTarget == null)
                        {
                            var bHit = rHit.collider.GetComponentInParent<Building>();
                            if (bHit != null) nodeTarget = bHit.GetComponentInChildren<ResourceNode>();
                        }
                        if (nodeTarget != null)
                        {
                            CommandBus.Submit(new SetRallyCommand { Building = EntityRegistry.IdOf(building), RallyPoint = nodeTarget.transform.position, Node = EntityRegistry.IdOf(nodeTarget) });
                            GroundMarker.Spawn(nodeTarget.transform.position, Color.yellow);
                            return;
                        }
                    }

                    if (Physics.Raycast(ray, out RaycastHit gHit, 1000f, groundLayerMask))
                    {
                        CommandBus.Submit(new SetRallyCommand { Building = EntityRegistry.IdOf(building), RallyPoint = gHit.point });
                        GroundMarker.Spawn(gHit.point, Color.yellow);
                        return;
                    }
                    else if (Physics.Raycast(ray, out RaycastHit anyHit, 1000f))
                    {
                        Vector3 pt = anyHit.point;
                        if (NavMesh.SamplePosition(pt, out NavMeshHit nHit, 10f, NavMesh.AllAreas)) pt = nHit.position;
                        CommandBus.Submit(new SetRallyCommand { Building = EntityRegistry.IdOf(building), RallyPoint = pt });
                        GroundMarker.Spawn(pt, Color.yellow);
                        return;
                    }
                }
            }

            // 1. Check if clicked an under-construction building
            // (anything hidden by fog counts as a plain ground click: no gathering/attacking what you cannot see)
            if (Physics.Raycast(ray, out RaycastHit objectHit, 1000f) && !VisibilityService.IsHiddenFromLocal(objectHit.collider))
            {
                var site = objectHit.collider.GetComponentInParent<ConstructionSite>();
                if (site != null && !site.IsComplete)
                {
                    bool anyWorkerAssigned = HasWorker(controllableUnits);
                    if (anyWorkerAssigned)
                    {
                        // workers build, other selected units escort the site (CommandExecutor.Repair)
                        CommandBus.Submit(new RepairCommand { Workers = UnitIds(controllableUnits, false), Building = EntityRegistry.IdOf(site.Building != null ? site.Building : site.GetComponent<Building>()) });
                        // Golden construction order marker
                        GroundMarker.Spawn(site.transform.position, new Color(1.0f, 0.78f, 0.15f, 0.95f), 1.45f);
                        return;
                    }
                }

                // 1b. Check if clicked a building (friendly dropoff / repair vs enemy attack)
                var buildingHit = objectHit.collider.GetComponentInParent<Building>();
                if (buildingHit != null && !buildingHit.IsDead)
                {
                    // If Friendly Building: check for dropoff or repair
                    if (buildingHit.Owner == GameAuthority.LocalSlot)
                    {
                        if (buildingHit.IsConstructed)
                        {
                            var dropoff = buildingHit.GetComponent<DropoffPoint>() ?? buildingHit.GetComponentInChildren<DropoffPoint>();
                            bool anyWorkerCanDeposit = false;
                            if (dropoff != null)
                            {
                                for (int i = 0; i < controllableUnits.Count; i++)
                                {
                                    var g = controllableUnits[i].GetComponent<Gatherer>();
                                    if (g != null && g.IsCarrying && dropoff.Accepts(g.CarriedType))
                                    {
                                        anyWorkerCanDeposit = true;
                                        break;
                                    }
                                }
                            }

                            var kb = Keyboard.current;
                            bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
                            if (dropoff != null && anyWorkerCanDeposit && !altHeld)
                            {
                                CommandBus.Submit(new DepositCommand
                                {
                                    Workers = UnitIds(controllableUnits, true),
                                    Building = EntityRegistry.IdOf(buildingHit)
                                });
                                // Emerald green / gold resource deposit feedback marker
                                float bScale = Mathf.Clamp(Mathf.Max(buildingHit.SizeInTiles.x, buildingHit.SizeInTiles.y) * 0.45f, 1.35f, 2.4f);
                                GroundMarker.Spawn(buildingHit.transform.position, new Color(0.25f, 0.95f, 0.45f, 0.95f), bScale);
                                return;
                            }

                            // If not depositing, check for repair
                            if (buildingHit.CurrentHp < buildingHit.MaxHp && buildingHit.CurrentHp > 0)
                            {
                                bool anyWorkerAssigned = HasWorker(controllableUnits);
                                if (anyWorkerAssigned)
                                {
                                    CommandBus.Submit(new RepairCommand { Workers = UnitIds(controllableUnits, true), Building = EntityRegistry.IdOf(buildingHit) });
                                    // Cyan/blue repair order marker
                                    float bScaleG = Mathf.Clamp(Mathf.Max(buildingHit.SizeInTiles.x, buildingHit.SizeInTiles.y) * 0.45f, 1.35f, 2.4f);
                                    GroundMarker.Spawn(buildingHit.transform.position, new Color(0.2f, 0.85f, 1.0f, 0.95f), bScaleG);
                                    return;
                                }
                            }

                            // If this building is a Farm or has a harvestable ResourceNode, workers gather food from it!
                            var farmNode = buildingHit.GetComponentInChildren<ResourceNode>();
                            if (farmNode != null && !farmNode.IsDepleted && farmNode.IsUsableBy(GameAuthority.LocalSlot))
                            {
                                bool anyWorker = HasWorker(controllableUnits);
                                if (anyWorker)
                                {
                                    CommandBus.Submit(new GatherCommand
                                    {
                                        Workers = UnitIds(controllableUnits, true),
                                        Node = EntityRegistry.IdOf(farmNode)
                                    });
                                    // Golden food harvesting feedback marker
                                    float bScaleF = Mathf.Clamp(Mathf.Max(buildingHit.SizeInTiles.x, buildingHit.SizeInTiles.y) * 0.45f, 1.35f, 2.4f);
                                    GroundMarker.Spawn(buildingHit.transform.position, new Color(1.0f, 0.85f, 0.2f, 0.95f), bScaleF);
                                    return;
                                }
                            }

                            // If friendly building has garrison capacity (Town Center, Watch Tower, Castle), shelter inside
                            buildingHit.EnsureGarrison();
                            var garrison = buildingHit.GetComponent<BuildingGarrison>();
                            if (garrison != null && !garrison.IsFull)
                            {
                                var gUnits = UnitIds(controllableUnits, false);
                                if (gUnits.Length > 0)
                                {
                                    CommandBus.Submit(new GarrisonCommand
                                    {
                                        Units = gUnits,
                                        Building = EntityRegistry.IdOf(buildingHit)
                                    });
                                    // Cyan-teal shelter order marker
                                    float bScaleD = Mathf.Clamp(Mathf.Max(buildingHit.SizeInTiles.x, buildingHit.SizeInTiles.y) * 0.45f, 1.35f, 2.4f);
                                    GroundMarker.Spawn(buildingHit.transform.position, new Color(0.2f, 0.95f, 0.8f, 0.95f), bScaleD);
                                    return;
                                }
                            }
                        }
                    }
                    else // Enemy Building: Order all selected combat units to attack it!
                    {
                        var attackers = UnitIds(controllableUnits, false);
                        bool anyAttackerAssigned = attackers.Length > 0;
                        if (anyAttackerAssigned)
                        {
                            CommandBus.Submit(new AttackCommand { Units = attackers, Target = EntityRegistry.IdOf(buildingHit) });
                            // Red attack order marker
                            float bScaleAtk = Mathf.Clamp(Mathf.Max(buildingHit.SizeInTiles.x, buildingHit.SizeInTiles.y) * 0.48f, 1.45f, 2.5f);
                            GroundMarker.Spawn(buildingHit.transform.position, new Color(1.0f, 0.2f, 0.2f, 0.95f), bScaleAtk);
                            return;
                        }
                    }
                }

                // 1c. Check if clicked a resource node (including fallen animal carcasses or farm buildings)
                var node = objectHit.collider.GetComponentInParent<ResourceNode>() ??
                           objectHit.collider.GetComponentInChildren<ResourceNode>();
                if (node == null && buildingHit != null)
                {
                    node = buildingHit.GetComponentInChildren<ResourceNode>();
                }
                if (node == null)
                {
                    var deadUnit = objectHit.collider.GetComponentInParent<Unit>();
                    if (deadUnit != null && deadUnit.IsDead)
                    {
                        node = deadUnit.GetComponent<ResourceNode>();
                    }
                }
                if (node == null)
                {
                    if (Physics.SphereCast(ray, 0.75f, out RaycastHit hitNode, 1000f) && !VisibilityService.IsHiddenFromLocal(hitNode.collider))
                    {
                        node = hitNode.collider.GetComponentInParent<ResourceNode>() ??
                               hitNode.collider.GetComponentInChildren<ResourceNode>();
                        if (node == null)
                        {
                            var deadUnit = hitNode.collider.GetComponentInParent<Unit>();
                            if (deadUnit != null && deadUnit.IsDead) node = deadUnit.GetComponent<ResourceNode>();
                        }
                    }
                }

                if (node != null && !node.IsDepleted)
                {
                    bool anyWorkerAssigned = HasWorker(controllableUnits);
                    if (anyWorkerAssigned)
                    {
                        CommandBus.Submit(new GatherCommand { Workers = UnitIds(controllableUnits, true), Node = EntityRegistry.IdOf(node) });
                        Color nodeColor = node.ResourceType == ResourceType.Wood ? new Color(0.25f, 0.9f, 0.35f, 0.95f) :
                                          node.ResourceType == ResourceType.Food ? new Color(1.0f, 0.85f, 0.2f, 0.95f) :
                                          node.ResourceType == ResourceType.Stone ? new Color(0.75f, 0.75f, 0.8f, 0.95f) :
                                          new Color(1.0f, 0.65f, 0.1f, 0.95f);
                        GroundMarker.Spawn(node.transform.position, nodeColor, 0.95f);
                        return;
                    }
                }

                // 1c. Check if clicked an attackable/huntable target (neutral animal or enemy unit)
                var targetUnit = objectHit.collider.GetComponentInParent<Unit>();
                if (targetUnit == null)
                {
                    if (Physics.SphereCast(ray, 0.45f, out RaycastHit hitUnit, 1000f, unitLayerMask) && !VisibilityService.IsHiddenFromLocal(hitUnit.collider))
                    {
                        targetUnit = hitUnit.collider.GetComponentInParent<Unit>();
                    }
                }

                if (targetUnit != null && !targetUnit.IsDead && 
                    (targetUnit.Owner == PlayerSlot.None || targetUnit.Owner != GameAuthority.LocalSlot || 
                     targetUnit.Role == UnitRole.Animal || targetUnit.GetComponent<AnimalAI>() != null))
                {
                    var attackers = UnitIds(controllableUnits, false, exclude: targetUnit);
                    bool anyAttackerAssigned = attackers.Length > 0;
                    if (anyAttackerAssigned)
                    {
                        CommandBus.Submit(new AttackCommand { Units = attackers, Target = EntityRegistry.IdOf(targetUnit) });
                        GroundMarker.Spawn(targetUnit.transform.position, new Color(1.0f, 0.2f, 0.2f, 0.95f), 0.95f);
                        return;
                    }
                }
            }

            // 2. Otherwise, ground movement
            if (Physics.Raycast(ray, out RaycastHit hit, 1000f, groundLayerMask))
            {
                Vector3 targetPos = hit.point;

                _lastMoveTargetPos = targetPos;
                _hasActiveMoveTarget = true;

                // Spawn hybrid ring + persistent move beacon (stays until ordered units arrive)
                GroundMarker.SpawnMoveBeacon(targetPos, controllableUnits);

                // the executor cancels gather/build/attack tasks and lays out the formation; Shift appends a waypoint
                SubmitMove(controllableUnits, targetPos, IsShiftHeld());
            }
        }

        /// <summary>
        /// Issues a ground move order from external sources (e.g. Minimap right-click).
        /// </summary>
        public void IssueMoveOrderTo(Vector3 targetPos)
        {
            if (_selectedUnits.Count == 0) return;

            // Single building with rally point
            if (_selectedUnits.Count == 1)
            {
                var building = _selectedUnits[0].GetComponent<Building>();
                var rally = building != null ? building.GetComponent<RallyPoint>() : null;
                if (rally != null && building.Owner == GameAuthority.LocalSlot)
                {
                    CommandBus.Submit(new SetRallyCommand { Building = EntityRegistry.IdOf(building), RallyPoint = targetPos });
                    GroundMarker.Spawn(targetPos, Color.yellow);
                    return;
                }
            }

            var controllableUnits = GetControllableSelectedUnits();
            if (controllableUnits.Count == 0) return;

            _lastMoveTargetPos = targetPos;
            _hasActiveMoveTarget = true;

            GroundMarker.SpawnMoveBeacon(targetPos, controllableUnits);
            SubmitMove(controllableUnits, targetPos, IsShiftHeld());   // minimap Shift+right-click queues too
        }

        private static bool IsShiftHeld()
        {
            var kb = Keyboard.current;
            return kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
        }

        // ── Shift waypoint route view (TASKS 3.1) ──
        private readonly WaypointRouteBook _routes = new WaypointRouteBook();
        private WaypointPathView _pathView;

        /// <summary>Local record of the move targets each unit still has ahead (drawn as a dashed path for Shift routes).</summary>
        public WaypointRouteBook Routes => _routes;

        private void LateUpdate()
        {
            _routes.Prune();
            if (_pathView == null) { _pathView = GetComponent<WaypointPathView>(); if (_pathView == null) _pathView = gameObject.AddComponent<WaypointPathView>(); }
            _pathView.Draw(_routes, _selectedUnits);
        }

        // ── Command helpers: input becomes GameCommands (plan §6.6); CommandExecutor applies them ──

        private void SubmitMove(List<Selectable> units, Vector3 target, bool queue = false)
        {
            // local-only route for the queued-path view (a client never sees the host's waypoint queue)
            _routes.Record(units, target, queue, WaypointRouteBook.ArriveRadiusFor(units.Count, unitFormationSpacing));

            for (int i = 0; i < units.Count; i++)
            {
                var combat = units[i]?.GetComponent<UnitCombat>();
                if (combat != null)
                {
                    combat.SetGuardOrigin(target);
                }
            }
            var movers = new List<Unit>(units.Count);
            foreach (var s in units) if (s != null && s.TryGetComponent<Unit>(out var u)) movers.Add(u);
            if (movers.Count == 0) return;
            // one shared formation even when CommandBus splits a >32 selection: ids go out in slot order with the facing
            var fallback = PrimarySelected != null ? PrimarySelected.transform.forward : Vector3.forward;
            float spacing = Mathf.Max(unitFormationSpacing, FormationMath.DefaultSpacing);
            CommandBus.Submit(FormationMath.BuildGroupMove(movers, target, currentFormation, spacing, queue, fallback));
        }

        private static bool HasWorker(List<Selectable> units)
        {
            foreach (var s in units)
                if (s != null && s.TryGetComponent<Unit>(out var u) && u.Role == UnitRole.Worker) return true;
            return false;
        }

        private static EntityId[] UnitIds(List<Selectable> units, bool workersOnly, Unit exclude = null)
        {
            var ids = new List<EntityId>(units.Count);
            foreach (var s in units)
            {
                if (s == null || !s.TryGetComponent<Unit>(out var u) || u == exclude) continue;
                if (workersOnly && u.Role != UnitRole.Worker) continue;
                ids.Add(EntityRegistry.IdOf(u));
            }
            return ids.ToArray();
        }

        private List<Selectable> GetControllableSelectedUnits()
        {
            var list = new List<Selectable>();
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                var sel = _selectedUnits[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u != null && u.Owner == GameAuthority.LocalSlot && u.Role != UnitRole.Animal && !u.IsDead)
                {
                    list.Add(sel);
                }
            }
            return list;
        }

        public void ApplyCurrentFormationToSelectedUnits()
        {
            var controllable = GetControllableSelectedUnits();
            if (controllable.Count <= 1) return;

            bool isAnyMoving = false;
            for (int i = 0; i < controllable.Count; i++)
            {
                if (controllable[i].Movement != null && controllable[i].Movement.IsMoving)
                {
                    isAnyMoving = true;
                    break;
                }
            }

            if (isAnyMoving && _hasActiveMoveTarget)
            {
                // Dynamic rearrangement on the move
                SubmitMove(controllable, _lastMoveTargetPos);
            }
            else
            {
                // Immediate rearrangement in place (target = group centre; the formation faces the units' heading)
                Vector3 center = Vector3.zero;
                for (int i = 0; i < controllable.Count; i++)
                {
                    center += controllable[i].transform.position;
                }
                center /= controllable.Count;

                SubmitMove(controllable, center);
            }
        }

        /// <summary>Lays out formation slots around targetPos and moves each unit to its nearest slot (FormationMath).</summary>
        /// <param name="queue">Shift order: append the slot to each unit's waypoint route instead of replacing it.</param>
        public void DispatchFormationMove(List<Selectable> units, Vector3 targetPos, MilitaryFormation formation, Vector3? overrideForward = null, bool queue = false)
        {
            if (units == null || units.Count == 0) return;
            Vector3? fwd = overrideForward;
            if (!fwd.HasValue && PrimarySelected != null)
            {
                Vector3 c = Vector3.zero; int n = 0;
                foreach (var u in units) if (u != null) { c += u.transform.position; n++; }
                if (n > 0) fwd = FormationMath.Facing(c / n, targetPos, PrimarySelected.transform.forward);
            }
            FormationMath.Dispatch(units, targetPos, formation, Mathf.Max(unitFormationSpacing, FormationMath.DefaultSpacing), queue, fwd);
        }

        public void SelectUnit(Selectable unit)
        {
            if (unit == null || _selectedUnits.Contains(unit)) return;

            _selectedUnits.Add(unit);
            unit.Select();
            EnsureValidActiveSubGroup();
            SelectionChanged?.Invoke();
        }

        public void DeselectUnit(Selectable unit)
        {
            if (unit == null || !_selectedUnits.Contains(unit)) return;

            _selectedUnits.Remove(unit);
            unit.Deselect();
            EnsureValidActiveSubGroup();
            SelectionChanged?.Invoke();
        }

        public void DeselectAll()
        {
            bool hadSelection = _selectedUnits.Count > 0;
            for (int i = _selectedUnits.Count - 1; i >= 0; i--)
            {
                var unit = _selectedUnits[i];
                if (unit != null)
                {
                    unit.Deselect();
                }
            }
            _selectedUnits.Clear();
            _activeUnitTypeId = null;
            OnActiveSubGroupChanged?.Invoke();
            if (hadSelection) SelectionChanged?.Invoke();
        }

        public void StopSelectedUnits()
        {
            var stopIds = UnitIds(GetControllableSelectedUnits(), false);
            if (stopIds.Length > 0) CommandBus.Submit(new StopCommand { Units = stopIds });
        }

        private void OnGUI()
        {
            if (_isDragging)
            {
                Rect guiRect = GetGuiRect(_dragStartMousePos, Mouse.current.position.ReadValue());
                DrawBox(guiRect, boxFillColor);
                DrawBorder(guiRect, boxBorderColor, boxBorderThickness);
            }

            _isFormationMenuVisible = false;
            _isEntityCardVisible = false;

            float startX = 15f;
            float boxHeight = 195f;
            float startY = Screen.height - boxHeight - 20f;
            float commandPanelWidth = 0f;

            // 1. Formation Command Panel (visible ONLY when military soldier units are selected)
            if (HasMilitarySelected && !SuppressLegacyOnGui)
            {
                float formW = 320f;
                _formationMenuRect = new Rect(startX, startY, formW, boxHeight);
                _isFormationMenuVisible = true;
                commandPanelWidth = formW;
                DrawFormationCommandPanel(_formationMenuRect);
            }
            else if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsMenuVisible)
            {
                commandPanelWidth = BuildingPlacementManager.Instance.MenuRect.width;
            }
            else if (ProductionUI.Instance != null && ProductionUI.Instance.IsVisible)
            {
                commandPanelWidth = ProductionUI.Instance.PanelRect.width;
            }
            else if (PrimarySelected != null && PrimarySelected.GetComponent<Building>() != null)
            {
                var b = PrimarySelected.GetComponent<Building>();
                if (b != null && b.GetComponent<ProductionQueue>() != null && b.IsConstructed)
                {
                    commandPanelWidth = 360f;
                }
            }

            // 2. Selected Entity Details Card (positioned immediately to the right of the command panel)
            if (_selectedUnits.Count > 0 && !SuppressLegacyOnGui)
            {
                float cardX = commandPanelWidth > 0 ? (startX + commandPanelWidth + 14f) : startX;
                float cardW = 340f;
                _entityCardRect = new Rect(cardX, startY, cardW, boxHeight);
                _isEntityCardVisible = true;
                DrawSelectedEntityCard(_entityCardRect);
            }
        }

        private void DrawFormationCommandPanel(Rect rect)
        {
            GUI.Box(rect, "Askeri Formasyonlar & Komut");

            int cols = 2;
            float btnW = 142f;
            float btnH = 26f;
            float topY = rect.y + 24f;
            float leftX = rect.x + 12f;

            var formations = new (MilitaryFormation form, string label)[]
            {
                (MilitaryFormation.Line, "Line (Çizgi) [1]"),
                (MilitaryFormation.Box, "Box (Dolu Kare) [2]"),
                (MilitaryFormation.Circle, "Circle (Daire) [3]"),
                (MilitaryFormation.HollowSquare, "Hollow (Boş Kare) [4]"),
                (MilitaryFormation.Flank, "Flank (Kanat) [5]"),
                (MilitaryFormation.Staggered, "Staggered (Dağınık) [6]")
            };

            for (int i = 0; i < formations.Length; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float x = leftX + c * (btnW + 8);
                float y = topY + r * (btnH + 4);

                bool isActive = currentFormation == formations[i].form;
                GUI.backgroundColor = isActive ? Color.cyan : Color.white;

                if (GUI.Button(new Rect(x, y, btnW, btnH), formations[i].label))
                {
                    ToggleFormation(formations[i].form);
                }
            }

            // Dur (Stop) command button below formation grid
            float stopY = topY + 3 * (btnH + 4);
            float stopW = btnW * 2 + 8;
            GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
            if (GUI.Button(new Rect(leftX, stopY, stopW, btnH), "Dur (Stop) [S]"))
            {
                var stopIds = UnitIds(GetControllableSelectedUnits(), false);
                if (stopIds.Length > 0) CommandBus.Submit(new StopCommand { Units = stopIds });
            }
            GUI.backgroundColor = Color.white;

            var footerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            footerStyle.normal.textColor = new Color(1f, 0.85f, 0.2f);
            GUI.Label(new Rect(rect.x + 8, rect.yMax - 22, rect.width - 16, 18), $"Aktif: {currentFormation}  (Kısayol: 1-6 / Z-N)", footerStyle);
        }

        private void DrawSelectedEntityCard(Rect rect)
        {
            var primary = PrimarySelected;
            if (primary == null) return;

            GUI.Box(rect, "Birim / Nesne Detaylari");

            float contentX = rect.x + 12f;
            float contentY = rect.y + 24f;
            float contentW = rect.width - 24f;

            var titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                richText = true
            };
            titleStyle.normal.textColor = new Color(1f, 0.88f, 0.3f);

            var labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                richText = true
            };
            labelStyle.normal.textColor = Color.white;

            var unit = primary.GetComponent<Unit>();
            var building = primary.GetComponent<Building>();
            var node = primary.GetComponent<ResourceNode>();
            var animalAi = primary.GetComponent<AnimalAI>();

            if (unit != null)
            {
                string unitTitle = !string.IsNullOrEmpty(unit.UnitName) ? unit.UnitName : unit.gameObject.name;
                string roleText = unit.Role switch
                {
                    UnitRole.Worker => "İşçi (Worker)",
                    UnitRole.Melee => "Piyade (Melee)",
                    UnitRole.Ranged => "Okçu (Ranged)",
                    UnitRole.Cavalry => "Süvari (Cavalry)",
                    UnitRole.Animal => "Doğal Hayvan (Wildlife)",
                    _ => unit.Role.ToString()
                };

                string ownerTag = unit.Owner == PlayerSlot.P1 ? "<color=#55ff55>Oyuncu 1</color>" : 
                                  unit.Owner == PlayerSlot.None ? "<color=#aaaaaa>Doğal (Neutral)</color>" : "<color=#ff5555>Düşman</color>";

                GUI.Label(new Rect(contentX, contentY, contentW, 20), $"<b>{unitTitle}</b>  •  {ownerTag}", titleStyle);
                contentY += 20;

                GUI.Label(new Rect(contentX, contentY, contentW, 18), $"Sınıf: <color=#aaddff>{roleText}</color>", labelStyle);
                contentY += 20;

                // HP Bar
                DrawHealthBar(contentX, contentY, contentW, 14, unit.CurrentHp, unit.MaxHp);
                contentY += 20;

                if (unit.Role == UnitRole.Worker)
                {
                    var gatherer = unit.GetComponent<Gatherer>();
                    var builder = unit.GetComponent<WorkerBuilder>();

                    if (gatherer != null && gatherer.IsCarrying)
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                            $"🎒 Taşınan: <color=#ffdd44>{gatherer.CarriedAmount}/{gatherer.MaxCarryCapacity} {gatherer.CarriedType}</color>", labelStyle);
                        contentY += 18;
                    }

                    if (gatherer != null && (gatherer.State == GatherState.Harvesting || gatherer.State == GatherState.MovingToNode))
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), $"⛏ Durum: <color=#88ff88>Kaynak Topluyor</color>", labelStyle);
                        contentY += 18;
                    }
                    else if (builder != null && builder.IsActivelyBuilding)
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), $"🔨 Durum: <color=#ffdd44>İnşa Ediyor</color>", labelStyle);
                        contentY += 18;
                    }
                    else if (builder != null && builder.IsActivelyRepairing)
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), $"🔧 Durum: <color=#55ddff>Binayı Tamir Ediyor</color>", labelStyle);
                        contentY += 18;
                    }
                    else
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), $"💤 Durum: <color=#cccccc>Boşta (Idle)</color>", labelStyle);
                        contentY += 18;
                    }

                    GUI.Label(new Rect(contentX, contentY, contentW, 18), $"⚡ Hız: {unit.MoveSpeed:F1}  |  ⚔ Avcılık: {unit.AttackDamage}", labelStyle);
                }
                else if (unit.Role == UnitRole.Animal || animalAi != null)
                {
                    int meat = animalAi != null ? animalAi.MeatAmount : 150;
                    string stateStr = (animalAi != null && animalAi.IsCarcass) ? "<color=#ff5555>Karkas (Et Toplanabilir)</color>" :
                                      (animalAi != null ? animalAi.CurrentState.ToString() : "Canlı");

                    GUI.Label(new Rect(contentX, contentY, contentW, 18), $"🥩 Avlanabilir Et: <color=#ffaa55>{meat}</color>", labelStyle);
                    contentY += 18;
                    GUI.Label(new Rect(contentX, contentY, contentW, 18), $"🐾 Durum: {stateStr}", labelStyle);
                    contentY += 18;
                    GUI.Label(new Rect(contentX, contentY, contentW, 18), $"⚡ Hız: {unit.MoveSpeed:F1}", labelStyle);
                }
                else
                {
                    // Military Unit Stats
                    GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                        $"⚔ Saldırı: <color=#ff6666>{unit.AttackDamage}</color>   🎯 Menzil: <color=#66ccff>{unit.AttackRange:F1}m</color>", labelStyle);
                    contentY += 18;
                    GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                        $"⚡ Hareket Hızı: {unit.MoveSpeed:F1}   🛡 Zırh: 1", labelStyle);
                    contentY += 18;
                    GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                        $"📐 Formasyon: <color=#ffdd44>{currentFormation}</color>", labelStyle);
                }
            }
            else if (building != null)
            {
                GUI.Label(new Rect(contentX, contentY, contentW, 20), $"<b>{building.BuildingName}</b>", titleStyle);
                contentY += 20;

                if (!building.IsConstructed)
                {
                    float prog = building.ConstructionProgress;
                    int pct = Mathf.RoundToInt(prog * 100f);
                    DrawProgressBar(contentX, contentY, contentW, 14, prog, new Color(1.0f, 0.78f, 0.15f), $"🔨 İnşa Ediliyor: %{pct} ({building.CurrentHp}/{building.MaxHp} HP)");
                    contentY += 22;

                    GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                        $"🔨 Durum: <color=#ffdd44>%{pct} (Yapım Aşamasında)</color>", labelStyle);
                    contentY += 18;

                    GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                        $"💡 <color=#ffff77>İşçi seçip binaya sağ tıklayarak inşa edin</color>", labelStyle);
                    contentY += 18;
                }
                else
                {
                    DrawHealthBar(contentX, contentY, contentW, 14, building.CurrentHp, building.MaxHp);
                    contentY += 22;

                    GUI.Label(new Rect(contentX, contentY, contentW, 18), $"Tamamlandı (%100)", labelStyle);
                    contentY += 18;
                }

                var queue = building.GetComponent<ProductionQueue>();
                if (queue != null)
                {
                    if (queue.IsTraining)
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                            $"⏳ Eğitim: <color=#55ff55>{queue.CurrentItem.UnitName}</color> (%{Mathf.RoundToInt(queue.CurrentProgress * 100)})", labelStyle);
                        contentY += 18;
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                            $"📋 Sırada: <color=#ffdd44>{queue.TotalQueuedUnits}</color> birim", labelStyle);
                    }
                    else
                    {
                        GUI.Label(new Rect(contentX, contentY, contentW, 18), "💤 Üretim Kuyruğu Boş", labelStyle);
                    }
                }

                // Demolish Button for Building
                GUI.backgroundColor = new Color(0.9f, 0.25f, 0.25f, 0.95f);
                if (GUI.Button(new Rect(contentX, rect.yMax - 30f, contentW, 22f), "💥 Binayı Yık (Demolish) [Del]"))
                {
                    building.Demolish();
                }
                GUI.backgroundColor = Color.white;
            }
            else if (node != null)
            {
                GUI.Label(new Rect(contentX, contentY, contentW, 20), $"<b>{node.ResourceType} Kaynağı</b>", titleStyle);
                contentY += 22;

                GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                    $"Kalan Miktar: <color=#ffdd44>{node.CurrentAmount} / {node.MaxAmount}</color>", labelStyle);
                contentY += 18;

                GUI.Label(new Rect(contentX, contentY, contentW, 18), 
                    $"Çalışan İşçiler: <color=#88ff88>{node.ActiveWorkerCount} / {node.MaxWorkers}</color>", labelStyle);
            }

            // Multi-selection count indicator
            if (_selectedUnits.Count > 1)
            {
                GUI.Label(new Rect(rect.x + 12, rect.yMax - 22, rect.width - 24, 18), 
                    $"<color=#aaaaaa>Seçili Toplam Birim: {_selectedUnits.Count}</color>", labelStyle);
            }
        }

        private void DrawHealthBar(float x, float y, float width, float height, int currentHp, int maxHp)
        {
            float fillPct = maxHp > 0 ? Mathf.Clamp01((float)currentHp / maxHp) : 0f;

            // Background
            DrawBox(new Rect(x, y, width, height), new Color(0.12f, 0.12f, 0.12f, 0.95f));

            // Fill
            Color barColor = fillPct > 0.5f ? new Color(0.2f, 0.85f, 0.25f) :
                             fillPct > 0.25f ? new Color(0.95f, 0.8f, 0.15f) :
                             new Color(0.9f, 0.2f, 0.2f);

            DrawBox(new Rect(x + 1, y + 1, (width - 2) * fillPct, height - 2), barColor);
            DrawBorder(new Rect(x, y, width, height), new Color(0.35f, 0.35f, 0.35f), 1f);

            // Label
            var hpStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                fontStyle = FontStyle.Bold
            };
            hpStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(x, y - 1, width, height), $"❤ {currentHp} / {maxHp}", hpStyle);
        }

        private void DrawProgressBar(float x, float y, float width, float height, float progress, Color barColor, string text)
        {
            float fillPct = Mathf.Clamp01(progress);

            // Background
            DrawBox(new Rect(x, y, width, height), new Color(0.12f, 0.12f, 0.12f, 0.95f));

            // Fill
            DrawBox(new Rect(x + 1, y + 1, (width - 2) * fillPct, height - 2), barColor);
            DrawBorder(new Rect(x, y, width, height), new Color(0.35f, 0.35f, 0.35f), 1f);

            // Label
            var pStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                fontStyle = FontStyle.Bold
            };
            pStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(x, y - 1, width, height), text, pStyle);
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

    /// <summary>
    /// Online client: whether the host says this worker has an order (set by UnitNetSync from the replicated job).
    /// Plain component so Gameplay needs no Network reference; absent or !HasValue = read local Gatherer/WorkerBuilder.
    /// </summary>
    public class ReplicatedWorkerBusy : MonoBehaviour
    {
        public bool IsBusy { get; set; }
        public bool HasValue { get; set; }
    }
}
