using TMPro;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Central crisp-typography helper for all Tactical HUD panels (7.27).
    /// Provides the high-resolution 2048x2048 Static Roboto SDF font (full Turkish charset + underlay)
    /// and enforces pixel-perfect canvas rendering and extraPadding to eliminate TMP blur/clipping.
    /// </summary>
    public static class HudTypography
    {
        public const string DefaultFontResourcePath = "Fonts/EmberfrontUI_Roboto SDF";

        private static TMP_FontAsset _cachedFont;
        private static bool _searched;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cachedFont = null;
            _searched = false;
        }

        public static TMP_FontAsset DefaultFont
        {
            get
            {
                if (_cachedFont != null) return _cachedFont;
                if (!_searched)
                {
                    _searched = true;
                    _cachedFont = Resources.Load<TMP_FontAsset>(DefaultFontResourcePath);
                }
                return _cachedFont;
            }
        }

        public static void ApplyToCanvas(Canvas canvas)
        {
            if (canvas == null) return;
            canvas.pixelPerfect = true;
            ApplyToHierarchy(canvas.transform);
        }

        public static void ApplyToHierarchy(Transform root)
        {
            if (root == null) return;
            var font = DefaultFont;
            var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                ApplyToText(texts[i], font);
            }
        }

        public static void ApplyToText(TextMeshProUGUI tmp, TMP_FontAsset font = null)
        {
            if (tmp == null) return;
            var targetFont = font != null ? font : DefaultFont;
            if (targetFont != null && tmp.font != targetFont)
            {
                tmp.font = targetFont;
            }
            tmp.extraPadding = true;
        }
    }
}
