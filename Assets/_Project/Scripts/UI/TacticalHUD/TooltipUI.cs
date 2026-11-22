using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Emberfront.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    public struct TooltipReq
    {
        public string Text;
        public bool Met;
        public TooltipReq(string text, bool met) { Text = text; Met = met; }
    }

    /// <summary>Plain data for one tooltip card; turned into TMP rich text by <see cref="TooltipText.Build"/>.</summary>
    public sealed class TooltipModel
    {
        public string Title;
        public string Hotkey;
        public bool HasCost;
        public ResourceBag Cost;
        public ResourceBag Have;
        public float Time;
        public string Description;
        public readonly List<string> Stats = new List<string>();
        public readonly List<TooltipReq> Reqs = new List<TooltipReq>();

        public bool AllRequirementsMet
        {
            get { foreach (var r in Reqs) if (!r.Met) return false; return true; }
        }
    }

    /// <summary>Pure content builders for the tooltip (no Unity objects, unit-testable).</summary>
    public static class TooltipText
    {
        public const string RedHex = "#FF5A4A";
        public const string GreenHex = "#7FE07F";
        public const string GoldHex = "#FFD966";
        public const string WhiteHex = "#F2F2EC";

        /// <summary>Cost line: every resource white when covered, red when the player lacks it.</summary>
        public static string CostLine(ResourceBag cost, ResourceBag have)
        {
            var parts = new List<string>(4);
            Part(parts, cost.Food, have.Food, "Gıda");
            Part(parts, cost.Wood, have.Wood, "Odun");
            Part(parts, cost.Gold, have.Gold, "Altın");
            Part(parts, cost.Stone, have.Stone, "Taş");
            return parts.Count == 0 ? "Ücretsiz" : string.Join("   ", parts);
        }

        static void Part(List<string> parts, int need, int have, string label)
        {
            if (need <= 0) return;
            string hex = have >= need ? WhiteHex : RedHex;
            parts.Add("<color=" + hex + ">" + need + " " + label + "</color>");
        }

        static string Num(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        public static string Build(TooltipModel m)
        {
            var sb = new StringBuilder();
            sb.Append("<b><color=").Append(GoldHex).Append('>').Append(m.Title).Append("</color></b>");
            if (!string.IsNullOrEmpty(m.Hotkey)) sb.Append("  <color=").Append(GoldHex).Append(">[").Append(m.Hotkey).Append("]</color>");
            if (m.HasCost) sb.Append('\n').Append(CostLine(m.Cost, m.Have));
            if (m.Time > 0f) sb.Append('\n').Append("Süre: ").Append(Num(m.Time)).Append(" sn");
            if (m.Stats.Count > 0) sb.Append('\n').Append(string.Join("   ", m.Stats));
            if (!string.IsNullOrEmpty(m.Description)) sb.Append('\n').Append("<color=#C9C9C0>").Append(m.Description).Append("</color>");
            foreach (var r in m.Reqs)
                sb.Append('\n').Append("<color=").Append(r.Met ? GreenHex : RedHex).Append('>').Append(r.Text).Append("</color>");
            return sb.ToString();
        }

        const string ReqPrefix = "Gerekli: ";

        /// <summary>"Kışla için gerekli: Kışla, Çağ II." style line for the notification feed, or null when nothing is missing.</summary>
        public static string MissingText(string displayName, IEnumerable<TooltipReq> reqs)
        {
            var missing = new List<string>();
            foreach (var r in reqs)
                if (!r.Met) missing.Add(r.Text != null && r.Text.StartsWith(ReqPrefix) ? r.Text.Substring(ReqPrefix.Length) : r.Text);
            if (missing.Count == 0) return null;
            return displayName + " için gerekli: " + string.Join(", ", missing) + ".";
        }

        static string AgeName(int age) => UiNames.AgeName(age);

        static void AddAgeReq(TooltipModel m, int need, IPlayerStateView p)
        {
            if (need > 1) m.Reqs.Add(new TooltipReq(ReqPrefix + AgeName(need), p != null && p.Age >= need));
        }

        static ResourceBag HaveOf(IPlayerStateView p) => p != null ? p.Resources : ResourceBag.Zero;

        public static TooltipModel ForBuilding(BuildingDef def, string title, string hotkey, IPlayerStateView p, ResourceBag cost)
        {
            // full Turkish name (catalog labels are shortened for the grid button, e.g. "Gözetleme" for the watch tower)
            var m = new TooltipModel { Title = def != null ? UiNames.BuildingName(def.id, title) : title, Hotkey = hotkey, HasCost = true, Cost = cost, Have = HaveOf(p), Time = def != null ? def.build_time : 0f, Description = UiNames.Description(def?.id, def?.description) };
            if (def == null) return m;
            if (def.pop_bonus > 0) m.Stats.Add("Nüfus +" + def.pop_bonus);
            if (def.hp > 0) m.Stats.Add("Can " + def.hp);
            string defense = InfoStatRows.DefenseRow(def);
            if (defense.Length > 0) m.Stats.Add(defense);
            AddAgeReq(m, def.age, p);
            if (def.requires != null)
                foreach (var req in def.requires)
                    if (!string.IsNullOrEmpty(req)) m.Reqs.Add(new TooltipReq(ReqPrefix + UiNames.RequirementName(req), p != null && p.HasRequiredBuilding(req)));
            return m;
        }

        public static TooltipModel ForUnit(UnitDef def, string title, string hotkey, IPlayerStateView p)
        {
            var m = new TooltipModel { Title = title, Hotkey = hotkey, HasCost = true, Cost = def.CostBag, Have = HaveOf(p), Time = def.train_time, Description = UiNames.Description(def.id, def.description) };
            m.Stats.Add("Can " + def.hp);
            if (def.damage > 0)
            {
                m.Stats.Add("Saldırı " + def.damage);
                m.Stats.Add("Menzil " + Num(def.range));
            }
            m.Stats.Add("Hız " + Num(def.speed));
            AddAgeReq(m, def.age, p);
            return m;
        }

        public static TooltipModel ForTech(TechDef def, string title, string hotkey, IPlayerStateView p)
        {
            var m = new TooltipModel { Title = title, Hotkey = hotkey, HasCost = true, Cost = def.CostBag, Have = HaveOf(p), Time = def.time, Description = UiNames.Description(def.id, def.description) };
            AddAgeReq(m, def.requires_age, p);
            if (def.requires != null)
                foreach (var req in def.requires)
                    if (!string.IsNullOrEmpty(req)) m.Reqs.Add(new TooltipReq(ReqPrefix + UiNames.RequirementName(req), p != null && (p.HasTech(req) || p.HasRequiredBuilding(req))));
            return m;
        }
    }

    /// <summary>
    /// Gold-framed dark info card shown while hovering an action-grid button. Self-builds under the root canvas on first use
    /// (the baked HUD is never rebuilt). Never blocks raycasts.
    /// </summary>
    public class TooltipUI : MonoBehaviour
    {
        const float Width = 360f;
        const float Pad = 8f;
        const float Border = 2f;

        static TooltipUI _instance;
        public static TooltipUI Instance => _instance;

        RectTransform _panel;
        TextMeshProUGUI _text;
        Canvas _canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _instance = null;

        /// <summary>Gets or creates the tooltip under <paramref name="anchor"/>'s root canvas.</summary>
        public static TooltipUI Ensure(Component anchor, TMP_FontAsset font)
        {
            if (_instance != null && _instance._canvas != null) return _instance;
            var canvas = anchor.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            canvas = canvas.rootCanvas;
            var go = new GameObject("TooltipUI", typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            var ui = go.AddComponent<TooltipUI>();
            ui.Build(canvas, font);
            _instance = ui;
            return ui;
        }

        void Build(Canvas canvas, TMP_FontAsset font)
        {
            _canvas = canvas;
            var rootRt = (RectTransform)transform;
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one; rootRt.offsetMin = rootRt.offsetMax = Vector2.zero;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            _panel = (RectTransform)panel.transform;
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
            _panel.pivot = new Vector2(0.5f, 0f);
            var border = panel.GetComponent<Image>();
            border.color = new Color(0.85f, 0.68f, 0.25f, 1f);
            border.raycastTarget = false;

            var inner = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(panel.transform, false);
            var irt = (RectTransform)inner.transform;
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(Border, Border); irt.offsetMax = new Vector2(-Border, -Border);
            var bg = inner.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.05f, 0.04f, 0.96f);
            bg.raycastTarget = false;

            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(panel.transform, false);
            _text = tgo.AddComponent<TextMeshProUGUI>();
            if (font != null) _text.font = font;
            _text.fontSize = 15;
            _text.richText = true;
            _text.raycastTarget = false;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.textWrappingMode = TextWrappingModes.Normal;
            _text.overflowMode = TextOverflowModes.Overflow;   // never cut text: the panel height follows the wrapped text
            var trt = _text.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(Pad + Border, Pad + Border); trt.offsetMax = new Vector2(-(Pad + Border), -(Pad + Border));
            panel.SetActive(false);
        }

        public void Show(string richText, RectTransform anchor)
        {
            if (_panel == null || anchor == null || string.IsNullOrEmpty(richText)) { Hide(); return; }
            _text.text = richText;
            float inner = Width - 2f * (Pad + Border);
            float h = _text.GetPreferredValues(richText, inner, 0f).y + 2f * (Pad + Border);
            _panel.sizeDelta = new Vector2(Width, h);

            var canvasRt = (RectTransform)_canvas.transform;
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            var corners = new Vector3[4];
            anchor.GetWorldCorners(corners);                           // 0 BL, 1 TL, 2 TR, 3 BR
            Vector3 topMid = (corners[1] + corners[2]) * 0.5f;
            Vector3 botMid = (corners[0] + corners[3]) * 0.5f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, RectTransformUtility.WorldToScreenPoint(cam, topMid), cam, out var top);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, RectTransformUtility.WorldToScreenPoint(cam, botMid), cam, out var bot);

            Rect r = canvasRt.rect;
            Vector2 pos = Place(top, bot, new Vector2(Width, h), r);
            _panel.anchoredPosition = pos - r.center;   // local space is pivot-relative, panel anchors sit at the canvas centre
            _panel.gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        /// <summary>Pure: bottom-centre position of the card, above the button when it fits, else below; clamped to the canvas.</summary>
        public static Vector2 Place(Vector2 buttonTop, Vector2 buttonBottom, Vector2 size, Rect canvas)
        {
            float x = Mathf.Clamp(buttonTop.x, canvas.xMin + size.x * 0.5f, canvas.xMax - size.x * 0.5f);
            float y = buttonTop.y + 6f;
            if (y + size.y > canvas.yMax) y = buttonBottom.y - 6f - size.y;
            y = Mathf.Max(y, canvas.yMin);
            return new Vector2(x, y);
        }

        public void Hide()
        {
            if (_panel != null && _panel.gameObject.activeSelf) _panel.gameObject.SetActive(false);
        }
    }
}
