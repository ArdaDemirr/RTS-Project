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
    /// TASKS 1.5 info card extras, built at runtime on the baked UnitInfoPanel (no scene edit):
    /// unit/building portrait (UnitPortraitCache snapshot), team-colour player flag, and a [+] button that
    /// opens a details box above the card (cost, train/build time, pop, armour class, drop-off...).
    /// UnitInfoUI adds this component and calls Show/Hide; it also shifts the stat rows right of the portrait.
    /// </summary>
    public class InfoCardExtras : MonoBehaviour
    {
        public const float TextInsetX = 112f;      // stat rows start right of the portrait
        public const float TextWidth = 368f;

        private RectTransform _portraitRoot, _flagRoot, _plusRoot, _detailsRoot;
        private RawImage _portrait;
        private TextMeshProUGUI _portraitFallback, _plusText, _detailsText;
        private Image _flagCloth;
        private TMP_FontAsset _font;
        private Selectable _target;
        private bool _expanded;
        private float _shiftY;

        public bool DetailsExpanded => _expanded;
        public bool PortraitReady => _portrait != null && _portrait.texture != null;
        public GameObject FlagObject => _flagRoot != null ? _flagRoot.gameObject : null;
        public GameObject DetailsObject => _detailsRoot != null ? _detailsRoot.gameObject : null;
        public string DetailsText => _detailsText != null ? _detailsText.text : "";

        public void Init(TMP_FontAsset font)
        {
            if (_portraitRoot != null) return;
            _font = font;
            var rt = (RectTransform)transform;

            // Portrait well: dark plate + RawImage + bronze rim
            _portraitRoot = NewRect("Portrait", rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -118f), new Vector2(80f, 80f));
            var well = _portraitRoot.gameObject.AddComponent<Image>();
            well.sprite = HudFrameArt.Plate(); well.type = Image.Type.Sliced;
            well.color = new Color(0.16f, 0.12f, 0.08f, 1f); well.raycastTarget = false;
            var pImg = NewRect("Snapshot", _portraitRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            pImg.offsetMin = new Vector2(3f, 3f); pImg.offsetMax = new Vector2(-3f, -3f);
            _portrait = pImg.gameObject.AddComponent<RawImage>();
            _portrait.raycastTarget = false;
            _portraitFallback = NewText("Fallback", _portraitRoot, 30f, TextAlignmentOptions.Center);
            _portraitFallback.color = new Color(1f, 0.88f, 0.55f, 0.85f);
            AddFrame(_portraitRoot, HudFrameArt.SlotFrame(), 2f);

            // Player flag: pole + team-colour swallow-tail cloth
            _flagRoot = NewRect("PlayerFlag", rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -10f), new Vector2(40f, 50f));
            var pole = NewRect("Pole", _flagRoot, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            pole.pivot = new Vector2(0f, 0.5f); pole.anchoredPosition = Vector2.zero;
            var poleImg = pole.gameObject.AddComponent<Image>();
            poleImg.color = new Color(0.35f, 0.22f, 0.1f, 1f); poleImg.raycastTarget = false;
            var cloth = NewRect("Cloth", _flagRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(5f, -2f), new Vector2(32f, 40f));
            _flagCloth = cloth.gameObject.AddComponent<Image>();
            _flagCloth.sprite = HudFrameArt.BannerCloth(); _flagCloth.raycastTarget = false;

            // [+] details toggle (top right)
            _plusRoot = NewRect("DetailsButton", rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -14f), new Vector2(30f, 30f));
            _plusRoot.pivot = new Vector2(1f, 1f); _plusRoot.anchoredPosition = new Vector2(-18f, -14f);
            var plusBg = _plusRoot.gameObject.AddComponent<Image>();
            plusBg.sprite = HudFrameArt.Plate(); plusBg.type = Image.Type.Sliced;
            plusBg.color = new Color(0.22f, 0.15f, 0.09f, 1f);
            var plusBtn = _plusRoot.gameObject.AddComponent<Button>();
            plusBtn.targetGraphic = plusBg;
            plusBtn.onClick.AddListener(ToggleDetails);
            _plusText = NewText("Txt", _plusRoot, 20f, TextAlignmentOptions.Center);
            _plusText.text = "+"; _plusText.fontStyle = FontStyles.Bold; _plusText.color = new Color(1f, 0.88f, 0.4f);
            AddFrame(_plusRoot, HudFrameArt.SlotFrame(), 1f);

            // Details box above the card (hidden until [+])
            _detailsRoot = NewRect("DetailsBox", rt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 6f), new Vector2(480f, 100f));
            _detailsRoot.pivot = new Vector2(0.5f, 0f); _detailsRoot.anchoredPosition = new Vector2(0f, 6f);
            var dBg = _detailsRoot.gameObject.AddComponent<Image>();
            dBg.sprite = HudFrameArt.Plate(); dBg.type = Image.Type.Sliced;
            dBg.color = new Color(0.11f, 0.085f, 0.06f, 0.96f);
            dBg.raycastTarget = true;   // swallow clicks so the map behind does not react
            _detailsText = NewText("Lines", _detailsRoot, 14f, TextAlignmentOptions.TopLeft);
            var dtr = _detailsText.rectTransform;
            dtr.offsetMin = new Vector2(20f, 12f); dtr.offsetMax = new Vector2(-20f, -12f);
            _detailsText.color = new Color(0.93f, 0.9f, 0.82f);
            _detailsText.lineSpacing = 2f;
            AddFrame(_detailsRoot, HudFrameArt.WoodFrame(), 6f);
            _detailsRoot.gameObject.SetActive(false);
        }

        /// <summary>Bind the card to a target; shiftY is the multi-select sub-group bar offset (0 or -28).</summary>
        public void Show(Selectable target, float shiftY)
        {
            if (_portraitRoot == null) return;
            if (target != _target) { _target = target; _portrait.texture = null; }
            _shiftY = shiftY;
            _portraitRoot.anchoredPosition = new Vector2(22f, -118f + shiftY);
            _flagRoot.anchoredPosition = new Vector2(20f, -10f + shiftY);
            _plusRoot.anchoredPosition = new Vector2(-18f, -14f + shiftY);

            PlayerSlot owner = OwnerOf(target, out bool hasOwner);
            _flagRoot.gameObject.SetActive(hasOwner);
            if (hasOwner) _flagCloth.color = HudFrameArt.TeamColor(owner);

            bool hasDetails = DetailLines(target).Count > 0;
            _plusRoot.gameObject.SetActive(hasDetails);
            if (!hasDetails && _expanded) SetExpanded(false);
            _portraitFallback.text = FallbackGlyph(target);
            RefreshDetails();
            RefreshPortrait();
        }

        public void Hide()
        {
            _target = null;
            if (_detailsRoot != null) _detailsRoot.gameObject.SetActive(false);
        }

        public void ToggleDetails() => SetExpanded(!_expanded);

        public void SetExpanded(bool on)
        {
            _expanded = on;
            if (_plusText != null) _plusText.text = on ? "-" : "+";
            RefreshDetails();
        }

        private void Update()
        {
            if (_target == null) return;
            if (_portrait != null && _portrait.texture == null) RefreshPortrait();
        }

        private void RefreshPortrait()
        {
            var tex = UnitPortraitCache.Get(_target);
            _portrait.texture = tex;
            _portrait.color = tex != null ? Color.white : new Color(0f, 0f, 0f, 0f);
            _portraitFallback.gameObject.SetActive(tex == null);
        }

        private void RefreshDetails()
        {
            if (_detailsRoot == null) return;
            var lines = _expanded ? DetailLines(_target) : null;
            bool show = lines != null && lines.Count > 0;
            _detailsRoot.gameObject.SetActive(show);
            if (!show) return;
            _detailsText.text = string.Join("\n", lines);
            _detailsRoot.sizeDelta = new Vector2(480f, 24f + lines.Count * 18f);
        }

        public static List<string> DetailLines(Selectable s)
        {
            if (s == null) return new List<string>();
            if (s.TryGetComponent(out Unit u) && u.Role != UnitRole.Animal && GameDatabase.TryGetUnit(u.UnitId, out var ud))
                return InfoStatRows.UnitDetailLines(ud);
            if (s.TryGetComponent(out Building b) && GameDatabase.TryGetBuilding(b.CanonicalBuildingId, out var bd))
                return InfoStatRows.BuildingDetailLines(bd);
            return new List<string>();
        }

        private static PlayerSlot OwnerOf(Selectable s, out bool has)
        {
            has = false;
            if (s == null) return PlayerSlot.None;
            PlayerSlot o = PlayerSlot.None;
            if (s.TryGetComponent(out Unit u)) o = u.Owner;
            else if (s.TryGetComponent(out Building b)) o = b.Owner;
            has = o == PlayerSlot.P1 || o == PlayerSlot.P2;
            return o;
        }

        private static string FallbackGlyph(Selectable s)
        {
            if (s == null) return "";
            if (s.TryGetComponent(out Unit u))
            {
                string n = UiNames.UnitTitle(u);
                return string.IsNullOrEmpty(n) ? "?" : n.Substring(0, 1);
            }
            if (s.TryGetComponent(out Building b))
            {
                string n = UiNames.BuildingTitle(b);
                return string.IsNullOrEmpty(n) ? "?" : n.Substring(0, 1);
            }
            return "";
        }

        // ---- small UI helpers ----

        internal static RectTransform NewRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin; r.anchorMax = aMax;
            r.pivot = new Vector2(aMin.x, aMin.y >= 1f ? 1f : (aMin.y <= 0f && aMax.y >= 1f ? 0.5f : aMin.y));
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        private TextMeshProUGUI NewText(string name, RectTransform parent, float size, TextAlignmentOptions align)
        {
            var r = NewRect(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            r.pivot = new Vector2(0.5f, 0.5f);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Truncate;
            return t;
        }

        /// <summary>Overlay a sliced frame on top of a rect (last sibling, no raycast), grown by `outset` px.</summary>
        internal static Image AddFrame(RectTransform target, Sprite sprite, float outset, string name = "AoE3Frame")
        {
            var existing = target.Find(name);
            if (existing != null) return existing.GetComponent<Image>();
            var r = NewRect(name, target, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(-outset, -outset);
            r.offsetMax = new Vector2(outset, outset);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.fillCenter = false;
            img.raycastTarget = false;
            r.SetAsLastSibling();
            return img;
        }
    }

    /// <summary>
    /// Gives the baked HUD panels the AoE3 wood/metal look at runtime: wood frame around the action grid,
    /// production queue and info card plates, bronze rims around every action/queue slot button.
    /// Self-bootstrapping like WorkerCountersBootstrap, so the scene file is not touched.
    /// </summary>
    public class HudFrameBootstrap : MonoBehaviour
    {
        private static HudFrameBootstrap _instance;
        private TacticalHUDController _styled;
        private float _nextCheck;

        public static bool Applied => _instance != null && _instance._styled != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        // Disabled after merging Arda's square icon action grid / AoE3 info card (his UiIconCatalog frames win):
        // no auto-bootstrap, so our wood frames and slot rims are never added at runtime.
        private static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("HudFrameBootstrap");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<HudFrameBootstrap>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            var hud = TacticalHUDController.Instance;
            if (hud == null || hud == _styled) return;
            if (hud.ActionGrid == null) return;
            Style(hud);
            _styled = hud;
        }

        public static void Style(TacticalHUDController hud)
        {
            if (hud.ActionGrid != null) StylePanel((RectTransform)hud.ActionGrid.transform, true);
            if (hud.ProductionQueue != null) StylePanel((RectTransform)hud.ProductionQueue.transform, true);
            if (hud.UnitInfo != null) StylePanel((RectTransform)hud.UnitInfo.transform, false);
        }

        private static void StylePanel(RectTransform panel, bool rimButtons)
        {
            // Wood frame matching the panel plate rect (MidBackground may extend outside the panel)
            var plate = panel.Find("MidBackground") as RectTransform;
            if (panel.Find("AoE3PanelFrame") == null)
            {
                var r = InfoCardExtras.NewRect("AoE3PanelFrame", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                r.pivot = new Vector2(0.5f, 0.5f);
                Vector2 min = plate != null ? plate.offsetMin : Vector2.zero;
                Vector2 max = plate != null ? plate.offsetMax : Vector2.zero;
                r.offsetMin = min + new Vector2(-4f, -4f);
                r.offsetMax = max + new Vector2(4f, 4f);
                var img = r.gameObject.AddComponent<Image>();
                img.sprite = HudFrameArt.WoodFrame();
                img.type = Image.Type.Sliced;
                img.fillCenter = false;
                img.raycastTarget = false;
                r.SetAsLastSibling();
            }

            if (!rimButtons) return;
            foreach (var btn in panel.GetComponentsInChildren<Button>(true))
            {
                if (btn == null) continue;
                InfoCardExtras.AddFrame((RectTransform)btn.transform, HudFrameArt.SlotFrame(), 1f);
            }
        }
    }
}
