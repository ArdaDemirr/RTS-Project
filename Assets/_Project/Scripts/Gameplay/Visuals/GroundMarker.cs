using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Visual ping/waypoint spawned on the terrain when a right-click movement order is issued.
    /// Features an expanding tactical pulse ring and smooth fade out.
    /// </summary>
    public class GroundMarker : MonoBehaviour
    {
        [SerializeField] private Color markerColor = new Color(0.2f, 1.0f, 0.5f, 0.85f); // Vibrant tactical green
        [SerializeField] private float duration = 0.75f;
        [SerializeField] private float startScale = 0.3f;
        [SerializeField] private float endScale = 1.6f;

        private float _elapsed;
        private Material _ringMaterial;
        private MeshRenderer _renderer;
        private Transform _ringTransform;
        private bool _usingVfxPrefab;

        /// <summary>Number of ring meshes in the ping (outer + inner ripple, or VFX child).</summary>
        public int RingCount => transform.childCount;

        public static GroundMarker Spawn(Vector3 position, Color? color = null)
        {
            var go = new GameObject("GroundMarker_Ping");
            // Slightly above ground to prevent z-fighting
            go.transform.position = position + new Vector3(0, 0.08f, 0);

            var marker = go.AddComponent<GroundMarker>();
            if (color.HasValue)
            {
                marker.markerColor = color.Value;
            }
            marker.EnsureBuilt();   // idempotent; also covers contexts where Awake has not run (EditMode)
            return marker;
        }

        private void Awake() => EnsureBuilt();

        private void EnsureBuilt()
        {
            if (_usingVfxPrefab || _ringMaterial != null) return;

            var cat = RuntimeAssetCatalog.Instance;
            if (Application.isPlaying && cat != null && cat.moveMarkerRingPrefab != null)
            {
                _usingVfxPrefab = true;
                duration = 0.95f;
                var vfx = Instantiate(cat.moveMarkerRingPrefab, transform, false);
                vfx.name = "MoveRing_VFX";
                vfx.transform.localPosition = Vector3.zero;
                vfx.transform.localScale = Vector3.one * 1.85f;

                // Bright golden-yellow for standard move orders (green blends into grass); keep red for attack orders
                bool isAttackRed = markerColor.r > 0.7f && markerColor.g < 0.4f;
                Color ringTint = isAttackRed ? new Color(1.0f, 0.25f, 0.2f, 1.0f) : new Color(1.0f, 0.88f, 0.16f, 1.0f);

                foreach (var ps in vfx.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.startColor = ringTint;
                    main.loop = false;
                }
                return;
            }

            BuildMarkerMesh();
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = _elapsed / duration;

            if (t >= 1.0f)
            {
                Destroy(gameObject);
                return;
            }

            if (_usingVfxPrefab) return;

            // Expand scale outward
            float currentScale = Mathf.Lerp(startScale, endScale, Mathf.Sqrt(t));
            transform.localScale = new Vector3(currentScale, currentScale, currentScale);

            // Fade alpha out smoothly
            if (_ringMaterial != null)
            {
                Color c = markerColor;
                c.a = Mathf.Lerp(markerColor.a, 0f, t * t);
                _ringMaterial.color = c;
            }
        }

        private void BuildMarkerMesh()
        {
            _ringMaterial = new Material(RuntimeShaders.Unlit);
            _ringMaterial.color = markerColor;

            if (_ringMaterial.HasProperty("_Surface")) _ringMaterial.SetFloat("_Surface", 1);
            if (_ringMaterial.HasProperty("_Blend")) _ringMaterial.SetFloat("_Blend", 0);
            if (_ringMaterial.HasProperty("_ZWrite")) _ringMaterial.SetFloat("_ZWrite", 0);
            if (_ringMaterial.HasProperty("_Cull")) _ringMaterial.SetFloat("_Cull", 0);

            _ringMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _ringMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _ringMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;

            // Horizontal ring lying on ground
            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localRotation = Quaternion.Euler(90f, 0, 0);

            var mf = ringGo.AddComponent<MeshFilter>();
            _renderer = ringGo.AddComponent<MeshRenderer>();
            _renderer.material = _ringMaterial;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            var ringMesh = GenerateRingMesh(0.7f, 1.0f, 24);
            mf.sharedMesh = ringMesh;

            // Second, smaller ring sharing the material: gives the ping a layered "ripple" look as the group scales up
            var innerGo = new GameObject("InnerRing");
            innerGo.transform.SetParent(transform, false);
            innerGo.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            innerGo.transform.localScale = new Vector3(0.55f, 0.55f, 0.55f);
            innerGo.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            var innerRenderer = innerGo.AddComponent<MeshRenderer>();
            innerRenderer.sharedMaterial = _ringMaterial;
            innerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            innerRenderer.receiveShadows = false;
        }

        private static Mesh GenerateRingMesh(float innerR, float outerR, int segments)
        {
            Mesh mesh = new Mesh();
            mesh.name = "GroundMarkerRingMesh";

            int vertexCount = (segments + 1) * 2;
            Vector3[] vertices = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            int[] triangles = new int[segments * 6];

            float angleStep = (2f * Mathf.PI) / segments;

            for (int i = 0; i <= segments; i++)
            {
                float angle = i * angleStep;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int innerIdx = i * 2;
                vertices[innerIdx] = new Vector3(cos * innerR, sin * innerR, 0f);
                uvs[innerIdx] = new Vector2((float)i / segments, 0f);

                int outerIdx = innerIdx + 1;
                vertices[outerIdx] = new Vector3(cos * outerR, sin * outerR, 0f);
                uvs[outerIdx] = new Vector2((float)i / segments, 1f);
            }

            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                int in0 = i * 2;
                int out0 = in0 + 1;
                int in1 = (i + 1) * 2;
                int out1 = in1 + 1;

                triangles[t++] = in0;
                triangles[t++] = out0;
                triangles[t++] = in1;

                triangles[t++] = in1;
                triangles[t++] = out0;
                triangles[t++] = out1;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        private void OnDestroy()
        {
            if (_ringMaterial != null) Destroy(_ringMaterial);
        }
    }
}
