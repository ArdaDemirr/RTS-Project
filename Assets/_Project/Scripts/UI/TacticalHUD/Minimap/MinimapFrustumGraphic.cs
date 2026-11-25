using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Draws the main camera's ground footprint (a trapezoid) on the minimap: faint warm fill, a dark under-stroke
    /// for contrast on bright terrain and a thin warm-gold line. Corners are in this RectTransform's local space
    /// (pivot-centred, same space as the map RawImage). Mesh is rebuilt only when a corner moves.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class MinimapFrustumGraphic : MaskableGraphic
    {
        [SerializeField] private float lineWidth = 1.6f;
        [SerializeField] private Color fillColor = new Color(1f, 0.93f, 0.72f, 0.07f);
        [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, 0.45f);

        private readonly Vector2[] _corners = new Vector2[4];   // bl, br, tr, tl
        private bool _hasCorners;

        public float LineWidth { get => lineWidth; set { lineWidth = value; SetVerticesDirty(); } }
        public Color FillColor { get => fillColor; set { fillColor = value; SetVerticesDirty(); } }

        public void SetCorners(Vector2 bl, Vector2 br, Vector2 tr, Vector2 tl)
        {
            const float eps = 0.05f;
            if (_hasCorners && (bl - _corners[0]).sqrMagnitude < eps && (br - _corners[1]).sqrMagnitude < eps &&
                (tr - _corners[2]).sqrMagnitude < eps && (tl - _corners[3]).sqrMagnitude < eps) return;
            _corners[0] = bl; _corners[1] = br; _corners[2] = tr; _corners[3] = tl;
            _hasCorners = true;
            SetVerticesDirty();
        }

        public void ClearCorners()
        {
            if (!_hasCorners) return;
            _hasCorners = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!_hasCorners) return;

            AddQuad(vh, _corners[0], _corners[1], _corners[2], _corners[3], fillColor);

            Vector2 shadowOffset = new Vector2(0.6f, -0.8f);
            for (int i = 0; i < 4; i++)
                AddLine(vh, _corners[i] + shadowOffset, _corners[(i + 1) & 3] + shadowOffset, lineWidth + 1.4f, shadowColor);
            for (int i = 0; i < 4; i++)
                AddLine(vh, _corners[i], _corners[(i + 1) & 3], lineWidth, color);
        }

        private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.001f) return;
            dir /= len;
            Vector2 n = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            Vector2 ext = dir * (width * 0.5f);   // overlap at the corners so joints close
            a -= ext; b += ext;
            AddQuad(vh, a - n, b - n, b + n, a + n, col);
        }

        private static void AddQuad(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color col)
        {
            int start = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = p0; vh.AddVert(v);
            v.position = p1; vh.AddVert(v);
            v.position = p2; vh.AddVert(v);
            v.position = p3; vh.AddVert(v);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
