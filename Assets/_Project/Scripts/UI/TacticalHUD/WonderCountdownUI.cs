using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Wonder victory banner: "Harika: P1 — 0:45 kaldı" in the owner's colour at the top centre, plus a feed
    /// notification when a countdown starts or is cancelled. Reads MatchController (host: computed, client: replicated).
    /// </summary>
    public class WonderCountdownUI : MonoBehaviour
    {
        static readonly Color P1Color = new Color(0.35f, 0.65f, 1f);
        static readonly Color P2Color = new Color(1f, 0.4f, 0.35f);

        TextMeshProUGUI _text;
        PlayerSlot _lastOwner = PlayerSlot.None;

        public static WonderCountdownUI Create(Transform canvas, TMP_FontAsset font = null)
        {
            // reuse if one already exists under this canvas (builder + runtime ensure must not double-create)
            var existing = canvas != null ? canvas.GetComponentInChildren<WonderCountdownUI>(true) : null;
            if (existing != null) return existing;
            var go = new GameObject("WonderCountdown", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -70f);
            rt.sizeDelta = new Vector2(520f, 36f);
            var ui = go.AddComponent<WonderCountdownUI>();
            ui._text = go.AddComponent<TextMeshProUGUI>();
            var f = font != null ? font : HudTypography.DefaultFont;
            if (f != null) ui._text.font = f;
            ui._text.fontSize = 22;
            ui._text.fontStyle = FontStyles.Bold;
            ui._text.alignment = TextAlignmentOptions.Center;
            ui._text.raycastTarget = false;
            ui._text.text = "";
            return ui;
        }

        public static string SlotName(PlayerSlot s) => s == PlayerSlot.P2 ? "P2" : "P1";
        public static Color SlotColor(PlayerSlot s) => s == PlayerSlot.P2 ? P2Color : P1Color;

        public static string Format(PlayerSlot owner, float remaining)
        {
            int sec = Mathf.CeilToInt(Mathf.Max(0f, remaining));
            return $"Harika: {SlotName(owner)} — {sec / 60}:{sec % 60:00} kaldı";
        }

        void Update()
        {
            var mc = MatchController.Instance;
            var owner = mc != null && !mc.IsOver ? mc.WonderOwner : PlayerSlot.None;
            if (owner != _lastOwner && !(mc != null && mc.IsOver)) Announce(_lastOwner, owner);   // wonder win ends the match: not a cancel
            _lastOwner = owner;
            if (_text == null) return;
            if (owner == PlayerSlot.None) { _text.text = ""; return; }
            _text.text = Format(owner, mc.WonderRemaining);
            _text.color = SlotColor(owner);
        }

        static void Announce(PlayerSlot before, PlayerSlot now)
        {
            var feed = NotificationFeedUI.Instance;
            if (feed == null) return;
            float t = Time.unscaledTime;
            if (now != PlayerSlot.None)
            {
                bool mine = now == GameAuthority.LocalSlot;
                string text = mine ? "Harikan tamamlandı! Ayakta tutarsan kazanırsın."
                    : $"{SlotName(now)} Harikasını tamamladı! Yık yoksa kaybedersin.";
                feed.Model.Post("wonder:start:" + (int)now, text, SlotColor(now), t);
            }
            else if (before != PlayerSlot.None)
                feed.Model.Post("wonder:cancel", $"{SlotName(before)} Harikası yıkıldı, geri sayım iptal.", new Color(1f, 0.85f, 0.4f), t);
        }
    }
}
