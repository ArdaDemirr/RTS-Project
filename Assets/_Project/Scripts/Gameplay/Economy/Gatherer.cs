using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    public enum GatherState
    {
        Idle,
        MovingToNode,
        Harvesting,
        MovingToDropoff,
        Depositing
    }

    /// <summary>
    /// Worker component handling RTS resource gathering lifecycle:
    /// MoveToNode -> Gather (animation + tick) -> MoveToDropoff -> Deposit -> Repeat.
    /// Supports automatic node fallback when a node depletes.
    /// Strictly Core/Gameplay separated (no Fusion).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class Gatherer : MonoBehaviour
    {
        [Header("Tuning")]
        [SerializeField] private int maxCarryCapacity = 15;
        [SerializeField] private float harvestRange = 2.4f;
        [SerializeField] private float depositRange = 3.5f;

        [Header("Runtime State")]
        [SerializeField] private GatherState state = GatherState.Idle;
        [SerializeField] private ResourceType carriedType = ResourceType.Wood;
        [SerializeField] private int carriedAmount = 0;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;
        private WorkerBuilder _workerBuilder;

        private ResourceNode _targetNode;
        private DropoffPoint _targetDropoff;
        private ResourceType _lastGatheredType = ResourceType.Wood;
        private float _gatherProgressAcc = 0f;
        private float _repathTimer = 0f;
        private float _stuckTimer = 0f;
        private float _orbitAngleOffset = 0f;
        private PlayerSlot _owner = PlayerSlot.P1;

        // Interior trees of a dense forest: the trees' carved obstacles leave no walkable point next to them, so the
        // agent only gets a partial path that ends short of reach, and the worker re-requested the same slot forever
        // (stuck in MovingToNode). Now: harvest if the path end is within a slightly longer reach, else switch to the
        // nearest reachable node of the same type in that forest, a bounded number of times.
        public const float PartialPathReachBonus = 1.0f;
        public const float ForestSearchRadius = 15f;
        private const int MaxReachabilityChecks = 8;
        private const int MaxRetargetsPerTrip = 3;
        public const int MaxFarRepathsPerTrip = 4;
        private static NavMeshPath s_path;
        private int _retargetCount;
        private int _farRepathCount;
        private bool _hasApproachPoint;      // verified reachable approach point for the current node (after a retarget)
        private Vector3 _approachPoint;

        public enum PartialPathDecision { KeepMoving, Gather, Retarget, Repath }

        public GatherState State => state;
        public ResourceType CarriedType => carriedType;
        public int CarriedAmount => carriedAmount;
        public int MaxCarryCapacity
        {
            get
            {
                int bonus = 0;
                if (TechManager.Instance != null && _unit != null)
                {
                    bonus = TechManager.Instance.GetEffects(Owner).GetCarryBonus(_unit.UnitId);
                }
                return maxCarryCapacity + bonus;
            }
        }
        public ResourceNode TargetNode => _targetNode;
        public bool IsCarrying => carriedAmount > 0;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();
            _workerBuilder = GetComponent<WorkerBuilder>();

            InitializeFromConfig();
        }

        private void InitializeFromConfig()
        {
            try
            {
                if (GameDatabase.Config?.economy != null)
                {
                    maxCarryCapacity = GameDatabase.Config.economy.base_carry_capacity;
                }
            }
            catch
            {
                maxCarryCapacity = 15;
            }
        }

        private void Update()
        {
            switch (state)
            {
                case GatherState.MovingToNode:
                    HandleMovingToNode();
                    break;

                case GatherState.Harvesting:
                    HandleHarvesting();
                    break;

                case GatherState.MovingToDropoff:
                    HandleMovingToDropoff();
                    break;
            }
        }

        public void SetOwner(PlayerSlot slot)
        {
            _owner = slot;
        }

        // The unit's owner wins: _owner defaulted to P1 and nothing set it, so every worker gathered for P1
        // (online, P2's gold went into P1's stock and P2's workers looked for P1's drop-off points)
        private PlayerSlot Owner => _unit != null ? _unit.Owner : _owner;

        public void CommandGather(ResourceNode node)
        {
            if (node == null || node.IsDepleted || !node.IsUsableBy(Owner)) return;

            // Cancel any building construction order
            if (_workerBuilder != null && _workerBuilder.State != WorkerBuildState.Idle)
            {
                _workerBuilder.CancelTask();
            }

            if (_targetNode != null)
            {
                _targetNode.UnregisterWorker(this);
            }

            _targetNode = node;
            _lastGatheredType = node.ResourceType;
            _hasApproachPoint = false;
            _retargetCount = 0;
            _farRepathCount = 0;

            if (_animator != null)
            {
                _animator.SetWorking(false);
                _animator.SetGatheringActivity(_lastGatheredType, false);
            }

            Vector3 dest = ApproachPoint();
            if (_movement != null)
            {
                _movement.MoveTo(dest);
            }

            state = GatherState.MovingToNode;
            _repathTimer = 0f;
            _gatherProgressAcc = 0f;
        }

        public void CommandDeliver(DropoffPoint dropoff = null)
        {
            if (_workerBuilder != null && _workerBuilder.State != WorkerBuildState.Idle)
            {
                _workerBuilder.CancelTask();
            }

            if (_animator != null)
            {
                _animator.SetWorking(false);
                _animator.SetGatheringActivity(_lastGatheredType, false);
            }

            if (dropoff == null)
            {
                dropoff = DropoffLocator.FindClosest(transform.position, carriedType, Owner);
                if (dropoff == null)
                {
                    state = GatherState.Idle;
                    return;
                }
            }

            if (carriedAmount == 0)
            {
                // Nothing to drop off; simply move to building
                Vector3 movePos = dropoff.GetClosestDropoffPosition(transform.position, this);
                if (_movement != null) _movement.MoveTo(movePos);
                return;
            }

            if (!dropoff.Accepts(carriedType))
            {
                // This dropoff does not accept this resource (e.g. wood to mining camp)
                var alternative = DropoffLocator.FindClosest(transform.position, carriedType, Owner);
                if (alternative != null)
                {
                    dropoff = alternative;
                }
                else
                {
                    Vector3 movePos = dropoff.GetClosestDropoffPosition(transform.position, this);
                    if (_movement != null) _movement.MoveTo(movePos);
                    return;
                }
            }

            _targetDropoff = dropoff;
            _stuckTimer = 0f;
            _orbitAngleOffset = 0f;
            _repathTimer = 0f;

            Vector3 dropoffPos = _targetDropoff.GetClosestDropoffPosition(transform.position, this, _orbitAngleOffset);
            if (_movement != null)
            {
                _movement.MoveTo(dropoffPos);
            }

            state = GatherState.MovingToDropoff;
        }

        /// <summary>The target is gone: depleted, destroyed, or a farm that is no longer ours / standing.</summary>
        private bool TargetNodeLost => _targetNode == null || _targetNode.IsDepleted || !_targetNode.IsUsableBy(Owner);

        private void HandleMovingToNode()
        {
            if (TargetNodeLost)
            {
                HandleNodeLost();
                return;
            }

            Collider col = _targetNode.GetComponent<Collider>();
            float surfaceDist = col != null 
                ? Vector3.Distance(transform.position, col.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, _targetNode.transform.position);

            bool arrived = surfaceDist <= harvestRange;
            if (!arrived && _movement != null && _movement.Agent != null && _movement.Agent.isOnNavMesh)
            {
                var agent = _movement.Agent;
                bool unreachable = !agent.pathPending &&
                                   (agent.pathStatus == NavMeshPathStatus.PathInvalid ||
                                    (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathPartial));
                if (unreachable)
                {
                    float endDist = agent.pathStatus == NavMeshPathStatus.PathInvalid
                        ? float.MaxValue
                        : SurfaceDistance(col, _targetNode.transform.position, agent.pathEndPosition);
                    bool settled = agent.remainingDistance <= agent.stoppingDistance + 0.35f || agent.velocity.sqrMagnitude < 0.08f;
                    Vector3 endToNode = _targetNode.transform.position - agent.pathEndPosition;
                    endToNode.y = 0f;
                    if (endDist != float.MaxValue && endToNode.sqrMagnitude > ForestSearchRadius * ForestSearchRadius)
                    {
                        // A long path cut short far from the node (path search limit), not a blocked node:
                        // walk to its end, then ask again from there (a bounded number of times per trip).
                        bool atPathEnd = agent.remainingDistance <= agent.stoppingDistance + 0.35f;
                        var farDecision = DecideFarPartialPath(atPathEnd, _farRepathCount, MaxFarRepathsPerTrip);
                        if (farDecision == PartialPathDecision.Repath && _movement != null)
                        {
                            _farRepathCount++;
                            _movement.Stop();
                            _movement.MoveTo(ApproachPoint());
                        }
                        else if (farDecision == PartialPathDecision.Retarget)
                        {
                            _farRepathCount = 0;
                            RetargetOrGiveUp();
                        }
                        return;
                    }
                    var decision = DecidePartialPath(endDist, surfaceDist, settled, harvestRange + PartialPathReachBonus);
                    if (decision == PartialPathDecision.Retarget)
                    {
                        RetargetOrGiveUp();
                        return;
                    }
                    if (decision == PartialPathDecision.Gather) arrived = true;
                }

                if (arrived)
                {
                    // accepted at the end of a partial path
                }
                else if (!agent.pathPending && (!agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.35f) &&
                         surfaceDist <= harvestRange + PartialPathReachBonus)
                {
                    // At the end of the path (the agent may already have dropped it) and as close as the NavMesh allows
                    arrived = true;
                }
                else if (agent.hasPath && agent.velocity.sqrMagnitude < 0.08f)
                {
                    _stuckTimer += Time.deltaTime;
                    if (_stuckTimer >= 0.8f)
                    {
                        _stuckTimer = 0f;
                        if (surfaceDist <= harvestRange + 0.8f)
                        {
                            arrived = true;
                        }
                        else
                        {
                            // Shift to another harvest slot around node
                            Vector3 dest = ApproachPoint();
                            _movement.MoveTo(dest);
                        }
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                }
            }

            if (arrived)
            {
                // Arrived at resource node perimeter slot
                _stuckTimer = 0f;
                _retargetCount = 0;
                _farRepathCount = 0;
                if (_movement != null)
                {
                    _movement.Stop();
                }

                FaceTarget(_targetNode.transform.position);

                if (_animator != null)
                {
                    _animator.SetGatheringActivity(_targetNode != null ? _targetNode.ResourceType : ResourceType.Wood, true);
                }

                state = GatherState.Harvesting;
                _gatherProgressAcc = 0f;
            }
            else
            {
                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 1.5f)
                {
                    _repathTimer = 0f;
                    Vector3 dest = ApproachPoint();
                    if (_movement != null)
                    {
                        _movement.MoveTo(dest);
                    }
                }
            }
        }

        private Vector3 ApproachPoint()
        {
            if (_hasApproachPoint)
            {
                _targetNode.RegisterWorker(this);
                return _approachPoint;
            }
            return _targetNode.GetHarvestSlotPosition(this);
        }

        private static float SurfaceDistance(Collider col, Vector3 center, Vector3 point)
        {
            return col != null && col.enabled
                ? Vector3.Distance(point, col.ClosestPoint(point))
                : Vector3.Distance(point, center);
        }

        /// <summary>
        /// What to do while the path to the node is partial (or invalid): the end of the path is the closest the worker
        /// can get. Gather once settled there if that is within the extended reach, otherwise pick another node.
        /// </summary>
        public static PartialPathDecision DecidePartialPath(float pathEndSurfaceDist, float currentSurfaceDist, bool settled, float extendedReach)
        {
            if (pathEndSurfaceDist > extendedReach) return PartialPathDecision.Retarget;
            if (settled && currentSurfaceDist <= extendedReach) return PartialPathDecision.Gather;
            return PartialPathDecision.KeepMoving;
        }

        /// <summary>
        /// A partial path that ends far from the node (cut by the path search limit): wait until the worker is at its
        /// end, then ask for a new path from there; after <paramref name="maxRepaths"/> such re-paths treat the node
        /// as unreachable (retarget, else idle / drop-off) so the worker can never loop forever.
        /// </summary>
        public static PartialPathDecision DecideFarPartialPath(bool atPathEnd, int repathsSoFar, int maxRepaths)
        {
            if (!atPathEnd) return PartialPathDecision.KeepMoving;
            return repathsSoFar < maxRepaths ? PartialPathDecision.Repath : PartialPathDecision.Retarget;
        }

        /// <summary>
        /// The node to gather from instead of an unreachable one: the original node if it can be reached after all,
        /// else the nearest (to the worker) node of the same type within <paramref name="radius"/> of the original
        /// (same forest / mine cluster). At most <paramref name="maxChecks"/> reachability checks (each is a path query).
        /// </summary>
        public static ResourceNode PickReachableNode(IReadOnlyList<ResourceNode> nodes, ResourceNode origin, Vector3 workerPos,
            float radius, int maxChecks, Func<ResourceNode, bool> isReachable)
        {
            if (origin == null || nodes == null || isReachable == null || maxChecks <= 0) return null;

            int checks = 0;
            if (!origin.IsDepleted)
            {
                checks++;
                if (isReachable(origin)) return origin;
            }

            Vector3 o = origin.transform.position;
            float radiusSqr = radius * radius;
            var candidates = new List<ResourceNode>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                // other farms are not "the same forest": a farmer never wanders to another farm on his own
                if (n == null || n == origin || n.IsDepleted || n.ResourceType != origin.ResourceType || n.IsFarmField) continue;
                Vector3 d = n.transform.position - o;
                d.y = 0f;
                if (d.sqrMagnitude <= radiusSqr) candidates.Add(n);
            }
            candidates.Sort((a, b) =>
                (a.transform.position - workerPos).sqrMagnitude.CompareTo((b.transform.position - workerPos).sqrMagnitude));

            for (int i = 0; i < candidates.Count && checks < maxChecks; i++, checks++)
            {
                if (isReachable(candidates[i])) return candidates[i];
            }
            return null;
        }

        private bool TryFindReachableApproach(ResourceNode node, Vector3 from, out Vector3 point)
        {
            point = node.GetClosestHarvestPosition(from);
            if (s_path == null) s_path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, point, NavMesh.AllAreas, s_path) || s_path.corners.Length == 0) return false;

            Vector3 end = s_path.corners[s_path.corners.Length - 1];
            if (SurfaceDistance(node.GetComponent<Collider>(), node.transform.position, end) > harvestRange + PartialPathReachBonus) return false;
            point = end;
            return true;
        }

        private void RetargetOrGiveUp()
        {
            ResourceNode origin = _targetNode;
            Vector3 from = transform.position;
            Vector3 point = from;
            ResourceNode next = null;
            if (_retargetCount < MaxRetargetsPerTrip)
            {
                _retargetCount++;
                // stops at the first reachable node, so 'point' is that node's approach point
                next = PickReachableNode(ResourceNode.AllNodes, origin, from, ForestSearchRadius, MaxReachabilityChecks,
                    n => TryFindReachableApproach(n, from, out point));
            }

            if (next == null)
            {
                // Nothing reachable nearby: stop here instead of re-pathing forever.
                if (_movement != null) _movement.Stop();
                if (origin != null) origin.UnregisterWorker(this);
                _targetNode = null;
                _hasApproachPoint = false;
                if (carriedAmount > 0) HeadToDropoff();
                else state = GatherState.Idle;
                return;
            }

            if (next != origin)
            {
                if (origin != null) origin.UnregisterWorker(this);
                _targetNode = next;
                next.RegisterWorker(this);
            }

            _approachPoint = point;
            _hasApproachPoint = true;
            _stuckTimer = 0f;
            _repathTimer = 0f;
            if (_movement != null) _movement.MoveTo(point);
        }

        private void HandleHarvesting()
        {
            if (TargetNodeLost)
            {
                if (_animator != null)
                {
                    _animator.SetGatheringActivity(_lastGatheredType, false);
                }

                if (carriedAmount > 0)
                {
                    HeadToDropoff();
                }
                else
                {
                    HandleNodeLost();
                }
                return;
            }

            // Hysteresis buffer: only abort harvesting if pushed significantly away (> harvestRange + 1.2f)
            Collider hCol = _targetNode.GetComponent<Collider>();
            float hDist = hCol != null
                ? Vector3.Distance(transform.position, hCol.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, _targetNode.transform.position);

            if (hDist > harvestRange + 1.2f)
            {
                if (_animator != null)
                {
                    _animator.SetGatheringActivity(_lastGatheredType, false);
                }
                state = GatherState.MovingToNode;
                Vector3 dest = ApproachPoint();
                if (_movement != null) _movement.MoveTo(dest);
                return;
            }

            FaceTarget(_targetNode.transform.position);

            // Tick gather progress
            _gatherProgressAcc += _targetNode.GatherRate * Time.deltaTime;
            if (_gatherProgressAcc >= 1.0f)
            {
                int ticks = Mathf.FloorToInt(_gatherProgressAcc);
                int spaceLeft = MaxCarryCapacity - carriedAmount;
                int toHarvest = Mathf.Min(ticks, spaceLeft);

                if (toHarvest > 0)
                {
                    // If switching to a different resource type without dropping off, discard previous resources (AoE2 mechanic)
                    if (carriedAmount > 0 && carriedType != _targetNode.ResourceType)
                    {
                        carriedAmount = 0;
                        spaceLeft = MaxCarryCapacity;
                        toHarvest = Mathf.Min(ticks, spaceLeft);
                    }

                    int gathered = _targetNode.Harvest(toHarvest);
                    carriedAmount += gathered;
                    carriedType = _targetNode.ResourceType;
                    _lastGatheredType = carriedType;
                    _gatherProgressAcc -= toHarvest;
                }

                if (carriedAmount >= MaxCarryCapacity)
                {
                    // Full inventory!
                    if (_animator != null)
                    {
                        _animator.SetGatheringActivity(_lastGatheredType, false);
                    }
                    HeadToDropoff();
                }
            }
        }

        private void HeadToDropoff()
        {
            _targetDropoff = DropoffLocator.FindClosest(transform.position, carriedType, Owner);
            if (_targetDropoff == null)
            {
                // No dropoff found in world; stand idle
                state = GatherState.Idle;
                return;
            }

            _stuckTimer = 0f;
            _orbitAngleOffset = 0f;
            Vector3 dropoffPos = _targetDropoff.GetClosestDropoffPosition(transform.position, this, _orbitAngleOffset);
            if (_movement != null)
            {
                _movement.MoveTo(dropoffPos);
            }

            state = GatherState.MovingToDropoff;
            _repathTimer = 0f;
        }

        private void HandleMovingToDropoff()
        {
            if (_targetDropoff == null || !_targetDropoff.Accepts(carriedType))
            {
                _targetDropoff = DropoffLocator.FindClosest(transform.position, carriedType, Owner);
                if (_targetDropoff == null)
                {
                    state = GatherState.Idle;
                    return;
                }
            }

            Collider col = _targetDropoff.GetComponent<Collider>();
            float surfaceDist = col != null 
                ? Vector3.Distance(transform.position, col.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, _targetDropoff.transform.position);

            // Generous arrival distance for drop-off buildings (Town Center, Camps, Mill)
            bool arrived = surfaceDist <= depositRange + 1.2f;
            if (!arrived && _movement != null && _movement.Agent != null && _movement.Agent.isOnNavMesh)
            {
                var agent = _movement.Agent;
                if (agent.hasPath && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.8f && surfaceDist <= depositRange + 3.0f)
                {
                    arrived = true;
                }
                else if (agent.hasPath && agent.velocity.sqrMagnitude < 0.08f)
                {
                    // Blocked or crowded by other workers approaching the dropoff!
                    _stuckTimer += Time.deltaTime;
                    if (_stuckTimer >= 0.6f)
                    {
                        _stuckTimer = 0f;
                        // If already close to the building apron, allow dropoff without forcing through crowd
                        if (surfaceDist <= depositRange + 2.5f)
                        {
                            arrived = true;
                        }
                        else
                        {
                            // Orbit/fan around the building perimeter to find an unblocked opening!
                            _orbitAngleOffset += 45f;
                            if (_orbitAngleOffset >= 360f) _orbitAngleOffset -= 360f;
                            Vector3 dest = _targetDropoff.GetClosestDropoffPosition(transform.position, this, _orbitAngleOffset);
                            if (_movement != null)
                            {
                                _movement.MoveTo(dest);
                            }
                        }
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                }
            }

            if (arrived)
            {
                // Deposit resources
                DepositResources();
            }
            else
            {
                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 1.5f)
                {
                    _repathTimer = 0f;
                    Vector3 dest = _targetDropoff.GetClosestDropoffPosition(transform.position, this, _orbitAngleOffset);
                    if (_movement != null)
                    {
                        _movement.MoveTo(dest);
                    }
                }
            }
        }

        private void DepositResources()
        {
            if (_targetDropoff != null)
            {
                _targetDropoff.UnregisterWorker(this);
            }
            _stuckTimer = 0f;
            _orbitAngleOffset = 0f;

            if (carriedAmount > 0)
            {
                var player = PlayerState.Get(Owner);
                if (player != null)
                {
                    player.AddResource(carriedType, carriedAmount);
                }

                carriedAmount = 0;
            }

            // After depositing, return to node or find nearby node
            if (!TargetNodeLost)
            {
                Vector3 dest = ApproachPoint();
                if (_movement != null)
                {
                    _movement.MoveTo(dest);
                }
                state = GatherState.MovingToNode;
                _repathTimer = 0f;
                _retargetCount = 0;
                _farRepathCount = 0;
            }
            else
            {
                if (_targetNode != null)
                {
                    // Node was depleted while delivering; search for closest same type
                    var nextNode = ResourceNode.FindClosest(transform.position, _lastGatheredType, _targetNode, Owner);
                    if (nextNode != null)
                    {
                        CommandGather(nextNode);
                        return;
                    }
                    _targetNode.UnregisterWorker(this);
                    _targetNode = null;
                }

                state = GatherState.Idle;
                if (_animator != null)
                {
                    _animator.SetGatheringActivity(_lastGatheredType, false);
                }
            }
        }

        private void HandleNodeLost()
        {
            if (_animator != null)
            {
                _animator.SetWorking(false);
            }

            if (carriedAmount > 0)
            {
                HeadToDropoff();
                return;
            }

            var nextNode = ResourceNode.FindClosest(transform.position, _lastGatheredType, _targetNode, Owner);
            if (nextNode != null)
            {
                CommandGather(nextNode);
            }
            else
            {
                if (_targetNode != null)
                {
                    _targetNode.UnregisterWorker(this);
                    _targetNode = null;
                }
                state = GatherState.Idle;
            }
        }

        private void FaceTarget(Vector3 worldTarget)
        {
            Vector3 toTarget = worldTarget - transform.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 10f);
            }
        }

        public void CancelGathering()
        {
            if (_animator != null)
            {
                _animator.SetWorking(false);
                _animator.SetGatheringActivity(_lastGatheredType, false);
            }

            if (_targetNode != null)
            {
                _targetNode.UnregisterWorker(this);
                _targetNode = null;
            }

            _targetDropoff = null;
            _hasApproachPoint = false;
            state = GatherState.Idle;
        }

        public void SetCarriedResourcesForTest(ResourceType type, int amount)
        {
            carriedType = type;
            carriedAmount = Mathf.Clamp(amount, 0, maxCarryCapacity);
            _lastGatheredType = type;
        }

        public void DepositResourcesForTest()
        {
            DepositResources();
        }

        private void OnDisable()
        {
            CancelGathering();
        }

        private void OnDestroy()
        {
            CancelGathering();
        }
    }
}
