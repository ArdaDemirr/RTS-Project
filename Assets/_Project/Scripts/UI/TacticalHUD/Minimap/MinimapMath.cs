using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Pure minimap maths (no scene access, EditMode-testable): world XZ &lt;-&gt; minimap-local mapping over a square
    /// world window, fog cell -&gt; overlay colour, and camera-ray -&gt; ground projection for the view trapezoid.
    /// The minimap shows a square world window (side = the larger map dimension, centred on the map) so the
    /// square medallion never stretches the playfield.
    /// </summary>
    public static class MinimapMath
    {
        /// <summary>Square window (min corner + side) that contains the rectangle origin..origin+size, centred on it.</summary>
        public static void SquareBounds(Vector2 origin, Vector2 size, out Vector2 min, out float side)
        {
            side = Mathf.Max(Mathf.Max(size.x, size.y), 0.001f);
            Vector2 centre = origin + size * 0.5f;
            min = centre - new Vector2(side * 0.5f, side * 0.5f);
        }

        /// <summary>World XZ -&gt; 0..1 over the window (not clamped).</summary>
        public static Vector2 WorldToNormalized(Vector3 world, Vector2 min, float side)
        {
            float inv = 1f / Mathf.Max(side, 0.001f);
            return new Vector2((world.x - min.x) * inv, (world.z - min.y) * inv);
        }

        /// <summary>World XZ -&gt; local point inside rect. Clamped to the rect when clamp is true.</summary>
        public static Vector2 WorldToLocal(Vector3 world, Vector2 min, float side, Rect rect, bool clamp = true)
        {
            Vector2 n = WorldToNormalized(world, min, side);
            if (clamp) { n.x = Mathf.Clamp01(n.x); n.y = Mathf.Clamp01(n.y); }
            return new Vector2(rect.xMin + n.x * rect.width, rect.yMin + n.y * rect.height);
        }

        /// <summary>Local point inside rect -&gt; world XZ (y = groundY), clamped to the window.</summary>
        public static Vector3 LocalToWorld(Vector2 local, Rect rect, Vector2 min, float side, float groundY = 0f)
        {
            float nx = rect.width > 0f ? Mathf.Clamp01((local.x - rect.xMin) / rect.width) : 0.5f;
            float ny = rect.height > 0f ? Mathf.Clamp01((local.y - rect.yMin) / rect.height) : 0.5f;
            return new Vector3(min.x + nx * side, groundY, min.y + ny * side);
        }

        /// <summary>Overlay colour of one fog cell: unexplored = dark charcoal, explored = greyed veil, visible = clear.</summary>
        public static Color32 FogColor(FogCell cell, Color32 unexplored, Color32 explored, Color32 visible)
        {
            switch (cell)
            {
                case FogCell.Visible: return visible;
                case FogCell.Explored: return explored;
                default: return unexplored;
            }
        }

        /// <summary>
        /// Writes overlay pixels for the fog grid bytes. Only cells that differ from `last` are rewritten
        /// (or all when force). Returns true when any pixel changed, so the caller can skip Texture2D.Apply.
        /// No allocations.
        /// </summary>
        public static bool FillFogPixels(byte[] raw, Color32[] dst, byte[] last, Color32 unexplored, Color32 explored, Color32 visible, bool force)
        {
            if (raw == null || dst == null || last == null) return false;
            int n = Mathf.Min(raw.Length, Mathf.Min(dst.Length, last.Length));
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                byte b = raw[i];
                if (!force && b == last[i]) continue;
                last[i] = b;
                dst[i] = FogColor((FogCell)b, unexplored, explored, visible);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// Where a camera ray meets the ground plane y = groundY. A ray that misses (horizon) or hits farther than
        /// maxDistance (horizontally) is cut to maxDistance along its flattened direction, so the view trapezoid stays finite.
        /// </summary>
        public static Vector3 ProjectToGround(Ray ray, float groundY, float maxDistance)
        {
            Vector3 o = ray.origin, d = ray.direction;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            if (flat.sqrMagnitude < 1e-8f) flat = Vector3.forward; else flat.Normalize();

            if (d.y < -1e-5f)
            {
                float t = (groundY - o.y) / d.y;
                if (t >= 0f)
                {
                    Vector3 hit = o + d * t;
                    Vector3 h = new Vector3(hit.x - o.x, 0f, hit.z - o.z);
                    if (h.magnitude <= maxDistance) { hit.y = groundY; return hit; }
                }
            }
            return new Vector3(o.x + flat.x * maxDistance, groundY, o.z + flat.z * maxDistance);
        }
    }
}
