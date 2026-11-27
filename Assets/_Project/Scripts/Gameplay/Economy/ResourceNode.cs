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
        [SerializeField] private float harvestRadius = 1.2f;
        [SerializeField] private NavMeshObstacle obstacle;
        [SerializeField] private Collider nodeCollider;
        [SerializeField] private int maxWorkers = 10;

        private readonly List<Gatherer> _activeWorkers = new List<Gatherer>();
        private Building _farm;
        private bool _isFarmField, _farmResolved, _farmBonusApplied;

        public string NodeDefId => nodeDefId;
        public ResourceType ResourceType => resourceType;
        public int MaxAmount => maxAmount;
        public int CurrentAmount => currentAmount;
        public float GatherRate => gatherRate;
        public bool IsInfinite => isInfinite;
        public bool IsDepleted => !isInfinite && currentAmount <= 0;
        public int MaxWorkers => maxWorkers;
        public int ActiveWorkerCount => _activeWorkers.Count;

        /// <summary>The farm building this field belongs to (null for trees, mines, bushes and carcasses).</summary>
        public Building Farm { get { ResolveFarm(); return _farm; } }
        public bool IsFarmField { get { ResolveFarm(); return _isFarmField; } }

        /// <summary>
        /// AoE farm: a farm field feeds only its owner, and only once the farm is built and still standing.
        /// Every other node can be gathered by anyone.
        /// </summary>
        public bool IsUsableBy(PlayerSlot slot)
        {
            ResolveFarm();
            if (!_isFarmField) return true;
            return _farm != null && _farm.IsConstructed && !_farm.IsDead && _farm.Owner == slot;
        }

        // lazy: Awake does not run for components added in EditMode tests
        public const int FarmMaxWorkers = 4;

        private void ResolveFarm()
        {
            if (_farmResolved) return;
            _farm = GetComponentInParent<Building>();
            _isFarmField = _farm != null;
            if (_isFarmField && (maxWorkers <= 0 || maxWorkers > FarmMaxWorkers))
            {
                maxWorkers = FarmMaxWorkers;
            }
            _farmResolved = true;
        }

        public event Action<ResourceNode, int> OnAmountChanged;
        /// <summary>Any node's amount changed by harvesting (the online host forwards these to clients).</summary>
        public static event Action<ResourceNode> AnyAmountChanged;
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
            if (nodeDefId == "food_carcass" || GetComponent<AnimalAI>() != null)
            {
                if (obstacle != null)
                {
                    obstacle.carving = false;
                    obstacle.enabled = false;
                }
            }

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
            TryApplyOwnerFarmBonus();
        }

        public void TryApplyOwnerFarmBonus()
        {
            if (_farmBonusApplied) return;
            ResolveFarm();
            if (!_isFarmField || _farm == null) return;
            _farmBonusApplied = true;
            var ps = PlayerState.Get(_farm.Owner);
            int bonus = ps?.TechEffects != null ? ps.TechEffects.FarmFoodBonus : 0;
            if (bonus > 0) AddBonusAmount(bonus);
        }

        public void AddBonusAmount(int bonus)
        {
            if (bonus <= 0 || isInfinite || IsDepleted) return;
            maxAmount += bonus;
            currentAmount += bonus;
            OnAmountChanged?.Invoke(this, currentAmount);
        }

        private void ConfigureComponents()
        {
            if (nodeCollider == null)
            {
                var sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = 1.0f;
                nodeCollider = sphere;
            }

            bool isAnimalCarcass = GetComponent<AnimalAI>() != null || nodeDefId == "food_carcass";

            if (obstacle == null)
            {
                obstacle = gameObject.AddComponent<NavMeshObstacle>();
                obstacle.carving = !isAnimalCarcass;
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

                if (isAnimalCarcass)
                {
                    obstacle.enabled = false;
                }
            }
            else if (isAnimalCarcass)
            {
                obstacle.carving = false;
                obstacle.enabled = false;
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
            else if (_warnedUnknownIds.Add(nodeDefId ?? ""))
            {
                // resources.json is the single source of truth: an unknown id keeps stale serialized prefab values.
                Debug.LogWarning($"[ResourceNode] nodeDefId '{nodeDefId}' on '{name}' is not in resources.json: using serialized values ({resourceType} {maxAmount} @ {gatherRate}/s). Fix the prefab/scene id.", this);
            }
        }

        private static readonly HashSet<string> _warnedUnknownIds = new HashSet<string>();

        private static ResourceType ParseResourceType(string res)
        {
            if (string.Equals(res, "food", StringComparison.OrdinalIgnoreCase)) return ResourceType.Food;
            if (string.Equals(res, "gold", StringComparison.OrdinalIgnoreCase)) return ResourceType.Gold;
            if (string.Equals(res, "stone", StringComparison.OrdinalIgnoreCase)) return ResourceType.Stone;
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
            if (defId == "farm_field") maxWorkers = FarmMaxWorkers;

            if (defId == "food_carcass" || GetComponent<AnimalAI>() != null)
            {
                if (obstacle != null)
                {
                    obstacle.carving = false;
                    obstacle.enabled = false;
                }
            }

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
            AnyAmountChanged?.Invoke(this);

            if (currentAmount <= 0)
            {
                currentAmount = 0;
                Deplete();
            }

            return gathered;
        }

        public bool HasWorkerSlotFor(Gatherer worker)
        {
            if (!IsFarmField || maxWorkers <= 0) return true;
            _activeWorkers.RemoveAll(w => w == null);
            if (worker != null && _activeWorkers.Contains(worker)) return true;
            return _activeWorkers.Count < maxWorkers;
        }

        public bool RegisterWorker(Gatherer worker)
        {
            if (worker == null) return false;
            _activeWorkers.RemoveAll(w => w == null);
            if (_activeWorkers.Contains(worker)) return true;
            if (IsFarmField && maxWorkers > 0 && _activeWorkers.Count >= maxWorkers) return false;
            _activeWorkers.Add(worker);
            return true;
        }

        public void UnregisterWorker(Gatherer worker)
        {
            if (worker != null)
            {
                _activeWorkers.Remove(worker);
            }
            _activeWorkers.RemoveAll(w => w == null);
        }

        /// <summary>
        /// Calculates a distinct, non-overlapping perimeter harvest slot for the given worker.
        /// Distributes up to 10 workers evenly around the 360-degree perimeter of the node.
        /// </summary>
        public Vector3 GetHarvestSlotPosition(Gatherer worker)
        {
            RegisterWorker(worker);
            int slot = _activeWorkers.IndexOf(worker);
            if (slot < 0) slot = 0;

            Vector3 center = transform.position;

            // TASKS 8.7: For walkable Farm fields, distribute workers across distinct, well-spaced spots
            // inside the wheat field instead of clumping them onto one edge.
            if (IsFarmField)
            {
                float halfX = 1.6f;
                float halfZ = 1.6f;
                if (nodeCollider != null)
                {
                    Vector3 ext = nodeCollider.bounds.extents;
                    halfX = Mathf.Clamp(ext.x * 0.65f, 1.1f, 3.2f);
                    halfZ = Mathf.Clamp(ext.z * 0.65f, 1.1f, 3.2f);
                }

                // 8 distinct well-spaced farm slots (4 quadrants + 4 mid-edges)
                Vector2[] offsets = new Vector2[]
                {
                    new Vector2(-halfX, -halfZ),
                    new Vector2( halfX,  halfZ),
                    new Vector2(-halfX,  halfZ),
                    new Vector2( halfX, -halfZ),
                    new Vector2( 0f,    -halfZ),
                    new Vector2( 0f,     halfZ),
                    new Vector2(-halfX,  0f),
                    new Vector2( halfX,  0f)
                };
                Vector2 chosen = offsets[slot % offsets.Length];
                Vector3 farmPos = new Vector3(center.x + chosen.x, center.y, center.z + chosen.y);
                if (NavMesh.SamplePosition(farmPos, out NavMeshHit fHit, 3.5f, NavMesh.AllAreas))
                {
                    return fHit.position;
                }
                return farmPos;
            }

            int totalSlots = Mathf.Max(maxWorkers, _activeWorkers.Count);
            float angle = (slot * (360f / totalSlots)) * Mathf.Deg2Rad;
            Vector3 offsetDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

            float offsetDist = harvestRadius;
            if (nodeCollider != null)
            {
                Vector3 closestOnBounds = nodeCollider.ClosestPoint(center + offsetDir * 15f);
                // Maintain generous 0.65m clearance from collider surface so worker's capsule collider
                // (radius 0.35m) never penetrates the resource node's solid obstacle box collider
                offsetDist = Vector3.Distance(center, closestOnBounds) + 0.65f;
            }

            Vector3 candidatePos = center + offsetDir * offsetDist;
            if (NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return candidatePos;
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
                Vector3 closestOnBounds = nodeCollider.ClosestPoint(center + dir * 15f);
                offsetDist = Vector3.Distance(center, closestOnBounds) + 0.15f;
            }

            Vector3 candidatePos = center + dir * offsetDist;

            if (NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return candidatePos;
        }

        /// <summary>
        /// Online client: take the host's amount; reaching zero plays the same depletion as harvesting would.
        /// </summary>
        public void ApplyNetworkAmount(int amount)
        {
            if (IsDepleted || amount == currentAmount) return;
            currentAmount = Mathf.Max(0, amount);
            OnAmountChanged?.Invoke(this, currentAmount);
            if (currentAmount == 0 && !isInfinite) Deplete();
        }

        /// <summary>
        /// Depletes and despawns or collapses the node (or auto-reseeds in place if Farm Auto-Reseed is enabled).
        /// </summary>
        public void Deplete()
        {
            ResolveFarm();
            if (_isFarmField && _farm != null && !_farm.IsDead && _farm.IsConstructed && GameAuthority.IsAuthority)
            {
                var ownerState = PlayerState.Get(_farm.Owner);
                if (ownerState != null && ownerState.AutoReseedFarms)
                {
                    ResourceBag reseedCost = GameDatabase.TryGetBuilding("farm", out var farmDef) && farmDef != null
                        ? farmDef.CostBag
                        : new ResourceBag(60, 0, 0, 0);

                    if (ownerState.TrySpendResources(reseedCost))
                    {
                        int baseFood = GameDatabase.TryGetResourceNode("farm_field", out var fieldDef) && fieldDef != null
                            ? fieldDef.amount
                            : 250;
                        int techBonus = ownerState.TechEffects != null ? ownerState.TechEffects.FarmFoodBonus : 0;
                        maxAmount = baseFood + techBonus;
                        currentAmount = maxAmount;
                        _farmBonusApplied = true;

                        OnAmountChanged?.Invoke(this, currentAmount);
                        AnyAmountChanged?.Invoke(this);

                        if (Application.isPlaying)
                        {
                            RTSVfxUtility.SpawnPlacementDust(transform.position + Vector3.up * 0.25f, 1.1f);
                        }
                        return;
                    }
                }
            }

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
            ResolveFarm();
            if (_isFarmField && _farm != null)
            {
                // TASKS 7.33 (AoE2 finite farms): when a farm's food runs out, remove the entire farm building.
                var farmGo = _farm.gameObject;
                if (!Application.isPlaying)
                {
                    DestroyImmediate(farmGo);
                }
                else
                {
                    RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.4f, new Color(0.68f, 0.56f, 0.30f, 0.85f), 1.4f);
                    EntitySpawner.Destroy(farmGo);
                }
                return;
            }

            if (!Application.isPlaying)
            {
                DestroyImmediate(gameObject);
                return;
            }

            if (resourceType == ResourceType.Wood)
            {
                StartCoroutine(TreeFallAndDespawnRoutine());
            }
            else if (resourceType == ResourceType.Gold)
            {
                RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.6f, new Color(1f, 0.85f, 0.2f), 1.3f);
                Destroy(gameObject, 0.2f);
            }
            else if (resourceType == ResourceType.Stone)
            {
                RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.6f, new Color(0.62f, 0.62f, 0.66f), 1.3f);
                Destroy(gameObject, 0.2f);
            }
            else if (TryGetComponent<Unit>(out _))
            {
                // a hunted animal's carcass: AnimalAI sinks it and then despawns the networked unit
            }
            else
            {
                RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.5f, new Color(0.6f, 0.6f, 0.6f), 1.1f);
                Destroy(gameObject, 0.2f);
            }
        }

        private System.Collections.IEnumerator TreeFallAndDespawnRoutine()
        {
            // Pick a random fall direction
            float randomAngle = UnityEngine.Random.Range(0f, 360f);
            Vector3 fallAxis = Quaternion.Euler(0, randomAngle, 0) * Vector3.right;
            Quaternion startRot = transform.rotation;

            // Fall over duration: ~1.4 seconds with gravity acceleration
            float fallDuration = 1.4f;
            float elapsed = 0f;

            while (elapsed < fallDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / fallDuration);
                // Ease In curve (accelerating fall due to gravity)
                float angle = Mathf.Lerp(0f, 85f, t * t);
                transform.rotation = Quaternion.AngleAxis(angle, fallAxis) * startRot;
                yield return null;
            }

            // Rest on ground for 2.5 seconds
            yield return new WaitForSeconds(2.5f);

            // Sink into the ground
            float sinkDuration = 1.8f;
            elapsed = 0f;
            Vector3 startPos = transform.position;

            while (elapsed < sinkDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / sinkDuration);
                transform.position = startPos - Vector3.up * (t * 2.5f);
                yield return null;
            }

            Destroy(gameObject);
        }

        /// <summary>
        /// Finds the closest non-depleted resource node of a given type.
        /// Farm fields count only when they are usable by <paramref name="forOwner"/> (never for PlayerSlot.None).
        /// </summary>
        public static ResourceNode FindClosest(Vector3 position, ResourceType type, ResourceNode exclude = null, PlayerSlot forOwner = PlayerSlot.None)
        {
            ResourceNode closest = null;
            float closestDistSqr = float.MaxValue;

            for (int i = 0; i < _allNodes.Count; i++)
            {
                var node = _allNodes[i];
                if (node == null || node == exclude || node.IsDepleted) continue;
                if (node.ResourceType != type) continue;
                if (node.IsFarmField && !node.IsUsableBy(forOwner)) continue;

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
                          resourceType == ResourceType.Food ? Color.yellow :
                          resourceType == ResourceType.Stone ? Color.gray : Color.magenta;
            Gizmos.DrawWireSphere(transform.position, harvestRadius);
        }
    }
}
