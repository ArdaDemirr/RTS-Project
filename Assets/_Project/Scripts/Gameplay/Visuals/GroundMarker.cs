using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Visual ping/waypoint spawned on the terrain when a right-click movement order is issued.
    /// - Standard pings: expanding shockwave ring.
    /// - Right-click Move orders (SpawnMoveBeacon): hybrid shockwave ring + concentrated golden beacon beam
    ///   that stays on the map until the ordered units arrive (or a new move order replaces it).
    /// </summary>
    public class GroundMarker : MonoBehaviour
    {
        private static readonly Color MoveGoldColor = new Color(1.0f, 0.88f, 0.16f, 1.0f);
        private static GroundMarker _activeMoveBeacon;

        [SerializeField] private Color markerColor = new Color(1.0f, 0.88f, 0.16f, 0.95f);
        [SerializeField] private float duration = 0.75f;
        [SerializeField] private float startScale = 0.3f;
        [SerializeField] private float endScale = 1.6f;

        private float _elapsed;
        private Material _ringMaterial;
        private MeshRenderer _renderer;
        private Transform _ringTransform;
        private bool _usingVfxPrefab;
        private bool _isPersistentBeacon;
        private float _scaleMultiplier = 1f;
        private Vector3 _destination;
        private readonly List<Unit> _trackedUnits = new List<Unit>();
        private float _arrivalRadius = 2.5f;
        private const float MaxBeaconLifetime = 25f;

        /// <summary>Number of ring meshes in the ping (outer + inner ripple, or VFX children).</summary>
        public int RingCount => transform.childCount;

        public static GroundMarker Spawn(Vector3 position, Color? color = null, float scaleMultiplier = 1f)
        {
            var go = new GameObject("GroundMarker_Ping");
            // Slightly above ground to prevent z-fighting
            go.transform.position = position + new Vector3(0, 0.08f, 0);

            var marker = go.AddComponent<GroundMarker>();
            if (color.HasValue)
            {
                marker.markerColor = color.Value;
            }
            marker._scaleMultiplier = Mathf.Max(0.4f, scaleMultiplier);
            marker.EnsureBuilt();   // idempotent; also covers contexts where Awake has not run (EditMode)
            return marker;
        }

        /// <summary>
        /// Hybrid right-click move marker: plays the golden shockwave ring AND plants a concentrated
        /// golden beacon beam that remains visible until the ordered units reach the destination.
        /// </summary>
        public static GroundMarker SpawnMoveBeacon(Vector3 position, IReadOnlyList<Selectable> orderedUnits)
        {
            if (_activeMoveBeacon != null)
            {
                Destroy(_activeMoveBeacon.gameObject);
                _activeMoveBeacon = null;
            }

            var go = new GameObject("GroundMarker_MoveBeacon");
            go.transform.position = position + new Vector3(0, 0.08f, 0);

            var marker = go.AddComponent<GroundMarker>();
            marker.markerColor = MoveGoldColor;
            marker._isPersistentBeacon = true;
            marker._destination = position;

            if (orderedUnits != null)
            {
                for (int i = 0; i < orderedUnits.Count; i++)
                {
                    if (orderedUnits[i] != null && orderedUnits[i].TryGetComponent<Unit>(out var u) && !u.IsDead)
                    {
                        marker._trackedUnits.Add(u);
                    }
                }
            }
            marker._arrivalRadius = Mathf.Clamp(2.2f + marker._trackedUnits.Count * 0.25f, 2.5f, 6.5f);
            marker.EnsureBuilt();
            _activeMoveBeacon = marker;
            return marker;
        }

        // NOTE: Do NOT call EnsureBuilt() in Awake(), because AddComponent<GroundMarker>() runs Awake() synchronously
        // BEFORE SpawnMoveBeacon() sets _isPersistentBeacon = true! Both Spawn() and SpawnMoveBeacon() call EnsureBuilt().
        private void Start() => EnsureBuilt();

        private void EnsureBuilt()
        {
            if (_usingVfxPrefab || _ringMaterial != null) return;

            var cat = RuntimeAssetCatalog.Instance;
            if (Application.isPlaying && cat != null && (cat.moveMarkerRingPrefab != null || cat.rallyPointBeamPrefab != null))
            {
                _usingVfxPrefab = true;
                duration = _isPersistentBeacon ? MaxBeaconLifetime : 0.95f;

                bool isAttackRed = !_isPersistentBeacon && markerColor.r > 0.7f && markerColor.g < 0.4f;
                // Keep golden-yellow for move beacons; preserve vivid HDR red/green/cyan/gold for target clicks
                Color boldRingTint;
                if (_isPersistentBeacon)
                {
                    boldRingTint = new Color(1.6f, 1.40f, 0.20f, 1.0f);
                }
                else if (isAttackRed)
                {
                    boldRingTint = new Color(1.9f, 0.24f, 0.18f, 1.0f);
                }
                else
                {
                    boldRingTint = new Color(
                        Mathf.Clamp(markerColor.r * 1.65f, 0.15f, 1.8f),
                        Mathf.Clamp(markerColor.g * 1.65f, 0.15f, 1.8f),
                        Mathf.Clamp(markerColor.b * 1.65f, 0.15f, 1.8f),
                        1.0f);
                }

                // 1. Tight, bold expanding ground shockwave ring (scaled up for buildings/units/nodes so never hidden inside meshes)
                if (cat.moveMarkerRingPrefab != null)
                {
                    float[] ringScales = _isPersistentBeacon
                        ? new[] { 0.60f, 0.48f }
                        : new[] { 0.68f * _scaleMultiplier, 0.56f * _scaleMultiplier, 0.44f * _scaleMultiplier };
                    for (int rIdx = 0; rIdx < ringScales.Length; rIdx++)
                    {
                        var ring = Instantiate(cat.moveMarkerRingPrefab, transform, false);
                        ring.name = rIdx == 0 ? "MoveRing_VFX" : $"MoveRingInner_{rIdx}_VFX";
                        ring.transform.localPosition = new Vector3(0f, 0.16f + rIdx * 0.02f, 0f);
                        ring.transform.localScale = Vector3.one * ringScales[rIdx];
                        foreach (var ps in ring.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            var main = ps.main;
                            main.startColor = boldRingTint;
                            main.simulationSpeed = _isPersistentBeacon ? 1.35f : 1.15f;
                            main.loop = false;
                        }
                        foreach (var r in ring.GetComponentsInChildren<ParticleSystemRenderer>(true))
                        {
                            r.sortingFudge = -2f;
                        }
                        if (_isPersistentBeacon) Destroy(ring, 1.1f);
                    }
                }

                // 2. Concentrated persistent vertical beacon beam (only on right-click Move orders)
                if (_isPersistentBeacon && cat.rallyPointBeamPrefab != null)
                {
                    var beam = Instantiate(cat.rallyPointBeamPrefab, transform, false);
                    beam.name = "MoveBeaconBeam_VFX";
                    // Lift cleanly above terrain & fog overlay (0.12) so bottom flare never clips into ground
                    beam.transform.localPosition = new Vector3(0f, 0.38f, 0f);
                    // Bold, concentrated tall vertical beam clearly visible from RTS camera height
                    beam.transform.localScale = new Vector3(1.5f, 2.5f, 1.5f);
                    foreach (var ps in beam.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        var main = ps.main;
                        main.startColor = MoveGoldColor;
                    }
                    foreach (var r in beam.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    {
                        r.sortingFudge = -2f;
                    }
                }
                return;
            }

            BuildMarkerMesh();
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;

            if (_isPersistentBeacon && _usingVfxPrefab)
            {
                if (_elapsed >= MaxBeaconLifetime || HaveTrackedUnitsArrived())
                {
                    if (_activeMoveBeacon == this) _activeMoveBeacon = null;
                    Destroy(gameObject);
                }
                return;
            }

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

        private bool HaveTrackedUnitsArrived()
        {
            // Keep visible for at least 0.6s so short clicks always show clear feedback
            if (_elapsed < 0.6f) return false;
            if (_trackedUnits.Count == 0) return _elapsed >= 1.5f;

            float radSq = _arrivalRadius * _arrivalRadius;
            int aliveCount = 0;
            int arrivedCount = 0;
            bool anyStillMoving = false;

            for (int i = 0; i < _trackedUnits.Count; i++)
            {
                var u = _trackedUnits[i];
                if (u == null || u.IsDead) continue;
                aliveCount++;

                Vector3 d = u.transform.position - _destination;
                d.y = 0f;
                if (d.sqrMagnitude <= radSq)
                {
                    arrivedCount++;
                }
                else if (u.TryGetComponent<UnitMovement>(out var mov) && mov.IsMoving)
                {
                    anyStillMoving = true;
                }
            }

            if (aliveCount == 0) return true;
            if (arrivedCount >= aliveCount) return true;
            if (!anyStillMoving && _elapsed >= 1.2f) return true;
            return false;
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
