using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Garrison Queue UI: positioned directly above the Unit Info Panel.
    /// Displays units garrisoned inside the currently selected building in AoE-style slots (up to 5 per slot).
    /// Always displays 5 slots (empty or filled) matching ProductionQueueUI and GlobalQueueUI visually.
    /// Clicking an individual slot ungarrisons 1 unit of that type immediately.
    /// Automatically hides when the garrison is empty or the building is deselected.
    /// </summary>
    public class BuildingGarrisonUI : MonoBehaviour
    {
        public const int MaxSlots = 5;
        public const int MaxStackPerSlot = 5;
        private const float RefreshInterval = 0.15f;
        private const float SlotSize = 48f;
        private const float Gap = 8f;
        private const float Pad = 12f;

        public class GarrisonSlotData
        {
            public string UnitId;
            public List<Unit> Units = new List<Unit>();
        }

        private class UiSlot
        {
            public GameObject Root;
            public Button Button;
            public Image Bg, Icon;
            public GameObject CountBadge;
            public TextMeshProUGUI CountText;
            public TextMeshProUGUI FallbackLabel;
        }

        private static BuildingGarrisonUI _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("BuildingGarrisonUI");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<BuildingGarrisonUI>();
        }

        private readonly List<GarrisonSlotData> _groupedSlots = new List<GarrisonSlotData>();
        private readonly List<UiSlot> _uiSlots = new List<UiSlot>();
        private RectTransform _panel;
        private TMP_FontAsset _font;
        private float _nextRefresh;
        private Building _currentBuilding;
        private BuildingGarrison _currentGarrison;

        private void OnEnable()
        {
            BuildingGarrison.OnAnyGarrisonChanged += HandleGarrisonChanged;
            SelectionManager.SelectionChanged += HandleSelectionChanged;
        }

        private void OnDisable()
        {
            BuildingGarrison.OnAnyGarrisonChanged -= HandleGarrisonChanged;
            SelectionManager.SelectionChanged -= HandleSelectionChanged;
        }

        private void HandleGarrisonChanged(BuildingGarrison garrison)
        {
            _nextRefresh = 0f;
        }

        private void HandleSelectionChanged()
        {
            _nextRefresh = 0f;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshInterval;

            if ((_panel == null || _uiSlots.Count < MaxSlots) && !BuildPanel()) return;

            FindSelectedGarrison();
            Refresh();
        }

        private void FindSelectedGarrison()
        {
            var sm = SelectionManager.Instance != null ? SelectionManager.Instance : FindAnyObjectByType<SelectionManager>();
            var sel = sm != null ? (sm.ActiveSelectedUnit != null ? sm.ActiveSelectedUnit : sm.PrimarySelected) : null;
            _currentBuilding = sel != null ? sel.GetComponent<Building>() : null;
            _currentGarrison = _currentBuilding != null ? _currentBuilding.GetComponent<BuildingGarrison>() : null;
        }

        public void Refresh()
        {
            if ((_panel == null || _uiSlots.Count < MaxSlots) && !BuildPanel()) return;

            if (_currentBuilding == null || _currentBuilding.IsDead || _currentGarrison == null || _currentGarrison.Count == 0)
            {
                if (_panel.gameObject.activeSelf) _panel.gameObject.SetActive(false);
                return;
            }

            if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);

            _panel.sizeDelta = new Vector2(Pad * 2f + MaxSlots * SlotSize + (MaxSlots - 1) * Gap, 60f);
            _panel.anchoredPosition = new Vector2(512f, 335f);

            // Group garrisoned units: up to 5 per slot
            GroupGarrisonUnits(_currentGarrison.GarrisonedUnits, _groupedSlots);

            int slotCount = _groupedSlots.Count;
            for (int i = 0; i < MaxSlots; i++)
            {
                var ui = _uiSlots[i];
                ui.Root.SetActive(true);
                ((RectTransform)ui.Root.transform).anchoredPosition = new Vector2(Pad + i * (SlotSize + Gap), 6f);

                if (i < slotCount)
                {
                    var data = _groupedSlots[i];
                    ui.Bg.color = new Color(0.12f, 0.12f, 0.14f, 0.95f);

                    var sp = UiIconCatalog.GetUnit(data.UnitId);
                    if (ui.Icon != null)
                    {
                        ui.Icon.sprite = sp;
                        ui.Icon.enabled = sp != null;
                    }

                    if (ui.FallbackLabel != null)
                    {
                        ui.FallbackLabel.text = sp == null ? UiNames.UnitName(data.UnitId, data.UnitId) : string.Empty;
                    }

                    int count = data.Units.Count;
                    if (ui.CountBadge != null) ui.CountBadge.SetActive(count > 1);
                    if (ui.CountText != null) ui.CountText.text = count > 1 ? $"x{count}" : string.Empty;

                    ui.Button.onClick.RemoveAllListeners();
                    var capturedData = data;
                    var capturedBuilding = _currentBuilding;
                    ui.Button.onClick.AddListener(() => OnSlotClicked(capturedBuilding, capturedData));
                }
                else
                {
                    // Empty slot frame matching ProductionQueueUI and GlobalQueueUI
                    ui.Bg.color = new Color(0.10f, 0.10f, 0.12f, 0.50f);
                    if (ui.Icon != null) ui.Icon.enabled = false;
                    if (ui.FallbackLabel != null) ui.FallbackLabel.text = string.Empty;
                    if (ui.CountBadge != null) ui.CountBadge.SetActive(false);
                    ui.Button.onClick.RemoveAllListeners();
                }
            }
        }

        public static void GroupGarrisonUnits(IReadOnlyList<GarrisonRecord> records, List<GarrisonSlotData> result)
        {
            result.Clear();
            if (records == null) return;

            for (int r = 0; r < records.Count; r++)
            {
                var rec = records[r];
                if (rec == null || rec.Unit == null) continue;
                string uId = rec.Unit.UnitId ?? "worker";

                // Find a slot with the same uId that has fewer than MaxStackPerSlot
                GarrisonSlotData targetSlot = null;
                for (int s = 0; s < result.Count; s++)
                {
                    if (result[s].UnitId == uId && result[s].Units.Count < MaxStackPerSlot)
                    {
                        targetSlot = result[s];
                        break;
                    }
                }

                if (targetSlot == null)
                {
                    targetSlot = new GarrisonSlotData { UnitId = uId };
                    result.Add(targetSlot);
                }

                targetSlot.Units.Add(rec.Unit);
            }
        }

        private void OnSlotClicked(Building building, GarrisonSlotData slotData)
        {
            if (building == null || slotData == null || slotData.Units.Count == 0) return;

            // Ungarrison 1 unit from this slot
            var unitToEject = slotData.Units[slotData.Units.Count - 1];
            CommandBus.Submit(new UngarrisonCommand
            {
                Building = EntityRegistry.IdOf(building),
                Unit = EntityRegistry.IdOf(unitToEject),
                BackToWork = false
            });

            _nextRefresh = 0f;
        }

        private bool BuildPanel()
        {
            var hud = TacticalHUDController.Instance;
            if (hud == null) return false;
            var canvas = hud.GetComponentInParent<Canvas>();
            var parent = canvas != null ? canvas.rootCanvas.transform : hud.transform;

            if (_panel != null)
            {
                DestroyImmediate(_panel.gameObject);
                _panel = null;
            }
            var old = parent.Find("GarrisonQueuePanel");
            if (old != null) DestroyImmediate(old.gameObject);

            var tmp = hud.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null) _font = tmp.font;

            var go = new GameObject("GarrisonQueuePanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            _panel = (RectTransform)go.transform;

            // Anchor directly above Unit Info Panel: (512, 320) with compact 5-slot size (296, 60)
            _panel.anchorMin = Vector2.zero;
            _panel.anchorMax = Vector2.zero;
            _panel.pivot = Vector2.zero;
            _panel.anchoredPosition = new Vector2(512f, 335f);
            _panel.sizeDelta = new Vector2(Pad * 2f + MaxSlots * SlotSize + (MaxSlots - 1) * Gap, 60f);

            var bg = go.GetComponent<Image>();
            bg.sprite = null;
            bg.color = new Color(0.07f, 0.07f, 0.08f, 0.94f);
            bg.raycastTarget = true;

            _uiSlots.Clear();
            for (int i = 0; i < MaxSlots; i++)
            {
                _uiSlots.Add(MakeSlot(_panel, i));
            }

            _panel.gameObject.SetActive(false);
            return true;
        }

        private UiSlot MakeSlot(Transform parent, int i)
        {
            var s = new UiSlot();
            float posX = Pad + i * (SlotSize + Gap);
            var go = new GameObject($"GarrisonSlot_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            s.Root = go;

            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(posX, 6f);
            rt.sizeDelta = new Vector2(SlotSize, SlotSize);

            s.Bg = go.GetComponent<Image>();
            s.Bg.sprite = null;
            s.Bg.color = new Color(0.12f, 0.12f, 0.14f, 0.95f);

            s.Button = go.GetComponent<Button>();

            // Icon
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var irt = (RectTransform)iconGo.transform;
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(4f, 4f);
            irt.offsetMax = new Vector2(-4f, -4f);
            s.Icon = iconGo.GetComponent<Image>();
            s.Icon.preserveAspect = true;
            s.Icon.raycastTarget = false;

            // Fallback Label
            var lblGo = new GameObject("Label", typeof(RectTransform));
            lblGo.transform.SetParent(go.transform, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            s.FallbackLabel = lblGo.AddComponent<TextMeshProUGUI>();
            if (_font != null) s.FallbackLabel.font = _font;
            s.FallbackLabel.fontSize = 9f;
            s.FallbackLabel.fontStyle = FontStyles.Bold;
            s.FallbackLabel.alignment = TextAlignmentOptions.Center;
            s.FallbackLabel.color = Color.white;
            s.FallbackLabel.raycastTarget = false;

            // Count Badge
            var badgeGo = new GameObject("CountBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(go.transform, false);
            var brt = (RectTransform)badgeGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0f);
            brt.anchoredPosition = new Vector2(-2f, 2f);
            brt.sizeDelta = new Vector2(22f, 15f);
            var bImg = badgeGo.GetComponent<Image>();
            bImg.sprite = null;
            bImg.color = new Color(0.05f, 0.05f, 0.07f, 0.92f);
            bImg.raycastTarget = false;
            s.CountBadge = badgeGo;

            var cntGo = new GameObject("CountText", typeof(RectTransform));
            cntGo.transform.SetParent(badgeGo.transform, false);
            var crt = (RectTransform)cntGo.transform;
            crt.anchorMin = Vector2.zero;
            crt.anchorMax = Vector2.one;
            crt.offsetMin = crt.offsetMax = Vector2.zero;
            s.CountText = cntGo.AddComponent<TextMeshProUGUI>();
            if (_font != null) s.CountText.font = _font;
            s.CountText.fontSize = 11f;
            s.CountText.fontStyle = FontStyles.Bold;
            s.CountText.alignment = TextAlignmentOptions.Center;
            s.CountText.color = new Color(1f, 0.92f, 0.45f);

            go.SetActive(true);
            return s;
        }
    }
}
