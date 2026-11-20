using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    public class ActionSlotData
    {
        public string Title;
        public string Subtitle;
        public string HotkeyText;
        public Key Hotkey;
        public bool IsEnabled;
        public bool IsActive; // e.g. active formation
        public Color CostColor = Color.white;
        public Action OnClick;
    }

    /// <summary>
    /// 4x3 Command Card Grid (12 Action Slots) with AoE/StarCraft keyboard shortcuts (Q-R, A-F, Z-V).
    /// Dynamically switches between Worker Construction (Economy/Military tabs), Military Formations & Commands,
    /// and Building Production/Research.
    /// </summary>
    public class ActionGridUI : MonoBehaviour
    {
        [Header("Grid References")]
        [SerializeField] private Button[] slotButtons = new Button[12];
        [SerializeField] private Image[] slotBackgrounds = new Image[12];
        [SerializeField] private TextMeshProUGUI[] slotHotkeyTexts = new TextMeshProUGUI[12];
        [SerializeField] private TextMeshProUGUI[] slotTitleTexts = new TextMeshProUGUI[12];
        [SerializeField] private TextMeshProUGUI[] slotCostTexts = new TextMeshProUGUI[12];

        [Header("Tab Headers (Worker Mode)")]
        [SerializeField] private GameObject tabHeaderRow;
        [SerializeField] private Button economyTabButton;
        [SerializeField] private Button militaryTabButton;
        [SerializeField] private TextMeshProUGUI tabTitleText;

        [Header("Sprites")]
        [SerializeField] private Sprite buttonNormalSprite;
        [SerializeField] private Sprite buttonActiveSprite;

        private readonly ActionSlotData[] _slotData = new ActionSlotData[12];
        private int _activeWorkerTab = 0; // 0 = Economy, 1 = Military

        private static readonly Key[] GridKeys = new Key[]
        {
            Key.Q, Key.W, Key.E, Key.R,
            Key.A, Key.S, Key.D, Key.F,
            Key.Z, Key.X, Key.C, Key.V
        };

        private static readonly string[] GridKeyLabels = new string[]
        {
            "Q", "W", "E", "R",
            "A", "S", "D", "F",
            "Z", "X", "C", "V"
        };

        private void Awake()
        {
            for (int i = 0; i < 12; i++)
            {
                int index = i;
                if (slotButtons[i] != null)
                {
                    slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                }
            }

            if (economyTabButton != null)
            {
                economyTabButton.onClick.AddListener(() => SetWorkerTab(0));
            }
            if (militaryTabButton != null)
            {
                militaryTabButton.onClick.AddListener(() => SetWorkerTab(1));
            }
        }

        public const float PollInterval = 0.25f;
        private bool _dirty;
        private float _lastRefreshTime;

        private void OnEnable()
        {
            SelectionManager.OnStanceChangedStatic += Refresh;
            // resource / age / tech changes re-evaluate affordability while the panel stays open (U5)
            PlayerState.OnResourcesChanged += OnEconomyChanged;
            PlayerState.OnAgeChanged += OnAgeChangedEvt;
            PlayerState.OnTechResearched += OnTechEvt;
            PlayerState.OnPopulationChanged += OnPopEvt;
            _lastRefreshTime = Time.unscaledTime;
            EnsurePanelsBlockClicks();
        }

        /// <summary>Scenes baked before HUDBuilder fixed it have non-raycast panel plates: make every HUD plate block map clicks.</summary>
        private void EnsurePanelsBlockClicks()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            foreach (var img in canvas.rootCanvas.GetComponentsInChildren<Image>(true))
            {
                if (img != null && img.name == "MidBackground") img.raycastTarget = true;
            }
        }

        private void OnDisable()
        {
            SelectionManager.OnStanceChangedStatic -= Refresh;
            PlayerState.OnResourcesChanged -= OnEconomyChanged;
            PlayerState.OnAgeChanged -= OnAgeChangedEvt;
            PlayerState.OnTechResearched -= OnTechEvt;
            PlayerState.OnPopulationChanged -= OnPopEvt;
        }

        private void OnEconomyChanged(PlayerSlot slot, ResourceBag bag) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnAgeChangedEvt(PlayerSlot slot, int age) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnTechEvt(PlayerSlot slot, string tech) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnPopEvt(PlayerSlot slot, int pop, int cap) { if (slot == GameAuthority.LocalSlot) _dirty = true; }

        /// <summary>Pure: refresh when an event marked the grid dirty, or as a cheap poll for changes with no event
        /// (a prerequisite building finishing, etc.).</summary>
        public static bool ShouldRefresh(bool dirty, float now, float lastRefresh, float interval)
        {
            return dirty || now - lastRefresh >= interval;
        }

        private void Update()
        {
            if (!gameObject.activeInHierarchy) return;

            if (ShouldRefresh(_dirty, Time.unscaledTime, _lastRefreshTime, PollInterval))
            {
                Refresh();
            }

            // Check Tab key for switching worker tabs
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame && tabHeaderRow != null && tabHeaderRow.activeSelf)
            {
                SetWorkerTab(_activeWorkerTab == 0 ? 1 : 0);
            }

            // Check hotkeys for slots
            if (Keyboard.current == null) return;

            for (int i = 0; i < 12; i++)
            {
                var data = _slotData[i];
                if (data != null && data.IsEnabled && data.Hotkey != Key.None)
                {
                    var keyControl = Keyboard.current[data.Hotkey];
                    if (keyControl != null && keyControl.wasPressedThisFrame)
                    {
                        data.OnClick?.Invoke();
                        break;
                    }
                }
            }
        }

        public void BindSlot(int index, Button btn, Image bg, TextMeshProUGUI hotkey, TextMeshProUGUI title, TextMeshProUGUI cost)
        {
            if (index < 0 || index >= 12) return;
            slotButtons[index] = btn;
            slotBackgrounds[index] = bg;
            slotHotkeyTexts[index] = hotkey;
            slotTitleTexts[index] = title;
            slotCostTexts[index] = cost;

            btn.onClick.RemoveAllListeners();
            int capturedIndex = index;
            btn.onClick.AddListener(() => OnSlotClicked(capturedIndex));
        }

        public void BindTabs(GameObject row, Button eco, Button mil, TextMeshProUGUI title)
        {
            tabHeaderRow = row;
            economyTabButton = eco;
            militaryTabButton = mil;
            tabTitleText = title;

            eco.onClick.RemoveAllListeners();
            eco.onClick.AddListener(() => SetWorkerTab(0));
            mil.onClick.RemoveAllListeners();
            mil.onClick.AddListener(() => SetWorkerTab(1));
        }

        public void SetWorkerTab(int tabIndex)
        {
            _activeWorkerTab = tabIndex;
            Refresh();
        }

        public void Refresh()
        {
            _dirty = false;
            _lastRefreshTime = Time.unscaledTime;
            ClearAllSlots();

            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            if (selMgr == null || selMgr.SelectedCount == 0)
            {
                return;
            }

            var activeSelectable = selMgr.ActiveSelectedUnit ?? selMgr.PrimarySelected;
            if (activeSelectable == null) return;

            var activeUnit = activeSelectable.GetComponent<Unit>();
            var activeBuilding = activeSelectable.GetComponent<Building>();

            // 1. Worker Active -> Building Placement (Economy & Military tabs)
            if (activeUnit != null && activeUnit.Role == UnitRole.Worker && activeUnit.Owner == GameAuthority.LocalSlot)
            {
                if (tabHeaderRow != null) tabHeaderRow.SetActive(true);
                PopulateWorkerSlots();
                ApplySlotDataToUI();
                return;
            }

            if (tabHeaderRow != null) tabHeaderRow.SetActive(false);

            // 2. Production / Tech Building Selected
            if (activeBuilding != null)
            {
                PopulateBuildingSlots(activeBuilding);
                ApplySlotDataToUI();
                return;
            }

            // 3. Military Units Active -> Formations & Tactics
            if (activeUnit != null && activeUnit.Role != UnitRole.Worker && activeUnit.Role != UnitRole.Animal && activeUnit.Owner == GameAuthority.LocalSlot)
            {
                PopulateMilitarySlots();
                ApplySlotDataToUI();
                return;
            }
        }

        public static string FormatCostClean(ResourceBag bag)
        {
            var parts = new List<string>(4);
            if (bag.Food > 0) parts.Add($"{bag.Food} Gıda");
            if (bag.Wood > 0) parts.Add($"{bag.Wood} Odun");
            if (bag.Gold > 0) parts.Add($"{bag.Gold} Altın");
            if (bag.Stone > 0) parts.Add($"{bag.Stone} Taş");
            if (parts.Count == 0) return "Ücretsiz";
            return string.Join(" | ", parts);
        }

        private void PopulateWorkerSlots()
        {
            var bpm = BuildingPlacementManager.Instance != null ? BuildingPlacementManager.Instance : UnityEngine.Object.FindAnyObjectByType<BuildingPlacementManager>();
            if (bpm == null) return;

            string category = _activeWorkerTab == 0 ? "Economy" : "Military";
            if (tabTitleText != null)
            {
                tabTitleText.text = _activeWorkerTab == 0 ? "EKONOMİ & SİVİL" : "ASKERİ & SAVUNMA";
            }

            var entries = bpm.AvailableBuildingsList.FindAll(b => b.category == category);

            for (int i = 0; i < entries.Count && i < 12; i++)
            {
                var entry = entries[i];
                bool canAfford = PlayerState.Local == null || PlayerState.Local.CanAfford(entry.CostBag);
                bool isPlacing = bpm.IsPlacing && bpm.ActiveBuildingId == entry.buildingId;
                string costClean = FormatCostClean(entry.CostBag);

                _slotData[i] = new ActionSlotData
                {
                    Title = entry.displayName,
                    Subtitle = costClean,
                    HotkeyText = GridKeyLabels[i],
                    Hotkey = GridKeys[i],
                    IsEnabled = canAfford || isPlacing,
                    IsActive = isPlacing,
                    CostColor = canAfford ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                    OnClick = () =>
                    {
                        if (bpm.IsPlacing && bpm.ActiveBuildingId == entry.buildingId)
                        {
                            bpm.CancelPlacement();
                        }
                        else
                        {
                            bpm.StartPlacement(entry.buildingId);
                        }
                        Refresh();
                    }
                };
            }
        }

        private void PopulateBuildingSlots(Building building)
        {
            var queue = building.GetComponent<ProductionQueue>();
            int slotIdx = 0;

            if (queue != null)
            {
                // Trainable Units
                foreach (string unitId in queue.TrainableUnits)
                {
                    if (slotIdx >= 12) break;
                    if (GameDatabase.TryGetUnit(unitId, out var uDef))
                    {
                        bool canTrain = queue.CanTrain(unitId, out string _);
                        string costStr = FormatCostClean(uDef.CostBag);
                        int capturedSlot = slotIdx;

                        _slotData[slotIdx] = new ActionSlotData
                        {
                            Title = UiNames.UnitName(uDef.id, uDef.name),
                            Subtitle = costStr,
                            HotkeyText = GridKeyLabels[capturedSlot],
                            Hotkey = GridKeys[capturedSlot],
                            IsEnabled = canTrain,
                            IsActive = false,
                            CostColor = canTrain ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                            OnClick = () =>
                            {
                                CommandBus.Submit(new TrainCommand { Building = EntityRegistry.IdOf(building), UnitDefId = uDef.id, Count = 1 });
                                Refresh();
                            }
                        };
                        slotIdx++;
                    }
                }

                // Researchable Technologies
                var player = PlayerState.Local;
                foreach (string techId in queue.ResearchableTechs)
                {
                    if (slotIdx >= 12) break;
                    if (GameDatabase.TryGetTech(techId, out var tDef))
                    {
                        bool isResearched = (player != null && player.HasTech(techId)) || (TechManager.Instance != null && TechManager.Instance.GetEffects(building.Owner).HasTech(techId));
                        bool canResearch = queue.CanResearch(techId, out string _);

                        string title = isResearched ? $"{UiNames.TechName(tDef.id, tDef.name)}" : UiNames.TechName(tDef.id, tDef.name);
                        string costStr = isResearched ? "Tamamlandı" : FormatCostClean(tDef.CostBag);
                        int capturedSlot = slotIdx;

                        _slotData[slotIdx] = new ActionSlotData
                        {
                            Title = title,
                            Subtitle = costStr,
                            HotkeyText = isResearched ? "" : GridKeyLabels[capturedSlot],
                            Hotkey = isResearched ? Key.None : GridKeys[capturedSlot],
                            IsEnabled = canResearch,
                            IsActive = false,
                            CostColor = isResearched ? new Color(0.4f, 1f, 0.4f) : (canResearch ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f)),
                            OnClick = () =>
                            {
                                if (!isResearched)
                                {
                                    CommandBus.Submit(new ResearchCommand { Building = EntityRegistry.IdOf(building), TechId = tDef.id });
                                    Refresh();
                                }
                            }
                        };
                        slotIdx++;
                    }
                }
            }

            // Demolish Button at last slot (Slot 11 / V)
            _slotData[11] = new ActionSlotData
            {
                Title = "Yık",
                Subtitle = "Binayı Kaldır",
                HotkeyText = "V",
                Hotkey = Key.V,
                IsEnabled = true,
                IsActive = false,
                CostColor = new Color(1f, 0.35f, 0.35f),
                OnClick = () =>
                {
                    CommandBus.Submit(new DemolishCommand { Building = EntityRegistry.IdOf(building) });
                    SelectionManager.Instance?.DeselectAll();
                }
            };
        }

        private void PopulateMilitarySlots()
        {
            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            if (selMgr == null) return;

            // Row 1: Line [Q], Box [W], Circle [E], Hollow [R]
            AddFormationSlot(0, MilitaryFormation.Line, "Çizgi", Key.Q, "Q");
            AddFormationSlot(1, MilitaryFormation.Box, "Kutu", Key.W, "W");
            AddFormationSlot(2, MilitaryFormation.Circle, "Daire", Key.E, "E");
            AddFormationSlot(3, MilitaryFormation.HollowSquare, "Boş Kare", Key.R, "R");

            // Row 2: Flank [A], Staggered [S], Dur/Stop [D], Devriye/Patrol [F]
            AddFormationSlot(4, MilitaryFormation.Flank, "Kanat", Key.A, "A");
            AddFormationSlot(5, MilitaryFormation.Staggered, "Dağınık", Key.S, "S");

            // Stop Command (Hotkey D to prevent S conflict with Staggered formation)
            _slotData[6] = new ActionSlotData
            {
                Title = "Dur",
                Subtitle = "Emirleri İptal Et",
                HotkeyText = "D",
                Hotkey = Key.D,
                IsEnabled = true,
                IsActive = false,
                CostColor = new Color(1f, 0.45f, 0.45f),
                OnClick = () =>
                {
                    selMgr.StopSelectedUnits();
                    Refresh();
                }
            };

            // Patrol Command
            _slotData[7] = new ActionSlotData
            {
                Title = "Devriye",
                Subtitle = "Alanı Koru",
                HotkeyText = "F",
                Hotkey = Key.F,
                IsEnabled = true,
                IsActive = false,
                CostColor = new Color(0.45f, 0.85f, 1f),
                OnClick = () =>
                {
                    // Patrol command trigger
                }
            };

            // Row 3: Tactical Stance Modes (Saldırgan [Z], Bölgeni Koru [X], Yerini Koru [C], Pasif [V])
            AddStanceSlot(8, UnitStance.Aggressive, "Saldırgan", "Atak Modu", Key.Z, "Z");
            AddStanceSlot(9, UnitStance.Defensive, "Bölgeni Koru", "Savunma", Key.X, "X");
            AddStanceSlot(10, UnitStance.StandGround, "Yerini Koru", "Sabit Dur", Key.C, "C");
            AddStanceSlot(11, UnitStance.Passive, "Pasif", "Saldırma", Key.V, "V");
        }

        private void AddFormationSlot(int index, MilitaryFormation formation, string label, Key hotkey, string hotkeyLabel)
        {
            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            bool isActive = selMgr != null && selMgr.CurrentFormation == formation;

            _slotData[index] = new ActionSlotData
            {
                Title = label,
                Subtitle = isActive ? "Aktif" : "Formasyon",
                HotkeyText = hotkeyLabel,
                Hotkey = hotkey,
                IsEnabled = true,
                IsActive = isActive,
                CostColor = isActive ? new Color(0.4f, 1f, 0.4f) : Color.white,
                OnClick = () =>
                {
                    if (selMgr != null)
                    {
                        selMgr.CurrentFormation = formation;
                        Refresh();
                    }
                }
            };
        }

        private void AddStanceSlot(int index, UnitStance stance, string label, string modeDesc, Key hotkey, string hotkeyLabel)
        {
            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            bool isActive = selMgr != null && selMgr.GetSelectedUnitsPrimaryStance() == stance;

            _slotData[index] = new ActionSlotData
            {
                Title = label,
                Subtitle = isActive ? "Aktif" : modeDesc,
                HotkeyText = hotkeyLabel,
                Hotkey = hotkey,
                IsEnabled = true,
                IsActive = isActive,
                CostColor = isActive ? new Color(0.4f, 1f, 0.4f) : Color.white,
                OnClick = () =>
                {
                    if (selMgr != null)
                    {
                        selMgr.SetSelectedUnitsStance(stance);
                        Refresh();
                    }
                }
            };
        }

        /// <summary>Runtime styling (baked HUD is never rebuilt): shrink to fit 2 lines, anchored at the slot bottom, below the title.</summary>
        private static void StyleCostText(TextMeshProUGUI cost)
        {
            cost.enableAutoSizing = true;
            cost.fontSizeMin = 6f;
            cost.fontSizeMax = 10f;
            cost.textWrappingMode = TextWrappingModes.Normal;
            cost.overflowMode = TextOverflowModes.Truncate;
            var rt = cost.rectTransform;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 2f);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 22f);
        }

        private void ApplySlotDataToUI()
        {
            for (int i = 0; i < 12; i++)
            {
                var data = _slotData[i];
                var btn = slotButtons[i];
                var bg = slotBackgrounds[i];
                var hotkey = slotHotkeyTexts[i];
                var title = slotTitleTexts[i];
                var cost = slotCostTexts[i];

                if (btn == null) continue;

                if (data == null)
                {
                    btn.interactable = false;
                    if (bg != null) bg.color = new Color(0.25f, 0.25f, 0.25f, 0.35f);
                    if (hotkey != null) hotkey.text = "";
                    if (title != null) title.text = "";
                    if (cost != null) cost.text = "";
                }
                else
                {
                    btn.interactable = data.IsEnabled;
                    if (bg != null)
                    {
                        bg.color = data.IsActive ? new Color(0.2f, 0.9f, 1f, 0.95f) : (data.IsEnabled ? Color.white : new Color(0.55f, 0.45f, 0.45f, 0.65f));
                    }
                    if (hotkey != null) hotkey.text = $"[{data.HotkeyText}]";
                    if (title != null) title.text = data.Title;
                    if (cost != null)
                    {
                        StyleCostText(cost);
                        cost.text = data.Subtitle.Replace(" | ", "  ");
                        cost.color = data.CostColor;
                    }
                }
            }
        }

        private void ClearAllSlots()
        {
            for (int i = 0; i < 12; i++)
            {
                _slotData[i] = null;
            }
        }

        private void OnSlotClicked(int index)
        {
            if (index >= 0 && index < 12 && _slotData[index] != null && _slotData[index].IsEnabled)
            {
                _slotData[index].OnClick?.Invoke();
            }
        }
    }
}
