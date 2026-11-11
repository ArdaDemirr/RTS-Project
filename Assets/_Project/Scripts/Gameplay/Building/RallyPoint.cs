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

        // ---- in-game flag: a pole + line, shown while the local owner has this building selected ----
        private GameObject _flag;
        private LineRenderer _line;

        private void LateUpdate()
        {
            bool show = hasCustomRally && _building != null && _building.Owner == GameAuthority.LocalSlot
                        && _building.Selectable != null && _building.Selectable.IsSelected;
            if (!show) { if (_flag != null && _flag.activeSelf) _flag.SetActive(false); return; }

            if (_flag == null) BuildFlag();
            if (!_flag.activeSelf) _flag.SetActive(true);
            _flag.transform.position = rallyPosition;
            _line.SetPosition(0, transform.position + Vector3.up * 0.3f);
            _line.SetPosition(1, rallyPosition + Vector3.up * 0.3f);
        }

        private void BuildFlag()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { color = Color.yellow };

            _flag = new GameObject("RallyPointFlag_" + name);   // world root: not scaled/hidden with the building model
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.layer = 2;   // Ignore Raycast: never blocks clicks
            var col = pole.GetComponent<Collider>();
            if (col != null) Destroy(col);
            pole.transform.SetParent(_flag.transform, false);
            pole.transform.localPosition = Vector3.up * 1f;
            pole.transform.localScale = new Vector3(0.12f, 1f, 0.12f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var lineGo = new GameObject("Line");
            lineGo.transform.SetParent(_flag.transform, false);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            _line.startWidth = _line.endWidth = 0.08f;
            _line.sharedMaterial = mat;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void OnDisable()
        {
            if (_flag != null) _flag.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_flag != null) Destroy(_flag);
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
