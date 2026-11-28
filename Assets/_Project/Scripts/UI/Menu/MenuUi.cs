using System;
using Emberfront.UI.TacticalHUD;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Emberfront.UI.Menu
{
    /// <summary>
    /// Small code-built uGUI kit for the main menu and the Esc menu, in the HUD's medieval style
    /// (dark ActionPanel plate + bronze outline, Gui_parts button2 crimson buttons, EmberfrontUI_Roboto SDF).
    /// </summary>
    public static class MenuUi
    {
        public static readonly Color Gold = new Color(1f, 0.85f, 0.34f, 1f);
        public static readonly Color Parchment = new Color(0.95f, 0.92f, 0.84f, 1f);
        public static readonly Color Muted = new Color(0.79f, 0.72f, 0.59f, 1f);
        public static readonly Color ErrorRed = new Color(1f, 0.45f, 0.38f, 1f);
        public static readonly Color Bronze = new Color(0.52f, 0.41f, 0.24f, 0.98f);

        static Sprite s_button, s_bar;

        public static Sprite ButtonSprite => s_button != null ? s_button : (s_button = FindSprite("button2"));
        public static Sprite BarSprite => s_bar != null ? s_bar : (s_bar = FindSprite("name_bar2"));

        static Sprite FindSprite(string name)
        {
            var s = UiSpriteCatalog.Get($"Gui_parts/{name}.png");
            if (s != null) return s;
            foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sp != null && sp.name == name) return sp;
            return null;
        }

        public static Canvas CreateCanvas(string name, int sortingOrder, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            canvas.pixelPerfect = true;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        public static Image FullScreenImage(string name, Transform parent, Color color, bool raycast = true)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(rt);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>Dark plate with a bronze outline and a darker header strip, like the result card.</summary>
        public static RectTransform Card(string name, Transform parent, Vector2 size, Vector2 pos = default)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            var dark = TopBarUI.ActionPanelDarkColor;
            img.color = new Color(dark.r, dark.g, dark.b, 0.97f);
            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = Bronze;
            outline.effectDistance = new Vector2(2f, -2f);
            return rt;
        }

        public static RectTransform Header(Transform card, float height = 64f)
        {
            var rt = Rect("Header", card, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, height));
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.105f, 0.10f, 0.98f);
            var line = Rect("AccentLine", card, new Vector2(0.5f, 1f), new Vector2(0f, -height), new Vector2(0f, 2f));
            line.anchorMin = new Vector2(0f, 1f);
            line.anchorMax = new Vector2(1f, 1f);
            line.sizeDelta = new Vector2(-28f, 2f);
            var li = line.gameObject.AddComponent<Image>();
            li.color = Gold;
            li.raycastTarget = false;
            return rt;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool bold = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            var font = HudTypography.DefaultFont;
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.extraPadding = true;
            t.raycastTarget = false;
            t.outlineWidth = 0.18f;
            t.outlineColor = new Color32(0, 0, 0, 220);
            return t;
        }

        public static TextMeshProUGUI StretchText(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool bold = false, float inset = 0f)
        {
            var t = Text(parent, name, text, size, color, align, bold);
            Stretch(t.rectTransform, inset);
            return t;
        }

        public static Button Button(Transform parent, string name, string label, Vector2 pos, Vector2 size, Action onClick,
            Vector2? anchor = null, float fontSize = 19f)
        {
            var rt = Rect(name, parent, anchor ?? new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            var sprite = ButtonSprite;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 2.2f;
                img.color = Color.white;
            }
            else img.color = new Color(0.55f, 0.14f, 0.14f, 0.96f);

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = new Color(1.06f, 0.96f, 0.92f, 1f);
            cb.highlightedColor = new Color(1.26f, 1.14f, 1.08f, 1f);
            cb.pressedColor = new Color(0.78f, 0.70f, 0.68f, 1f);
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(0.45f, 0.42f, 0.42f, 0.8f);
            btn.colors = cb;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var txt = StretchText(rt, "Txt", label, fontSize, new Color(1f, 0.96f, 0.88f, 1f), TextAlignmentOptions.Center, true, 6f);
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            return btn;
        }

        public static void SetLabel(Button b, string label)
        {
            var t = b != null ? b.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            if (t != null) t.text = label;
        }

        public static TMP_InputField InputField(Transform parent, string name, Vector2 pos, Vector2 size, string placeholder)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.14f, 0.13f, 0.15f, 1f);
            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = Bronze;
            outline.effectDistance = new Vector2(1f, -1f);

            var area = Rect("TextArea", rt, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(12f, 4f); area.offsetMax = new Vector2(-12f, -4f);
            area.gameObject.AddComponent<RectMask2D>();

            var ph = StretchText(area, "Placeholder", placeholder, 20f, new Color(0.6f, 0.58f, 0.55f, 0.8f), TextAlignmentOptions.MidlineLeft);
            ph.fontStyle = FontStyles.Italic;
            ph.outlineWidth = 0f;
            var txt = StretchText(area, "Text", "", 20f, Color.white, TextAlignmentOptions.MidlineLeft);
            txt.outlineWidth = 0f;

            var field = rt.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = img;
            field.textViewport = area;
            field.textComponent = txt;
            field.placeholder = ph;
            if (txt.font != null) field.fontAsset = txt.font;
            field.pointSize = 20f;
            field.characterLimit = Emberfront.Network.Bootstrap.MatchLaunch.MaxRoomLength;
            field.lineType = TMP_InputField.LineType.SingleLine;
            return field;
        }

        /// <summary>"Label ........ [====o----] 80%" row; the returned slider runs 0..1.</summary>
        public static Slider SliderRow(Transform parent, string label, float y, float width, float value, Action<float> onChanged)
        {
            var row = Rect("Row_" + label, parent, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(width, 40f));
            var lbl = Text(row, "Label", label, 19f, Parchment, TextAlignmentOptions.MidlineLeft, true);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0.34f, 1f);
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;

            var pct = Text(row, "Value", "", 18f, Gold, TextAlignmentOptions.MidlineRight, true);
            var prt = pct.rectTransform;
            prt.anchorMin = new Vector2(0.86f, 0f); prt.anchorMax = new Vector2(1f, 1f);
            prt.offsetMin = prt.offsetMax = Vector2.zero;

            var sliderGo = DefaultControls.CreateSlider(new DefaultControls.Resources());
            sliderGo.name = "Slider";
            sliderGo.transform.SetParent(row, false);
            var srt = (RectTransform)sliderGo.transform;
            srt.anchorMin = new Vector2(0.36f, 0.5f); srt.anchorMax = new Vector2(0.84f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = Vector2.zero;
            srt.sizeDelta = new Vector2(0f, 18f);

            foreach (var img in sliderGo.GetComponentsInChildren<Image>(true))
            {
                switch (img.gameObject.name)
                {
                    case "Background": img.color = new Color(0.06f, 0.055f, 0.06f, 1f); break;
                    case "Fill": img.color = new Color(0.72f, 0.24f, 0.18f, 1f); break;
                    case "Handle": img.color = Gold; break;
                }
            }
            var handle = sliderGo.transform.Find("Handle Slide Area/Handle") as RectTransform;
            if (handle != null) handle.sizeDelta = new Vector2(18f, 0f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = value;
            pct.text = Mathf.RoundToInt(value * 100f) + "%";
            slider.onValueChanged.AddListener(v =>
            {
                pct.text = Mathf.RoundToInt(v * 100f) + "%";
                onChanged?.Invoke(v);
            });
            return slider;
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>Master / Müzik / Oyun sesleri sliders bound to GameAudioSettings (shared by the main menu and the Esc menu).</summary>
    public static class VolumeSettingsPanel
    {
        public static RectTransform Build(Transform parent, Action onBack)
        {
            var card = MenuUi.Card("SettingsCard", parent, new Vector2(560f, 360f));
            var header = MenuUi.Header(card);
            MenuUi.StretchText(header, "Title", "AYARLAR", 30f, MenuUi.Gold, TMPro.TextAlignmentOptions.Center, true);

            var v = GameAudioSettings.Current;
            Slider master = null, music = null, sfx = null;
            void Changed(float _)
            {
                if (master == null || music == null || sfx == null) return;
                GameAudioSettings.Set(new AudioVolumes(master.value, music.value, sfx.value));
            }
            master = MenuUi.SliderRow(card, "Ana Ses", -100f, 480f, v.Master, Changed);
            music = MenuUi.SliderRow(card, "Müzik", -150f, 480f, v.Music, Changed);
            // no AudioMixer: this scales the AudioListener = every non-music sound (SFX, voices, ambience), so name it that
            sfx = MenuUi.SliderRow(card, "Oyun sesleri", -200f, 480f, v.Sfx, Changed);

            // "AI tehdit önerileri: Açık/Kapalı" (proactive threat card of the AI Commander), PlayerPrefs, default on
            var aiRow = MenuUi.Rect("Row_AiThreat", card, new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(480f, 40f));
            var aiLbl = MenuUi.Text(aiRow, "Label", "AI tehdit önerileri", 19f, MenuUi.Parchment, TMPro.TextAlignmentOptions.MidlineLeft, true);
            aiLbl.rectTransform.anchorMin = new Vector2(0f, 0f); aiLbl.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            aiLbl.rectTransform.offsetMin = aiLbl.rectTransform.offsetMax = Vector2.zero;
            UnityEngine.UI.Button aiBtn = null;
            string AiLabel() => Emberfront.UI.AiCommander.AiThreatSettings.Enabled ? "Açık" : "Kapalı";
            aiBtn = MenuUi.Button(aiRow, "AiThreatToggle", AiLabel(), Vector2.zero, new Vector2(140f, 40f), () =>
            {
                Emberfront.UI.AiCommander.AiThreatSettings.Enabled = !Emberfront.UI.AiCommander.AiThreatSettings.Enabled;
                MenuUi.SetLabel(aiBtn, AiLabel());
            }, new Vector2(1f, 0.5f));

            MenuUi.Button(card, "BackBtn", "Geri", new Vector2(0f, 28f), new Vector2(200f, 50f), onBack, new Vector2(0.5f, 0f));
            card.pivot = new Vector2(0.5f, 0.5f);
            return card;
        }
    }
}
