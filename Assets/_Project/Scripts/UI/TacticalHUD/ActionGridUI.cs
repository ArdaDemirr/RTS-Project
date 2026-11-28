using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
        public Sprite Icon;
        public ResourceBag CostBag;
        public int PopCost;
        public string RequirementLine;
        public bool RequirementUnmet;
        public string TooltipDescription;
        public Action OnClick;
        /// <summary>Disabled only because of resources / prerequisites: still clickable so the local pre-check can give feedback.</summary>
        public bool PreCheckBlocked;
        public bool Clickable => IsEnabled || PreCheckBlocked;
    }

    public enum PreCheckResult { Ok, MissingPrereq, Insufficient }

    /// <summary>Pure local decision made before a command is sent (works on clients, which never get CommandResult).</summary>
    public static class ActionPreCheck
    {
        public static PreCheckResult Evaluate(ResourceBag have, ResourceBag cost, bool prereqMet)
        {
            if (!prereqMet) return PreCheckResult.MissingPrereq;
            return have.Covers(cost) ? PreCheckResult.Ok : PreCheckResult.Insufficient;
        }
    }

    /// <summary>
    /// 4x3 Square Command Card Grid (12 Action Slots, 80x80 square icon buttons) with AoE keyboard shortcuts (Q-R, A-F, Z-V).
    /// Left and right margins are strictly symmetric; each slot renders a sharp border frame with the full-color icon on top.
    /// </summary>
    public class ActionGridUI : MonoBehaviour
    {
        public const float ExpandedPanelHeight = 342f;
        public const float SquareSlotSize = 80f;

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
        private readonly Image[] _slotIcons = new Image[12];
        private readonly GameObject[] _hotkeyBadges = new GameObject[12];
        private int _activeWorkerTab = 0; // 0 = Economy, 1 = Military
        private int _activeMarketTab = 0; // 0 = Technology, 1 = Trade
        private int _hoveredSlotIndex = -1;
        private bool _squareLayoutApplied;

        public Image GetSlotIcon(int index) => (index >= 0 && index < 12) ? _slotIcons[index] : null;
        public GameObject GetHotkeyBadge(int index) => (index >= 0 && index < 12) ? _hotkeyBadges[index] : null;
        public ActionSlotData GetSlotData(int index) => (index >= 0 && index < 12) ? _slotData[index] : null;

        public void SetSlotDataForTesting(int index, ActionSlotData data)
        {
            if (index >= 0 && index < 12)
            {
                _slotData[index] = data;
                ApplySlotDataToUI();
            }
        }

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
            EnsureSquareGridLayout();
            for (int i = 0; i < 12; i++)
            {
                int index = i;
                if (slotButtons[i] != null)
                {
                    slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                    EnsureSlotIconAndHover(index);
                }
            }

            if (economyTabButton != null)
            {
                economyTabButton.onClick.AddListener(() => SetTab(0));
            }
            if (militaryTabButton != null)
            {
                militaryTabButton.onClick.AddListener(() => SetTab(1));
            }
        }

        public const float PollInterval = 0.25f;
        private bool _dirty;
        private float _lastRefreshTime;

        private void OnEnable()
        {
            SelectionManager.OnStanceChangedStatic += Refresh;
            BuildingGarrison.OnAnyGarrisonChanged += OnGarrisonEvt;
            SelectionManager.SelectionChanged += MarkDirty;
            ConstructionSite.AnyConstructionCompleted += OnSiteDone;   // a finished building can unlock prerequisites
            PlayerState.OnResourcesChanged += OnEconomyChanged;
            PlayerState.OnAgeChanged += OnAgeChangedEvt;
            PlayerState.OnTechResearched += OnTechEvt;
            PlayerState.OnPopulationChanged += OnPopEvt;
            PlayerState.OnAutoReseedChanged += OnAutoReseedEvt;
            ProductionQueue.AnyQueueChanged += OnAnyQueueChangedEvt;
            MarketService.OnPricesChanged += MarkDirty;
            MarketService.OnTradeExecuted += OnTradeEvt;
            MosqueHealService.TargetingRefused += OnHealTargetRefused;
            _lastRefreshTime = Time.unscaledTime;
            EnsureSquareGridLayout();
            EnsurePanelsBlockClicks();
        }

        private void EnsurePanelsBlockClicks()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            foreach (var img in canvas.rootCanvas.GetComponentsInChildren<Image>(true))
            {
                if (img != null && img.name == "MidBackground") img.raycastTarget = true;
            }
        }

        /// <summary>
        /// Expands ActionGridPanel upward to 500x342, normalizes MidBackground so left and right borders are equal,
        /// and centers the 4x3 grid of 80x80 square buttons with equal left and right margins.
        /// </summary>
        public void EnsureSquareGridLayout()
        {
            var panelRt = transform as RectTransform;
            if (panelRt != null && panelRt.sizeDelta.y >= 250f && panelRt.sizeDelta.y < ExpandedPanelHeight)
            {
                panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, ExpandedPanelHeight);
            }

            // Ensure MidBackground has symmetric left/right offsets so left and right panel margins are strictly equal
            var midBg = transform.Find("MidBackground") as RectTransform;
            if (midBg != null)
            {
                midBg.anchorMin = Vector2.zero;
                midBg.anchorMax = Vector2.one;
                midBg.offsetMin = new Vector2(0f, -12f);
                midBg.offsetMax = new Vector2(0f, 0f);
            }

            if (transform.parent != null)
            {
                var pq = transform.parent.Find("ProductionQueuePanel") as RectTransform;
                if (pq != null && pq.anchoredPosition.y < ExpandedPanelHeight)
                {
                    pq.anchoredPosition = new Vector2(pq.anchoredPosition.x, ExpandedPanelHeight);
                }
            }

            if (tabHeaderRow != null)
            {
                var trt = tabHeaderRow.transform as RectTransform;
                if (trt != null)
                {
                    trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.anchoredPosition = new Vector2(0f, -16f);
                    trt.sizeDelta = new Vector2(416f, 30f);
                }
            }

            var gridContent = transform.Find("GridContent") as RectTransform;
            if (gridContent != null)
            {
                gridContent.anchorMin = gridContent.anchorMax = new Vector2(0.5f, 0f);
                gridContent.pivot = new Vector2(0.5f, 0f);
                gridContent.anchoredPosition = new Vector2(0f, 18f);
                gridContent.sizeDelta = new Vector2(416f, 264f);
            }

            // 4 columns of 80px squares with 32px gap -> total width = 4*80 + 3*32 = 416px (left margin = 42px, right margin = 42px)
            const float pitchX = 112f;
            const float pitchY = 88f;

            for (int i = 0; i < 12; i++)
            {
                var btn = slotButtons[i];
                if (btn == null) continue;
                var rt = btn.transform as RectTransform;
                if (rt == null) continue;

                int r = i / 4;
                int c = i % 4;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(SquareSlotSize, SquareSlotSize);
                if (gridContent != null && rt.parent == gridContent)
                {
                    float posX = (c - 1.5f) * pitchX;
                    float posY = (1 - r) * pitchY;
                    rt.anchoredPosition = new Vector2(posX, posY);
                }
            }
            _squareLayoutApplied = true;
        }

        // Şifa Duası cursor click refused locally (out of range): same red feed line as the cooldown refusal (SFX played there)
        private static void OnHealTargetRefused(string reason) =>
            NotificationFeedUI.Instance?.Model.Post("cd:area_heal", reason, new Color(1f, 0.50f, 0.45f), Time.unscaledTime);

        private void OnDisable()
        {
            SelectionManager.OnStanceChangedStatic -= Refresh;
            BuildingGarrison.OnAnyGarrisonChanged -= OnGarrisonEvt;
            SelectionManager.SelectionChanged -= MarkDirty;
            ConstructionSite.AnyConstructionCompleted -= OnSiteDone;
            PlayerState.OnResourcesChanged -= OnEconomyChanged;
            PlayerState.OnAgeChanged -= OnAgeChangedEvt;
            PlayerState.OnTechResearched -= OnTechEvt;
            PlayerState.OnPopulationChanged -= OnPopEvt;
            PlayerState.OnAutoReseedChanged -= OnAutoReseedEvt;
            ProductionQueue.AnyQueueChanged -= OnAnyQueueChangedEvt;
            MarketService.OnPricesChanged -= MarkDirty;
            MarketService.OnTradeExecuted -= OnTradeEvt;
            MosqueHealService.TargetingRefused -= OnHealTargetRefused;
            if (HoverTooltipUI.Instance != null) HoverTooltipUI.Instance.Hide();
        }

        private void MarkDirty() => _dirty = true;
        private void OnSiteDone(ConstructionSite site) => _dirty = true;
        private void OnEconomyChanged(PlayerSlot slot, ResourceBag bag) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnAgeChangedEvt(PlayerSlot slot, int age) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnTechEvt(PlayerSlot slot, string tech) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnPopEvt(PlayerSlot slot, int pop, int cap) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnAutoReseedEvt(PlayerSlot slot, bool enabled) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnAnyQueueChangedEvt(PlayerSlot slot) { if (slot == GameAuthority.LocalSlot) _dirty = true; }
        private void OnGarrisonEvt(BuildingGarrison g) { _dirty = true; }
        private void OnTradeEvt(PlayerSlot slot, ResourceType res, bool isBuy, int amount, int gold) { if (slot == GameAuthority.LocalSlot) _dirty = true; }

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

            if (TextInputFocus.IsTyping) return;   // letters typed into a text field are not build hotkeys

            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame && tabHeaderRow != null && tabHeaderRow.activeSelf)
            {
                var activeSelectable = SelectionManager.Instance != null ? SelectionManager.Instance.PrimarySelected : null;
                if (activeSelectable != null && activeSelectable.TryGetComponent<Building>(out var b) && b.CanonicalBuildingId == "market")
                {
                    SetTab(_activeMarketTab == 0 ? 1 : 0);
                }
                else
                {
                    SetTab(_activeWorkerTab == 0 ? 1 : 0);
                }
            }

            if (Keyboard.current == null) return;

            for (int i = 0; i < 12; i++)
            {
                var data = _slotData[i];
                if (data != null && data.Clickable && data.Hotkey != Key.None)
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
            EnsureSlotIconAndHover(index);
        }

        private void EnsureSlotIconAndHover(int index)
        {
            var btn = slotButtons[index];
            if (btn == null) return;

            var rt = btn.transform as RectTransform;
            if (rt != null)
            {
                rt.sizeDelta = new Vector2(SquareSlotSize, SquareSlotSize);
            }

            // Destroy any old SquareFrame overlay that covered the parent button Image
            var oldFrame = btn.transform.Find("SquareFrame");
            if (oldFrame != null)
            {
                if (Application.isPlaying) Destroy(oldFrame.gameObject);
                else DestroyImmediate(oldFrame.gameObject);
            }

            // Parent button Image (bg) acts as the outer 80x80 square border frame.
            // Child "SlotIcon" sits inset by 2px ON TOP OF bg so the icon renders in full vivid color!
            var iconTr = btn.transform.Find("SlotIcon");
            Image iconImg;
            if (iconTr == null)
            {
                var iconGo = new GameObject("SlotIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(btn.transform, false);
                iconGo.transform.SetAsFirstSibling();
                iconImg = iconGo.GetComponent<Image>();
            }
            else
            {
                iconTr.gameObject.SetActive(true);
                iconTr.SetAsFirstSibling();
                iconImg = iconTr.GetComponent<Image>() ?? iconTr.gameObject.AddComponent<Image>();
            }

            var irt = iconImg.rectTransform;
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(2f, 2f);
            irt.offsetMax = new Vector2(-2f, -2f);
            iconImg.type = Image.Type.Simple;
            iconImg.preserveAspect = false;
            iconImg.raycastTarget = false;
            _slotIcons[index] = iconImg;

            // Hotkey badge plate behind the hotkey text
            var badgeTr = btn.transform.Find("HotkeyBadge");
            GameObject badgeGo;
            if (badgeTr == null)
            {
                badgeGo = new GameObject("HotkeyBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
                badgeGo.transform.SetParent(btn.transform, false);
            }
            else
            {
                badgeGo = badgeTr.gameObject;
            }

            var brt = (RectTransform)badgeGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(2f, -2f);
            brt.sizeDelta = new Vector2(26f, 18f);

            var bImg = badgeGo.GetComponent<Image>();
            bImg.color = new Color(0.06f, 0.05f, 0.04f, 0.88f);
            bImg.raycastTarget = false;

            var bOutline = badgeGo.GetComponent<Outline>() ?? badgeGo.AddComponent<Outline>();
            bOutline.effectColor = new Color(0.65f, 0.52f, 0.28f, 0.80f);
            bOutline.effectDistance = new Vector2(1f, -1f);

            _hotkeyBadges[index] = badgeGo;

            // Enforce drawing order:
            // 0: SlotIcon (full art)
            // 1: HotkeyBadge (dark backing plate)
            // 2: Hotkey text (on top of badge)
            // 3: Title
            // 4: Cost
            if (iconImg != null) iconImg.transform.SetSiblingIndex(0);
            badgeGo.transform.SetSiblingIndex(1);
            var hk = slotHotkeyTexts[index];
            if (hk != null)
            {
                hk.transform.SetSiblingIndex(2);
                var hrt = hk.rectTransform;
                hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
                hrt.anchoredPosition = new Vector2(2f, -2f);
                hrt.sizeDelta = new Vector2(26f, 18f);
                hk.alignment = TextAlignmentOptions.Center;
            }

            var relay = btn.gameObject.GetComponent<ActionSlotHoverRelay>() ?? btn.gameObject.AddComponent<ActionSlotHoverRelay>();
            relay.Bind(this, index);
        }

        public void OnSlotPointerEnter(int index)
        {
            _hoveredSlotIndex = index;
            var data = (index >= 0 && index < 12) ? _slotData[index] : null;
            if (data == null)
            {
                if (HoverTooltipUI.Instance != null) HoverTooltipUI.Instance.Hide();
                return;
            }

            var canvas = GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.rootCanvas.transform : transform.root;
            var font = (slotTitleTexts[0] != null) ? slotTitleTexts[0].font : null;
            MiniTooltipUI.EnsureOnCanvas(root, font);
            var tooltip = HoverTooltipUI.EnsureOnCanvas(root, font);
            var slotRt = slotButtons[index] != null ? slotButtons[index].GetComponent<RectTransform>() : null;
            tooltip.ShowForSlot(data, slotRt);
        }

        public void OnSlotPointerExit(int index)
        {
            if (_hoveredSlotIndex == index)
            {
                _hoveredSlotIndex = -1;
                if (HoverTooltipUI.Instance != null) HoverTooltipUI.Instance.Hide();
            }
        }

        /// <summary>Local pre-check for a button/hotkey press. False = do not send the command; notification + buzz already shown.</summary>
        public static bool PassesLocalPreCheck(string defId, string displayName, ResourceBag cost, bool prereqMet, string missingText, bool building)
        {
            var ps = PlayerState.Local;
            if (ps == null) return true;
            var result = ActionPreCheck.Evaluate(ps.Resources, cost, prereqMet);
            if (result == PreCheckResult.Ok) return true;
            var feed = NotificationFeedUI.Instance;
            if (result == PreCheckResult.Insufficient)
            {
                if (feed != null) feed.NotifyShortage(defId, cost, ps.Resources, building);
            }
            else if (feed != null && !string.IsNullOrEmpty(missingText))
            {
                feed.Model.Post("prereq:" + defId, missingText, new Color(1f, 0.50f, 0.45f), Time.unscaledTime);
            }
            SfxService.PlayNotEnoughResources();
            return false;
        }

        public void BindTabs(GameObject row, Button eco, Button mil, TextMeshProUGUI title)
        {
            tabHeaderRow = row;
            economyTabButton = eco;
            militaryTabButton = mil;
            tabTitleText = title;

            eco.onClick.RemoveAllListeners();
            eco.onClick.AddListener(() => SetTab(0));
            mil.onClick.RemoveAllListeners();
            mil.onClick.AddListener(() => SetTab(1));

            UpdateTabHeaders();
        }

        public void SetTab(int tabIndex)
        {
            var activeSelectable = SelectionManager.Instance != null ? SelectionManager.Instance.PrimarySelected : null;
            if (activeSelectable != null && activeSelectable.TryGetComponent<Building>(out var b) && b.CanonicalBuildingId == "market")
            {
                _activeMarketTab = tabIndex;
            }
            else
            {
                _activeWorkerTab = tabIndex;
            }
            UpdateTabHeaders();
            Refresh();
        }

        public void SetWorkerTab(int tabIndex) => SetTab(tabIndex);

        private void UpdateTabHeaders()
        {
            if (tabHeaderRow == null) return;

            var ecoTxt = economyTabButton != null ? economyTabButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            var milTxt = militaryTabButton != null ? militaryTabButton.GetComponentInChildren<TextMeshProUGUI>() : null;

            var activeSelectable = SelectionManager.Instance != null ? SelectionManager.Instance.PrimarySelected : null;
            if (activeSelectable != null && activeSelectable.TryGetComponent<Building>(out var b) && b.CanonicalBuildingId == "market")
            {
                StyleTab(economyTabButton, ecoTxt, "Teknoloji", _activeMarketTab == 0);
                StyleTab(militaryTabButton, milTxt, "Ticaret", _activeMarketTab == 1);
                if (tabTitleText != null) tabTitleText.text = _activeMarketTab == 0 ? "PAZAR ARAŞTIRMALARI" : "KAYNAK TİCARETİ";
            }
            else
            {
                StyleTab(economyTabButton, ecoTxt, "Ekonomi", _activeWorkerTab == 0);
                StyleTab(militaryTabButton, milTxt, "Askeri", _activeWorkerTab == 1);
                if (tabTitleText != null) tabTitleText.text = _activeWorkerTab == 0 ? "EKONOMİ & SİVİL" : "ASKERİ & SAVUNMA";
            }
        }

        private static readonly string[] EconomyBuildingOrder =
        {
            "house", "mining_camp", "lumber_camp", "windmill",
            "farm", "market", "church", "wall",
            "wall_door", "town_center", "wonder"
        };

        private static readonly string[] MilitaryBuildingOrder =
        {
            "barracks", "archery_range", "stable", "watch_tower",
            "blacksmith", "castle"
        };

        private static int GetBuildingOrderIndex(string buildingId, string[] order)
        {
            string norm = UiIconCatalog.NormalizeBuildingId(buildingId);
            for (int i = 0; i < order.Length; i++)
            {
                if (string.Equals(order[i], norm, System.StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return order.Length;
        }

        // TASKS 1.9: clean flat-framed tab buttons (avoids squished sliced-button sprite),
        // active tab = warm gold fill/border + gold text; inactive tab = dark fill + [Tab] switch hint.
        private static void StyleTab(Button btn, TextMeshProUGUI txt, string label, bool active)
        {
            if (btn != null)
            {
                var rt = btn.transform as RectTransform;
                if (rt != null) rt.sizeDelta = new Vector2(124f, 28f);
                if (btn.targetGraphic is Image img)
                {
                    img.sprite = null;
                    img.type = Image.Type.Simple;
                    img.color = active
                        ? new Color(0.28f, 0.20f, 0.08f, 0.96f)
                        : new Color(0.11f, 0.10f, 0.10f, 0.90f);
                }

                var outline = btn.GetComponent<Outline>();
                if (outline == null) outline = btn.gameObject.AddComponent<Outline>();
                outline.effectColor = active
                    ? new Color(0.90f, 0.75f, 0.30f, 0.95f)
                    : new Color(0.38f, 0.34f, 0.28f, 0.75f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }
            if (txt == null) return;
            string labelColor = active ? "#FFF040" : "#EAE2D3";
            txt.text = active
                ? $"<color={labelColor}><b>{label}</b></color>"
                : $"<color={labelColor}>{label}</color> <color=#3DEBFF><b>[Tab]</b></color>";
            txt.fontSize = 13.5f;
            txt.fontStyle = FontStyles.Bold;
            txt.enableAutoSizing = false;
            txt.alignment = TextAlignmentOptions.Center;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            if (txt.transform is RectTransform trt)
            {
                trt.anchoredPosition = Vector2.zero;
                trt.sizeDelta = new Vector2(118f, 26f);
            }
        }

        public void Refresh()
        {
            if (!_squareLayoutApplied) EnsureSquareGridLayout();
            _dirty = false;
            _lastRefreshTime = Time.unscaledTime;
            ClearAllSlots();
            if (tabHeaderRow != null) tabHeaderRow.SetActive(false);

            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            if (selMgr == null || selMgr.SelectedCount == 0)
            {
                ApplySlotDataToUI();
                if (HoverTooltipUI.Instance != null) HoverTooltipUI.Instance.Hide();
                return;
            }

            var activeSelectable = selMgr.ActiveSelectedUnit ?? selMgr.PrimarySelected;
            if (activeSelectable == null)
            {
                ApplySlotDataToUI();
                return;
            }

            var activeUnit = activeSelectable.GetComponent<Unit>();
            var activeBuilding = activeSelectable.GetComponent<Building>();

            // 1. Worker Active -> Building Placement (Economy & Military tabs)
            if (activeUnit != null && activeUnit.Role == UnitRole.Worker && activeUnit.Owner == GameAuthority.LocalSlot)
            {
                if (tabHeaderRow != null) tabHeaderRow.SetActive(true);
                UpdateTabHeaders();
                PopulateWorkerSlots();
                ApplySlotDataToUI();
                RefreshHoveredTooltip();
                return;
            }

            // 2. Production / Tech Building Selected
            if (activeBuilding != null)
            {
                if (activeBuilding.CanonicalBuildingId == "market" && activeBuilding.Owner == GameAuthority.LocalSlot)
                {
                    if (tabHeaderRow != null) tabHeaderRow.SetActive(true);
                    UpdateTabHeaders();
                    PopulateMarketSlots(activeBuilding);
                    ApplySlotDataToUI();
                    RefreshHoveredTooltip();
                    return;
                }

                if (tabHeaderRow != null) tabHeaderRow.SetActive(false);
                PopulateBuildingSlots(activeBuilding);
                ApplySlotDataToUI();
                RefreshHoveredTooltip();
                return;
            }

            // 3. Military Units Active -> Formations & Tactics
            if (activeUnit != null && activeUnit.Role != UnitRole.Worker && activeUnit.Role != UnitRole.Animal && activeUnit.Owner == GameAuthority.LocalSlot)
            {
                PopulateMilitarySlots();
                ApplySlotDataToUI();
                RefreshHoveredTooltip();
                return;
            }

            ApplySlotDataToUI();
        }

        private void RefreshHoveredTooltip()
        {
            if (_hoveredSlotIndex >= 0 && _hoveredSlotIndex < 12 && HoverTooltipUI.Instance != null && HoverTooltipUI.Instance.IsShowing)
            {
                var data = _slotData[_hoveredSlotIndex];
                if (data != null)
                {
                    var slotRt = slotButtons[_hoveredSlotIndex] != null ? slotButtons[_hoveredSlotIndex].GetComponent<RectTransform>() : null;
                    HoverTooltipUI.Instance.ShowForSlot(data, slotRt);
                }
                else
                {
                    HoverTooltipUI.Instance.Hide();
                }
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

        private static string TurkishBuildingDescription(string id, BuildingDef bDef)
        {
            return UiIconCatalog.NormalizeBuildingId(id) switch
            {
                "town_center" => "Ana üs merkezi. İşçi eğitir, tüm kaynakları kabul eder ve Çağ II–IV araştırmalarını yapar.",
                "house" => "Nüfus kapasitesini +10 artırır (maksimum nüfus 200).",
                "barracks" => "Piyade birimleri (Mızraklı, Kılıçlı) eğitir ve piyade taktiklerini araştırır.",
                "archery_range" => "Menzilli birimler (Okçu, Tüfekçi) eğitir; okçuluk ve barut teknolojilerini araştırır.",
                "stable" => "Süvari birimleri (Süvari, Şövalye, Atlı Okçu, Ejderha Süvarisi) eğitir ve atlı geliştirmelerini açar.",
                "farm" => "İşçiler için 250 Gıda sağlayan tarla; Otomatik Ekim açıkken tükendiğinde 60 Odun karşılığı yerinde otomatik yenilenir.",
                "lumber_camp" => "Orman yakınlarında odun teslim noktası ve hızar/odunculuk araştırmaları merkezi.",
                "mining_camp" => "Maden yakınlarında altın ve taş teslim noktası ve madencilik araştırmaları merkezi.",
                "watch_tower" => "Geniş görüş alanına (34m) sahip savunma gözetleme kulesi; Muhafız ve Tahkimli Kuleye yükseltilebilir.",
                "blacksmith" => "Piyade, süvari ve menzilli birimler için 3 kademeli silah ve zırh geliştirmelerini araştırır.",
                "windmill" => "Gıda teslim noktası; çiftliklerin gıda verimini artıran tarım araştırmaları ve Otomatik Ekim kontrol merkezi.",
                "church" => "Cami: [Q] Şifa Duası ile seçili çemberdeki dost birimleri 2sn boyunca iyileştirir ve sivil/askeri araştırmalar sunar.",
                "market" => "Dinamik kaynak ticareti, avcılık, işçi savunması ve Loncalar araştırmaları için pazar yeri.",
                "castle" => "Bölgeye hakim devasa kale. +20 nüfus sağlar, güçlü ok savunması ve kuşatma/seferberlik araştırmaları sunar.",
                "wonder" => "Çağ IV'te inşa edilen görkemli Dünya Harikası; tamamlandığında zafer geri sayımını başlatır.",
                "wall" => "Üssü koruyan savunma suru; Çağ II'de Tahkimli Sur araştırmasıyla tüm surlar taş sura dönüşür.",
                "wall_door" => "Dost birimlerin geçişine izin veren güçlendirilmiş sur kapısı.",
                _ => bDef != null && !string.IsNullOrEmpty(bDef.description) ? bDef.description : "Bina inşa eder."
            };
        }

        private static string TurkishUnitDescription(UnitDef uDef)
        {
            if (uDef == null) return "";
            string baseDesc = uDef.id switch
            {
                "worker" => "Kaynak toplar ve bina inşa eder. Yakın dövüşte zayıftır.",
                "spearman" => "Mızraklı piyade. Süvari ve Şövalyelere karşı 2x bonus hasar verir.",
                "archer" => "Menzilli okçu. Piyadelere karşı üstündür, süvari baskınına karşı kırılgandır.",
                "cavalry" => "Hızlı hafif süvari. Okçu ve işçileri avlar; mızraklılara karşı zayıftır.",
                "swordsman" => "Zırhlı ağır piyade. Binalara karşı 2x yıkım hasarı verir.",
                "knight" => "Yüksek can ve zırha sahip ağır şövalye süvarisi.",
                "rifleman" => "Uzun menzilli tüfekçi piyade. Yüksek ateş gücüne sahiptir.",
                "horse_archer" => "Vur-kaç taktiklerine uygun hızlı atlı okçu.",
                "horse_rifleman" => "Hem yüksek hareket kabiliyeti hem güçlü tüfek ateşine sahip atlı tüfekçi.",
                _ => uDef.description
            };
            string counters = InfoStatRows.CounterLine(uDef.strengths, uDef.weaknesses);
            return string.IsNullOrEmpty(counters) ? baseDesc : $"{baseDesc}\n• {counters}";
        }

        private static string TurkishTechDescription(TechDef tDef)
        {
            if (tDef == null) return "";
            return UiNames.Description(tDef.id, tDef.description);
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
            var order = _activeWorkerTab == 0 ? EconomyBuildingOrder : MilitaryBuildingOrder;
            entries.Sort((a, b) => GetBuildingOrderIndex(a.buildingId, order).CompareTo(GetBuildingOrderIndex(b.buildingId, order)));
            var player = PlayerState.Local;

            for (int i = 0; i < entries.Count && i < 12; i++)
            {
                var entry = entries[i];
                string entryDisplayName = UiNames.BuildingName(entry.buildingId, entry.displayName);
                bool canAfford = player == null || player.CanAfford(entry.CostBag);
                bool isPlacing = bpm.IsPlacing && bpm.ActiveBuildingId == entry.buildingId;
                string costClean = FormatCostClean(entry.CostBag);

                GameDatabase.TryGetBuilding(UiIconCatalog.NormalizeBuildingId(entry.buildingId), out var bDef);
                string reqLine = "";
                bool reqUnmet = false;
                if (bDef != null)
                {
                    if (player != null && bDef.age > player.Age)
                    {
                        reqLine = $"• Gereksinim: Çağ {bDef.age}";
                        reqUnmet = true;
                    }
                    else if (bDef.pop_bonus > 0)
                    {
                        reqLine = $"• Nüfus Katkısı: +{bDef.pop_bonus}  |  Can: {bDef.hp}";
                    }
                    else
                    {
                        reqLine = $"• Can: {bDef.hp}  |  Görüş: {bDef.vision}m";
                    }
                }

                // building prerequisites (e.g. stable needs barracks): local pre-check, shown in the hover tooltip
                bool prereqOk = bDef == null || player == null || GameRules.BuildPrereqMet(player, bDef);
                bool limitReached = false;
                if (bDef != null && bDef.build_limit > 0 && player != null)
                {
                    int currentCount = player.CompletedCount(bDef.id);
                    var sites = ConstructionSite.AllSites;
                    for (int s = 0; s < sites.Count; s++)
                    {
                        if (sites[s] != null && sites[s].Building != null && sites[s].Building.Owner == player.Slot &&
                            BuildingDef.NormalizeId(sites[s].Building.CanonicalBuildingId) == bDef.id)
                        {
                            currentCount++;
                        }
                    }
                    if (currentCount >= bDef.build_limit)
                    {
                        limitReached = true;
                        reqLine = $"• Sınır Doldu ({currentCount}/{bDef.build_limit} {entryDisplayName})";
                        reqUnmet = true;
                    }
                }
                bool buildOk = canAfford && prereqOk && !limitReached;
                if (!prereqOk && !reqUnmet)
                {
                    string missing = TooltipText.MissingText(entryDisplayName, TooltipText.ForBuilding(bDef, entryDisplayName, null, player, entry.CostBag).Reqs);
                    if (!string.IsNullOrEmpty(missing)) reqLine = "• " + missing;
                    reqUnmet = true;
                }

                _slotData[i] = new ActionSlotData
                {
                    Title = entryDisplayName,
                    Subtitle = costClean,
                    HotkeyText = GridKeyLabels[i],
                    Hotkey = GridKeys[i],
                    IsEnabled = buildOk || isPlacing,
                    PreCheckBlocked = !buildOk && !isPlacing,
                    IsActive = isPlacing,
                    CostColor = canAfford ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                    Icon = UiIconCatalog.GetBuilding(entry.buildingId),
                    CostBag = entry.CostBag,
                    RequirementLine = reqLine,
                    RequirementUnmet = reqUnmet,
                    TooltipDescription = TurkishBuildingDescription(entry.buildingId, bDef),
                    OnClick = () =>
                    {
                        if (bpm.IsPlacing && bpm.ActiveBuildingId == entry.buildingId)
                        {
                            bpm.CancelPlacement();
                        }
                        else
                        {
                            if (limitReached)
                            {
                                Refresh();
                                return;
                            }
                            var m = TooltipText.ForBuilding(bDef, entryDisplayName, null, PlayerState.Local, entry.CostBag);
                            bool prereqNow = bDef == null || PlayerState.Local == null || GameRules.BuildPrereqMet(PlayerState.Local, bDef);
                            if (!PassesLocalPreCheck(entry.buildingId, entryDisplayName, entry.CostBag, prereqNow, TooltipText.MissingText(entryDisplayName, m.Reqs), true))
                            {
                                Refresh();
                                return;
                            }
                            bpm.StartPlacement(entry.buildingId);
                        }
                        Refresh();
                    }
                };
            }
        }

        private static bool UnitAgeMet(PlayerSlot owner, UnitDef def)
        {
            var ps = PlayerState.Local;
            if (ps == null) return true;
            if (ps.Age >= def.age) return true;
            return TechManager.Instance != null && TechManager.Instance.GetEffects(owner).IsUnitUnlocked(def.id, def.age);
        }

        /// <summary>
        /// AoE progressive upgrade-line visibility:
        /// - Hides later tiers in the same building until their predecessor tech in the same building is researched.
        /// - Once a tier is researched, replaces it with its successor tier in the same building (final/standalone techs remain visible as "Tamamlandı").
        /// </summary>
        public static bool ShouldDisplayTechInChain(string techId, IReadOnlyList<string> buildingTechs, Func<string, bool> isResearched)
        {
            if (string.IsNullOrEmpty(techId) || buildingTechs == null || isResearched == null) return true;
            if (!GameDatabase.TryGetTech(techId, out var tDef)) return true;

            // 1. Wait behind any unresearched predecessor that lives in this same building
            if (tDef.requires != null)
            {
                for (int i = 0; i < tDef.requires.Length; i++)
                {
                    string req = tDef.requires[i];
                    if (string.IsNullOrEmpty(req)) continue;
                    bool inSameBuilding = false;
                    for (int j = 0; j < buildingTechs.Count; j++)
                    {
                        if (string.Equals(buildingTechs[j], req, StringComparison.OrdinalIgnoreCase))
                        {
                            inSameBuilding = true;
                            break;
                        }
                    }
                    if (inSameBuilding && !isResearched(req)) return false;
                }
            }

            // 2. If already researched, hide if a successor tier in this same building requires this tech
            if (isResearched(techId))
            {
                for (int j = 0; j < buildingTechs.Count; j++)
                {
                    string otherId = buildingTechs[j];
                    if (string.IsNullOrEmpty(otherId) || string.Equals(otherId, techId, StringComparison.OrdinalIgnoreCase)) continue;
                    if (GameDatabase.TryGetTech(otherId, out var otherDef) && otherDef.requires != null)
                    {
                        for (int k = 0; k < otherDef.requires.Length; k++)
                        {
                            if (string.Equals(otherDef.requires[k], techId, StringComparison.OrdinalIgnoreCase))
                                return false;
                        }
                    }
                }
            }

            return true;
        }

        private void PopulateBuildingSlots(Building building)
        {
            building.EnsureProductionQueue();
            var queue = building.GetComponent<ProductionQueue>();
            string canonId = building.CanonicalBuildingId;
            // Reserve Slot 0 ([Q]) on Wall segments ("Kapıya Çevir") and on Cami ("Şifa Duası") so techs shift 1 slot right ([W]..)
            int slotIdx = (WallLineLayout.IsWallId(building.BuildingId) || canonId == "church") ? 1 : 0;
            var player = PlayerState.Local;

            // Cami [Q] Slot 0: AoE-style Circle-Targeted 2-Second Area Heal ("Şifa Duası")
            if (canonId == "church" && building.Owner == GameAuthority.LocalSlot && !building.IsDead)
            {
                var healSvc = MosqueHealService.EnsureExists();
                bool finished = building.IsConstructed;
                float remCd = healSvc.GetRemainingCooldown(building.Owner);
                bool cdReady = remCd <= 0.01f;
                bool canAffordHeal = player == null || player.CanAfford(MosqueHealService.CostBag);
                bool isTargeting = healSvc.IsTargeting && healSvc.TargetingBuilding == building;
                bool canActivate = finished && cdReady && canAffordHeal;

                string sub = !finished ? "İnşa Ediliyor"
                    : !cdReady ? $"Doluyor ({Mathf.CeilToInt(remCd)}sn)"
                    : isTargeting ? "Hedef Seç (İptal)"
                    : FormatCostClean(MosqueHealService.CostBag);

                string reqLine = !finished ? "• Önce Cami tamamlanmalı"
                    : !cdReady ? $"• Yeniden Dolum: {Mathf.CeilToInt(remCd)}sn kaldı (Toplam {MosqueHealService.CooldownSeconds:0}sn)"
                    : $"• Çember Yarıçapı: {MosqueHealService.RadiusMeters:0}m  |  Uygulama Süresi: {MosqueHealService.DurationSeconds:0}sn  |  Menzil: {MosqueHealService.MaxCastRangeMeters:0}m  |  +{MosqueHealService.TotalHealAmount} Can";

                _slotData[0] = new ActionSlotData
                {
                    PreCheckBlocked = finished && (!cdReady || !canAffordHeal) && !isTargeting,
                    Title = "Şifa Duası",
                    Subtitle = sub,
                    HotkeyText = GridKeyLabels[0],
                    Hotkey = GridKeys[0],
                    IsEnabled = canActivate || isTargeting,
                    IsActive = isTargeting,
                    CostColor = isTargeting ? new Color(0.85f, 0.55f, 1f) : (canActivate ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f)),
                    Icon = UiIconCatalog.GetFeature("area_heal") ?? UiIconCatalog.GetBuilding("church"),
                    CostBag = cdReady ? MosqueHealService.CostBag : ResourceBag.Zero,
                    RequirementLine = reqLine,
                    RequirementUnmet = !finished || !cdReady,
                    TooltipDescription = "İmleci şifa çemberine dönüştürür; haritada tıkladığınız alandaki tüm dost birimleri 2 saniye boyunca mor şifa haçı efektiyle iyileştirir (Sağ Tık / Esc iptal eder).",
                    OnClick = () =>
                    {
                        if (building == null || building.IsDead || !building.IsConstructed) { Refresh(); return; }
                        var svc = MosqueHealService.EnsureExists();
                        if (svc.IsTargeting && svc.TargetingBuilding == building)
                        {
                            svc.CancelTargeting();
                            Refresh();
                            return;
                        }
                        float cdNow = svc.GetRemainingCooldown(building.Owner);
                        if (cdNow > 0.01f)
                        {
                            NotificationFeedUI.Instance?.Model.Post("cd:area_heal", $"Şifa Duası doluyor ({Mathf.CeilToInt(cdNow)}sn)", new Color(1f, 0.50f, 0.45f), Time.unscaledTime);
                            SfxService.PlayNotEnoughResources();
                            Refresh();
                            return;
                        }
                        if (!PassesLocalPreCheck("area_heal", "Şifa Duası", MosqueHealService.CostBag, true, null, false))
                        {
                            Refresh();
                            return;
                        }
                        svc.BeginTargeting(building);
                        Refresh();
                    }
                };
            }

            if (queue != null)
            {
                // Trainable Units
                foreach (string unitId in queue.TrainableUnits)
                {
                    if (slotIdx >= 12) break;
                    if (GameDatabase.TryGetUnit(unitId, out var uDef))
                    {
                        ResourceBag effectiveUnitCost = player?.TechEffects != null ? player.TechEffects.GetAdjustedUnitCost(uDef) : uDef.CostBag;
                        bool canTrain = queue.CanTrain(unitId, out string _);
                        string costStr = FormatCostClean(effectiveUnitCost);
                        int capturedSlot = slotIdx;
                        string uTitle = UiNames.UnitName(uDef.id, uDef.name);
                        bool uBlocked = !canTrain && (!UnitAgeMet(building.Owner, uDef) || (PlayerState.Local != null && !PlayerState.Local.CanAfford(effectiveUnitCost)));

                        bool ageLocked = player != null && uDef.age > player.Age;
                        bool popLocked = player != null && (player.Population + uDef.pop > player.PopCap);
                        string reqLine;
                        bool reqUnmet = false;
                        if (ageLocked)
                        {
                            reqLine = $"• Gereksinim: Çağ {uDef.age}  |  Gereken Nüfus: {uDef.pop}";
                            reqUnmet = true;
                        }
                        else if (popLocked)
                        {
                            reqLine = $"• Nüfus Yetersiz ({player.Population}/{player.PopCap}) — Gereken: {uDef.pop} Nüfus";
                            reqUnmet = true;
                        }
                        else
                        {
                            int uAge = player != null ? player.Age : 1;
                            reqLine = $"• Nüfus: {uDef.pop}  |  Can: {uDef.GetHpForAge(uAge)}  |  Saldırı: {uDef.GetDamageForAge(uAge)}";
                        }

                        _slotData[slotIdx] = new ActionSlotData
                        {
                            PreCheckBlocked = uBlocked,
                            Title = uTitle,
                            Subtitle = costStr,
                            HotkeyText = GridKeyLabels[capturedSlot],
                            Hotkey = GridKeys[capturedSlot],
                            IsEnabled = canTrain,
                            IsActive = false,
                            CostColor = canTrain ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                            Icon = UiIconCatalog.GetUnit(uDef.id),
                            CostBag = effectiveUnitCost,
                            PopCost = uDef.pop,
                            RequirementLine = reqLine,
                            RequirementUnmet = reqUnmet,
                            TooltipDescription = TurkishUnitDescription(uDef),
                            OnClick = () =>
                            {
                                var curCost = PlayerState.Local?.TechEffects != null ? PlayerState.Local.TechEffects.GetAdjustedUnitCost(uDef) : uDef.CostBag;
                                var um = TooltipText.ForUnit(uDef, uTitle, null, PlayerState.Local);
                                if (!PassesLocalPreCheck(uDef.id, uTitle, curCost, UnitAgeMet(building.Owner, uDef), TooltipText.MissingText(uTitle, um.Reqs), false))
                                {
                                    Refresh();
                                    return;
                                }
                                CommandBus.Submit(new TrainCommand { Building = EntityRegistry.IdOf(building), UnitDefId = uDef.id, Count = 1 });
                                Refresh();
                            }
                        };
                        slotIdx++;
                    }
                }

                // Researchable Technologies (progressive AoE chain display)
                Func<string, bool> checkResearched = id =>
                    (player != null && player.HasTech(id)) ||
                    (TechManager.Instance != null && TechManager.Instance.GetEffects(building.Owner).HasTech(id));

                foreach (string techId in queue.ResearchableTechs)
                {
                    if (slotIdx >= 12) break;
                    if (!ShouldDisplayTechInChain(techId, queue.ResearchableTechs, checkResearched)) continue;
                    if (GameDatabase.TryGetTech(techId, out var tDef))
                    {
                        bool isResearched = checkResearched(techId);
                        bool isQueued = !isResearched && ProductionQueue.IsTechQueuedByPlayer(building.Owner, techId);
                        bool canResearch = !isQueued && queue.CanResearch(techId, out string _);

                        string title = UiNames.TechName(tDef.id, tDef.name);
                        string costStr = isResearched ? "Tamamlandı" : (isQueued ? "Araştırılıyor" : FormatCostClean(tDef.CostBag));
                        int capturedSlot = slotIdx;
                        bool techPrereq = isResearched || GameRules.TechPrereqMet(player, tDef);
                        bool tBlocked = !isResearched && !isQueued && !canResearch && (!techPrereq || (player != null && !player.CanAfford(tDef.CostBag)));

                        bool ageLocked = !isResearched && !isQueued && player != null && tDef.requires_age > player.Age;
                        bool prereqBlocked = !isResearched && !isQueued && !techPrereq;
                        string reqLine;
                        if (isResearched)
                        {
                            reqLine = "• Araştırma Tamamlandı";
                        }
                        else if (isQueued)
                        {
                            reqLine = "• Şu Anda Araştırılıyor (Başka bir binada kuyrukta olabilir)";
                        }
                        else if (ageLocked)
                        {
                            reqLine = $"• Gereksinim: Çağ {tDef.requires_age}";
                        }
                        else if (prereqBlocked)
                        {
                            var tmPre = TooltipText.ForTech(tDef, title, null, player);
                            string miss = TooltipText.MissingText(title, tmPre.Reqs);
                            reqLine = !string.IsNullOrEmpty(miss) ? "• " + miss : "• Önkoşul eksik";
                        }
                        else
                        {
                            reqLine = $"• Araştırma Süresi: {tDef.time}sn";
                        }

                        _slotData[slotIdx] = new ActionSlotData
                        {
                            PreCheckBlocked = tBlocked,
                            Title = title,
                            Subtitle = costStr,
                            HotkeyText = (isResearched || isQueued) ? "" : GridKeyLabels[capturedSlot],
                            Hotkey = (isResearched || isQueued) ? Key.None : GridKeys[capturedSlot],
                            IsEnabled = canResearch,
                            IsActive = isQueued,
                            CostColor = isResearched ? new Color(0.4f, 1f, 0.4f) : (isQueued ? new Color(0.5f, 0.85f, 1f) : (canResearch ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f))),
                            Icon = UiIconCatalog.GetTech(tDef.id),
                            CostBag = (isResearched || isQueued) ? ResourceBag.Zero : tDef.CostBag,
                            RequirementLine = reqLine,
                            RequirementUnmet = ageLocked || prereqBlocked,
                            TooltipDescription = TurkishTechDescription(tDef),
                            OnClick = () =>
                            {
                                if (!isResearched && !isQueued)
                                {
                                    var tm = TooltipText.ForTech(tDef, title, null, PlayerState.Local);
                                    if (!PassesLocalPreCheck(tDef.id, title, tDef.CostBag, GameRules.TechPrereqMet(PlayerState.Local, tDef), TooltipText.MissingText(title, tm.Reqs), false))
                                    {
                                        Refresh();
                                        return;
                                    }
                                    CommandBus.Submit(new ResearchCommand { Building = EntityRegistry.IdOf(building), TechId = tDef.id });
                                    Refresh();
                                }
                            }
                        };
                        slotIdx++;
                    }
                }
            }

            // AoE2-style Farm Auto-Reseed ("Otomatik Ekim") toggle on Farm ([Q] Slot 0) and Windmill (next free slot, e.g. [W] Slot 1)
            if (building.Owner == GameAuthority.LocalSlot && !building.IsDead && (canonId == "farm" || canonId == "windmill"))
            {
                int reseedSlot = canonId == "farm" ? 0 : Mathf.Clamp(slotIdx, 1, 10);
                bool autoOn = player != null && player.AutoReseedFarms;
                ResourceBag farmCost = GameDatabase.TryGetBuilding("farm", out var fDef) && fDef != null
                    ? fDef.CostBag
                    : new ResourceBag(60, 0, 0, 0);

                _slotData[reseedSlot] = new ActionSlotData
                {
                    Title = "Otomatik Ekim",
                    Subtitle = autoOn ? "Açık (Kapat)" : $"Kapalı ({FormatCostClean(farmCost)})",
                    HotkeyText = GridKeyLabels[reseedSlot],
                    Hotkey = GridKeys[reseedSlot],
                    IsEnabled = building.IsConstructed,
                    PreCheckBlocked = !building.IsConstructed,
                    IsActive = autoOn,
                    CostColor = autoOn ? new Color(0.4f, 1f, 0.4f) : new Color(1f, 0.88f, 0.35f),
                    Icon = UiIconCatalog.GetFeature("auto_reseed") ?? UiIconCatalog.GetBuilding("farm"),
                    CostBag = ResourceBag.Zero,
                    RequirementLine = !building.IsConstructed
                        ? "• Önce bina tamamlanmalı"
                        : (autoOn
                            ? $"• Durum: AÇIK — Tarla tükendiğinde {FormatCostClean(farmCost)} ile yerinde otomatik yenilenir"
                            : $"• Durum: KAPALI — Açıldığında tükenen tarlalar {FormatCostClean(farmCost)} harcayarak yenilenir"),
                    RequirementUnmet = !building.IsConstructed,
                    TooltipDescription = "Age of Empires II tarzı Otomatik Ekim sistemi: Açık olduğunda, gıdası tükenen çiftlikler yıkılmak yerine yeterli odun varsa anında yerinde yeniden ekilir ve işçiler hiç durmadan hasada devam eder.",
                    OnClick = () =>
                    {
                        if (building == null || building.IsDead || !building.IsConstructed) { Refresh(); return; }
                        bool nextState = !(PlayerState.Local != null && PlayerState.Local.AutoReseedFarms);
                        CommandBus.Submit(new SetAutoReseedCommand { Enabled = nextState });
                        Refresh();
                    }
                };
            }

            // TASKS 5.2: an own finished wall segment can be turned into a gate in place (AoE "convert to gate")
            if (building.Owner == GameAuthority.LocalSlot && !building.IsDead && WallLineLayout.IsWallId(building.BuildingId))
            {
                const string gateId = "wall_door";
                var gateCost = BuildingCostLookup.Resolve(gateId, ResourceBag.Zero);
                string gateName = UiNames.BuildingName(gateId);
                bool finished = building.IsConstructed;
                bool gatePrereq = !BuildingPlacementManager.GatePrereqMissingOnWall(player, gateId, out string gateMissing, out _);
                bool gateAffordable = player == null || player.CanAfford(gateCost);
                _slotData[0] = new ActionSlotData
                {
                    PreCheckBlocked = finished && (!gatePrereq || !gateAffordable),
                    Title = UiNames.ConvertToGateTitle,
                    Subtitle = FormatCostClean(gateCost),
                    HotkeyText = GridKeyLabels[0],
                    Hotkey = GridKeys[0],
                    IsEnabled = finished && gatePrereq && gateAffordable,
                    IsActive = false,
                    CostColor = finished && gatePrereq && gateAffordable ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                    Icon = UiIconCatalog.GetBuilding(gateId),
                    CostBag = gateCost,
                    RequirementLine = !finished ? UiNames.ConvertToGateUnfinished
                        : !gatePrereq ? "• " + BuildingPlacementManager.PrereqReasonText(gateMissing, gateId)
                        : "• " + gateName,
                    RequirementUnmet = !finished || !gatePrereq,
                    TooltipDescription = UiNames.ConvertToGateDescription,
                    OnClick = () =>
                    {
                        if (building == null || building.IsDead || !building.IsConstructed) { Refresh(); return; }
                        bool prereqNow = !BuildingPlacementManager.GatePrereqMissingOnWall(PlayerState.Local, gateId, out string missNow, out _);
                        string missingText = prereqNow ? null : BuildingPlacementManager.PrereqReasonText(missNow, gateId);
                        if (!PassesLocalPreCheck(gateId, gateName, gateCost, prereqNow, missingText, true))
                        {
                            Refresh();
                            return;
                        }
                        // host-authoritative: the host re-checks owner, prereq/age and price, then swaps the wall for a gate site
                        CommandBus.Submit(new ConvertToGateCommand { Wall = EntityRegistry.IdOf(building) });
                        SelectionManager.Instance?.DeselectAll();
                    }
                };
            }

            // Garrison actions (Slot 8 / Z and Slot 9 / X)
            if (building.TryGetComponent<BuildingGarrison>(out var garrison) && garrison.Count > 0)
            {
                _slotData[8] = new ActionSlotData
                {
                    Title = "Tahliye Et",
                    Subtitle = $"{garrison.Count} Birim",
                    HotkeyText = "Z",
                    Hotkey = Key.Z,
                    IsEnabled = true,
                    IsActive = false,
                    CostColor = new Color(0.6f, 0.9f, 1f),
                    Icon = UiIconCatalog.GetFeature("stat_garrison"),
                    TooltipDescription = "Garnizondaki tüm birimleri binadan çıkarır.",
                    OnClick = () =>
                    {
                        CommandBus.Submit(new UngarrisonCommand { Building = EntityRegistry.IdOf(building), BackToWork = false });
                        Refresh();
                    }
                };

                if (garrison.HasWorkers)
                {
                    _slotData[9] = new ActionSlotData
                    {
                        Title = "İşe Geri Dön",
                        Subtitle = "İşçileri Yolla",
                        HotkeyText = "X",
                        Hotkey = Key.X,
                        IsEnabled = true,
                        IsActive = false,
                        CostColor = new Color(1f, 0.88f, 0.4f),
                        Icon = UiIconCatalog.GetUnit("worker"),
                        TooltipDescription = "Garnizondaki işçileri tahliye ederek sığınmadan önceki görevlerine (ağaç, taş, altın veya inşaat) otomatik geri gönderir.",
                        OnClick = () =>
                        {
                            CommandBus.Submit(new UngarrisonCommand { Building = EntityRegistry.IdOf(building), BackToWork = true });
                            Refresh();
                        }
                    };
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
                Icon = UiIconCatalog.GetFeature("cmd_demolish"),
                TooltipDescription = "Seçili binayı yıkarak alanı temizler.",
                OnClick = () =>
                {
                    CommandBus.Submit(new DemolishCommand { Building = EntityRegistry.IdOf(building) });
                    SelectionManager.Instance?.DeselectAll();
                }
            };
        }

        private void PopulateMarketSlots(Building building)
        {
            building.EnsureProductionQueue();
            var queue = building.GetComponent<ProductionQueue>();
            if (queue != null && (queue.ResearchableTechs == null || queue.ResearchableTechs.Count == 0))
            {
                queue.ConfigureTrainableUnits();
            }

            var player = PlayerState.Local;

            if (_activeMarketTab == 0)
            {
                // Tech Tab: 10 Market Technologies
                IReadOnlyList<string> techs = (queue != null && queue.ResearchableTechs != null && queue.ResearchableTechs.Count > 0)
                    ? queue.ResearchableTechs
                    : (GameDatabase.TryGetBuilding("market", out var bDef) && bDef.researches != null ? (IReadOnlyList<string>)bDef.researches : Array.Empty<string>());

                if (techs != null)
                {
                    Func<string, bool> checkResearched = id =>
                        (player != null && player.HasTech(id)) ||
                        (TechManager.Instance != null && TechManager.Instance.GetEffects(building.Owner).HasTech(id));

                    int slotIdx = 0;
                    foreach (string techId in techs)
                    {
                        if (slotIdx >= 10) break;
                        if (!ShouldDisplayTechInChain(techId, techs, checkResearched)) continue;
                        if (GameDatabase.TryGetTech(techId, out var tDef))
                        {
                            bool isResearched = checkResearched(techId);
                            bool isQueued = !isResearched && ProductionQueue.IsTechQueuedByPlayer(building.Owner, techId);
                            bool canResearch = !isQueued && queue != null && queue.CanResearch(techId, out string _);

                            string title = UiNames.TechName(tDef.id, tDef.name);
                            string costStr = isResearched ? "Tamamlandı" : (isQueued ? "Kuyrukta" : FormatCostClean(tDef.CostBag));
                            int capturedSlot = slotIdx;
                            bool techPrereq = isResearched || GameRules.TechPrereqMet(player, tDef);
                            bool tBlocked = !isResearched && !isQueued && !canResearch && (!techPrereq || (player != null && !player.CanAfford(tDef.CostBag)));

                            bool ageLocked = !isResearched && player != null && tDef.requires_age > player.Age;
                            bool prereqBlocked = !isResearched && !isQueued && !techPrereq;
                            string reqLine;
                            if (isResearched)
                            {
                                reqLine = "• Araştırma Tamamlandı";
                            }
                            else if (isQueued)
                            {
                                reqLine = "• Araştırılıyor...";
                            }
                            else if (ageLocked)
                            {
                                reqLine = $"• Gereksinim: Çağ {tDef.requires_age}";
                            }
                            else if (prereqBlocked)
                            {
                                var tmPre = TooltipText.ForTech(tDef, title, null, player);
                                string miss = TooltipText.MissingText(title, tmPre.Reqs);
                                reqLine = !string.IsNullOrEmpty(miss) ? "• " + miss : "• Önkoşul eksik";
                            }
                            else
                            {
                                reqLine = $"• Araştırma Süresi: {tDef.time}sn";
                            }

                            _slotData[slotIdx] = new ActionSlotData
                            {
                                PreCheckBlocked = tBlocked,
                                Title = title,
                                Subtitle = costStr,
                                HotkeyText = isResearched || isQueued ? "" : GridKeyLabels[capturedSlot],
                                Hotkey = isResearched || isQueued ? Key.None : GridKeys[capturedSlot],
                                IsEnabled = canResearch,
                                IsActive = false,
                                CostColor = isResearched ? new Color(0.4f, 1f, 0.4f) : (isQueued ? new Color(0.5f, 0.8f, 1f) : (canResearch ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f))),
                                Icon = UiIconCatalog.GetTech(tDef.id),
                                CostBag = isResearched || isQueued ? ResourceBag.Zero : tDef.CostBag,
                                RequirementLine = reqLine,
                                RequirementUnmet = ageLocked || prereqBlocked,
                                TooltipDescription = TurkishTechDescription(tDef),
                                OnClick = () =>
                                {
                                    if (!isResearched && !isQueued)
                                    {
                                        var tm = TooltipText.ForTech(tDef, title, null, PlayerState.Local);
                                        if (!PassesLocalPreCheck(tDef.id, title, tDef.CostBag, GameRules.TechPrereqMet(PlayerState.Local, tDef), TooltipText.MissingText(title, tm.Reqs), false))
                                        {
                                            Refresh();
                                            return;
                                        }
                                        CommandBus.Submit(new ResearchCommand { Building = EntityRegistry.IdOf(building), TechId = tDef.id });
                                        Refresh();
                                    }
                                }
                            };
                            slotIdx++;
                        }
                    }
                }
            }
            else
            {
                // Trade Tab: Buy & Sell Food, Wood, Stone for Gold (includes Guilds fee discount for local player)
                var market = MarketService.EnsureExists();
                var pState = PlayerState.Local;
                PlayerSlot localSlot = GameAuthority.LocalSlot;

                // Slot 0 (Q): Buy 100 Food
                int foodBuyPrice = market.GetBuyPriceForPlayer(localSlot, ResourceType.Food, 100);
                bool canAffordFoodBuy = pState != null && pState.Gold >= foodBuyPrice;
                _slotData[0] = CreateTradeSlot(building, ResourceType.Food, true, 100, foodBuyPrice, 0, canAffordFoodBuy);

                // Slot 1 (W): Sell 100 Food
                int foodSellPrice = market.GetSellPriceForPlayer(localSlot, ResourceType.Food, 100);
                bool canAffordFoodSell = pState != null && pState.Food >= 100;
                _slotData[1] = CreateTradeSlot(building, ResourceType.Food, false, 100, foodSellPrice, 1, canAffordFoodSell);

                // Slot 4 (A): Buy 100 Wood
                int woodBuyPrice = market.GetBuyPriceForPlayer(localSlot, ResourceType.Wood, 100);
                bool canAffordWoodBuy = pState != null && pState.Gold >= woodBuyPrice;
                _slotData[4] = CreateTradeSlot(building, ResourceType.Wood, true, 100, woodBuyPrice, 4, canAffordWoodBuy);

                // Slot 5 (S): Sell 100 Wood
                int woodSellPrice = market.GetSellPriceForPlayer(localSlot, ResourceType.Wood, 100);
                bool canAffordWoodSell = pState != null && pState.Wood >= 100;
                _slotData[5] = CreateTradeSlot(building, ResourceType.Wood, false, 100, woodSellPrice, 5, canAffordWoodSell);

                // Slot 8 (Z): Buy 100 Stone
                int stoneBuyPrice = market.GetBuyPriceForPlayer(localSlot, ResourceType.Stone, 100);
                bool canAffordStoneBuy = pState != null && pState.Gold >= stoneBuyPrice;
                _slotData[8] = CreateTradeSlot(building, ResourceType.Stone, true, 100, stoneBuyPrice, 8, canAffordStoneBuy);

                // Slot 9 (X): Sell 100 Stone
                int stoneSellPrice = market.GetSellPriceForPlayer(localSlot, ResourceType.Stone, 100);
                bool canAffordStoneSell = pState != null && pState.Stone >= 100;
                _slotData[9] = CreateTradeSlot(building, ResourceType.Stone, false, 100, stoneSellPrice, 9, canAffordStoneSell);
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
                Icon = UiIconCatalog.GetFeature("cmd_demolish"),
                TooltipDescription = "Seçili binayı yıkarak alanı temizler.",
                OnClick = () =>
                {
                    CommandBus.Submit(new DemolishCommand { Building = EntityRegistry.IdOf(building) });
                    SelectionManager.Instance?.DeselectAll();
                }
            };
        }

        private ActionSlotData CreateTradeSlot(Building building, ResourceType res, bool isBuy, int amount, int goldPrice, int slotIdx, bool canAfford)
        {
            string resName = res switch
            {
                ResourceType.Food => "Gıda",
                ResourceType.Wood => "Odun",
                ResourceType.Stone => "Taş",
                _ => res.ToString()
            };

            string title = isBuy ? $"{amount} {resName} Al" : $"{amount} {resName} Sat";
            string subtitle = isBuy ? $"{goldPrice} Altın" : $"+{goldPrice} Altın";
            ResourceBag costBag = isBuy
                ? new ResourceBag(0, 0, goldPrice, 0)
                : (res switch
                {
                    ResourceType.Food => new ResourceBag(0, amount, 0, 0),
                    ResourceType.Wood => new ResourceBag(amount, 0, 0, 0),
                    ResourceType.Stone => new ResourceBag(0, 0, 0, amount),
                    _ => ResourceBag.Zero
                });

            string reqLine = isBuy ? $"• +{amount} {resName} Kazanırsın" : $"• +{goldPrice} Altın Kazanırsın";
            string desc = isBuy
                ? $"Pazardan {goldPrice} Altın ödeyerek {amount} {resName} satın alırsın. Her alımda talep arttığı için fiyat yükselir."
                : $"Pazara {amount} {resName} satarak {goldPrice} Altın kazanırsın. Her satışta arz arttığı için fiyat düşer.";

            return new ActionSlotData
            {
                Title = title,
                Subtitle = subtitle,
                HotkeyText = GridKeyLabels[slotIdx],
                Hotkey = GridKeys[slotIdx],
                IsEnabled = canAfford,
                PreCheckBlocked = !canAfford,
                CostColor = canAfford ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.42f, 0.42f),
                Icon = UiIconCatalog.GetResource(res),
                CostBag = costBag,
                RequirementLine = reqLine,
                RequirementUnmet = !canAfford,
                TooltipDescription = desc,
                OnClick = () =>
                {
                    if (!canAfford)
                    {
                        Refresh();
                        return;
                    }
                    CommandBus.Submit(new MarketTradeCommand
                    {
                        Building = EntityRegistry.IdOf(building),
                        Resource = res,
                        IsBuy = isBuy,
                        Amount = amount
                    });
                    Refresh();
                }
            };
        }

        private void PopulateMilitarySlots()
        {
            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            if (selMgr == null) return;

            AddFormationSlot(0, MilitaryFormation.Line, "Çizgi", "form_line", "Birimleri standart yatay cephe hattında dizerek ateş gücünü maksimize eder.", Key.Q, "Q");
            AddFormationSlot(1, MilitaryFormation.Box, "Kutu", "form_box", "Zayıf birimleri merkezde koruyan sıkı kare savunma düzeni.", Key.W, "W");
            AddFormationSlot(2, MilitaryFormation.Circle, "Daire", "form_circle", "Her yönden gelen süvari baskınlarına karşı 360 derece dairesel koruma.", Key.E, "E");
            AddFormationSlot(3, MilitaryFormation.HollowSquare, "Boş Kare", "form_hollow", "İç kısmı boş bırakılmış geniş taktiksel kare dizilimi.", Key.R, "R");

            AddFormationSlot(4, MilitaryFormation.Flank, "Kanat", "form_flank", "Düşmanı iki kanattan kuşatmak için ayrık kol düzeni.", Key.A, "A");
            AddFormationSlot(5, MilitaryFormation.Staggered, "Dağınık", "form_staggered", "Alan hasarına ve yoğun ateşe karşı aralıklı dağınık düzen.", Key.S, "S");

            _slotData[6] = new ActionSlotData
            {
                Title = "Dur",
                Subtitle = "Emirleri İptal Et",
                HotkeyText = "D",
                Hotkey = Key.D,
                IsEnabled = true,
                IsActive = false,
                CostColor = new Color(1f, 0.45f, 0.45f),
                Icon = UiIconCatalog.GetFeature("cmd_stop"),
                TooltipDescription = "Seçili birimlerin mevcut hareket ve saldırı emirlerini anında durdurur.",
                OnClick = () =>
                {
                    selMgr.StopSelectedUnits();
                    Refresh();
                }
            };

            _slotData[7] = new ActionSlotData
            {
                Title = "Devriye",
                Subtitle = "Alanı Koru",
                HotkeyText = "F",
                Hotkey = Key.F,
                IsEnabled = true,
                IsActive = false,
                CostColor = new Color(0.45f, 0.85f, 1f),
                Icon = UiIconCatalog.GetFeature("cmd_patrol"),
                TooltipDescription = "Seçili noktalar arasında devriye gezerek görülen düşmanlara müdahale eder.",
                OnClick = () =>
                {
                }
            };

            AddStanceSlot(8, UnitStance.Aggressive, "Saldırgan", "Atak Modu", "stance_aggressive", "Görüş alanına giren tüm düşmanları otomatik olarak kovalar ve saldırır.", Key.Z, "Z");
            AddStanceSlot(9, UnitStance.Defensive, "Bölgeni Koru", "Savunma", "stance_defensive", "Yakındaki düşmanlara saldırır ancak konuşlandığı bölgeden fazla uzaklaşmaz.", Key.X, "X");
            AddStanceSlot(10, UnitStance.StandGround, "Yerini Koru", "Sabit Dur", "stance_stand_ground", "Olduğu noktadan kıpırdamadan yalnızca menziline giren hedeflere saldırır.", Key.C, "C");
            AddStanceSlot(11, UnitStance.Passive, "Pasif", "Saldırma", "stance_passive", "Saldırıya uğrasa bile kendiliğinden karşılık vermez; yalnızca verilen emri uygular.", Key.V, "V");
        }

        private void AddFormationSlot(int index, MilitaryFormation formation, string label, string iconKey, string desc, Key hotkey, string hotkeyLabel)
        {
            var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            bool isActive = selMgr != null && selMgr.CurrentFormation == formation;

            _slotData[index] = new ActionSlotData
            {
                Title = label,
                Subtitle = isActive ? "Aktif (Kapat)" : "Formasyon",
                HotkeyText = hotkeyLabel,
                Hotkey = hotkey,
                IsEnabled = true,
                IsActive = isActive,
                CostColor = isActive ? new Color(0.4f, 1f, 0.4f) : Color.white,
                Icon = (isActive ? UiIconCatalog.GetFeature(iconKey + "_active") : null) ?? UiIconCatalog.GetFeature(iconKey),
                TooltipDescription = desc + "\n(Aktif formasyona tekrar basıldığında Varsayılan AoE taktik düzenine dönülür.)",
                OnClick = () =>
                {
                    if (selMgr != null)
                    {
                        selMgr.ToggleFormation(formation);
                        Refresh();
                    }
                }
            };
        }

        private void AddStanceSlot(int index, UnitStance stance, string label, string modeDesc, string iconKey, string desc, Key hotkey, string hotkeyLabel)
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
                Icon = (isActive ? UiIconCatalog.GetFeature(iconKey + "_active") : null) ?? UiIconCatalog.GetFeature(iconKey),
                TooltipDescription = desc,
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

        private static void StyleCostText(TextMeshProUGUI cost)
        {
            cost.enableAutoSizing = true;
            cost.fontSizeMin = 7f;
            cost.fontSizeMax = 10.5f;
            cost.textWrappingMode = TextWrappingModes.NoWrap;
            cost.overflowMode = TextOverflowModes.Truncate;
            var rt = cost.rectTransform;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 1f);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 14f);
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
                EnsureSlotIconAndHover(i);
                var iconImg = _slotIcons[i];

                if (data == null)
                {
                    btn.interactable = false;
                    var badge = _hotkeyBadges[i];
                    if (badge != null) badge.SetActive(false);
                    if (bg != null)
                    {
                        bg.sprite = null;
                        bg.type = Image.Type.Simple;
                        bg.color = new Color(0.14f, 0.11f, 0.08f, 0.68f);
                    }
                    if (iconImg != null)
                    {
                        iconImg.sprite = null;
                        iconImg.gameObject.SetActive(false);
                    }
                    if (hotkey != null) hotkey.text = "";
                    if (title != null) title.text = "";
                    if (cost != null) cost.text = "";
                }
                else
                {
                    btn.interactable = data.IsEnabled;
                    bool hasIcon = data.Icon != null;

                    // Parent bg is the 2px outer border frame behind the icon
                    if (bg != null)
                    {
                        bg.sprite = null;
                        bg.type = Image.Type.Simple;
                        bg.color = data.IsActive
                            ? new Color(1f, 0.88f, 0.28f, 1f)
                            : (data.IsEnabled ? new Color(0.62f, 0.50f, 0.28f, 0.96f) : new Color(0.32f, 0.24f, 0.20f, 0.75f));
                    }

                    // Child SlotIcon renders ON TOP of bg in full vivid color!
                    if (iconImg != null)
                    {
                        iconImg.gameObject.SetActive(hasIcon);
                        iconImg.sprite = data.Icon;
                        iconImg.color = data.IsEnabled ? Color.white : new Color(0.45f, 0.40f, 0.40f, 0.92f);
                    }

                    var badge = _hotkeyBadges[i];
                    bool hasHotkey = !string.IsNullOrEmpty(data.HotkeyText);
                    if (badge != null) badge.SetActive(hasHotkey);

                    if (hotkey != null)
                    {
                        hotkey.text = hasHotkey ? $"[{data.HotkeyText}]" : "";
                        hotkey.fontSize = 12.5f;
                        hotkey.fontStyle = FontStyles.Bold;
                        // Bright High-Contrast Electric Cyan for unmistakable readability on dark badge
                        hotkey.color = new Color(0.24f, 0.92f, 1f, 1f);
                        hotkey.alignment = TextAlignmentOptions.Center;
                        var hrt = hotkey.rectTransform;
                        hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
                        hrt.anchoredPosition = new Vector2(2f, -2f);
                        hrt.sizeDelta = new Vector2(26f, 18f);
                    }

                    if (title != null)
                    {
                        title.text = data.Title;
                        title.color = hasIcon ? new Color(1f, 1f, 1f, 0.005f) : Color.white;
                    }

                    if (cost != null)
                    {
                        StyleCostText(cost);
                        cost.text = !string.IsNullOrEmpty(data.Subtitle) ? data.Subtitle.Replace(" | ", "  ") : "";
                        cost.color = hasIcon ? new Color(data.CostColor.r, data.CostColor.g, data.CostColor.b, 0.005f) : data.CostColor;
                    }
                }
            }
            UpdateTabHeaders();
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
            if (index >= 0 && index < 12 && _slotData[index] != null && _slotData[index].Clickable)
            {
                _slotData[index].OnClick?.Invoke();
            }
        }
    }

    public class ActionSlotHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private ActionGridUI _grid;
        private int _index;

        public void Bind(ActionGridUI grid, int index)
        {
            _grid = grid;
            _index = index;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_grid != null) _grid.OnSlotPointerEnter(_index);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_grid != null) _grid.OnSlotPointerExit(_index);
        }
    }
}
