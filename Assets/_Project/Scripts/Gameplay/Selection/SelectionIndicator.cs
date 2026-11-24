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

        [Tooltip("Binalar icin zemin dikdortgen secim cercevesi (AoE stili)")]
        [SerializeField] private Transform boxOutlineTransform;

        [Tooltip("TASKS 7.11: sari isik sutunu (varsayilan kapali, sade zemin halkasi kullanilir)")]
        [SerializeField] private bool showBeam = false;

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
        [SerializeField] private float ringInnerRadius = 0.52f;

        [Tooltip("Halkanin dis yaricapi (daha dengeli border icin)")]
        [SerializeField] private float ringOuterRadius = 0.72f;

        private bool _isSelected;
        private Building _cachedBuilding;
        private float? _cachedFeetLocalY = null;

        // ──────────────────────────────────────────────────────────────────────
        // Lifecycle
        // ──────────────────────────────────────────────────────────────────────

        private void Awake()
        {
            _cachedBuilding = GetComponentInParent<Building>();
            bool isBuilding = _cachedBuilding != null;

            // Clean up any legacy or duplicate child objects
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == "Overhead_HealthBar" || child.name == "Beam" || child.name == "BuildingBoxOutline" || child.name == "Ring")
                {
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }
            }
            beamTransform = null;
            boxOutlineTransform = null;
            ringTransform = null;

            EnsureHierarchyBuilt(isBuilding);
            AlignToUnitFeet();
            SetVisible(false);
        }

        private void Update()
        {
            if (!_isSelected) return;

            // Rotate ground ring continuously for units only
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

            var building = GetComponentInParent<Building>();
            bool isBuilding = building != null;

            EnsureHierarchyBuilt(isBuilding);

            if (selected)
            {
                AlignToUnitFeet();
            }

            SetVisible(selected);
        }

        private void EnsureHierarchyBuilt(bool isBuilding)
        {
            if (!isBuilding)
            {
                var unit = GetComponentInParent<Unit>();
                bool isMounted = unit != null && (unit.Role == UnitRole.Cavalry || (unit.UnitId != null && (unit.UnitId.Contains("horse") || unit.UnitId == "cavalry" || unit.UnitId == "knight")));
                if (isMounted)
                {
                    if (beamBottomRadius <= 1.15f) beamBottomRadius = 1.5f;
                    if (beamTopRadius <= 0.8f) beamTopRadius = 1.15f;
                    ringInnerRadius = 0.92f;
                    ringOuterRadius = 1.18f;
                }
                else
                {
                    // Keep foot unit rings crisp so they never overlap in formation (8.6)
                    ringInnerRadius = 0.52f;
                    ringOuterRadius = 0.72f;
                }
            }

            bool rebuildBeam = beamTransform == null;
            if (!rebuildBeam)
            {
                var mf = beamTransform.GetComponent<MeshFilter>();
                var mr = beamTransform.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null || mr == null || mr.sharedMaterial == null || mr.sharedMaterial.name.Contains("ToySoldier"))
                {
                    rebuildBeam = true;
                    if (Application.isPlaying) Destroy(beamTransform.gameObject);
                    else DestroyImmediate(beamTransform.gameObject);
                    beamTransform = null;
                }
            }

            // TASKS 7.11: the yellow sun-pillar is off by default; selection shows the ground ring / box only.
            if (rebuildBeam && showBeam)
            {
                BuildBeamHierarchy(isBuilding);
            }

            if (isBuilding)
            {
                if (boxOutlineTransform == null)
                {
                    BuildBuildingBoxHierarchy();
                }
            }
            else
            {
                bool rebuildRing = ringTransform == null;
                if (!rebuildRing)
                {
                    var mf = ringTransform.GetComponent<MeshFilter>();
                    var mr = ringTransform.GetComponent<MeshRenderer>();
                    if (mf == null || mf.sharedMesh == null || mr == null || mr.sharedMaterial == null || mr.sharedMaterial.name.Contains("ToySoldier"))
                    {
                        rebuildRing = true;
                        if (Application.isPlaying) Destroy(ringTransform.gameObject);
                        else DestroyImmediate(ringTransform.gameObject);
                        ringTransform = null;
                    }
                }

                if (rebuildRing)
                {
                    BuildRingHierarchy();
                }
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // Alignment & Visibility
        // ──────────────────────────────────────────────────────────────────────

        private void SetVisible(bool visible)
        {
            var building = GetComponentInParent<Building>();
            bool isBuilding = building != null;

            if (beamTransform != null) beamTransform.gameObject.SetActive(visible);

            if (isBuilding)
            {
                if (ringTransform != null) ringTransform.gameObject.SetActive(false);
                if (boxOutlineTransform != null) boxOutlineTransform.gameObject.SetActive(visible);
            }
            else
            {
                if (ringTransform != null) ringTransform.gameObject.SetActive(visible);
                if (boxOutlineTransform != null) boxOutlineTransform.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Detects the bottom of the unit/building (feet / ground level) and positions
        /// the ground indicator right at the base.
        /// </summary>
        public void AlignToUnitFeet()
        {
            float feetLocalY = DetectFeetLocalY();

            Transform unitRoot = GetComponentInParent<Selectable>()?.transform
                              ?? (transform.parent != null ? transform.parent : transform);
            var col = unitRoot.GetComponentInChildren<BoxCollider>();
            Vector3 center = col != null ? col.center : Vector3.zero;

            var building = GetComponentInParent<Building>();
            bool isBuilding = building != null;

            if (ringTransform != null)
            {
                // 2cm above the feet plane to avoid z-fighting with the ground terrain
                ringTransform.localPosition = new Vector3(0f, feetLocalY + 0.02f, 0f);
            }

            if (boxOutlineTransform != null)
            {
                boxOutlineTransform.localPosition = new Vector3(center.x, feetLocalY + 0.02f, center.z);
            }

            if (beamTransform != null && isBuilding)
            {
                beamTransform.localPosition = new Vector3(center.x, 0f, center.z);
            }
        }

        /// <summary>
        /// Finds the local Y coordinate of the unit's feet relative to this component.
        /// Inspects Collider, NavMeshAgent, or Renderer bounds of the parent unit.
        /// </summary>
        private float DetectFeetLocalY()
        {
            if (_cachedFeetLocalY.HasValue)
            {
                return _cachedFeetLocalY.Value;
            }

            Transform unitRoot = GetComponentInParent<Selectable>()?.transform
                              ?? (transform.parent != null ? transform.parent : transform);

            // 1. Try Collider (most reliable: bounds.min.y is the physical bottom touching ground)
            var col = unitRoot.GetComponentInChildren<Collider>();
            if (col != null)
            {
                float worldBottomY = col.bounds.min.y;
                float result = transform.InverseTransformPoint(new Vector3(transform.position.x, worldBottomY, transform.position.z)).y;
                _cachedFeetLocalY = result;
                return result;
            }

            // 2. Try NavMeshAgent (baseOffset defines feet relative to pivot)
            var agent = unitRoot.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null)
            {
                float worldBottomY = unitRoot.position.y - agent.baseOffset;
                float result = transform.InverseTransformPoint(new Vector3(transform.position.x, worldBottomY, transform.position.z)).y;
                _cachedFeetLocalY = result;
                return result;
            }

            // 3. Try Renderer bounds (visual bottom)
            var renderers = unitRoot.GetComponentsInChildren<Renderer>();
            float minWorldY = float.MaxValue;
            foreach (var r in renderers)
            {
                if (beamTransform != null && r.transform == beamTransform) continue;
                if (ringTransform != null && r.transform == ringTransform) continue;
                if (boxOutlineTransform != null && r.transform == boxOutlineTransform) continue;
                if (r.bounds.min.y < minWorldY) minWorldY = r.bounds.min.y;
            }
            if (minWorldY != float.MaxValue)
            {
                float result = transform.InverseTransformPoint(new Vector3(transform.position.x, minWorldY, transform.position.z)).y;
                _cachedFeetLocalY = result;
                return result;
            }

            // Fallback for standard 2m tall unit centered at local origin
            _cachedFeetLocalY = -1.0f;
            return -1.0f;
        }

        // ──────────────────────────────────────────────────────────────────────
        // Indicator Construction
        // ──────────────────────────────────────────────────────────────────────

        private void BuildBeamHierarchy(bool isBuilding)
        {
            float feetLocalY = DetectFeetLocalY();

            // Build-safe: Resources/RuntimeAssetCatalog references M_SelectionBeam_Civ.mat (AssetDatabase is editor only).
            Material beamMat = RuntimeAssetCatalog.Instance != null ? RuntimeAssetCatalog.Instance.selectionBeamMaterial : null;
            if (beamMat == null)
            {
                beamMat = new Material(RuntimeShaders.SelectionBeam);
                beamMat.SetColor("_Color", new Color(1.0f, 0.82f, 0.22f, 0.18f));
                beamMat.SetFloat("_ScrollSpeed",      0.0f);
                beamMat.SetFloat("_BottomFade",       0.04f);
                beamMat.SetFloat("_TopFade",          0.80f);
                beamMat.SetFloat("_FresnelPower",     3.0f);
                beamMat.SetFloat("_FresnelIntensity", 0.8f);
                beamMat.SetFloat("_Intensity",        1.0f);
            }

            Transform unitRoot = GetComponentInParent<Selectable>()?.transform
                              ?? (transform.parent != null ? transform.parent : transform);
            var col = unitRoot.GetComponentInChildren<BoxCollider>();
            Vector3 center = col != null ? col.center : Vector3.zero;
            float width = col != null ? Mathf.Max(col.size.x, col.size.z) : 4f;

            float bottomR = isBuilding ? Mathf.Max(width * 0.72f, 2.8f) : beamBottomRadius;
            float topR = isBuilding ? Mathf.Max(bottomR * 0.85f, 2.2f) : beamTopRadius;

            var go = new GameObject("Beam");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = isBuilding ? new Vector3(center.x, 0f, center.z) : Vector3.zero;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.material = beamMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            mf.sharedMesh = GenerateBeamMesh(bottomR, topR, feetLocalY, feetLocalY + beamHeight, 32);
            beamTransform = go.transform;
        }

        private void BuildRingHierarchy()
        {
            float feetLocalY = DetectFeetLocalY();

            // Build-safe: Resources/RuntimeAssetCatalog references M_SelectionGroundRing.mat (AssetDatabase is editor only).
            Material ringMat = RuntimeAssetCatalog.Instance != null ? RuntimeAssetCatalog.Instance.selectionGroundRingMaterial : null;
            if (ringMat == null)
            {
                ringMat = new Material(RuntimeShaders.ParticlesUnlit);
                ringMat.SetFloat("_Surface", 1);
                ringMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                ringMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                ringMat.SetInt("_ZWrite", 0);
                ringMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;
                ringMat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.25f, 0.95f));
            }

            var go = new GameObject("Ring");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, feetLocalY + 0.02f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.material = ringMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            mf.sharedMesh = GenerateThinRingMesh(ringInnerRadius, ringOuterRadius, 64);
            ringTransform = go.transform;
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

        private void BuildBuildingBoxHierarchy()
        {
            float feetLocalY = DetectFeetLocalY();
            Transform unitRoot = GetComponentInParent<Selectable>()?.transform
                              ?? (transform.parent != null ? transform.parent : transform);
            var col = unitRoot.GetComponentInChildren<BoxCollider>();
            var building = unitRoot.GetComponentInChildren<Building>();

            float width = (col != null ? col.size.x : (building != null ? building.SizeInTiles.x : 4f)) + 0.35f;
            float length = (col != null ? col.size.z : (building != null ? building.SizeInTiles.y : 4f)) + 0.35f;
            Vector3 center = col != null ? col.center : Vector3.zero;

            var go = new GameObject("BuildingBoxOutline");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(center.x, feetLocalY + 0.02f, center.z);
            go.transform.localRotation = Quaternion.identity;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();

            Material ringMat = RuntimeAssetCatalog.Instance != null ? RuntimeAssetCatalog.Instance.selectionGroundRingMaterial : null;
            if (ringMat != null)
            {
                mr.material = ringMat;
            }
            else
            {
                var mat = new Material(RuntimeShaders.ParticlesUnlit);
                mat.SetFloat("_Surface", 1);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 30;
                mat.color = new Color(1f, 0.85f, 0.25f, 0.95f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.25f, 0.95f));
                mr.material = mat;
            }
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            mf.sharedMesh = GenerateRectangularBorderMesh(width, length, 0.08f);
            boxOutlineTransform = go.transform;
        }

        private static Mesh GenerateRectangularBorderMesh(float width, float length, float thickness)
        {
            var mesh = new Mesh { name = "AoEBuildingSelectionBoxMesh" };

            float halfX = width * 0.5f;
            float halfZ = length * 0.5f;
            float inHalfX = Mathf.Max(0.01f, halfX - thickness);
            float inHalfZ = Mathf.Max(0.01f, halfZ - thickness);

            var verts = new Vector3[8];
            // Outer 4 corners
            verts[0] = new Vector3(-halfX, 0f, -halfZ);
            verts[1] = new Vector3( halfX, 0f, -halfZ);
            verts[2] = new Vector3( halfX, 0f,  halfZ);
            verts[3] = new Vector3(-halfX, 0f,  halfZ);
            // Inner 4 corners
            verts[4] = new Vector3(-inHalfX, 0f, -inHalfZ);
            verts[5] = new Vector3( inHalfX, 0f, -inHalfZ);
            verts[6] = new Vector3( inHalfX, 0f,  inHalfZ);
            verts[7] = new Vector3(-inHalfX, 0f,  inHalfZ);

            var uvs = new Vector2[8];
            for (int i = 0; i < 8; i++) uvs[i] = new Vector2(verts[i].x, verts[i].z);

            var tris = new int[48];
            int t = 0;

            void AddBorderQuad(int o1, int o2, int i2, int i1)
            {
                // Top
                tris[t++] = o1; tris[t++] = o2; tris[t++] = i2;
                tris[t++] = o1; tris[t++] = i2; tris[t++] = i1;
                // Bottom
                tris[t++] = i1; tris[t++] = i2; tris[t++] = o2;
                tris[t++] = i1; tris[t++] = o2; tris[t++] = o1;
            }

            AddBorderQuad(0, 1, 5, 4); // South (-Z)
            AddBorderQuad(1, 2, 6, 5); // East (+X)
            AddBorderQuad(2, 3, 7, 6); // North (+Z)
            AddBorderQuad(3, 0, 4, 7); // West (-X)

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
