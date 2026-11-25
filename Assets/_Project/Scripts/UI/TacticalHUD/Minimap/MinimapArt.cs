using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Procedural minimap sprites in the HUD language (HudFrameArt): charcoal plate, bronze/gold rim lit from the
    /// top-left, brass corner rivets. Icons are white shapes with a baked near-black outline, so tinting them with a
    /// team colour keeps the outline dark. Built once at runtime (no art files), safe in builds.
    /// </summary>
    public static class MinimapArt
    {
        /// <summary>Frame band width in sprite px (= UI units at 100 ppu): outline 2, gold rim 3, plate 7, hairline 1, lip 1.</summary>
        public const float FrameBorder = 14f;
        /// <summary>Corner radius of the outer medallion edge.</summary>
        public const float FrameRadius = 20f;

        static readonly Color Outline = new Color(0.05f, 0.04f, 0.03f, 1f);
        static readonly Color GoldLit = new Color(0.93f, 0.77f, 0.42f, 1f);
        static readonly Color GoldShade = new Color(0.50f, 0.38f, 0.18f, 1f);
        static readonly Color PlateHi = new Color(0.19f, 0.175f, 0.16f, 1f);
        static readonly Color PlateLo = new Color(0.085f, 0.08f, 0.075f, 1f);
        static readonly Color Lip = new Color(0.02f, 0.018f, 0.015f, 1f);
        static readonly Color IconOutline = new Color(0.06f, 0.05f, 0.04f, 1f);

        static Sprite _frame, _mask, _shadow, _dot, _square, _keep, _wonder, _diamond, _soft;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _frame = _mask = _shadow = _dot = _square = _keep = _wonder = _diamond = _soft = null; }

        // ── Frame pieces ───────────────────────────────────────────────

        /// <summary>Rounded-square medallion frame, 9-sliced, transparent centre.</summary>
        public static Sprite Frame()
        {
            if (_frame != null) return _frame;
            const int S = 64; const float H = S * 0.5f;
            var px = new Color32[S * S];
            float studOff = (H - FrameRadius) + (FrameRadius - 8.5f) * 0.7071f;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float p = x + 0.5f - H, q = y + 0.5f - H;
                float d = -RoundedBoxSdf(p, q, H, H, FrameRadius);   // depth inward from the outer edge
                if (d <= -0.5f || d >= FrameBorder + 0.5f) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }
                float lit = Mathf.Clamp01(0.5f + 0.5f * (q - p) / (Mathf.Abs(p) + Mathf.Abs(q) + 0.001f));   // top/left catch the light

                Color c;
                if (d < 2f) c = Outline;
                else if (d < 5f) { c = Color.Lerp(GoldShade, GoldLit, lit); if (d < 3f) c *= 0.82f; }
                else if (d < 12f)
                {
                    c = Color.Lerp(PlateHi, PlateLo, (d - 5f) / 7f);
                    c *= Mathf.Lerp(0.85f, 1.12f, lit);
                }
                else if (d < 13f) c = Color.Lerp(GoldShade, GoldLit, 1f - lit) * 0.95f;   // inner bevel: lit on the opposite side
                else c = Lip;

                // brass rivets in the plate band at the four corners
                float sx = Mathf.Abs(p) - studOff, sy = Mathf.Abs(q) - studOff;
                float r = Mathf.Sqrt(sx * sx + sy * sy);
                if (r < 3.0f)
                {
                    if (r < 1.1f) c = new Color(1f, 0.93f, 0.70f, 1f);
                    else if (r < 2.2f) c = new Color(0.78f, 0.62f, 0.32f, 1f);
                    else c = new Color(0.10f, 0.08f, 0.05f, 1f);
                }

                c.a = Mathf.Min(Mathf.Clamp01(d + 0.5f), Mathf.Clamp01(FrameBorder + 0.5f - d));
                px[y * S + x] = c;
            }
            return _frame = Make(S, S, px, new Vector4(24, 24, 24, 24), "MinimapFrame", false);
        }

        /// <summary>White rounded square for the map Mask (inner corner radius matches the frame's inner edge).</summary>
        public static Sprite MaskShape()
        {
            if (_mask != null) return _mask;
            const int S = 32; const float H = S * 0.5f;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = RoundedBoxSdf(x + 0.5f - H, y + 0.5f - H, H, H, 8f);
                px[y * S + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d));
            }
            return _mask = Make(S, S, px, new Vector4(10, 10, 10, 10), "MinimapMask", false);
        }

        /// <summary>Inner shadow / vignette: black at the edge fading to clear over ~26 px, 9-sliced.</summary>
        public static Sprite InnerShadow()
        {
            if (_shadow != null) return _shadow;
            const int S = 64; const float H = S * 0.5f;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = -RoundedBoxSdf(x + 0.5f - H, y + 0.5f - H, H, H, 8f);
                float a = d <= 0f ? 0f : 1f - Mathf.SmoothStep(0f, 1f, d / 26f);
                px[y * S + x] = new Color(0f, 0f, 0f, a * a);
            }
            return _shadow = Make(S, S, px, new Vector4(28, 28, 28, 28), "MinimapInnerShadow", false);
        }

        // ── Icons (32 px, mip-mapped: they are drawn at 4..16 px) ─────────

        public static Sprite Dot() => _dot != null ? _dot : (_dot = Icon("MinimapDot", 5f, (x, y) => Mathf.Sqrt(x * x + y * y) - 14.5f));
        public static Sprite Square() => _square != null ? _square : (_square = Icon("MinimapSquare", 5f, (x, y) => RoundedBoxSdf(x, y, 14f, 14f, 3.5f)));
        public static Sprite Diamond() => _diamond != null ? _diamond : (_diamond = Icon("MinimapDiamond", 5f, (x, y) => (Mathf.Abs(x) + Mathf.Abs(y) - 15f) * 0.7071f));

        /// <summary>Town centre: a little keep with three merlons.</summary>
        public static Sprite Keep() => _keep != null ? _keep : (_keep = Icon("MinimapKeep", 4f, (x, y) =>
        {
            float body = RoundedBoxSdf(x, y + 4.5f, 14f, 9.5f, 1.5f);
            float m1 = RoundedBoxSdf(x + 10f, y - 7f, 3.6f, 4.5f, 1f);
            float m2 = RoundedBoxSdf(x, y - 7f, 3.6f, 4.5f, 1f);
            float m3 = RoundedBoxSdf(x - 10f, y - 7f, 3.6f, 4.5f, 1f);
            return Mathf.Min(body, Mathf.Min(m1, Mathf.Min(m2, m3)));
        }));

        /// <summary>Wonder: eight-point rosette (square + diamond).</summary>
        public static Sprite Wonder() => _wonder != null ? _wonder : (_wonder = Icon("MinimapWonder", 4f, (x, y) =>
            Mathf.Min(RoundedBoxSdf(x, y, 10.5f, 10.5f, 1f), (Mathf.Abs(x) + Mathf.Abs(y) - 15.5f) * 0.7071f)));

        /// <summary>Soft disc without outline (trees, berries: subtle resource marks).</summary>
        public static Sprite SoftDot()
        {
            if (_soft != null) return _soft;
            const int S = 32; const float H = S * 0.5f;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float p = x + 0.5f - H, q = y + 0.5f - H;
                float a = Mathf.Clamp01((14.5f - Mathf.Sqrt(p * p + q * q)) / 6f);
                px[y * S + x] = new Color(1f, 1f, 1f, a);
            }
            return _soft = Make(S, S, px, Vector4.zero, "MinimapSoftDot", true);
        }

        // ── helpers ──────────────────────────────────────────────────

        /// <summary>Signed distance to a rounded box centred at 0 with half extents hx/hy (negative inside).</summary>
        public static float RoundedBoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - (hx - r), qy = Mathf.Abs(py) - (hy - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static Sprite Icon(string name, float outline, System.Func<float, float, float> sdf)
        {
            const int S = 32; const float H = S * 0.5f;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = sdf(x + 0.5f - H, y + 0.5f - H);
                float shape = Mathf.Clamp01(0.5f - d);               // outer edge of the outline
                float fill = Mathf.Clamp01(0.5f - (d + outline));    // white core
                Color c = Color.Lerp(IconOutline, Color.white, fill);
                c.a = shape;
                px[y * S + x] = c;
            }
            return Make(S, S, px, Vector4.zero, name, true);
        }

        static Sprite Make(int w, int h, Color32[] px, Vector4 border, string name, bool mips)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mips)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = name,
                hideFlags = HideFlags.DontSave
            };
            tex.SetPixels32(px);
            tex.Apply(mips, true);
            var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.name = name;
            s.hideFlags = HideFlags.DontSave;
            return s;
        }
    }
}
