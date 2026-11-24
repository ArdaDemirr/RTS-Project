using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.UI
{
    // Values 0..5 are kept stable; new kinds are appended.
    public enum CursorKind : byte
    {
        Default = 0,
        Attack = 1,   // crossed swords
        Gather = 2,   // generic gather = pickaxe
        Build = 3,    // hammer
        Move = 4,     // ring + dot
        Invalid = 5,  // red ring + slash
        Chop = 6,     // axe (trees)
        Mine = 7,     // pickaxe (gold / stone)
        Harvest = 8,  // sickle (food: farms, berries, carcasses)
        Hunt = 9,     // spear (huntable animals)
        Shoot = 10,   // bow / ranged attack crosshair
        Select = 11,  // hand (hovering selectable unit/building)
        MoveAlt = 12, // 2nd frame of right-click move animation
        Valid = 13    // silver pointer with green arrow (valid placement)
    }

    /// <summary>
    /// Procedural cursor textures (no image assets). Authored on a 64x64 grid, rasterised at 4x
    /// supersampling and box-filtered down to Size x Size. Every cursor gets a dark outline and a soft drop shadow.
    /// Tools are drawn upright (head up) and rotated so the working tip points up-left.
    /// </summary>
    public static class CursorArt
    {
        public const int Size = 48;
        const int Grid = 64;     // authoring grid
        const int Super = 4;     // supersample factor

        static readonly Dictionary<CursorKind, Texture2D> _cache = new Dictionary<CursorKind, Texture2D>();
        static readonly HashSet<CursorKind> _assetBacked = new HashSet<CursorKind>();

        static string ResourceName(CursorKind kind)
        {
            switch (kind)
            {
                case CursorKind.Default: return "Cursors/G_Cursor_Basic";
                case CursorKind.Select: return "Cursors/G_Cursor_Hand";
                case CursorKind.Attack: return "Cursors/G_Cursor_Attack_R";
                case CursorKind.Shoot: return "Cursors/G_Cursor_shoot";
                case CursorKind.Move: return "Cursors/G_Cursor_Move1";
                case CursorKind.MoveAlt: return "Cursors/G_Cursor_Move2";
                case CursorKind.Valid: return "Cursors/G_Cursor_Basic2_G";
                case CursorKind.Invalid: return "Cursors/G_Cursor_Basic2_R";
                // Preserve classic procedural tool cursors (axe, pickaxe, sickle, spear, hammer)
                case CursorKind.Gather:
                case CursorKind.Chop:
                case CursorKind.Mine:
                case CursorKind.Harvest:
                case CursorKind.Hunt:
                case CursorKind.Build:
                default:
                    return null;
            }
        }

        // Palette
        static readonly Color32 Steel = new Color32(206, 214, 224, 255);
        static readonly Color32 SteelHi = new Color32(244, 248, 252, 255);
        static readonly Color32 SteelDk = new Color32(120, 130, 146, 255);
        static readonly Color32 Wood = new Color32(150, 96, 50, 255);
        static readonly Color32 WoodHi = new Color32(196, 140, 84, 255);
        static readonly Color32 WoodDk = new Color32(98, 58, 28, 255);
        static readonly Color32 Gold = new Color32(240, 190, 60, 255);
        static readonly Color32 Green = new Color32(70, 230, 120, 255);
        static readonly Color32 Red = new Color32(232, 56, 50, 255);
        static readonly Color32 White = new Color32(250, 250, 250, 255);
        static readonly Color32 OutlineCol = new Color32(20, 18, 24, 255);

        const float ToolTilt = 45f; // degrees counter-clockwise

        /// <summary>Authoring-grid point of the working tip for tool cursors (in unrotated local space).</summary>
        static Vector2 ToolTip(CursorKind kind)
        {
            switch (kind)
            {
                case CursorKind.Chop: return Rot(12, 18, ToolTilt);
                case CursorKind.Gather:
                case CursorKind.Mine: return Rot(10, 22, ToolTilt);
                case CursorKind.Harvest: return Rot(4, 31, ToolTilt);
                case CursorKind.Build: return Rot(16, 16, ToolTilt);
                case CursorKind.Hunt: return Rot(32, 2, ToolTilt);
                case CursorKind.Attack: return new Vector2(10, 10);
                case CursorKind.Shoot: return new Vector2(32, 32);
                case CursorKind.Select: return new Vector2(18, 8);
                case CursorKind.Valid: return new Vector2(18, 6);
                case CursorKind.Move:
                case CursorKind.MoveAlt:
                case CursorKind.Invalid: return new Vector2(32, 32);
                default: return new Vector2(18, 6);
            }
        }

        /// <summary>Hotspot in pixels from the top-left of the texture (what Cursor.SetCursor expects).</summary>
        public static Vector2 Hotspot(CursorKind kind)
        {
            var p = ToolTip(kind) * (Size / (float)Grid);
            return new Vector2(Mathf.Clamp(Mathf.Round(p.x), 0, Size - 1), Mathf.Clamp(Mathf.Round(p.y), 0, Size - 1));
        }

        /// <summary>Hotspot scaled to the actual active texture dimensions (e.g. 96x96 silver pack vs 64x64 procedural).</summary>
        public static Vector2 HotspotForTexture(CursorKind kind, Texture2D tex)
        {
            if (tex == null || tex.width <= 0 || tex.height <= 0) return Hotspot(kind);
            var p = ToolTip(kind);
            float sx = tex.width / (float)Grid;
            float sy = tex.height / (float)Grid;
            return new Vector2(Mathf.Clamp(Mathf.Round(p.x * sx), 0, tex.width - 1), Mathf.Clamp(Mathf.Round(p.y * sy), 0, tex.height - 1));
        }

        /// <summary>Cached texture for a kind: uses silver pack textures for pointer/hand/attack/shoot/move/valid/invalid, procedural tools for gather/build.</summary>
        public static Texture2D Get(CursorKind kind)
        {
            if (_cache.TryGetValue(kind, out var tex) && tex != null) return tex;

            var res = ResourceName(kind);
            if (!string.IsNullOrEmpty(res))
            {
                var pack = Resources.Load<Texture2D>(res);
                if (pack != null)
                {
                    _cache[kind] = pack;
                    _assetBacked.Add(kind);
                    return pack;
                }
            }

            tex = Generate(kind);
            _cache[kind] = tex;
            return tex;
        }

        /// <summary>Destroys cached procedural textures (never destroys Resources asset textures).</summary>
        public static void ClearCache()
        {
            foreach (var kv in _cache)
            {
                if (kv.Value == null || _assetBacked.Contains(kv.Key)) continue;
                if (Application.isPlaying) Object.Destroy(kv.Value); else Object.DestroyImmediate(kv.Value);
            }
            _cache.Clear();
            _assetBacked.Clear();
        }

        /// <summary>Rotates a grid point about the grid centre; positive degrees = counter-clockwise on screen.</summary>
        static Vector2 Rot(float x, float y, float deg)
        {
            float dx = x - 32f, dy = y - 32f;
            float r = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(32f + dx * c + dy * s, 32f - dx * s + dy * c);
        }

        static void Handle(Canvas c, float x, float y0, float y1, float w)
        {
            c.Line(x, y0, x, y1, w, Wood);
            c.Line(x + w * 0.28f, y0, x + w * 0.28f, y1, w * 0.3f, WoodDk);
            c.Line(x - w * 0.22f, y0 - 1f, x - w * 0.22f, y1 + 1f, w * 0.26f, WoodHi);
        }

        static void Sword(Canvas c, float deg)
        {
            c.Deg = deg;
            c.Polygon(new[] { V(32, 3), V(36.5f, 11), V(36.5f, 40), V(27.5f, 40), V(27.5f, 11) }, Steel);
            c.Polygon(new[] { V(32, 3), V(32, 40), V(27.5f, 40), V(27.5f, 11) }, SteelHi);
            c.Line(32, 8, 32, 39, 1f, SteelDk);
            c.Polygon(new[] { V(21, 39), V(43, 39), V(43, 44), V(21, 44) }, Gold);
            c.Polygon(new[] { V(29.5f, 44), V(34.5f, 44), V(34.5f, 54), V(29.5f, 54) }, Wood);
            c.Disc(32, 57, 3.4f, Gold);
            c.Disc(32, 41.5f, 1.6f, Red);
        }

        static Vector2 V(float x, float y) => new Vector2(x, y);

        /// <summary>Builds a fresh, uncached texture.</summary>
        public static Texture2D Generate(CursorKind kind)
        {
            var c = new Canvas();
            switch (kind)
            {
                case CursorKind.Attack: // crossed swords
                    Sword(c, 45f);
                    Sword(c, -45f);
                    break;

                case CursorKind.Chop: // axe
                    c.Deg = ToolTilt;
                    Handle(c, 32, 58, 12, 5f);
                    c.Polygon(new[] { V(32, 11), V(24, 12), V(15, 8), V(12, 18), V(15, 28), V(24, 26), V(32, 27) }, Steel);
                    c.Polygon(new[] { V(32, 11), V(24, 12), V(15, 8), V(18, 18), V(32, 18) }, SteelHi);
                    c.Polygon(new[] { V(32, 14), V(38, 14), V(38, 24), V(32, 24) }, SteelDk);
                    c.Line(15, 9, 12.5f, 18, 1.4f, White);
                    break;

                case CursorKind.Gather: // pickaxe (generic gather)
                case CursorKind.Mine:
                    c.Deg = ToolTilt;
                    Handle(c, 32, 58, 10, 5f);
                    c.Polygon(new[]
                    {
                        V(10, 22), V(14, 16), V(22, 12), V(32, 10), V(42, 12), V(50, 16), V(54, 22),
                        V(46, 18), V(38, 16), V(32, 15.5f), V(26, 16), V(18, 18)
                    }, Steel);
                    c.Polyline(new[] { V(11, 20), V(15, 15.5f), V(22, 12.5f), V(32, 10.5f) }, 1.4f, SteelHi);
                    c.Polygon(new[] { V(28.5f, 9), V(35.5f, 9), V(35.5f, 19.5f), V(28.5f, 19.5f) }, SteelDk);
                    break;

                case CursorKind.Harvest: // sickle
                    c.Deg = ToolTilt;
                    Handle(c, 34, 59, 32, 5f);
                    {
                        const int n = 10;
                        for (int i = 0; i < n; i++)
                        {
                            float a0 = Mathf.Lerp(0f, -170f, i / (float)n) * Mathf.Deg2Rad;
                            float a1 = Mathf.Lerp(0f, -170f, (i + 1) / (float)n) * Mathf.Deg2Rad;
                            float t = i / (float)n;
                            c.Line(20 + 16 * Mathf.Cos(a0), 34 + 16 * Mathf.Sin(a0),
                                   20 + 16 * Mathf.Cos(a1), 34 + 16 * Mathf.Sin(a1),
                                   Mathf.Lerp(6f, 2.2f, t), Steel);
                        }
                        // highlight along the outer edge
                        for (int i = 1; i < 8; i++)
                        {
                            float a0 = Mathf.Lerp(0f, -170f, i / 10f) * Mathf.Deg2Rad;
                            float a1 = Mathf.Lerp(0f, -170f, (i + 1) / 10f) * Mathf.Deg2Rad;
                            c.Line(20 + 17.2f * Mathf.Cos(a0), 34 + 17.2f * Mathf.Sin(a0),
                                   20 + 17.2f * Mathf.Cos(a1), 34 + 17.2f * Mathf.Sin(a1), 1.2f, SteelHi);
                        }
                    }
                    c.Disc(34, 33, 3f, SteelDk);
                    break;

                case CursorKind.Build: // hammer
                    c.Deg = ToolTilt;
                    Handle(c, 32, 58, 20, 5f);
                    c.Polygon(new[] { V(16, 8), V(48, 8), V(48, 24), V(16, 24) }, Steel);
                    c.Polygon(new[] { V(16, 8), V(48, 8), V(48, 12), V(16, 12) }, SteelHi);
                    c.Polygon(new[] { V(16, 8), V(23, 8), V(23, 24), V(16, 24) }, SteelDk);
                    c.Polygon(new[] { V(48, 11), V(54, 13), V(54, 19), V(48, 21) }, SteelDk);
                    c.Line(26, 16, 44, 16, 1.2f, SteelDk);
                    break;

                case CursorKind.Hunt: // spear with red tassel
                    c.Deg = ToolTilt;
                    Handle(c, 32, 61, 14, 4f);
                    c.Polygon(new[] { V(32, 1), V(37.5f, 11), V(36, 18), V(28, 18), V(26.5f, 11) }, Steel);
                    c.Polygon(new[] { V(32, 1), V(32, 18), V(28, 18), V(26.5f, 11) }, SteelHi);
                    c.Polygon(new[] { V(28, 18), V(36, 18), V(40, 28), V(32, 24), V(24, 28) }, Red);
                    c.Line(32, 18, 32, 20, 3f, SteelDk);
                    break;

                case CursorKind.Move: // target ring + dot
                    c.Ring(32, 32, 21f, 14.5f, Green);
                    c.Disc(32, 32, 4.5f, Green);
                    break;

                case CursorKind.MoveAlt: // expanded pulse ring
                    c.Ring(32, 32, 25f, 19f, Green);
                    c.Disc(32, 32, 5.5f, Gold);
                    break;

                case CursorKind.Shoot: // ranged crosshair
                    c.Ring(32, 32, 19f, 14f, Red);
                    c.Line(32, 6, 32, 22, 3.5f, Red);
                    c.Line(32, 42, 32, 58, 3.5f, Red);
                    c.Line(6, 32, 22, 32, 3.5f, Red);
                    c.Line(42, 32, 58, 32, 3.5f, Red);
                    c.Disc(32, 32, 3.5f, Gold);
                    break;

                case CursorKind.Select: // hand pointer
                    c.Polygon(new[] { V(22, 10), V(29, 10), V(29, 32), V(44, 28), V(47, 46), V(38, 56), V(20, 56), V(15, 40), V(22, 32) }, Gold);
                    break;

                case CursorKind.Valid: // green pointer arrow
                    c.Polygon(new[] { V(12, 6), V(12, 48), V(24, 38), V(32, 54), V(39, 50), V(31, 35), V(45, 35) }, Green);
                    break;

                case CursorKind.Invalid: // red ring with slash
                    c.Ring(32, 32, 21f, 14.5f, Red);
                    c.Line(19, 19, 45, 45, 6.5f, Red);
                    break;

                default: // arrow
                    c.Polygon(new[]
                    {
                        V(3, 3), V(3, 47), V(14, 37), V(22, 55), V(30, 51), V(22, 34), V(37, 34)
                    }, White);
                    c.Polygon(new[] { V(3, 3), V(3, 47), V(7, 43.5f), V(7, 12) }, SteelHi);
                    c.Polygon(new[] { V(22, 34), V(37, 34), V(34, 31), V(20, 31) }, Steel);
                    break;
            }
            return c.ToTexture(OutlineCol);
        }

        /// <summary>High-res binary raster in authoring coordinates; outline/shadow/downsample happen in ToTexture.</summary>
        sealed class Canvas
        {
            const int N = Size * Super;
            const float K = N / (float)Grid;           // grid unit -> hi-res px
            readonly Color32[] _fill = new Color32[N * N];
            public float Deg;                           // rotation applied to subsequent shapes

            Vector2 P(float x, float y)
            {
                var r = Deg == 0f ? new Vector2(x, y) : Rot(x, y, Deg);
                return new Vector2(r.x * K, r.y * K);
            }

            static float SegDist(float px, float py, float ax, float ay, float bx, float by)
            {
                float dx = bx - ax, dy = by - ay;
                float len2 = dx * dx + dy * dy;
                float t = len2 <= 0f ? 0f : Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / len2);
                float qx = ax + t * dx - px, qy = ay + t * dy - py;
                return Mathf.Sqrt(qx * qx + qy * qy);
            }

            public void Line(float x0, float y0, float x1, float y1, float thickness, Color32 col)
            {
                var a = P(x0, y0); var b = P(x1, y1);
                float r = thickness * 0.5f * K;
                int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r - 1));
                int maxX = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r + 1));
                int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r - 1));
                int maxY = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r + 1));
                for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                        if (SegDist(x + 0.5f, y + 0.5f, a.x, a.y, b.x, b.y) <= r) _fill[y * N + x] = col;
            }

            public void Polyline(Vector2[] pts, float thickness, Color32 col)
            {
                for (int i = 0; i + 1 < pts.Length; i++) Line(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, thickness, col);
            }

            public void Disc(float cx, float cy, float radius, Color32 col)
            {
                var c = P(cx, cy);
                float r = radius * K;
                int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - r - 1)), maxX = Mathf.Min(N - 1, Mathf.CeilToInt(c.x + r + 1));
                int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - r - 1)), maxY = Mathf.Min(N - 1, Mathf.CeilToInt(c.y + r + 1));
                for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        float dx = x + 0.5f - c.x, dy = y + 0.5f - c.y;
                        if (dx * dx + dy * dy <= r * r) _fill[y * N + x] = col;
                    }
            }

            public void Ring(float cx, float cy, float outer, float inner, Color32 col)
            {
                var c = P(cx, cy);
                float ro = outer * K, ri = inner * K;
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float dx = x + 0.5f - c.x, dy = y + 0.5f - c.y;
                        float d2 = dx * dx + dy * dy;
                        if (d2 <= ro * ro && d2 >= ri * ri) _fill[y * N + x] = col;
                    }
            }

            public void Polygon(Vector2[] poly, Color32 col)
            {
                var p = new Vector2[poly.Length];
                float minXf = float.MaxValue, minYf = float.MaxValue, maxXf = float.MinValue, maxYf = float.MinValue;
                for (int i = 0; i < poly.Length; i++)
                {
                    p[i] = P(poly[i].x, poly[i].y);
                    minXf = Mathf.Min(minXf, p[i].x); maxXf = Mathf.Max(maxXf, p[i].x);
                    minYf = Mathf.Min(minYf, p[i].y); maxYf = Mathf.Max(maxYf, p[i].y);
                }
                int minX = Mathf.Max(0, Mathf.FloorToInt(minXf)), maxX = Mathf.Min(N - 1, Mathf.CeilToInt(maxXf));
                int minY = Mathf.Max(0, Mathf.FloorToInt(minYf)), maxY = Mathf.Min(N - 1, Mathf.CeilToInt(maxYf));
                for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                        if (Inside(p, x + 0.5f, y + 0.5f)) _fill[y * N + x] = col;
            }

            static bool Inside(Vector2[] p, float x, float y)
            {
                bool inside = false;
                for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                {
                    if ((p[i].y > y) != (p[j].y > y) &&
                        x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                        inside = !inside;
                }
                return inside;
            }

            /// <summary>Dilates the filled mask by radius (hi-res px) into a bool mask.</summary>
            bool[] Dilate(int radius)
            {
                var mask = new bool[N * N];
                var offs = new List<Vector2Int>();
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                        if (dx * dx + dy * dy <= radius * radius) offs.Add(new Vector2Int(dx, dy));

                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        if (_fill[y * N + x].a == 0) continue;
                        mask[y * N + x] = true;
                        // only boundary pixels need to stamp the disc
                        bool edge = x == 0 || y == 0 || x == N - 1 || y == N - 1 ||
                                    _fill[y * N + x - 1].a == 0 || _fill[y * N + x + 1].a == 0 ||
                                    _fill[(y - 1) * N + x].a == 0 || _fill[(y + 1) * N + x].a == 0;
                        if (!edge) continue;
                        for (int i = 0; i < offs.Count; i++)
                        {
                            int nx = x + offs[i].x, ny = y + offs[i].y;
                            if (nx < 0 || ny < 0 || nx >= N || ny >= N) continue;
                            mask[ny * N + nx] = true;
                        }
                    }
                return mask;
            }

            public Texture2D ToTexture(Color32 outlineCol)
            {
                int outlineR = Mathf.RoundToInt(1.5f * Super);  // ~1.5 px outline in final pixels
                int shadowOff = 2 * Super;                       // 2 px shadow offset
                var outlineMask = Dilate(outlineR);

                // Composite at hi-res into premultiplied float RGBA.
                var comp = new float[N * N * 4];
                const float shadowA = 0.35f;
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        int sx = x - shadowOff, sy = y - shadowOff;
                        if (sx >= 0 && sy >= 0 && sx < N && sy < N && outlineMask[sy * N + sx])
                            comp[(y * N + x) * 4 + 3] = shadowA; // black, premultiplied rgb = 0
                    }
                for (int i = 0; i < N * N; i++)
                {
                    if (outlineMask[i])
                    {
                        comp[i * 4] = outlineCol.r / 255f; comp[i * 4 + 1] = outlineCol.g / 255f;
                        comp[i * 4 + 2] = outlineCol.b / 255f; comp[i * 4 + 3] = 1f;
                    }
                    var f = _fill[i];
                    if (f.a != 0)
                    {
                        comp[i * 4] = f.r / 255f; comp[i * 4 + 1] = f.g / 255f;
                        comp[i * 4 + 2] = f.b / 255f; comp[i * 4 + 3] = 1f;
                    }
                }

                // Box downsample (premultiplied) -> straight alpha output.
                var outPx = new Color32[Size * Size];
                float inv = 1f / (Super * Super);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float r = 0, g = 0, b = 0, a = 0;
                        for (int sy = 0; sy < Super; sy++)
                            for (int sx = 0; sx < Super; sx++)
                            {
                                int idx = ((y * Super + sy) * N + (x * Super + sx)) * 4;
                                r += comp[idx]; g += comp[idx + 1]; b += comp[idx + 2]; a += comp[idx + 3];
                            }
                        r *= inv; g *= inv; b *= inv; a *= inv;
                        if (a > 0.0001f) { r /= a; g /= a; b /= a; }
                        outPx[(Size - 1 - y) * Size + x] = new Color32(
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f)); // Texture2D rows run bottom-up
                    }

                var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Cursor"
                };
                tex.SetPixels32(outPx);
                tex.Apply(false, false); // keep readable
                return tex;
            }
        }
    }
}
