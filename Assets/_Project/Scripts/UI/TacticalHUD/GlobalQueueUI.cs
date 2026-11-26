using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Global production queue: anchored bottom-right above the Minimap and MCP panel.
    /// Always visible with 5 slots (empty or filled). As items complete or get cancelled,
    /// subsequent productions slide into view. Clicking a slot cancels/refunds that production.
    /// Visual style is 100% identical to the building-based ProductionQueueUI.
    /// </summary>
    public class GlobalQueueUI : MonoBehaviour
    {
        public const int MaxSlots = 5;
        const float RefreshInterval = 0.15f;
        const float SlotSize = 52f;
        const float Gap = 14f;
        const float PanelHeight = 80f;
        const float FallbackMinimapWidth = 350f;
        const float FallbackMinimapTop = 350f;
        const float VerticalGapFromMinimap = 16f;

        public class Entry
        {
            public ProductionQueue Queue;
            public Building Building;
            public int Index;
            public bool IsTech;
            public string Id;
            public string Label;
            public int Count;
            public float Progress;
            public bool Active; // first item of its building = currently being produced
        }

        // ---------- pure list logic (unit tested) ----------

        /// <summary>Flattens the queues of all live buildings owned by local into one ordered list (max entries).
        /// Returns the total number of items before truncation.</summary>
        public static int BuildEntries(IReadOnlyList<Building> buildings, PlayerSlot local, List<Entry> result, int max = MaxSlots)
        {
            result.Clear();
            int total = 0;
            if (buildings == null) return 0;
            for (int b = 0; b < buildings.Count; b++)
            {
                var building = buildings[b];
                if (building == null || building.IsDead || building.Owner != local) continue;
                var queue = building.GetComponent<ProductionQueue>();
                if (queue == null) continue;
                var items = queue.Queue;
                for (int i = 0; i < items.Count; i++)
                {
                    total++;
                    if (result.Count >= max) continue;
                    var it = items[i];
                    result.Add(new Entry
                    {
                        Queue = queue,
                        Building = building,
                        Index = i,
                        IsTech = it.IsTech,
                        Id = it.Id,
                        Label = it.IsTech ? UiNames.TechName(it.Id, it.DisplayName) : UiNames.UnitName(it.Id, it.DisplayName),
                        Count = it.Count,
                        Progress = i == 0 ? it.Progress : 0f,
                        Active = i == 0,
                    });
                }
            }
            return total;
        }

        public static void Cancel(Entry e)
        {
            if (e == null || e.Building == null) return;
            CommandBus.Submit(new CancelQueueCommand { Building = EntityRegistry.IdOf(e.Building), QueueIndex = e.Index });
        }

        // ---------- bootstrap ----------

        static GlobalQueueUI _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("GlobalQueueUI");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GlobalQueueUI>();
        }

        // ---------- runtime ----------

        class Slot
        {
            public GameObject Root;
            public Image Bg, Icon, Pie;
            public GameObject CountBadge;
            public TextMeshProUGUI Label, CountText;
            public SlotClick Click;
        }

        readonly List<Entry> _entries = new List<Entry>();
        readonly List<Slot> _slots = new List<Slot>();
        RectTransform _panel;
        TextMeshProUGUI _header;
        Sprite _white;
        TMP_FontAsset _font;
        float _next;

        void OnEnable()
        {
            ProductionQueue.AnyUnitProduced += HandleProduced;
            ConstructionSite.AnyConstructionCompleted += HandleSiteDone;
        }

        void OnDisable()
        {
            ProductionQueue.AnyUnitProduced -= HandleProduced;
            ConstructionSite.AnyConstructionCompleted -= HandleSiteDone;
        }

        void HandleProduced(Building producer, Unit unit) => _next = 0f;
        void HandleSiteDone(ConstructionSite site) => _next = 0f;

        void Update()
        {
            if ((_panel == null || _slots.Count < MaxSlots) && !BuildPanel()) return;

            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + RefreshInterval;
                Refresh();
                return;
            }

            // Smooth per-frame radial pie animation matching ProductionQueueUI
            if (_panel != null && _panel.gameObject.activeSelf)
            {
                int count = Mathf.Min(_entries.Count, _slots.Count);
                for (int i = 0; i < count; i++)
                {
                    var e = _entries[i];
                    var s = _slots[i];
                    if (e.Active && e.Queue != null && s.Pie != null && s.Pie.gameObject.activeSelf)
                    {
                        s.Pie.fillAmount = e.Queue.CurrentProgress;
                    }
                }
            }
        }

        public void Refresh()
        {
            if ((_panel == null || _slots.Count < MaxSlots) && !BuildPanel()) return;

            BuildEntries(Building.Active, GameAuthority.LocalSlot, _entries, MaxSlots);

            // Show global queue ONLY when there is active production/research
            if (_entries.Count == 0)
            {
                if (_panel.gameObject.activeSelf) _panel.gameObject.SetActive(false);
                return;
            }

            if (!_panel.gameObject.activeSelf) _panel.gameObject.SetActive(true);

            // Match MinimapPanel's exact width (flush to right edge x=0) and sit cleanly between Minimap and AiCommanderPanel
            float panelWidth = FallbackMinimapWidth;
            float panelBottomY = FallbackMinimapTop + VerticalGapFromMinimap;
            var hud = TacticalHUDController.Instance;
            if (hud != null)
            {
                var canvas = hud.GetComponentInParent<Canvas>();
                var root = canvas != null ? canvas.rootCanvas.transform : hud.transform;
                var minimapRt = root.Find("MinimapPanel") as RectTransform;
                if (minimapRt != null)
                {
                    panelWidth = minimapRt.sizeDelta.x;
                    panelBottomY = minimapRt.anchoredPosition.y + minimapRt.sizeDelta.y + VerticalGapFromMinimap;
                }
            }
            _panel.anchoredPosition = new Vector2(0f, panelBottomY);
            _panel.sizeDelta = new Vector2(panelWidth, PanelHeight);

            float totalSlotsWidth = MaxSlots * SlotSize + (MaxSlots - 1) * Gap;
            float padX = (panelWidth - totalSlotsWidth) * 0.5f;
            float padY = (PanelHeight - SlotSize) * 0.5f;

            // Show all 5 slots inside the dark panel: filled (full brightness) or empty frames
            for (int i = 0; i < MaxSlots; i++)
            {
                var s = _slots[i];
                if (!s.Root.activeSelf) s.Root.SetActive(true);
                var srt = (RectTransform)s.Root.transform;
                srt.anchoredPosition = new Vector2(padX + i * (SlotSize + Gap), padY);
                srt.sizeDelta = new Vector2(SlotSize, SlotSize);

                if (i < _entries.Count)
                {
                    var e = _entries[i];
                    s.Bg.color = new Color(0.12f, 0.12f, 0.14f, 0.95f);

                    var sp = e.IsTech ? UiIconCatalog.GetTech(e.Id) : UiIconCatalog.GetUnit(e.Id);
                    if (s.Icon != null)
                    {
                        s.Icon.sprite = sp;
                        s.Icon.color = Color.white;
                        s.Icon.enabled = sp != null;
                        s.Icon.gameObject.SetActive(sp != null);
                    }
                    if (sp != null)
                    {
                        s.Label.text = string.Empty;
                    }
                    else
                    {
                        s.Label.text = e.Label;
                    }

                    if (s.CountBadge != null) s.CountBadge.SetActive(e.Count > 1);
                    if (s.CountText != null) s.CountText.text = e.Count > 1 ? "x" + e.Count : string.Empty;

                    s.Pie.fillAmount = e.Active && e.Queue != null ? e.Queue.CurrentProgress : e.Progress;
                    s.Pie.gameObject.SetActive(e.Active);

                    var captured = e;
                    s.Click.OnLeft = () => Cancel(captured);
                    s.Click.OnRight = () => Cancel(captured);
                }
                else
                {
                    // Empty slot frame
                    s.Bg.color = new Color(0.10f, 0.10f, 0.12f, 0.50f);
                    if (s.Icon != null)
                    {
                        s.Icon.enabled = false;
                        s.Icon.gameObject.SetActive(false);
                    }
                    s.Label.text = string.Empty;
                    if (s.CountBadge != null) s.CountBadge.SetActive(false);
                    s.Pie.gameObject.SetActive(false);
                    s.Click.OnLeft = null;
                    s.Click.OnRight = null;
                }
            }
        }

        static void Jump(Entry e)
        {
            if (e == null || e.Building == null) return;
            var sm = SelectionManager.Instance;
            var sel = e.Building.Selectable != null ? e.Building.Selectable : e.Building.GetComponent<Selectable>();
            if (sm != null && sel != null)
            {
                sm.DeselectAll();
                sm.SelectUnit(sel);
            }
            var cam = FindAnyObjectByType<RTSCameraController>();
            if (cam != null) cam.FocusOn(e.Building.transform.position);
        }

        bool BuildPanel()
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
            var old = parent.Find("GlobalQueuePanel");
            if (old != null) DestroyImmediate(old.gameObject);

            var tmp = hud.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null) _font = tmp.font;

            var tex = new Texture2D(4, 4);
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            _white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));

            var go = new GameObject("GlobalQueuePanel", typeof(RectTransform), typeof(Image), typeof(Outline));
            go.transform.SetParent(parent, false);
            _panel = (RectTransform)go.transform;
            // Flush to right edge (x=0), matching MinimapPanel width (350px) and ProductionQueueUI height (80px),
            // cleanly centered vertically between MinimapPanel (top 350) and AiCommanderPanel (bottom 462)
            _panel.anchorMin = new Vector2(1f, 0f);
            _panel.anchorMax = new Vector2(1f, 0f);
            _panel.pivot = new Vector2(1f, 0f);
            _panel.anchoredPosition = new Vector2(0f, FallbackMinimapTop + VerticalGapFromMinimap);
            _panel.sizeDelta = new Vector2(FallbackMinimapWidth, PanelHeight);

            var bg = go.GetComponent<Image>();
            bg.sprite = null;
            bg.type = Image.Type.Simple;
            bg.color = TopBarUI.ActionPanelDarkColor;
            bg.raycastTarget = true;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.28f, 0.24f, 0.18f, 0.92f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            _header = MakeText(_panel, "Header", 11, FontStyles.Bold, new Color(1f, 0.88f, 0.35f));
            _header.gameObject.SetActive(false); // Clean plain panel without title clutter

            _slots.Clear();
            for (int i = 0; i < MaxSlots; i++) _slots.Add(MakeSlot(_panel, i));

            // Hidden until there is active production/research
            _panel.gameObject.SetActive(false);
            return true;
        }

        Slot MakeSlot(Transform parent, int i)
        {
            var s = new Slot();
            var go = new GameObject("Slot" + i, typeof(RectTransform), typeof(Image), typeof(SlotClick));
            go.transform.SetParent(parent, false);
            s.Root = go;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(SlotSize, SlotSize);
            s.Bg = go.GetComponent<Image>();
            s.Bg.sprite = null;
            s.Bg.color = new Color(0.12f, 0.12f, 0.14f, 0.95f);
            s.Click = go.GetComponent<SlotClick>();

            // Icon in the center of the slot
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var irt = (RectTransform)iconGo.transform;
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(4f, 4f); irt.offsetMax = new Vector2(-4f, -4f);
            s.Icon = iconGo.GetComponent<Image>();
            s.Icon.preserveAspect = true;
            s.Icon.raycastTarget = false;

            // Radial Pie progress fill directly over the icon
            var pieGo = new GameObject("Pie", typeof(RectTransform), typeof(Image));
            pieGo.transform.SetParent(go.transform, false);
            var prt = (RectTransform)pieGo.transform;
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
            s.Pie = pieGo.GetComponent<Image>();
            s.Pie.sprite = _white;
            s.Pie.type = Image.Type.Filled;
            s.Pie.fillMethod = Image.FillMethod.Radial360;
            s.Pie.fillOrigin = (int)Image.Origin360.Top;
            s.Pie.fillClockwise = true;
            s.Pie.color = new Color(1f, 0.85f, 0.28f, 0.45f);
            s.Pie.raycastTarget = false;

            // Fallback Label if no sprite available
            s.Label = MakeText(go.transform, "Label", 9, FontStyles.Bold, Color.white);
            var lrt = s.Label.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(1f, 1f); lrt.offsetMax = new Vector2(-1f, -1f);
            s.Label.overflowMode = TextOverflowModes.Truncate;

            // Count badge with dark pill background for max readability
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

            s.CountText = MakeText(badgeGo.transform, "Count", 11, FontStyles.Bold, new Color(1f, 0.92f, 0.45f));
            var crt = s.CountText.rectTransform;
            crt.anchorMin = Vector2.zero; crt.anchorMax = Vector2.one; crt.offsetMin = crt.offsetMax = Vector2.zero;
            s.CountText.alignment = TextAlignmentOptions.Center;

            go.SetActive(true);
            return s;
        }

        TextMeshProUGUI MakeText(Transform parent, string name, float size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }

        class SlotClick : MonoBehaviour, IPointerClickHandler
        {
            public Action OnLeft, OnRight;
            public void OnPointerClick(PointerEventData d)
            {
                if (d.button == PointerEventData.InputButton.Left) OnLeft?.Invoke();
                else if (d.button == PointerEventData.InputButton.Right) OnRight?.Invoke();
            }
        }
    }
}
