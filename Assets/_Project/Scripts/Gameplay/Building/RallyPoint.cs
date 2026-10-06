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
