using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Tracks the destination rally point for units produced by this building.
    /// Supports both ground positions and direct target nodes (e.g. rally workers directly to a tree).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class RallyPoint : MonoBehaviour
    {
        [SerializeField] private Vector3 rallyPosition;
        [SerializeField] private ResourceNode targetResourceNode;
        [SerializeField] private bool hasCustomRally = false;

        public Vector3 Position => hasCustomRally ? rallyPosition : GetDefaultSpawnPosition();
        public ResourceNode TargetResourceNode => targetResourceNode;
        public bool HasCustomRally => hasCustomRally;

        private Building _building;

        private void Awake()
        {
            _building = GetComponent<Building>();
            rallyPosition = GetDefaultSpawnPosition();
        }

        public void SetRallyPoint(Vector3 worldPos)
        {
            rallyPosition = worldPos;
            targetResourceNode = null;
            hasCustomRally = true;
        }

        public void SetRallyNode(ResourceNode node)
        {
            if (node == null) return;
            targetResourceNode = node;
            rallyPosition = node.transform.position;
            hasCustomRally = true;
        }

        /// <summary>Online client: mirror the host's rally point (the node target only matters on the host).</summary>
        public void ApplyNetworkRally(bool hasRally, Vector3 worldPos)
        {
            if (!hasRally) { if (hasCustomRally) ClearRallyPoint(); return; }
            if (hasCustomRally && (rallyPosition - worldPos).sqrMagnitude < 0.0001f) return;
            rallyPosition = worldPos;
            targetResourceNode = null;
            hasCustomRally = true;
        }

        public void ClearRallyPoint()
        {
            hasCustomRally = false;
            targetResourceNode = null;
            rallyPosition = GetDefaultSpawnPosition();
        }

        public Vector3 GetDefaultSpawnPosition()
        {
            Vector3 forward = transform.forward;
            float spawnDist = 5.0f;
            var col = GetComponent<BoxCollider>();
            if (col != null)
            {
                float maxExtent = Mathf.Max(col.size.x, col.size.z) * 0.5f;
                spawnDist = maxExtent + 2.5f;
            }
            else if (_building != null)
            {
                spawnDist = Mathf.Max(_building.SizeInTiles.x, _building.SizeInTiles.y) * 1.0f + 2.0f;
            }
            return transform.position + forward * spawnDist;
        }

        // ---- in-game banner: toy flag in team colour on a pole + dashed line, shown while the local owner has this building selected ----
        private const float DashSpacing = 0.7f;
        private const float DashLength = 0.35f;
        private const int MaxDashes = 80;

        private static readonly Color P1Color = new Color(0.18f, 0.65f, 1.0f, 1f);   // matches TeamColor P1 silhouette
        private static readonly Color P2Color = new Color(1.0f, 0.22f, 0.22f, 1f);   // matches TeamColor P2 silhouette
        private static readonly Color NeutralColor = new Color(1.0f, 0.80f, 0.20f, 1f);

        private GameObject _flag;
        private Transform _cloth;
        private Material _teamMat;
        private Material _poleMat;
        private Material _dashMat;
        private PlayerSlot _flagOwner = PlayerSlot.None;
        private readonly System.Collections.Generic.List<Transform> _dashes = new System.Collections.Generic.List<Transform>();

        /// <summary>Root of the local-only banner visual (null until first shown).</summary>
        public GameObject FlagRoot => _flag;
        public int ActiveDashCount { get { int n = 0; foreach (var d in _dashes) if (d != null && d.gameObject.activeSelf) n++; return n; } }
        public Color FlagColor => _teamMat != null ? _teamMat.color : Color.clear;

        public static Color ColorForOwner(PlayerSlot slot) => slot == PlayerSlot.P1 ? P1Color : slot == PlayerSlot.P2 ? P2Color : NeutralColor;

        private void LateUpdate()
        {
            bool show = hasCustomRally && _building != null && _building.Owner == GameAuthority.LocalSlot
                        && _building.Selectable != null && _building.Selectable.IsSelected;
            RefreshFlag(show);
        }

        /// <summary>Shows or hides the banner and updates its pole position, team colour and dashed line.</summary>
        public void RefreshFlag(bool show)
        {
            if (!show) { if (_flag != null && _flag.activeSelf) _flag.SetActive(false); return; }

            if (_building == null) _building = GetComponent<Building>();   // Awake does not run in EditMode tests
            if (_flag == null) BuildFlag();
            if (!_flag.activeSelf) _flag.SetActive(true);
            _flag.transform.position = rallyPosition;

            PlayerSlot owner = _building != null ? _building.Owner : PlayerSlot.None;
            if (owner != _flagOwner)
            {
                _flagOwner = owner;
                var c = ColorForOwner(owner);
                _teamMat.color = c;
                if (_teamMat.HasProperty("_BaseColor")) _teamMat.SetColor("_BaseColor", c);
            }

            UpdateDashes(transform.position + Vector3.up * 0.3f, rallyPosition + Vector3.up * 0.3f);
        }

        private void UpdateDashes(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            int count = dist < 0.01f ? 0 : Mathf.Min(MaxDashes, Mathf.Max(1, Mathf.FloorToInt(dist / DashSpacing)));
            Quaternion rot = count > 0 ? Quaternion.LookRotation(delta / dist) : Quaternion.identity;
            for (int i = 0; i < _dashes.Count; i++)
            {
                if (_dashes[i] == null) continue;
                bool on = i < count;
                if (_dashes[i].gameObject.activeSelf != on) _dashes[i].gameObject.SetActive(on);
                if (!on) continue;
                float step = dist / count;
                _dashes[i].position = from + delta / dist * (step * (i + 0.5f));
                _dashes[i].rotation = rot;
                _dashes[i].localScale = new Vector3(0.1f, 0.05f, Mathf.Min(DashLength, step * 0.6f));
            }
        }

        private static void SafeDestroy(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        private static Material MakeMat(Color color)
        {
            var mat = new Material(RuntimeShaders.Unlit) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            return mat;
        }

        private static Transform MakePart(PrimitiveType type, string partName, Transform parent, Material mat, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            go.layer = 2;   // Ignore Raycast: never blocks clicks
            var col = go.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private void BuildFlag()
        {
            _teamMat = MakeMat(NeutralColor);
            _poleMat = MakeMat(new Color(0.95f, 0.92f, 0.85f, 1f));
            _dashMat = MakeMat(new Color(1f, 0.95f, 0.6f, 1f));

            _flag = new GameObject("RallyPointFlag_" + name);   // world root: not scaled/hidden with the building model

            var cat = RuntimeAssetCatalog.Instance;
            if (Application.isPlaying && cat != null && cat.rallyPointBeamPrefab != null)
            {
                var beam = Instantiate(cat.rallyPointBeamPrefab, _flag.transform, false);
                beam.name = "RallyBeam_VFX";
                beam.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                beam.transform.localScale = Vector3.one * 0.78f;
                foreach (var c in beam.GetComponentsInChildren<Collider>(true)) SafeDestroy(c);
            }
            else
            {
                MakePart(PrimitiveType.Cylinder, "Pole", _flag.transform, _poleMat, Vector3.up * 1f, new Vector3(0.12f, 1f, 0.12f));
                MakePart(PrimitiveType.Sphere, "Knob", _flag.transform, _poleMat, Vector3.up * 2.05f, Vector3.one * 0.2f);
                // Toy banner: team-coloured cloth with a small white shield emblem, hanging off the top of the pole
                _cloth = MakePart(PrimitiveType.Cube, "Banner", _flag.transform, _teamMat, new Vector3(0.55f, 1.65f, 0f), new Vector3(1.0f, 0.65f, 0.05f));
                MakePart(PrimitiveType.Cylinder, "Emblem", _cloth, _poleMat, new Vector3(0f, 0f, -0.6f), new Vector3(0.35f, 0.5f, 0.4f))
                    .localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            for (int i = 0; i < MaxDashes; i++)
            {
                var d = MakePart(PrimitiveType.Cube, "Dash", _flag.transform, _dashMat, Vector3.zero, Vector3.one * 0.1f);
                d.gameObject.SetActive(false);
                _dashes.Add(d);
            }
        }

        private void OnDisable()
        {
            if (_flag != null) _flag.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_flag != null) SafeDestroy(_flag);
            if (_teamMat != null) SafeDestroy(_teamMat);
            if (_poleMat != null) SafeDestroy(_poleMat);
            if (_dashMat != null) SafeDestroy(_dashMat);
        }

        private void OnDrawGizmosSelected()
        {
            if (hasCustomRally)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(transform.position, rallyPosition);
                Gizmos.DrawWireSphere(rallyPosition, 0.6f);
            }
        }
    }
}
