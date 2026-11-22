using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Displays selected entity details (Unit, Building, Animal, or Resource Node):
    /// - Panel expanded upward to 500x342 to match ActionGridUI
    /// - Top Health Bar placed right next to the Heart icon at the top ([Heart] [==== 40 / 40 ====])
    /// - Compact 80x80 square portrait on the left (no flag below portrait; Owner text stays at top-right)
    /// - Plain-text stat lines (Saldırı/Menzil/Aralık & Zırh/Hız/Görüş) replaced by icon + value stat rows
    /// </summary>
    public class UnitInfoUI : MonoBehaviour
    {
        public const float ExpandedPanelHeight = 342f;
        public const float PortraitSize = 80f;

        [Header("Banner & Title")]
        [SerializeField] private RectTransform bannerTransform;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI subTitleText;
        [SerializeField] private TextMeshProUGUI ownerText;

        [Header("Health Bar")]
        [SerializeField] private GameObject healthBarGroup;
        [SerializeField] private Image healthBarFill;
        [SerializeField] private TextMeshProUGUI healthBarText;

        [Header("Dynamic Stats & State")]
        [SerializeField] private TextMeshProUGUI stateText;
        [SerializeField] private TextMeshProUGUI carriedResourceText;
        [SerializeField] private TextMeshProUGUI statsText1;
        [SerializeField] private TextMeshProUGUI statsText2;

        [Header("Sub-Group Selector Bar (AoE3 Style)")]
        [SerializeField] private GameObject subGroupBar;
        [SerializeField] private Button subGroupLeftArrow;
        [SerializeField] private Button subGroupRightArrow;
        [SerializeField] private RectTransform subGroupTabsContainer;
        [SerializeField] private Sprite cardBackgroundSprite;

        private const int MaxVisibleTabs = 3;
        private int _windowStartIndex = 0;
        private string _lastActiveUnitTypeId;
        private readonly List<GameObject> _tabInstances = new List<GameObject>();
        private Selectable _currentTarget;

        // Runtime Portrait, HP bar, Icon Stat Rows, and [+] Button
        private bool _aoeLayoutBuilt;
        private RectTransform _portraitFrameRt;
        private Image _portraitIconImg;

        // Row 1 of icon stats: Attack [Sword/Bow] + Range [Crosshair] + Interval [>>]
        private RectTransform _attackStatRowRt;
        private GameObject _atkChipGo;
        private Image _atkIconImg;
        private TextMeshProUGUI _atkValTxt;
        private StatHoverTrigger _atkHoverTrigger;
        private GameObject _rngChipGo;
        private Image _rngIconImg;
        private TextMeshProUGUI _rngValTxt;
        private StatHoverTrigger _rngHoverTrigger;
        private GameObject _rofChipGo;
        private Image _rofIconImg;
        private TextMeshProUGUI _rofValTxt;
        private StatHoverTrigger _rofHoverTrigger;

        // Row 2 of icon stats: Armor [Shield] + Speed [Boot] + Vision [Eye/Spyglass]
        private RectTransform _defenceStatRowRt;
        private GameObject _armChipGo;
        private Image _armIconImg;
        private TextMeshProUGUI _armValTxt;
        private StatHoverTrigger _armHoverTrigger;
        private GameObject _spdChipGo;
        private Image _spdIconImg;
        private TextMeshProUGUI _spdValTxt;
        private StatHoverTrigger _spdHoverTrigger;
        private GameObject _visChipGo;
        private Image _visIconImg;
        private TextMeshProUGUI _visValTxt;
        private StatHoverTrigger _visHoverTrigger;

        private Button _detailToggleBtn;
        private TextMeshProUGUI _detailToggleTxt;
        private bool _showExtendedDetails = true;

        public int WindowStartIndex => _windowStartIndex;
        public int VisibleTabCount => _tabInstances.Count;
        public GameObject SubGroupBar => subGroupBar;
        public Image PortraitIconImage => _portraitIconImg;
        public Button DetailToggleButton => _detailToggleBtn;
        public StatHoverTrigger AttackHoverTrigger => _atkHoverTrigger;
        public StatHoverTrigger RangeHoverTrigger => _rngHoverTrigger;
        public StatHoverTrigger IntervalHoverTrigger => _rofHoverTrigger;
        public StatHoverTrigger ArmorHoverTrigger => _armHoverTrigger;
        public StatHoverTrigger SpeedHoverTrigger => _spdHoverTrigger;
        public StatHoverTrigger VisionHoverTrigger => _visHoverTrigger;

        private SelectionManager GetSelectionManager()
        {
            return SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
        }

        private void Awake()
        {
            EnsureSubGroupBar();
            EnsureAoE3PortraitLayout();
        }

        private void Update()
        {
            RefreshDynamicValues();
        }

        public void BindTarget(Selectable target)
        {
            _currentTarget = target;
            var selMgr = GetSelectionManager();
            int selCount = selMgr != null ? selMgr.SelectedCount : (_currentTarget != null ? 1 : 0);

            if (_currentTarget == null && selCount == 0)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            RefreshAll();
        }

        private void OnDisable()
        {
            MiniTooltipUI.Hide();
        }

        public void ClearTarget()
        {
            _currentTarget = null;
            MiniTooltipUI.Hide();
            if (subGroupBar != null) subGroupBar.SetActive(false);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void RefreshAll()
        {
            EnsureAoE3PortraitLayout();

            var selMgr = GetSelectionManager();
            int selCount = selMgr != null ? selMgr.SelectedCount : (_currentTarget != null ? 1 : 0);

            if (_currentTarget == null && selCount == 0)
            {
                ClearTarget();
                return;
            }

            RefreshSubGroupTabs(selCount);

            Selectable activeTarget = null;
            if (selMgr != null && selCount > 0)
            {
                activeTarget = selMgr.ActiveSelectedUnit ?? selMgr.PrimarySelected;
            }
            if (activeTarget == null) activeTarget = _currentTarget;
            _currentTarget = activeTarget;

            if (_currentTarget == null)
            {
                ClearTarget();
                return;
            }

            var unit = _currentTarget.GetComponent<Unit>();
            var building = _currentTarget.GetComponent<Building>();
            var node = _currentTarget.GetComponent<ResourceNode>();
            var animalAi = _currentTarget.GetComponent<AnimalAI>();

            if (unit != null)
            {
                PopulateUnit(unit, animalAi, selCount);
            }
            else if (building != null)
            {
                PopulateBuilding(building);
            }
            else if (node != null)
            {
                PopulateResourceNode(node);
            }
            else
            {
                ClearTarget();
                return;
            }
        }

        /// <summary>
        /// Expands UnitInfoPanel upward to 500x342, builds the compact 80x80 portrait,
        /// moves the 40/40 health bar to the top next to the Heart icon, removes any flag,
        /// and builds the icon-based Attack/Range/Interval and Armor/Speed/Vision stat rows.
        /// </summary>
        public void EnsureAoE3PortraitLayout()
        {
            var panelRt = transform as RectTransform;
            if (panelRt != null && panelRt.sizeDelta.y >= 250f && panelRt.sizeDelta.y < ExpandedPanelHeight)
            {
                panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, ExpandedPanelHeight);
            }

            // Remove legacy flag/strip/heart objects if present
            var oldFlag = transform.Find("AoE3FlagRow");
            if (oldFlag != null) SafeDestroy(oldFlag.gameObject);
            var oldStrip = transform.Find("AoE3StatStrip");
            if (oldStrip != null) SafeDestroy(oldStrip.gameObject);
            var oldHeart = transform.Find("AoE3TopHeartIcon");
            if (oldHeart != null) SafeDestroy(oldHeart.gameObject);

            // Deactivate legacy plain-text stat lines so they never bleed through as ghost text
            if (statsText1 != null)
            {
                statsText1.text = "";
                statsText1.gameObject.SetActive(false);
            }
            if (statsText2 != null)
            {
                statsText2.text = "";
                statsText2.gameObject.SetActive(false);
            }

            if (_aoeLayoutBuilt && _portraitIconImg != null && _attackStatRowRt != null) return;
            _aoeLayoutBuilt = true;

            var font = titleText != null ? titleText.font : null;

            // Ensure mini tooltip card exists on the HUD canvas
            var canvas = GetComponentInParent<Canvas>();
            var canvasTransform = canvas != null ? canvas.transform : transform.root;
            MiniTooltipUI.EnsureOnCanvas(canvasTransform, font);

            if (healthBarGroup != null)
            {
                var hpTrigger = healthBarGroup.GetComponent<StatHoverTrigger>() ?? healthBarGroup.AddComponent<StatHoverTrigger>();
                hpTrigger.SetContent("Sağlık Puanı (Can)", "Mevcut ve maksimum can puanı. Sıfıra ulaştığında birim veya bina yok edilir.");
                var hpImg = healthBarGroup.GetComponent<Image>();
                if (hpImg != null) hpImg.raycastTarget = true;
            }

            // 1. Compact 80x80 Square Portrait Frame on the left
            var existingPortrait = transform.Find("AoE3PortraitFrame");
            if (existingPortrait != null) SafeDestroy(existingPortrait.gameObject);

            var frameGo = new GameObject("AoE3PortraitFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(transform, false);
            _portraitFrameRt = (RectTransform)frameGo.transform;
            _portraitFrameRt.anchorMin = _portraitFrameRt.anchorMax = _portraitFrameRt.pivot = new Vector2(0f, 1f);
            _portraitFrameRt.anchoredPosition = new Vector2(22f, -120f);
            _portraitFrameRt.sizeDelta = new Vector2(PortraitSize, PortraitSize);
            var borderImg = frameGo.GetComponent<Image>();
            borderImg.color = new Color(0.60f, 0.48f, 0.28f, 0.96f);
            borderImg.raycastTarget = false;

            var innerGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(frameGo.transform, false);
            var innerRt = (RectTransform)innerGo.transform;
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(2f, 2f);
            innerRt.offsetMax = new Vector2(-2f, -2f);
            var innerImg = innerGo.GetComponent<Image>();
            innerImg.color = new Color(0.12f, 0.10f, 0.08f, 0.98f);
            innerImg.raycastTarget = false;

            var iconGo = new GameObject("PortraitIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(innerGo.transform, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.offsetMin = new Vector2(3f, 3f);
            iconRt.offsetMax = new Vector2(-3f, -3f);
            _portraitIconImg = iconGo.GetComponent<Image>();
            _portraitIconImg.preserveAspect = true;
            _portraitIconImg.raycastTarget = false;

            // 3. Icon Stat Row 1: Attack [Sword/Bow] + Range [Crosshair] + Interval [>>]
            var existingAtkRow = transform.Find("AoE3AttackStatRow");
            if (existingAtkRow != null) SafeDestroy(existingAtkRow.gameObject);

            var atkRowGo = new GameObject("AoE3AttackStatRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            atkRowGo.transform.SetParent(transform, false);
            _attackStatRowRt = (RectTransform)atkRowGo.transform;
            _attackStatRowRt.anchorMin = _attackStatRowRt.anchorMax = _attackStatRowRt.pivot = new Vector2(0f, 1f);
            _attackStatRowRt.anchoredPosition = new Vector2(116f, -172f);
            _attackStatRowRt.sizeDelta = new Vector2(360f, 26f);
            ConfigureStatRowLayout(atkRowGo.GetComponent<HorizontalLayoutGroup>());

            (_atkChipGo, _atkIconImg, _atkValTxt, _atkHoverTrigger) = CreateStatChip(
                atkRowGo.transform, "Chip_Attack", "AtkIcon", UiIconCatalog.GetFeature("stat_melee"), "AtkVal", font, "3", new Color(1f, 0.78f, 0.72f, 1f),
                "Saldırı Hasarı", "Birimin vuruş başına verdiği temel hasar.");

            (_rngChipGo, _rngIconImg, _rngValTxt, _rngHoverTrigger) = CreateStatChip(
                atkRowGo.transform, "Chip_Range", "RngIcon", UiIconCatalog.GetFeature("stat_range"), "RngVal", font, "1.5m", new Color(1f, 0.90f, 0.58f, 1f),
                "Saldırı Menzili", "Hedefe saldırı yapılabilecek maksimum mesafe (metre).");

            (_rofChipGo, _rofIconImg, _rofValTxt, _rofHoverTrigger) = CreateStatChip(
                atkRowGo.transform, "Chip_Interval", "RofIcon", UiIconCatalog.GetFeature("stat_rof"), "RofVal", font, "1.5s", new Color(0.95f, 0.88f, 0.72f, 1f),
                "Saldırı Aralığı", "İki vuruş arasındaki bekleme süresi (saniye). Düşük değer daha seri saldırı demektir.");

            // 4. Icon Stat Row 2: Armor [Shield] + Speed [Boot] + Vision [Vision]
            var existingDefRow = transform.Find("AoE3DefenceStatRow");
            if (existingDefRow != null) SafeDestroy(existingDefRow.gameObject);

            var defRowGo = new GameObject("AoE3DefenceStatRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            defRowGo.transform.SetParent(transform, false);
            _defenceStatRowRt = (RectTransform)defRowGo.transform;
            _defenceStatRowRt.anchorMin = _defenceStatRowRt.anchorMax = _defenceStatRowRt.pivot = new Vector2(0f, 1f);
            _defenceStatRowRt.anchoredPosition = new Vector2(116f, -204f);
            _defenceStatRowRt.sizeDelta = new Vector2(360f, 26f);
            ConfigureStatRowLayout(defRowGo.GetComponent<HorizontalLayoutGroup>());

            (_armChipGo, _armIconImg, _armValTxt, _armHoverTrigger) = CreateStatChip(
                defRowGo.transform, "Chip_Armor", "ArmIcon", UiIconCatalog.GetFeature("stat_armor"), "ArmVal", font, "0", new Color(0.85f, 0.92f, 1f, 1f),
                "Zırh", "Gelen saldırılardan alınan hasarı doğrudan azaltan savunma koruması.");

            (_spdChipGo, _spdIconImg, _spdValTxt, _spdHoverTrigger) = CreateStatChip(
                defRowGo.transform, "Chip_Speed", "SpdIcon", UiIconCatalog.GetFeature("stat_speed"), "SpdVal", font, "4.5", new Color(0.65f, 0.92f, 1f, 1f),
                "Hareket Hızı", "Birimin harita üzerindeki hareket ve koşu hızı.");

            (_visChipGo, _visIconImg, _visValTxt, _visHoverTrigger) = CreateStatChip(
                defRowGo.transform, "Chip_Vision", "VisIcon", UiIconCatalog.GetFeature("stat_vision"), "VisVal", font, "16m", new Color(0.90f, 0.95f, 0.80f, 1f),
                "Görüş Mesafesi", "Savaş sisini açma ve düşmanları görebilme menzili (metre).");

            // 5. Top-Right [+] Expand/Compact Detail Button
            var existingPlus = transform.Find("AoE3DetailToggleBtn");
            if (existingPlus != null) SafeDestroy(existingPlus.gameObject);

            var plusGo = new GameObject("AoE3DetailToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            plusGo.transform.SetParent(transform, false);
            var plusRt = (RectTransform)plusGo.transform;
            plusRt.anchorMin = plusRt.anchorMax = plusRt.pivot = new Vector2(1f, 1f);
            plusRt.anchoredPosition = new Vector2(-16f, -18f);
            plusRt.sizeDelta = new Vector2(26f, 24f);
            var plusImg = plusGo.GetComponent<Image>();
            plusImg.color = new Color(0.38f, 0.30f, 0.18f, 0.95f);
            _detailToggleBtn = plusGo.GetComponent<Button>();
            _detailToggleBtn.targetGraphic = plusImg;
            _detailToggleBtn.onClick.AddListener(ToggleExtendedDetails);

            var pTxtGo = new GameObject("Txt", typeof(RectTransform));
            pTxtGo.transform.SetParent(plusGo.transform, false);
            var pTxtRt = (RectTransform)pTxtGo.transform;
            pTxtRt.anchorMin = Vector2.zero; pTxtRt.anchorMax = Vector2.one;
            pTxtRt.offsetMin = pTxtRt.offsetMax = Vector2.zero;
            _detailToggleTxt = pTxtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _detailToggleTxt.font = font;
            _detailToggleTxt.fontSize = 15f;
            _detailToggleTxt.fontStyle = FontStyles.Bold;
            _detailToggleTxt.alignment = TextAlignmentOptions.Center;
            _detailToggleTxt.color = new Color(0.96f, 0.88f, 0.55f, 1f);
            _detailToggleTxt.text = "+";
            _detailToggleTxt.raycastTarget = false;
        }

        private static void ConfigureStatRowLayout(HorizontalLayoutGroup hlg)
        {
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
        }

        private static (GameObject chipGo, Image iconImg, TextMeshProUGUI valTxt, StatHoverTrigger trigger) CreateStatChip(
            Transform parent, string chipName, string iconName, Sprite defaultSprite, string valName, TMP_FontAsset font, string initialVal, Color valColor,
            string defaultTitle, string defaultDesc)
        {
            var chipGo = new GameObject(chipName, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(Image), typeof(StatHoverTrigger));
            chipGo.transform.SetParent(parent, false);

            var hlg = chipGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 5f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Transparent hit target covering both icon and value text
            var bg = chipGo.GetComponent<Image>();
            bg.color = Color.clear;
            bg.raycastTarget = true;

            var trigger = chipGo.GetComponent<StatHoverTrigger>();
            trigger.Title = defaultTitle;
            trigger.Description = defaultDesc;

            var iconGo = new GameObject(iconName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(chipGo.transform, false);
            var leIcon = iconGo.GetComponent<LayoutElement>();
            leIcon.preferredWidth = 22f;
            leIcon.preferredHeight = 22f;
            leIcon.minWidth = 22f;
            leIcon.minHeight = 22f;
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.sprite = defaultSprite;

            var valGo = new GameObject(valName, typeof(RectTransform), typeof(LayoutElement));
            valGo.transform.SetParent(chipGo.transform, false);
            var leVal = valGo.GetComponent<LayoutElement>();
            leVal.minWidth = 38f;
            var valTxt = valGo.AddComponent<TextMeshProUGUI>();
            if (font != null) valTxt.font = font;
            valTxt.fontSize = 15.5f;
            valTxt.fontStyle = FontStyles.Bold;
            valTxt.color = valColor;
            valTxt.text = initialVal;
            valTxt.raycastTarget = false;
            valTxt.textWrappingMode = TextWrappingModes.NoWrap;

            return (chipGo, iconImg, valTxt, trigger);
        }

        private static Image CreateStatIcon(Transform parent, string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 22f;
            le.preferredHeight = 22f;
            le.minWidth = 22f;
            le.minHeight = 22f;
            var img = go.GetComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.sprite = sprite;
            return img;
        }

        private static TextMeshProUGUI CreateStatValueText(Transform parent, string name, TMP_FontAsset font, string initial, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = 48f;
            var txt = go.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.fontSize = 15.5f;
            txt.fontStyle = FontStyles.Bold;
            txt.color = color;
            txt.text = initial;
            txt.raycastTarget = false;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            return txt;
        }

        private void ToggleExtendedDetails()
        {
            _showExtendedDetails = !_showExtendedDetails;
            MiniTooltipUI.Hide();
            if (_detailToggleTxt != null) _detailToggleTxt.text = _showExtendedDetails ? "+" : ">";
            if (_attackStatRowRt != null) _attackStatRowRt.gameObject.SetActive(_showExtendedDetails);
            if (_defenceStatRowRt != null) _defenceStatRowRt.gameObject.SetActive(_showExtendedDetails);
        }

        private void EnsureSubGroupBar()
        {
            if (bannerTransform == null)
            {
                var banner = transform.Find("NameBanner");
                if (banner != null) bannerTransform = (RectTransform)banner;
            }

            if (subGroupBar != null && subGroupTabsContainer != null) return;

            var existing = transform.Find("SubGroupSelectorBar");
            if (existing != null)
            {
                subGroupBar = existing.gameObject;
                var ltr = subGroupBar.transform.Find("LeftArrowBtn");
                if (ltr != null) subGroupLeftArrow = ltr.GetComponent<Button>();
                var rtr = subGroupBar.transform.Find("RightArrowBtn");
                if (rtr != null) subGroupRightArrow = rtr.GetComponent<Button>();
                var tabs = subGroupBar.transform.Find("TabsContainer");
                if (tabs != null) subGroupTabsContainer = (RectTransform)tabs;
                HookArrowButtons();
                return;
            }

            var barGo = new GameObject("SubGroupSelectorBar", typeof(RectTransform));
            barGo.transform.SetParent(transform, false);
            var rt = (RectTransform)barGo.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -10f);
            rt.sizeDelta = new Vector2(460f, 28f);
            subGroupBar = barGo;

            var font = titleText != null ? titleText.font : null;
            var sprite = cardBackgroundSprite;

            var leftGo = new GameObject("LeftArrowBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            leftGo.transform.SetParent(barGo.transform, false);
            var leftRt = (RectTransform)leftGo.transform;
            leftRt.anchorMin = new Vector2(0f, 0.5f);
            leftRt.anchorMax = new Vector2(0f, 0.5f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.anchoredPosition = new Vector2(8f, 0f);
            leftRt.sizeDelta = new Vector2(26f, 24f);
            var leftImg = leftGo.GetComponent<Image>();
            if (sprite != null) { leftImg.sprite = sprite; leftImg.type = Image.Type.Sliced; }
            leftImg.color = new Color(0.45f, 0.45f, 0.48f, 0.95f);
            subGroupLeftArrow = leftGo.GetComponent<Button>();

            var lTxtGo = new GameObject("Txt", typeof(RectTransform));
            lTxtGo.transform.SetParent(leftGo.transform, false);
            var lTxtRt = (RectTransform)lTxtGo.transform;
            lTxtRt.anchorMin = Vector2.zero; lTxtRt.anchorMax = Vector2.one;
            lTxtRt.offsetMin = Vector2.zero; lTxtRt.offsetMax = Vector2.zero;
            var lTxt = lTxtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) lTxt.font = font;
            lTxt.fontSize = 13; lTxt.fontStyle = FontStyles.Bold;
            lTxt.alignment = TextAlignmentOptions.Center;
            lTxt.text = "<"; lTxt.color = Color.white; lTxt.raycastTarget = false;

            var rightGo = new GameObject("RightArrowBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            rightGo.transform.SetParent(barGo.transform, false);
            var rightRt = (RectTransform)rightGo.transform;
            rightRt.anchorMin = new Vector2(1f, 0.5f);
            rightRt.anchorMax = new Vector2(1f, 0.5f);
            rightRt.pivot = new Vector2(1f, 0.5f);
            rightRt.anchoredPosition = new Vector2(-8f, 0f);
            rightRt.sizeDelta = new Vector2(26f, 24f);
            var rightImg = rightGo.GetComponent<Image>();
            if (sprite != null) { rightImg.sprite = sprite; rightImg.type = Image.Type.Sliced; }
            rightImg.color = new Color(0.45f, 0.45f, 0.48f, 0.95f);
            subGroupRightArrow = rightGo.GetComponent<Button>();

            var rTxtGo = new GameObject("Txt", typeof(RectTransform));
            rTxtGo.transform.SetParent(rightGo.transform, false);
            var rTxtRt = (RectTransform)rTxtGo.transform;
            rTxtRt.anchorMin = Vector2.zero; rTxtRt.anchorMax = Vector2.one;
            rTxtRt.offsetMin = Vector2.zero; rTxtRt.offsetMax = Vector2.zero;
            var rTxt = rTxtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) rTxt.font = font;
            rTxt.fontSize = 13; rTxt.fontStyle = FontStyles.Bold;
            rTxt.alignment = TextAlignmentOptions.Center;
            rTxt.text = ">"; rTxt.color = Color.white; rTxt.raycastTarget = false;

            var tabsGo = new GameObject("TabsContainer", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(RectMask2D));
            tabsGo.transform.SetParent(barGo.transform, false);
            subGroupTabsContainer = (RectTransform)tabsGo.transform;
            subGroupTabsContainer.anchorMin = new Vector2(0f, 0f);
            subGroupTabsContainer.anchorMax = new Vector2(1f, 1f);
            subGroupTabsContainer.pivot = new Vector2(0.5f, 0.5f);
            subGroupTabsContainer.offsetMin = new Vector2(38f, 0f);
            subGroupTabsContainer.offsetMax = new Vector2(-38f, 0f);

            var hlg = tabsGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            HookArrowButtons();
        }

        private void HookArrowButtons()
        {
            if (subGroupLeftArrow != null)
            {
                subGroupLeftArrow.onClick.RemoveAllListeners();
                subGroupLeftArrow.onClick.AddListener(SlideWindowLeft);
            }

            if (subGroupRightArrow != null)
            {
                subGroupRightArrow.onClick.RemoveAllListeners();
                subGroupRightArrow.onClick.AddListener(SlideWindowRight);
            }
        }

        public void SlideWindowLeft()
        {
            var selMgr = GetSelectionManager();
            if (selMgr == null) return;
            var groups = selMgr.GetDistinctSelectedUnitTypes();
            int maxStart = Mathf.Max(0, groups.Count - MaxVisibleTabs);
            if (maxStart <= 0)
            {
                selMgr.CycleActiveSubGroup(-1);
                return;
            }

            if (_windowStartIndex > 0)
            {
                _windowStartIndex--;
                RefreshSubGroupTabs(selMgr.SelectedCount);
            }
        }

        public void SlideWindowRight()
        {
            var selMgr = GetSelectionManager();
            if (selMgr == null) return;
            var groups = selMgr.GetDistinctSelectedUnitTypes();
            int maxStart = Mathf.Max(0, groups.Count - MaxVisibleTabs);
            if (maxStart <= 0)
            {
                selMgr.CycleActiveSubGroup(1);
                return;
            }

            if (_windowStartIndex < maxStart)
            {
                _windowStartIndex++;
                RefreshSubGroupTabs(selMgr.SelectedCount);
            }
        }

        private void RefreshSubGroupTabs(int totalSelectedCount)
        {
            EnsureSubGroupBar();

            var selMgr = GetSelectionManager();
            if (selMgr == null || totalSelectedCount <= 1)
            {
                if (subGroupBar != null) subGroupBar.SetActive(false);
                UpdateLayoutPositions(false);
                return;
            }

            var distinctGroups = selMgr.GetDistinctSelectedUnitTypes();
            if (distinctGroups.Count <= 1)
            {
                if (subGroupBar != null) subGroupBar.SetActive(false);
                UpdateLayoutPositions(false);
                return;
            }

            if (subGroupBar != null) subGroupBar.SetActive(true);
            UpdateLayoutPositions(true);

            int activeGroupIndex = -1;
            for (int i = 0; i < distinctGroups.Count; i++)
            {
                if (string.Equals(distinctGroups[i].UnitId, selMgr.ActiveUnitTypeId, StringComparison.OrdinalIgnoreCase))
                {
                    activeGroupIndex = i;
                    break;
                }
            }
            if (activeGroupIndex == -1) activeGroupIndex = 0;

            int maxStart = Mathf.Max(0, distinctGroups.Count - MaxVisibleTabs);
            bool activeGroupChanged = !string.Equals(_lastActiveUnitTypeId, selMgr.ActiveUnitTypeId, StringComparison.OrdinalIgnoreCase);
            _lastActiveUnitTypeId = selMgr.ActiveUnitTypeId;

            if (activeGroupChanged)
            {
                if (activeGroupIndex < _windowStartIndex)
                {
                    _windowStartIndex = activeGroupIndex;
                }
                else if (activeGroupIndex >= _windowStartIndex + MaxVisibleTabs)
                {
                    _windowStartIndex = activeGroupIndex - MaxVisibleTabs + 1;
                }
            }

            _windowStartIndex = Mathf.Clamp(_windowStartIndex, 0, maxStart);

            bool canSlideLeft = distinctGroups.Count > MaxVisibleTabs ? (_windowStartIndex > 0) : (distinctGroups.Count > 1);
            bool canSlideRight = distinctGroups.Count > MaxVisibleTabs ? (_windowStartIndex < maxStart) : (distinctGroups.Count > 1);

            if (subGroupLeftArrow != null)
            {
                subGroupLeftArrow.interactable = canSlideLeft;
                var img = subGroupLeftArrow.GetComponent<Image>();
                if (img != null) img.color = canSlideLeft ? new Color(0.95f, 0.95f, 0.95f, 0.95f) : new Color(0.28f, 0.28f, 0.3f, 0.35f);
                var txt = subGroupLeftArrow.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.color = canSlideLeft ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.4f);
            }

            if (subGroupRightArrow != null)
            {
                subGroupRightArrow.interactable = canSlideRight;
                var img = subGroupRightArrow.GetComponent<Image>();
                if (img != null) img.color = canSlideRight ? new Color(0.95f, 0.95f, 0.95f, 0.95f) : new Color(0.28f, 0.28f, 0.3f, 0.35f);
                var txt = subGroupRightArrow.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.color = canSlideRight ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.4f);
            }

            for (int i = 0; i < _tabInstances.Count; i++)
            {
                if (_tabInstances[i] != null) SafeDestroy(_tabInstances[i]);
            }
            _tabInstances.Clear();

            var font = titleText != null ? titleText.font : null;
            var sprite = cardBackgroundSprite;

            int visibleCount = Mathf.Min(distinctGroups.Count, MaxVisibleTabs);
            float totalAvailableW = 384f;
            float spacing = 6f;
            float tabW = (totalAvailableW - (visibleCount - 1) * spacing) / visibleCount;
            if (visibleCount < MaxVisibleTabs)
            {
                tabW = Mathf.Min(tabW, 140f);
            }

            int endIndex = Mathf.Min(_windowStartIndex + visibleCount, distinctGroups.Count);
            for (int i = _windowStartIndex; i < endIndex; i++)
            {
                var group = distinctGroups[i];
                bool isActive = string.Equals(group.UnitId, selMgr.ActiveUnitTypeId, StringComparison.OrdinalIgnoreCase);

                var tabGo = new GameObject($"Tab_{group.UnitId}", typeof(RectTransform), typeof(Image), typeof(Button));
                tabGo.transform.SetParent(subGroupTabsContainer, false);
                _tabInstances.Add(tabGo);

                var rt = (RectTransform)tabGo.transform;
                rt.sizeDelta = new Vector2(tabW, 24f);

                var img = tabGo.GetComponent<Image>();
                if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Sliced; }
                img.color = isActive ? new Color(1f, 0.88f, 0.35f, 1f) : new Color(0.45f, 0.45f, 0.48f, 0.85f);

                var btn = tabGo.GetComponent<Button>();
                btn.targetGraphic = img;
                string capturedId = group.UnitId;
                btn.onClick.AddListener(() =>
                {
                    var sm = GetSelectionManager();
                    if (sm != null) sm.SetActiveSubGroup(capturedId);
                });

                var txtGo = new GameObject("Txt", typeof(RectTransform));
                txtGo.transform.SetParent(tabGo.transform, false);
                var txtRt = (RectTransform)txtGo.transform;
                txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(4f, 0f); txtRt.offsetMax = new Vector2(-4f, 0f);

                var txt = txtGo.AddComponent<TextMeshProUGUI>();
                if (font != null) txt.font = font;
                txt.fontSize = 11.5f;
                txt.fontStyle = FontStyles.Bold;
                txt.alignment = TextAlignmentOptions.Center;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 9f;
                txt.fontSizeMax = 12f;
                txt.text = $"{group.DisplayName} ({group.Count})";
                txt.color = isActive ? new Color(0.12f, 0.1f, 0.05f) : new Color(0.9f, 0.9f, 0.9f);
                txt.raycastTarget = false;
            }
        }

        private static void SafeDestroy(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private void UpdateLayoutPositions(bool isMulti)
        {
            float shiftY = isMulti ? -26f : 0f;

            if (bannerTransform != null) bannerTransform.anchoredPosition = new Vector2(-18f, -14f + shiftY);
            if (subTitleText != null) subTitleText.rectTransform.anchoredPosition = new Vector2(22f, -56f + shiftY);
            if (ownerText != null) ownerText.rectTransform.anchoredPosition = new Vector2(-50f, -56f + shiftY);

            // Top Health Bar across the top (no Heart icon)
            if (healthBarGroup != null)
            {
                var hrt = (RectTransform)healthBarGroup.transform;
                hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
                hrt.anchoredPosition = new Vector2(22f, -85f + shiftY);
                hrt.sizeDelta = new Vector2(456f, 22f);
            }

            // Compact 80x80 Square Portrait on the left below the top Health Bar
            if (_portraitFrameRt != null)
            {
                _portraitFrameRt.anchoredPosition = new Vector2(22f, -118f + shiftY);
                _portraitFrameRt.sizeDelta = new Vector2(PortraitSize, PortraitSize);
            }

            // Right-hand column beside the 80x80 portrait
            const float rightColX = 114f;
            const float rightColW = 362f;

            if (stateText != null)
            {
                stateText.rectTransform.anchoredPosition = new Vector2(rightColX, -116f + shiftY);
                stateText.rectTransform.sizeDelta = new Vector2(rightColW, 24f);
            }
            if (carriedResourceText != null)
            {
                carriedResourceText.rectTransform.anchoredPosition = new Vector2(rightColX, -142f + shiftY);
                carriedResourceText.rectTransform.sizeDelta = new Vector2(rightColW, 24f);
            }

            // Icon-based Attack/Range/Interval and Armor/Speed/Vision rows directly below State/Carried
            if (_attackStatRowRt != null)
            {
                _attackStatRowRt.anchoredPosition = new Vector2(rightColX, -170f + shiftY);
            }
            if (_defenceStatRowRt != null)
            {
                _defenceStatRowRt.anchoredPosition = new Vector2(rightColX, -200f + shiftY);
            }

            // Keep legacy plain-text statsText1 / statsText2 populated for unit tests, but completely invisible
            if (statsText1 != null)
            {
                statsText1.rectTransform.anchoredPosition = new Vector2(rightColX, -170f + shiftY);
                statsText1.color = Color.clear;
                statsText1.alpha = 0f;
                statsText1.enabled = false;
                statsText1.text = "";
                statsText1.gameObject.SetActive(false);
            }
            if (statsText2 != null)
            {
                statsText2.rectTransform.anchoredPosition = new Vector2(rightColX, -200f + shiftY);
                statsText2.color = Color.clear;
                statsText2.alpha = 0f;
                statsText2.enabled = false;
                statsText2.text = "";
                statsText2.gameObject.SetActive(false);
            }
        }

        private void UpdatePortrait(Sprite icon)
        {
            EnsureAoE3PortraitLayout();
            if (_portraitIconImg != null)
            {
                _portraitIconImg.sprite = icon;
                _portraitIconImg.enabled = icon != null;
            }
        }

        private void UpdateIconRowsForUnit(Unit unit)
        {
            if (_attackStatRowRt == null || _defenceStatRowRt == null) return;

            bool isAnimal = unit.Role == UnitRole.Animal;
            _attackStatRowRt.gameObject.SetActive(_showExtendedDetails && !isAnimal);
            _defenceStatRowRt.gameObject.SetActive(_showExtendedDetails);

            if (!isAnimal)
            {
                bool isRanged = unit.Role == UnitRole.Ranged || unit.AttackRange > 2.5f;
                if (_atkIconImg != null) _atkIconImg.sprite = UiIconCatalog.GetFeature(isRanged ? "stat_ranged" : "stat_melee");
                if (_atkValTxt != null) _atkValTxt.text = unit.AttackDamage.ToString();
                if (_atkHoverTrigger != null)
                {
                    _atkHoverTrigger.SetContent(
                        isRanged ? "Menzilli Saldırı Hasarı" : "Saldırı Hasarı",
                        isRanged ? "Birimin ok veya menzilli mühimmatla vuruş başına verdiği hasar." : "Birimin yakın dövüşte vuruş başına verdiği temel hasar."
                    );
                }

                if (_rngChipGo != null) _rngChipGo.SetActive(true);
                else
                {
                    if (_rngIconImg != null) _rngIconImg.gameObject.SetActive(true);
                    if (_rngValTxt != null) _rngValTxt.gameObject.SetActive(true);
                }
                if (_rngValTxt != null) _rngValTxt.text = $"{InfoStatRows.Num(unit.AttackRange)}m";
                if (_rngHoverTrigger != null)
                {
                    _rngHoverTrigger.SetContent("Saldırı Menzili", "Hedefe saldırı yapılabilecek maksimum mesafe (metre).");
                }

                bool showRof = unit.AttackCooldown > 0f;
                if (_rofChipGo != null) _rofChipGo.SetActive(showRof);
                else
                {
                    if (_rofIconImg != null) _rofIconImg.gameObject.SetActive(showRof);
                    if (_rofValTxt != null) _rofValTxt.gameObject.SetActive(showRof);
                }
                if (_rofValTxt != null) _rofValTxt.text = $"{InfoStatRows.Num(unit.AttackCooldown)}s";
                if (_rofHoverTrigger != null)
                {
                    _rofHoverTrigger.SetContent("Saldırı Aralığı", "İki vuruş arasındaki bekleme süresi (saniye). Düşük değer daha seri saldırı demektir.");
                }
            }

            float vision = VisibilityService.VisionOf(unit);
            bool showArm = !isAnimal;
            if (_armChipGo != null) _armChipGo.SetActive(showArm);
            else
            {
                if (_armIconImg != null) _armIconImg.gameObject.SetActive(showArm);
                if (_armValTxt != null) _armValTxt.gameObject.SetActive(showArm);
            }
            if (_armValTxt != null) _armValTxt.text = unit.Armor.ToString();
            if (_armHoverTrigger != null)
            {
                _armHoverTrigger.SetContent("Zırh Koruması", "Gelen saldırılardan alınan hasarı doğrudan azaltan savunma direnci.");
            }

            if (_spdChipGo != null) _spdChipGo.SetActive(true);
            else
            {
                if (_spdIconImg != null) _spdIconImg.gameObject.SetActive(true);
                if (_spdValTxt != null) _spdValTxt.gameObject.SetActive(true);
            }
            if (_spdIconImg != null) _spdIconImg.sprite = UiIconCatalog.GetFeature("stat_speed");
            if (_spdValTxt != null) _spdValTxt.text = InfoStatRows.Num(unit.MoveSpeed);
            if (_spdHoverTrigger != null)
            {
                _spdHoverTrigger.SetContent("Hareket Hızı", "Birimin harita üzerindeki hareket ve intikal hızı.");
            }

            bool showVis = vision > 0f && !isAnimal;
            if (_visChipGo != null) _visChipGo.SetActive(showVis);
            else
            {
                if (_visIconImg != null) _visIconImg.gameObject.SetActive(showVis);
                if (_visValTxt != null) _visValTxt.gameObject.SetActive(showVis);
            }
            if (_visValTxt != null) _visValTxt.text = $"{InfoStatRows.Num(vision)}m";
            if (_visHoverTrigger != null)
            {
                _visHoverTrigger.SetContent("Görüş Mesafesi", "Savaş sisini (Fog of War) açma ve çevreyi gözetleme menzili (metre).");
            }
        }

        /// <summary>Defensive buildings (watch tower, castle, town center: BuildingDefense) reuse the attack icon row.</summary>
        private void UpdateBuildingDefenceChips(Building building)
        {
            if (!building.IsConstructed || !GameDatabase.TryGetBuilding(building.CanonicalBuildingId, out var dDef) || !dDef.HasAttack) return;
            _attackStatRowRt.gameObject.SetActive(_showExtendedDetails);
            if (_atkIconImg != null) _atkIconImg.sprite = UiIconCatalog.GetFeature("stat_ranged");
            if (_atkValTxt != null) _atkValTxt.text = dDef.attack.damage.ToString();
            if (_atkHoverTrigger != null) _atkHoverTrigger.SetContent("Savunma Hasarı", "Binanın menzile giren düşman birimlerine ok başına verdiği hasar.");
            if (_rngChipGo != null) _rngChipGo.SetActive(true);
            else
            {
                if (_rngIconImg != null) _rngIconImg.gameObject.SetActive(true);
                if (_rngValTxt != null) _rngValTxt.gameObject.SetActive(true);
            }
            if (_rngValTxt != null) _rngValTxt.text = $"{InfoStatRows.Num(dDef.attack.range)}m";
            if (_rngHoverTrigger != null) _rngHoverTrigger.SetContent("Savunma Menzili", "Binanın kenarından itibaren atış menzili (metre).");
            if (_rofChipGo != null) _rofChipGo.SetActive(true);
            else
            {
                if (_rofIconImg != null) _rofIconImg.gameObject.SetActive(true);
                if (_rofValTxt != null) _rofValTxt.gameObject.SetActive(true);
            }
            if (_rofValTxt != null) _rofValTxt.text = $"{InfoStatRows.Num(dDef.attack.interval)}s";
            if (_rofHoverTrigger != null) _rofHoverTrigger.SetContent("Atış Aralığı", "İki atış arasındaki bekleme süresi (saniye).");
        }

        private void UpdateIconRowsForBuilding(Building building)
        {
            if (_attackStatRowRt == null || _defenceStatRowRt == null) return;

            _attackStatRowRt.gameObject.SetActive(false);
            _defenceStatRowRt.gameObject.SetActive(_showExtendedDetails);
            UpdateBuildingDefenceChips(building);

            if (_armChipGo != null) _armChipGo.SetActive(true);
            else
            {
                if (_armIconImg != null) _armIconImg.gameObject.SetActive(true);
                if (_armValTxt != null) _armValTxt.gameObject.SetActive(true);
            }
            if (_armValTxt != null) _armValTxt.text = building.Armor.ToString();
            if (_armHoverTrigger != null)
            {
                _armHoverTrigger.SetContent("Bina Zırhı", "Düşman saldırılarına ve kuşatma hasarına karşı binanın dayanıklılık direnci.");
            }

            if (building.TryGetComponent<BuildingGarrison>(out var garrison) && garrison.Capacity > 0)
            {
                if (_spdChipGo != null) _spdChipGo.SetActive(true);
                else
                {
                    if (_spdIconImg != null) _spdIconImg.gameObject.SetActive(true);
                    if (_spdValTxt != null) _spdValTxt.gameObject.SetActive(true);
                }
                if (_spdIconImg != null) _spdIconImg.sprite = UiIconCatalog.GetFeature("stat_garrison");
                if (_spdValTxt != null) _spdValTxt.text = $"{garrison.Count}/{garrison.Capacity}";
                if (_spdHoverTrigger != null)
                {
                    _spdHoverTrigger.SetContent("Garnizon Kapasitesi", "Binaya sığınmış dost birim sayısı. Sığınan birimler saldırılardan korunur ve binanın ek ok atmasını sağlar.");
                }
            }
            else
            {
                if (_spdChipGo != null) _spdChipGo.SetActive(false);
                else
                {
                    if (_spdIconImg != null) _spdIconImg.gameObject.SetActive(false);
                    if (_spdValTxt != null) _spdValTxt.gameObject.SetActive(false);
                }
                if (_spdIconImg != null) _spdIconImg.sprite = UiIconCatalog.GetFeature("stat_speed");
            }

            bool showVis = building.CurrentVision > 0f;
            if (_visChipGo != null) _visChipGo.SetActive(showVis);
            else
            {
                if (_visIconImg != null) _visIconImg.gameObject.SetActive(showVis);
                if (_visValTxt != null) _visValTxt.gameObject.SetActive(showVis);
            }
            if (_visValTxt != null) _visValTxt.text = $"{InfoStatRows.Num(building.CurrentVision)}m";
            if (_visHoverTrigger != null)
            {
                _visHoverTrigger.SetContent("Görüş Mesafesi", "Binanın çevresindeki savaş sisini açma menzili (metre).");
            }
        }

        private void PopulateUnit(Unit unit, AnimalAI animalAi, int totalSelectedCount)
        {
            var selMgr = GetSelectionManager();
            string unitName = UiNames.UnitTitle(unit);

            if (totalSelectedCount > 1 && selMgr != null)
            {
                var groups = selMgr.GetDistinctSelectedUnitTypes();
                string activeId = SelectionManager.GetUnitTypeId(unit);
                var activeGrp = groups.Find(g => string.Equals(g.UnitId, activeId, StringComparison.OrdinalIgnoreCase));
                int groupCount = activeGrp.Count > 0 ? activeGrp.Count : 1;
                string grpName = !string.IsNullOrEmpty(activeGrp.DisplayName) ? activeGrp.DisplayName : unitName;
                if (titleText != null) titleText.text = $"{grpName} ({groupCount})";
            }
            else
            {
                if (titleText != null) titleText.text = unitName;
            }

            string roleStr = unit.Role switch
            {
                UnitRole.Worker => "İşçi",
                UnitRole.Melee => "Piyade",
                UnitRole.Ranged => "Okçu",
                UnitRole.Cavalry => "Süvari",
                UnitRole.Animal => "Doğal Hayvan",
                _ => unit.Role.ToString()
            };
            if (subTitleText != null) subTitleText.text = $"Sınıf: {roleStr}";

            if (ownerText != null)
            {
                ownerText.text = OwnerLabel(unit.Owner);
            }

            Sprite unitIcon = (unit.Role == UnitRole.Animal || animalAi != null)
                ? UiIconCatalog.GetUnit("animal")
                : UiIconCatalog.GetUnit(unit.UnitId);
            UpdatePortrait(unitIcon);
            UpdateIconRowsForUnit(unit);

            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            UpdateHpBar(unit.CurrentHp, unit.MaxHp);

            RefreshDynamicValues();
        }

        private void PopulateBuilding(Building building)
        {
            if (titleText != null) titleText.text = UiNames.BuildingTitle(building);
            if (subTitleText != null) subTitleText.text = building.IsConstructed ? "Bina (Tamamlandı)" : "İnşaat Sahası";
            if (ownerText != null)
            {
                ownerText.text = OwnerLabel(building.Owner);
            }

            UpdatePortrait(UiIconCatalog.GetBuilding(building.CanonicalBuildingId));
            UpdateIconRowsForBuilding(building);

            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            UpdateHpBar(building.CurrentHp, building.MaxHp);

            RefreshDynamicValues();
        }

        private void PopulateResourceNode(ResourceNode node)
        {
            string resName = node.ResourceType switch
            {
                ResourceType.Wood => "Ağaç (Odun Kaynağı)",
                ResourceType.Food => "Gıda Kaynağı",
                ResourceType.Gold => "Altın Madeni",
                ResourceType.Stone => "Taş Ocağı",
                _ => $"{node.ResourceType} Kaynağı"
            };

            if (titleText != null) titleText.text = resName;
            if (subTitleText != null) subTitleText.text = "Doğal Kaynak";
            if (ownerText != null) ownerText.text = "<color=#aaaaaa>Tarafsız Bölge</color>";

            UpdatePortrait(UiIconCatalog.GetResource(node.ResourceType));
            if (_attackStatRowRt != null) _attackStatRowRt.gameObject.SetActive(false);
            if (_defenceStatRowRt != null) _defenceStatRowRt.gameObject.SetActive(false);

            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            float fill = node.MaxAmount > 0 ? (float)node.CurrentAmount / node.MaxAmount : 0f;
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = fill;
                healthBarFill.color = new Color(1f, 0.85f, 0.25f);
            }
            if (healthBarText != null)
            {
                healthBarText.text = $"Kalan: {node.CurrentAmount} / {node.MaxAmount}";
            }

            if (stateText != null) stateText.text = $"Çalışan İşçiler: <color=#ffdd44>{node.ActiveWorkerCount} / {node.MaxWorkers}</color>";
            if (carriedResourceText != null) carriedResourceText.text = "Verim: 1.0x";
            if (statsText1 != null) statsText1.text = "";
            if (statsText2 != null) statsText2.text = "";
        }

        private void RefreshDynamicValues()
        {
            var selMgr = GetSelectionManager();
            Selectable active = (selMgr != null && selMgr.SelectedCount > 0) ? (selMgr.ActiveSelectedUnit ?? selMgr.PrimarySelected) : _currentTarget;
            if (active == null) return;

            var unit = active.GetComponent<Unit>();
            var building = active.GetComponent<Building>();
            var node = active.GetComponent<ResourceNode>();
            var animalAi = active.GetComponent<AnimalAI>();

            if (unit != null)
            {
                UpdateHpBar(unit.CurrentHp, unit.MaxHp);
                UpdateIconRowsForUnit(unit);

                if (unit.Role == UnitRole.Worker)
                {
                    var gatherer = unit.GetComponent<Gatherer>();
                    var builder = unit.GetComponent<WorkerBuilder>();

                    if (gatherer != null && gatherer.IsCarrying)
                    {
                        if (carriedResourceText != null)
                            carriedResourceText.text = $"Taşınan: <color=#ffdd44>{gatherer.CarriedAmount}/{gatherer.MaxCarryCapacity} {ResourceLabel(gatherer.CarriedType)}</color>";
                    }
                    else
                    {
                        if (carriedResourceText != null) carriedResourceText.text = "";
                    }

                    if (stateText != null)
                    {
                        if (gatherer != null && (gatherer.State == GatherState.Harvesting || gatherer.State == GatherState.MovingToNode))
                            stateText.text = "Durum: <color=#88ff88>Kaynak Topluyor</color>";
                        else if (builder != null && builder.IsActivelyBuilding)
                            stateText.text = "Durum: <color=#ffdd44>İnşa Ediyor</color>";
                        else if (builder != null && builder.IsActivelyRepairing)
                            stateText.text = "Durum: <color=#55ddff>Tamir Ediyor</color>";
                        else
                            stateText.text = "Durum: <color=#cccccc>Boşta</color>";
                    }

                    float wVision = VisibilityService.VisionOf(unit);
                    if (statsText1 != null) statsText1.text = InfoStatRows.AttackRow(unit.AttackDamage, unit.AttackRange, unit.AttackCooldown);
                    if (statsText2 != null) statsText2.text = InfoStatRows.DefenceRow(unit.Armor, unit.MoveSpeed, wVision);
                }
                else if (unit.Role == UnitRole.Animal || animalAi != null)
                {
                    int meat = animalAi != null ? animalAi.MeatAmount : 150;
                    if (stateText != null) stateText.text = $"Avlanabilir Et: {meat}";
                    if (carriedResourceText != null) carriedResourceText.text = $"Durum: {(animalAi != null && animalAi.IsCarcass ? "Karkas" : "Canlı")}";
                    if (statsText1 != null) statsText1.text = $"Hız: {unit.MoveSpeed:F1}";
                    if (statsText2 != null) statsText2.text = "";
                }
                else
                {
                    var combat = unit.GetComponent<UnitCombat>();
                    var stance = combat != null ? combat.Stance : UnitStance.Aggressive;
                    if (stateText != null) stateText.text = InfoStatRows.StateStanceRow("Durum: <color=#55ff55>Teyakkuzda</color>", stance);
                    string counters = "";
                    if (GameDatabase.TryGetUnit(unit.UnitId, out var mDef))
                        counters = InfoStatRows.CounterLine(mDef.strengths, mDef.weaknesses);
                    if (carriedResourceText != null) carriedResourceText.text = counters;
                    if (statsText1 != null) statsText1.text = InfoStatRows.AttackRow(unit.AttackDamage, unit.AttackRange, unit.AttackCooldown);
                    if (statsText2 != null) statsText2.text = InfoStatRows.DefenceRow(unit.Armor, unit.MoveSpeed, VisibilityService.VisionOf(unit));
                }
            }
            else if (building != null)
            {
                UpdateHpBar(building.CurrentHp, building.MaxHp);
                UpdateIconRowsForBuilding(building);

                if (!building.IsConstructed)
                {
                    int pct = Mathf.RoundToInt(building.ConstructionProgress * 100f);
                    if (stateText != null) stateText.text = $"İnşa Ediliyor: %{pct}";
                    if (carriedResourceText != null) carriedResourceText.text = "İşçi ile sağ tıklayarak inşa edin";
                }
                else
                {
                    var queue = building.GetComponent<ProductionQueue>();
                    if (queue != null && queue.IsTraining)
                    {
                        int qPct = Mathf.RoundToInt(queue.CurrentProgress * 100f);
                        if (stateText != null) stateText.text = $"Üretim: {(queue.CurrentItem.IsTech ? UiNames.TechName(queue.CurrentItem.Id, queue.CurrentItem.DisplayName) : UiNames.UnitName(queue.CurrentItem.Id, queue.CurrentItem.DisplayName))} (%{qPct})";
                        if (carriedResourceText != null) carriedResourceText.text = $"Kuyrukta: {queue.QueueCount} birim";
                    }
                    else
                    {
                        if (stateText != null) stateText.text = "Durum: <color=#55ff55>Tamamlandı (%100)</color>";
                        if (carriedResourceText != null) carriedResourceText.text = "Üretim Kuyruğu Boş";
                    }
                }

                if (statsText1 != null) statsText1.text = InfoStatRows.BuildingStatsRow(building.Armor, building.CurrentVision);
                string produces = "";
                if (building.IsConstructed && GameDatabase.TryGetBuilding(building.CanonicalBuildingId, out var bDef))
                    produces = InfoStatRows.BuildingProducesRow(bDef.trains);
                if (statsText2 != null)
                {
                    statsText2.text = produces;
                    statsText2.color = Color.clear;
                    statsText2.alpha = 0f;
                }
            }
            else if (node != null)
            {
                float fill = node.MaxAmount > 0 ? (float)node.CurrentAmount / node.MaxAmount : 0f;
                if (healthBarFill != null) healthBarFill.fillAmount = fill;
                if (healthBarText != null) healthBarText.text = $"Kalan: {node.CurrentAmount} / {node.MaxAmount}";
                if (stateText != null) stateText.text = $"Çalışan İşçiler: {node.ActiveWorkerCount} / {node.MaxWorkers}";
            }
        }

        private void UpdateHpBar(int current, int max)
        {
            if (max <= 0) return;
            float fill = Mathf.Clamp01((float)current / max);
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = fill;
                healthBarFill.color = Color.white;
            }
            if (healthBarText != null)
            {
                healthBarText.text = $"{current} / {max}";
            }
        }

        private static string ResourceLabel(ResourceType t) => t switch
        {
            ResourceType.Wood => "Odun",
            ResourceType.Food => "Gıda",
            ResourceType.Gold => "Altın",
            ResourceType.Stone => "Taş",
            _ => t.ToString()
        };

        private static string OwnerLabel(PlayerSlot owner)
        {
            if (owner == PlayerSlot.None) return "<color=#aaaaaa>Doğal</color>";
            if (owner == GameAuthority.LocalSlot)
                return owner == PlayerSlot.P2 ? "<color=#55ff55>Oyuncu 2</color>" : "<color=#55ff55>Oyuncu 1</color>";
            return "<color=#ff5555>Düşman</color>";
        }
    }
}
