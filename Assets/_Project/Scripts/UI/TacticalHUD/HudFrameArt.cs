using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Procedural AoE3-like frame sprites (wood plank border with iron corner plates, bronze slot rims,
    /// a cloth banner for the player flag). Built once at runtime, so no new art files and it works in builds.
    /// All sprites are 9-slice (sliced) with a transparent centre unless noted.
    /// </summary>
    public static class HudFrameArt
    {
        public static readonly Color P1Color = new Color(0.18f, 0.65f, 1.0f, 1f);   // matches TeamColor / RallyPoint
        public static readonly Color P2Color = new Color(1.0f, 0.22f, 0.22f, 1f);

        private static Sprite _wood, _slot, _cloth, _plate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _wood = null; _slot = null; _cloth = null; _plate = null; }

        public static Color TeamColor(Emberfront.Core.PlayerSlot slot)
            => slot == Emberfront.Core.PlayerSlot.P2 ? P2Color : P1Color;

        /// <summary>Thick wood frame (12 px border): dark outline, grained plank, bronze inner bevel, iron corner plates with rivets.</summary>
        public static Sprite WoodFrame()
        {
            if (_wood != null) return _wood;
            const int S = 48, B = 12;
            var tex = NewTex(S, S);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(S - 1 - x, S - 1 - y));
                bool corner = (x < B || x >= S - B) && (y < B || y >= S - B);
                Color c;
                if (d >= B) c = Color.clear;
                else if (d < 2) c = new Color(0.07f, 0.045f, 0.025f, 1f);
                else if (corner)
                {
                    // iron plate + rivet
                    int cx = x < B ? 6 : S - 7, cy = y < B ? 6 : S - 7;
                    float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float shade = 0.30f + 0.06f * ((x + y) % 3 == 0 ? 1 : 0);
                    c = new Color(shade, shade, shade + 0.03f, 1f);
                    if (d == 2) c = new Color(0.55f, 0.55f, 0.58f, 1f);
                    if (r < 2.2f) c = new Color(0.78f, 0.72f, 0.55f, 1f);
                    else if (r < 3.0f) c = new Color(0.15f, 0.15f, 0.16f, 1f);
                }
                else if (d < 10)
                {
                    bool horiz = y < B || y >= S - B;
                    float along = horiz ? x : y;
                    float across = horiz ? y : x;
                    float grain = 0.5f + 0.5f * Mathf.Sin(along * 0.45f + across * 2.1f + Mathf.Sin(along * 0.13f) * 2f);
                    float k = 0.78f + 0.26f * grain;
                    c = new Color(0.43f * k, 0.27f * k, 0.14f * k, 1f);
                    if (d == 2) c = Color.Lerp(c, new Color(0.75f, 0.55f, 0.32f, 1f), 0.6f);
                    if (d == 9) c *= 0.6f;
                    c.a = 1f;
                }
                else
                {
                    c = d == 10 ? new Color(0.92f, 0.76f, 0.38f, 1f) : new Color(0.55f, 0.40f, 0.17f, 1f);
                }
                px[y * S + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _wood = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
            _wood.name = "HudWoodFrame";
            return _wood;
        }

        /// <summary>Thin bronze/iron rim for buttons and slots (5 px border) with a light top-left bevel.</summary>
        public static Sprite SlotFrame()
        {
            if (_slot != null) return _slot;
            const int S = 24, B = 5;
            var tex = NewTex(S, S);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(S - 1 - x, S - 1 - y));
                Color c;
                if (d >= B) c = Color.clear;
                else if (d == 0) c = new Color(0.05f, 0.04f, 0.03f, 1f);
                else if (d == B - 1) c = new Color(0.12f, 0.09f, 0.05f, 0.9f);
                else
                {
                    bool lit = (y >= S - B) || (x < B && y >= B);   // top + left edges catch the light
                    c = lit ? new Color(0.86f, 0.70f, 0.38f, 1f) : new Color(0.50f, 0.38f, 0.18f, 1f);
                    if (d == 2) c *= 1.08f;
                    c.a = 1f;
                }
                px[y * S + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _slot = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
            _slot.name = "HudSlotFrame";
            return _slot;
        }

        /// <summary>Opaque dark plate (for the details box / portrait well), sliced with a 4 px soft edge.</summary>
        public static Sprite Plate()
        {
            if (_plate != null) return _plate;
            const int S = 16, B = 4;
            var tex = NewTex(S, S);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(S - 1 - x, S - 1 - y));
                float v = 0.75f + 0.25f * Mathf.Clamp01(d / (float)B);
                px[y * S + x] = new Color(v, v, v, 1f);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _plate = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
            _plate.name = "HudPlate";
            return _plate;
        }

        /// <summary>White swallow-tail banner cloth with soft folds (greyscale, tint it with the team colour). Simple sprite.</summary>
        public static Sprite BannerCloth()
        {
            if (_cloth != null) return _cloth;
            const int W = 40, H = 48;
            var tex = NewTex(W, H);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // swallow tail: notch cut into the bottom centre
                int fromBottom = y;
                int notch = 12 - Mathf.Abs(x - W / 2) * 12 / (W / 2);
                bool inside = fromBottom >= notch;
                if (!inside) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }
                int edge = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(H - 1 - y, fromBottom - notch));
                float fold = 0.86f + 0.14f * Mathf.Sin(x * 0.42f);
                Color c = new Color(fold, fold, fold, 1f);
                if (edge < 2) c = new Color(0.25f, 0.2f, 0.12f, 1f);           // dark hem
                else if (edge < 4) c = new Color(0.95f, 0.82f, 0.45f, 1f);      // gold trim
                // simple emblem: a light chevron in the middle
                int cx = x - W / 2; int cy = y - H / 2 - 2;
                if (edge >= 4 && Mathf.Abs(cy - (6 - Mathf.Abs(cx))) <= 1 && Mathf.Abs(cx) <= 8) c = new Color(1f, 0.95f, 0.75f, 1f);
                px[y * W + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _cloth = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 1f), 100f);
            _cloth.name = "HudBannerCloth";
            return _cloth;
        }

        private static Texture2D NewTex(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
        }
    }
}
