using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Civilization VI style selection indicator attached to selectable units.
    /// Shows a narrow golden sunbeam pillar descending from the sky onto the unit,
    /// plus a thick rotating ground ring right at the unit's feet (on the ground).
    /// </summary>
    [DisallowMultipleComponent]
    public class SelectionIndicator : MonoBehaviour
    {
        [Header("References (Child Transforms — leave null to auto-build)")]
        [Tooltip("Dikey isin (beam) mesh'ini tasiyan cocuk obje")]
        [SerializeField] private Transform beamTransform;

        [Tooltip("Zemindeki donen halka mesh'ini tasiyan cocuk obje")]
        [SerializeField] private Transform ringTransform;

        [Header("Ground Ring Rotation")]
        [SerializeField] private float ringRotationSpeed = 30.0f; // degrees / second

        [Header("Beam Dimensions — Sunbeam Spotlight Column")]
        [Tooltip("Gokten kac metre insin")]
        [SerializeField] private float beamHeight = 25.0f;

        [Tooltip("Alt radius — birimin uzerine dusen yon genisligi")]
        [SerializeField] private float beamBottomRadius = 1.1f;

        [Tooltip("Ust radius — hafif daralir ama esit silindir gibi durur")]
        [SerializeField] private float beamTopRadius = 0.75f;

        [Header("Ground Ring Dimensions")]
        [Tooltip("Halkanin ic yaricapi")]
        [SerializeField] private float ringInnerRadius = 0.75f;

        [Tooltip("Halkanin dis yaricapi (daha dengeli border icin)")]
        [SerializeField] private float ringOuterRadius = 1.10f;

        private bool _isSelected;

        // ──────────────────────────────────────────────────────────────────────
        // Lifecycle
        // ──────────────────────────────────────────────────────────────────────

        private void Awake()
        {
            if (beamTransform == null || ringTransform == null)
            {
                BuildIndicatorHierarchy();
            }

            AlignToUnitFeet();
            SetVisible(false);
        }

        private void Update()
        {
            if (!_isSelected) return;

            // Rotate ground ring continuously
            if (ringTransform != null)
            {
                ringTransform.Rotate(Vector3.up, ringRotationSpeed * Time.deltaTime, Space.World);
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────────────────────────────

        public void SetSelected(bool selected)
        {
            if (_isSelected == selected) return;
            _isSelected = selected;

            if (selected)
            {
                // Re-align on select in case unit model or position initialized after Awake
                AlignToUnitFeet();
            }

            SetVisible(selected);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Alignment & Visibility
        // ──────────────────────────────────────────────────────────────────────

        private void SetVisible(bool visible)
        {
            if (beamTransform != null)
                beamTransform.gameObject.SetActive(visible);

            if (ringTransform != null)
                ringTransform.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Detects the bottom of the unit (feet / ground level) and positions
        /// the ground ring right at the feet and aligns the beam from ground up.
        /// </summary>
        public void AlignToUnitFeet()
        {
            float feetLocalY = DetectFeetLocalY();

            if (ringTransform != null)
            {
                // 2cm above the feet plane to avoid z-fighting with the ground terrain
                ringTransform.localPosition = new Vector3(0f, feetLocalY + 0.02f, 0f);
            }
        }

        /// <summary>
        /// Finds the local Y coordinate of the unit's feet relative to this component.
        /// Inspects Collider, NavMeshAgent, or Renderer bounds of the parent unit.
        /// </summary>
        private float DetectFeetLocalY()
        {
            Transform unitRoot = GetComponentInParent<Selectable>()?.transform
                              ?? (transform.parent != null ? transform.parent : transform);

            // 1. Try Collider (most reliable: bounds.min.y is the physical bottom touching ground)
            var col = unitRoot.GetComponentInChildren<Collider>();
            if (col != null)
            {
                float worldBottomY = col.bounds.min.y;
                return transform.InverseTransformPoint(new Vector3(transform.position.x, worldBottomY, transform.position.z)).y;
            }

            // 2. Try NavMeshAgent (baseOffset defines feet relative to pivot)
            var agent = unitRoot.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null)
            {
                float worldBottomY = unitRoot.position.y - agent.baseOffset;
                return transform.InverseTransformPoint(new Vector3(transform.position.x, worldBottomY, transform.position.z)).y;
            }

            // 3. Try Renderer bounds (visual bottom)
            var renderers = unitRoot.GetComponentsInChildren<Renderer>();
            float minWorldY = float.MaxValue;
            foreach (var r in renderers)
            {
                if (beamTransform != null && r.transform == beamTransform) continue;
                if (ringTransform != null && r.transform == ringTransform) continue;
                if (r.bounds.min.y < minWorldY) minWorldY = r.bounds.min.y;
            }
            if (minWorldY != float.MaxValue)
            {
                return transform.InverseTransformPoint(new Vector3(transform.position.x, minWorldY, transform.position.z)).y;
            }

            // Fallback for standard 2m tall unit centered at local origin
            return -1.0f;
        }

        // ──────────────────────────────────────────────────────────────────────
        // Indicator Construction
        // ──────────────────────────────────────────────────────────────────────

        private void BuildIndicatorHierarchy()
        {
            float feetLocalY = DetectFeetLocalY();

            // ── Material resolution ────────────────────────────────────────────
            Material beamMat = null;
            Material ringMat = null;

#if UNITY_EDITOR
            beamMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Art/Materials/M_SelectionBeam_Civ.mat");
            ringMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Art/Materials/M_SelectionGroundRing.mat");
#endif

            if (beamMat == null)
            {
                Shader sh = Shader.Find("Custom/SelectionBeam")
                         ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                beamMat = new Material(sh);
                beamMat.SetColor("_Color", new Color(1.0f, 0.82f, 0.22f, 0.18f));
                beamMat.SetFloat("_ScrollSpeed",      0.0f);
                beamMat.SetFloat("_BottomFade",       0.04f);
                beamMat.SetFloat("_TopFade",          0.80f);
                beamMat.SetFloat("_FresnelPower",     3.0f);
                beamMat.SetFloat("_FresnelIntensity", 0.8f);
                beamMat.SetFloat("_Intensity",        1.0f);
            }

            if (ringMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Sprites/Default");
                ringMat = new Material(sh);
                ringMat.SetFloat("_Surface", 1);
                ringMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                ringMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                ringMat.SetInt("_ZWrite", 0);
                ringMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;
                ringMat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.25f, 0.95f));
            }

            // ── Build Beam GameObject ──────────────────────────────────────────
            if (beamTransform == null)
            {
                var go = new GameObject("Beam");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.zero;

                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.material = beamMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                // Beam starts from feetLocalY and extends beamHeight up into the sky
                mf.sharedMesh = GenerateBeamMesh(
                    beamBottomRadius, beamTopRadius,
                    feetLocalY, feetLocalY + beamHeight, 32);

                beamTransform = go.transform;
            }

            // ── Build Ground Ring GameObject ───────────────────────────────────
            if (ringTransform == null)
            {
                var go = new GameObject("Ring");
                go.transform.SetParent(transform, false);

                // Position right at unit's feet (2cm above ground to avoid z-fighting)
                go.transform.localPosition = new Vector3(0f, feetLocalY + 0.02f, 0f);
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.material = ringMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                // Sleek border: inner=0.75, outer=1.10 -> thickness 0.35m
                mf.sharedMesh = GenerateThinRingMesh(ringInnerRadius, ringOuterRadius, 64);
                ringTransform = go.transform;
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // Procedural Mesh Generators
        // ──────────────────────────────────────────────────────────────────────

        private static Mesh GenerateBeamMesh(
            float rBottom, float rTop,
            float yMin,    float yMax,
            int   segments)
        {
            var mesh = new Mesh { name = "CivSelectionBeamMesh" };

            int vertCount = (segments + 1) * 2;
            var verts = new Vector3[vertCount];
            var uvs   = new Vector2[vertCount];
            var tris  = new int[segments * 6 * 2]; // double-sided

            float step = (2f * Mathf.PI) / segments;

            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);

                // Bottom vertex at yMin (feet/ground level): UV.y = 0.0
                int bi = i * 2;
                verts[bi] = new Vector3(c * rBottom, yMin, s * rBottom);
                uvs[bi]   = new Vector2((float)i / segments, 0f);

                // Top vertex at yMax (sky): UV.y = 1.0
                int ti = bi + 1;
                verts[ti] = new Vector3(c * rTop, yMax, s * rTop);
                uvs[ti]   = new Vector2((float)i / segments, 1f);
            }

            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2,     t0 = b0 + 1;
                int b1 = (i + 1)*2, t1 = b1 + 1;

                // Outer face
                tris[t++] = b0; tris[t++] = t0; tris[t++] = b1;
                tris[t++] = b1; tris[t++] = t0; tris[t++] = t1;

                // Inner face (double-sided)
                tris[t++] = b1; tris[t++] = t0; tris[t++] = b0;
                tris[t++] = t1; tris[t++] = t0; tris[t++] = b1;
            }

            mesh.vertices  = verts;
            mesh.uv        = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh GenerateThinRingMesh(float innerR, float outerR, int segments)
        {
            var mesh = new Mesh { name = "CivSelectionRingMesh" };

            int vertCount = (segments + 1) * 2;
            var verts = new Vector3[vertCount];
            var uvs   = new Vector2[vertCount];
            var tris  = new int[segments * 6 * 2];

            float step = (2f * Mathf.PI) / segments;

            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);

                int ii = i * 2;
                verts[ii] = new Vector3(c * innerR, s * innerR, 0f);
                uvs[ii]   = new Vector2((float)i / segments, 0f);

                int oi = ii + 1;
                verts[oi] = new Vector3(c * outerR, s * outerR, 0f);
                uvs[oi]   = new Vector2((float)i / segments, 1f);
            }

            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                int i0 = i * 2,     o0 = i0 + 1;
                int i1 = (i + 1)*2, o1 = i1 + 1;

                tris[t++] = i0; tris[t++] = o0; tris[t++] = i1;
                tris[t++] = i1; tris[t++] = o0; tris[t++] = o1;

                tris[t++] = i1; tris[t++] = o0; tris[t++] = i0;
                tris[t++] = o1; tris[t++] = o0; tris[t++] = i1;
            }

            mesh.vertices  = verts;
            mesh.uv        = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
