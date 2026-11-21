using System.Collections.Generic;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Runtime portrait snapshots for the info card. The first time a unit type (or building / resource kind)
    /// is shown, its visible meshes are copied (skinned meshes baked in their current pose) to a hidden stage,
    /// rendered once into a small RenderTexture and cached per key (type + owner). No per-frame camera cost.
    /// </summary>
    public class UnitPortraitCache : MonoBehaviour
    {
        public const int Size = 128;
        private const string StageLayerName = "PortraitStage";
        private static readonly Vector3 StageOrigin = new Vector3(9500f, -5200f, 9500f);
        private static readonly Color Backdrop = new Color(0.16f, 0.12f, 0.08f, 1f);

        private static UnitPortraitCache _instance;
        private static readonly Dictionary<string, RenderTexture> Cache = new Dictionary<string, RenderTexture>();
        private static readonly HashSet<string> Failed = new HashSet<string>();

        private Camera _cam;
        private Light _key;
        private int _lastCaptureFrame = -1;

        public static int CachedCount => Cache.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var rt in Cache.Values) if (rt != null) { rt.Release(); Destroy(rt); }
            Cache.Clear();
            Failed.Clear();
            _instance = null;
        }

        /// <summary>Cache key: kind + type id + owner (+ build state for buildings). Null when the target has nothing to show.</summary>
        public static string KeyFor(Selectable s)
        {
            if (s == null) return null;
            if (s.TryGetComponent(out Unit u)) return $"u|{u.UnitId}|{u.Owner}";
            if (s.TryGetComponent(out Building b))
                return $"b|{b.CanonicalBuildingId}|{b.Owner}|{(b.IsConstructed ? 1 : 0)}|{CountVisible(b.transform)}";
            if (s.TryGetComponent(out ResourceNode n)) return $"n|{n.ResourceType}|{FirstMeshName(n.transform)}";
            return null;
        }

        /// <summary>Cached portrait or null. Captures at most one new portrait per frame (synchronous render).</summary>
        public static Texture Get(Selectable s)
        {
            string key = KeyFor(s);
            if (key == null || Failed.Contains(key)) return null;
            if (Cache.TryGetValue(key, out var rt) && rt != null && rt.IsCreated()) return rt;
            var inst = EnsureInstance();
            if (inst == null || inst._lastCaptureFrame == Time.frameCount) return null;
            inst._lastCaptureFrame = Time.frameCount;
            var tex = inst.Capture(s.transform);
            if (tex == null) { Failed.Add(key); return null; }
            Cache[key] = tex;
            return tex;
        }

        private static UnitPortraitCache EnsureInstance()
        {
            if (_instance != null) return _instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("UnitPortraitCache");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<UnitPortraitCache>();
            return _instance;
        }

        private static int CountVisible(Transform t)
        {
            int n = 0;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false)) if (Usable(r)) n++;
            return n;
        }

        private static string FirstMeshName(Transform t)
        {
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(false))
                if (mf.sharedMesh != null) return mf.sharedMesh.name;
            return t.name;
        }

        private static readonly string[] SkipNames =
        {
            "select", "ring", "beam", "aura", "glow", "circle", "marker", "indicator", "highlight", "range", "fog", "health", "hpbar",
            "outline", "decal", "minimap", "icon", "projector", "shadow", "rally", "silhouette", "footprint", "ghost", "preview"
        };

        private static bool Usable(Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) return false;
            string n = r.gameObject.name.ToLowerInvariant();
            foreach (var s in SkipNames) if (n.Contains(s)) return false;
            return true;
        }

        private RenderTexture Capture(Transform src)
        {
            int layer = LayerMask.NameToLayer(StageLayerName);
            if (layer < 0) layer = 31;
            EnsureRig(layer);

            var root = new GameObject("PortraitSnap");
            root.transform.position = StageOrigin;
            var baked = new List<Mesh>();
            var mpb = new MaterialPropertyBlock();
            Quaternion inv = Quaternion.Inverse(src.rotation);
            bool any = false;
            Bounds bounds = default;

            foreach (var r in src.GetComponentsInChildren<Renderer>(false))
            {
                if (!Usable(r)) continue;
                Mesh mesh;
                Vector3 scale;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;
                    mesh = new Mesh { name = "PortraitBake" };
                    smr.BakeMesh(mesh, true);
                    baked.Add(mesh);
                    scale = Vector3.one;
                }
                else
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    mesh = mf.sharedMesh;
                    scale = r.transform.lossyScale;
                }

                var go = new GameObject(r.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.layer = layer;
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = inv * (r.transform.position - src.position);
                go.transform.localRotation = inv * r.transform.rotation;
                go.transform.localScale = scale;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterials = r.sharedMaterials;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (r.HasPropertyBlock()) { r.GetPropertyBlock(mpb); mr.SetPropertyBlock(mpb); }

                if (!any) { bounds = mr.bounds; any = true; }
                else bounds.Encapsulate(mr.bounds);
            }

            RenderTexture rt = null;
            if (any)
            {
                // 3/4 front view (units face +Z of their root), framed on the bounds sphere
                float radius = Mathf.Max(0.2f, bounds.extents.magnitude);
                float fullRadius = radius;
                Vector3 focus = bounds.center;
                // soldiers/workers: head-and-shoulders bust like AoE3 portraits; animals/buildings stay whole
                if (src.TryGetComponent(out Unit unit) && unit.Role != UnitRole.Animal)
                {
                    focus += Vector3.up * bounds.extents.y * 0.42f;
                    radius *= 0.55f;
                }
                Vector3 dir = new Vector3(0.55f, 0.42f, 1f).normalized;
                float dist = radius / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.92f;
                _cam.transform.position = focus + dir * dist;
                _cam.transform.LookAt(focus, Vector3.up);
                _cam.nearClipPlane = Mathf.Max(0.01f, dist - fullRadius * 2f);
                _cam.farClipPlane = dist + fullRadius * 2f;
                _key.transform.position = bounds.center + new Vector3(-0.6f, 1.1f, 1f).normalized * dist;
                _key.range = dist * 3f;

                rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32)
                {
                    name = "UnitPortrait_RT",
                    antiAliasing = 4,
                    useMipMap = false,
                    filterMode = FilterMode.Bilinear
                };
                rt.Create();
                Render(rt);
            }

            Destroy(root);
            foreach (var m in baked) Destroy(m);
            return rt;
        }

        private void Render(RenderTexture rt)
        {
            _key.enabled = true;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(_cam, req))
            {
                RenderPipeline.SubmitRenderRequest(_cam, req);
            }
            else
            {
                _cam.targetTexture = rt;
                _cam.Render();
                _cam.targetTexture = null;
            }
            _key.enabled = false;
        }

        private void EnsureRig(int layer)
        {
            if (_cam != null) return;
            var camGo = new GameObject("UnitPortraitCamera");
            camGo.transform.SetParent(transform, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.enabled = false;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Backdrop;
            _cam.fieldOfView = 28f;
            _cam.cullingMask = 1 << layer;
            _cam.allowHDR = false;
            _cam.allowMSAA = true;
            _cam.depth = -30f;

            var lightGo = new GameObject("UnitPortraitKey");
            lightGo.transform.SetParent(transform, false);
            _key = lightGo.AddComponent<Light>();
            _key.type = LightType.Point;
            _key.intensity = 2.2f;
            _key.color = new Color(1f, 0.93f, 0.82f);
            _key.cullingMask = 1 << layer;
            _key.shadows = LightShadows.None;
            _key.enabled = false;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }
}
