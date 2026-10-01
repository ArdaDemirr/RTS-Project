using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Represents an in-world gatherable resource node (Tree, Berry Bush, Gold Mine).
    /// Tracks remaining resource quantity, harvest rates, interaction perimeter, and depletion lifecycle.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [SelectionBase]
    [DisallowMultipleComponent]
    public class ResourceNode : MonoBehaviour
    {
        private static readonly List<ResourceNode> _allNodes = new List<ResourceNode>();
        public static IReadOnlyList<ResourceNode> AllNodes => _allNodes;

        [Header("Definition")]
        [Tooltip("Def ID matching resources.json (e.g. 'tree', 'berry_bush', 'gold_mine')")]
        [SerializeField] private string nodeDefId = "tree";
        [SerializeField] private ResourceType resourceType = ResourceType.Wood;

        [Header("Quantities & Rates")]
        [SerializeField] private int maxAmount = 100;
        [SerializeField] private int currentAmount = 100;
        [SerializeField] private float gatherRate = 1.0f; // units per second
        [SerializeField] private bool isInfinite = false;

        [Header("Interaction & Pathing")]
        [SerializeField] private float harvestRadius = 2.0f;
        [SerializeField] private NavMeshObstacle obstacle;
        [SerializeField] private Collider nodeCollider;

        public string NodeDefId => nodeDefId;
        public ResourceType ResourceType => resourceType;
        public int MaxAmount => maxAmount;
        public int CurrentAmount => currentAmount;
        public float GatherRate => gatherRate;
        public bool IsInfinite => isInfinite;
        public bool IsDepleted => !isInfinite && currentAmount <= 0;

        public event Action<ResourceNode, int> OnAmountChanged;
        public event Action<ResourceNode> OnDepleted;

        private void Awake()
        {
            if (nodeCollider == null) nodeCollider = GetComponent<Collider>();
            if (obstacle == null) obstacle = GetComponent<NavMeshObstacle>();

            ConfigureComponents();
            InitializeFromDatabase();
        }

        private void OnEnable()
        {
            if (!_allNodes.Contains(this))
            {
                _allNodes.Add(this);
            }
        }

        private void OnDisable()
        {
            _allNodes.Remove(this);
        }

        private void Start()
        {
            int resourceLayer = LayerMask.NameToLayer("Resource");
            if (resourceLayer != -1 && gameObject.layer != resourceLayer)
            {
                gameObject.layer = resourceLayer;
                foreach (Transform child in transform)
                {
                    child.gameObject.layer = resourceLayer;
                }
            }
        }

        private void ConfigureComponents()
        {
            if (nodeCollider == null)
            {
                var sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = 1.0f;
                nodeCollider = sphere;
            }

            if (obstacle == null)
            {
                obstacle = gameObject.AddComponent<NavMeshObstacle>();
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
                obstacle.shape = NavMeshObstacleShape.Box;

                if (nodeCollider is BoxCollider box)
                {
                    obstacle.center = box.center;
                    obstacle.size = box.size;
                }
                else
                {
                    obstacle.size = new Vector3(1.5f, 2.0f, 1.5f);
                }
            }
        }

        private void InitializeFromDatabase()
        {
            if (GameDatabase.TryGetResourceNode(nodeDefId, out var def))
            {
                resourceType = ParseResourceType(def.resource);
                maxAmount = def.amount;
                currentAmount = def.amount;
                gatherRate = def.gather_rate;
                isInfinite = def.infinite;
            }
        }

        private static ResourceType ParseResourceType(string res)
        {
            if (string.Equals(res, "food", StringComparison.OrdinalIgnoreCase)) return ResourceType.Food;
            if (string.Equals(res, "gold", StringComparison.OrdinalIgnoreCase)) return ResourceType.Gold;
            return ResourceType.Wood;
        }

        /// <summary>
        /// Explicit initialization for tests or dynamic node spawners.
        /// </summary>
        public void Initialize(string defId, ResourceType type, int amount, float rate, bool infinite = false)
        {
            nodeDefId = defId;
            resourceType = type;
            maxAmount = amount;
            currentAmount = amount;
            gatherRate = rate;
            isInfinite = infinite;

            if (!_allNodes.Contains(this))
            {
                _allNodes.Add(this);
            }
        }

        /// <summary>
        /// Harvests up to requestedAmount from this node.
        /// Returns the actual amount harvested.
        /// </summary>
        public int Harvest(int requestedAmount)
        {
            if (IsDepleted || requestedAmount <= 0) return 0;

            if (isInfinite)
            {
                OnAmountChanged?.Invoke(this, currentAmount);
                return requestedAmount;
            }

            int gathered = Mathf.Min(requestedAmount, currentAmount);
            currentAmount -= gathered;
            OnAmountChanged?.Invoke(this, currentAmount);

            if (currentAmount <= 0)
            {
                currentAmount = 0;
                Deplete();
            }

            return gathered;
        }

        /// <summary>
        /// Calculates the best interaction point on the perimeter of this node for a worker at workerPos.
        /// </summary>
        public Vector3 GetClosestHarvestPosition(Vector3 workerPos)
        {
            Vector3 center = transform.position;
            Vector3 dir = (workerPos - center);
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.001f)
            {
                dir = Vector3.forward;
            }
            else
            {
                dir.Normalize();
            }

            float offsetDist = harvestRadius;
            if (nodeCollider != null)
            {
                Vector3 closestOnBounds = nodeCollider.ClosestPoint(center + dir * 10f);
                offsetDist = Vector3.Distance(center, closestOnBounds) + 0.8f;
            }

            Vector3 candidatePos = center + dir * offsetDist;

            if (NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return candidatePos;
        }

        /// <summary>
        /// Depletes and despawns or collapses the node.
        /// </summary>
        public void Deplete()
        {
            if (obstacle != null)
            {
                obstacle.enabled = false;
            }

            if (nodeCollider != null)
            {
                nodeCollider.enabled = false;
            }

            _allNodes.Remove(this);
            OnDepleted?.Invoke(this);

            // Publish game event
            GameServices.Events?.Publish(new GameEvent(
                GameEventType.ResourceDepleted,
                PlayerSlot.None,
                string.Empty,
                nodeDefId,
                Time.time
            ));

            // Sinking/collapsing animation or destroy
            if (Application.isPlaying)
            {
                Destroy(gameObject, 0.2f);
            }
            else
            {
                DestroyImmediate(gameObject);
            }
        }

        /// <summary>
        /// Finds the closest non-depleted resource node of a given type.
        /// </summary>
        public static ResourceNode FindClosest(Vector3 position, ResourceType type, ResourceNode exclude = null)
        {
            ResourceNode closest = null;
            float closestDistSqr = float.MaxValue;

            for (int i = 0; i < _allNodes.Count; i++)
            {
                var node = _allNodes[i];
                if (node == null || node == exclude || node.IsDepleted) continue;
                if (node.ResourceType != type) continue;

                float distSqr = (node.transform.position - position).sqrMagnitude;
                if (distSqr < closestDistSqr)
                {
                    closestDistSqr = distSqr;
                    closest = node;
                }
            }

            return closest;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = resourceType == ResourceType.Wood ? Color.green :
                          resourceType == ResourceType.Food ? Color.yellow : Color.magenta;
            Gizmos.DrawWireSphere(transform.position, harvestRadius);
        }
    }
}
