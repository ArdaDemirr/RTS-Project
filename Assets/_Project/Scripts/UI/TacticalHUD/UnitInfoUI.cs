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
    /// Displays selected entity details (Unit, Building, Animal, or Resource Node).
    /// In Age of Empires 3 style Multi-Selection, a top sub-group navigation bar [ < ] [ İşçi (5) ] [ Okçu (3) ] [ > ]
    /// allows cycling and switching focus, while the main panel continues to display the complete single-unit stats
    /// (single HP, status, carried resources, speed, hunting/combat attack, and armor) for the active representative unit.
    /// Hides automatically when nothing is selected.
    /// </summary>
    public class UnitInfoUI : MonoBehaviour
    {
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

        public int WindowStartIndex => _windowStartIndex;
        public int VisibleTabCount => _tabInstances.Count;
        public GameObject SubGroupBar => subGroupBar;

        private SelectionManager GetSelectionManager()
        {
            return SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
        }

        private void Awake()
        {
            EnsureSubGroupBar();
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

        public void ClearTarget()
        {
            _currentTarget = null;
            if (subGroupBar != null) subGroupBar.SetActive(false);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void RefreshAll()
        {
            var selMgr = GetSelectionManager();
            int selCount = selMgr != null ? selMgr.SelectedCount : (_currentTarget != null ? 1 : 0);

            if (_currentTarget == null && selCount == 0)
            {
                ClearTarget();
                return;
            }

            // 1. Update Sub-Group Navigation Bar (visible if >1 unit is selected)
            RefreshSubGroupTabs(selCount);

            // 2. Resolve active target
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
            }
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

            // Create dynamically if not baked into canvas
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

            // Left Arrow Button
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

            // Right Arrow Button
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

            // Tabs Container with RectMask2D to prevent any pixel clipping outside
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

            // 1. Resolve active sub-group index in distinct groups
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

            // 2. If active sub-group changed externally (e.g. via keyboard Tab cycle or new selection),
            // ensure the active tab is visible inside the sliding window!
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

            // 3. Arrow button states and navigation
            bool canSlideLeft = distinctGroups.Count > MaxVisibleTabs ? (_windowStartIndex > 0) : (distinctGroups.Count > 1);
            bool canSlideRight = distinctGroups.Count > MaxVisibleTabs ? (_windowStartIndex < maxStart) : (distinctGroups.Count > 1);

            if (subGroupLeftArrow != null)
            {
                subGroupLeftArrow.interactable = canSlideLeft;
                var img = subGroupLeftArrow.GetComponent<Image>();
                if (img != null)
                {
                    img.color = canSlideLeft ? new Color(0.95f, 0.95f, 0.95f, 0.95f) : new Color(0.28f, 0.28f, 0.3f, 0.35f);
                }
                var txt = subGroupLeftArrow.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null)
                {
                    txt.color = canSlideLeft ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.4f);
                }
            }

            if (subGroupRightArrow != null)
            {
                subGroupRightArrow.interactable = canSlideRight;
                var img = subGroupRightArrow.GetComponent<Image>();
                if (img != null)
                {
                    img.color = canSlideRight ? new Color(0.95f, 0.95f, 0.95f, 0.95f) : new Color(0.28f, 0.28f, 0.3f, 0.35f);
                }
                var txt = subGroupRightArrow.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null)
                {
                    txt.color = canSlideRight ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.4f);
                }
            }

            // 4. Clear old tab instances safely
            for (int i = 0; i < _tabInstances.Count; i++)
            {
                if (_tabInstances[i] != null) SafeDestroy(_tabInstances[i]);
            }
            _tabInstances.Clear();

            var font = titleText != null ? titleText.font : null;
            var sprite = cardBackgroundSprite;

            // 5. Render visible tabs in sliding window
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
            float shiftY = isMulti ? -28f : 0f;

            if (bannerTransform != null) bannerTransform.anchoredPosition = new Vector2(0f, -20f + shiftY);
            if (subTitleText != null) subTitleText.rectTransform.anchoredPosition = new Vector2(28f, -62f + shiftY);
            if (ownerText != null) ownerText.rectTransform.anchoredPosition = new Vector2(-28f, -62f + shiftY);
            if (healthBarGroup != null) ((RectTransform)healthBarGroup.transform).anchoredPosition = new Vector2(0f, -90f + shiftY);
            if (stateText != null) stateText.rectTransform.anchoredPosition = new Vector2(28f, -122f + shiftY);
            if (carriedResourceText != null) carriedResourceText.rectTransform.anchoredPosition = new Vector2(28f, -150f + shiftY);
            if (statsText1 != null) statsText1.rectTransform.anchoredPosition = new Vector2(28f, -178f + shiftY);
            if (statsText2 != null) statsText2.rectTransform.anchoredPosition = new Vector2(28f, -206f + shiftY);
        }

        private void PopulateUnit(Unit unit, AnimalAI animalAi, int totalSelectedCount)
        {
            var selMgr = GetSelectionManager();
            string unitName = UiNames.UnitTitle(unit);

            // Banner Title:
            // When multiple units are selected, show active sub-group with its count in parentheses: "İşçi (5)"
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

            // Health Bar: Age of Empires 3 displays the individual HP of the active unit (e.g. 40/40)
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
                    // Military unit
                    // Stance comes from UnitCombat (host value replicated to clients via UnitNetSync).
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
                if (statsText2 != null) statsText2.text = produces;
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
            ResourceType.Food => "Yiyecek",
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
