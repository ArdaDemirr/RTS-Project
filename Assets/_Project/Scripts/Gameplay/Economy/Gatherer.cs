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

    /// <summary>What a worker does when its <see cref="StallWatchdog"/> fires in a moving state.</summary>
    public enum StallDecision { Arrive, Repath, GiveUp }

    /// <summary>
    /// Generic "busy but motionless" detector for worker move states. A worker that has not travelled
    /// <c>minTravel</c> metres (XZ) for <c>window</c> seconds is stalled, whatever the NavMeshAgent reports:
    /// no path at a far slot (stands still), or a blocked path (walks in place). Each firing re-arms it, so the
    /// caller escalates (re-path / retarget / idle) once per window.
    /// </summary>
    public sealed class StallWatchdog
    {
        public const float DefaultWindow = 3f;
        public const float DefaultMinTravel = 0.6f;

        private Vector3 _anchor;
        private float _timer;
        private bool _armed;

        public void Reset(Vector3 position)
        {
            _anchor = position;
            _timer = 0f;
            _armed = true;
        }

        /// <summary>True once per window of no progress.</summary>
        public bool Tick(Vector3 position, float deltaTime, float window = DefaultWindow, float minTravel = DefaultMinTravel)
        {
            if (!_armed)
            {
                Reset(position);
                return false;
            }

            Vector3 moved = position - _anchor;
            moved.y = 0f;
            if (moved.sqrMagnitude >= minTravel * minTravel)
            {
                Reset(position);
                return false;
            }

            _timer += deltaTime;
            if (_timer < window) return false;
            Reset(position);
            return true;
        }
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
        /// <summary>Raised when a gatherer (workers and farms alike) delivers resources: owner, type, amount.</summary>
        public static event Action<PlayerSlot, ResourceType, int> ResourceDeposited;

        /// <summary>Test hook: raise the deposit event without a gatherer.</summary>
        public static void RaiseResourceDepositedForTest(PlayerSlot slot, ResourceType type, int amount) => ResourceDeposited?.Invoke(slot, type, amount);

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
        private float _gatherSfxTimer = 0.2f;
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

        // No-progress watchdog (U8): a worker could sit in MovingToNode / MovingToDropoff forever with no path
        // (slot sampled out of reach) or a blocked one, showing "gathering" while standing still.
        public const int MaxDropoffStalls = 8;              // 8 x 45 deg = a full orbit of the drop-off
        public const float HarvestNoGainTimeout = 12f;
        private readonly StallWatchdog _moveWatchdog = new StallWatchdog();
        private GatherState _watchedState = GatherState.Idle;
        private int _dropoffStalls;
        private float _harvestNoGainTimer;

        // Waiting in the queue around a busy node is not "stuck": a few windows of patience before retargeting.
        public const float NearQueueMargin = 3f;
        public const int MaxNearWaitStalls = 3;
        private int _nearWaitStalls;

        // Giving up a node must not end the job: after a drop-off (or a give-up with empty hands) the worker looks for
        // the nearest reachable node of the same type around where it last worked, a bounded number of times until
        // it harvests something again (U8 regression: whole wood line went Idle next to 27 live trees).
        public const float ResumeSearchRadius = 20f;
        public const int MaxResumesWithoutGain = 3;
        private int _resumeCount;
        private int _altNodeTries;   // unreachable-node fallbacks since the last harvest gain (bounded to 1)
        private Vector3 _lastNodePosition;
        private bool _hasLastNodePosition;
        private bool _lastNodeWasFarm;

        /// <summary>AoE style: a depleted node's worker moves on to the nearest explored same-type node within this many metres.</summary>
        public const float NextNodeRadius = 8f;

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
            if (state != _watchedState)
            {
                // every state entry starts a fresh no-progress window
                _watchedState = state;
                _moveWatchdog.Reset(transform.position);
                _harvestNoGainTimer = 0f;
            }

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
            if (!node.HasWorkerSlotFor(this)) return;

            // Cancel any building construction order
            if (_workerBuilder != null && _workerBuilder.State != WorkerBuildState.Idle)
            {
                _workerBuilder.CancelTask();
            }

            if (_targetNode != null && _targetNode != node)
            {
                _targetNode.UnregisterWorker(this);
            }

            if (!node.RegisterWorker(this)) return;
            _targetNode = node;
            _lastGatheredType = node.ResourceType;
            _lastNodePosition = node.transform.position;
            _hasLastNodePosition = true;
            _lastNodeWasFarm = node.IsFarmField;
            _hasApproachPoint = false;
            _retargetCount = 0;
            _farRepathCount = 0;
            _nearWaitStalls = 0;
            _altNodeTries = 0;
            _resumeCount = 0;   // a fresh order (player or auto-chain); TryResumeNearLastNode restores its own count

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
            _dropoffStalls = 0;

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

            // TASKS 8.7: When multiple workers share a node (especially farms/trees/mines), walk to the assigned
            // perimeter/field slot instead of all stopping piled up on the nearest edge.
            Vector3 slotTarget = ApproachPoint();
            float slotDistXZ = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(slotTarget.x, slotTarget.z));
            bool singleWorker = _targetNode.ActiveWorkerCount <= 1;
            bool arrived = _targetNode.IsFarmField
                ? (slotDistXZ <= 0.95f || (surfaceDist <= harvestRange && _stuckTimer >= 0.45f))
                : ((singleWorker && surfaceDist <= harvestRange) ||
                   (slotDistXZ <= 1.05f && surfaceDist <= harvestRange + 0.65f) ||
                   (surfaceDist <= harvestRange && _stuckTimer >= 0.45f));

            // U8: no progress for a whole window (no path at an out-of-reach slot, or blocked) -> gather if close
            // enough, else retarget (bounded by MaxRetargetsPerTrip, then idle / drop-off). Runs before the partial-
            // path branches because the far-path branch returns early and skipped every stuck check.
            if (!arrived && _moveWatchdog.Tick(transform.position, Time.deltaTime))
            {
                var stall = DecideStalledApproach(surfaceDist, harvestRange + PartialPathReachBonus, _nearWaitStalls,
                    MaxNearWaitStalls, NearQueueMargin);
                if (stall == StallDecision.Arrive)
                {
                    arrived = true;
                }
                else if (stall == StallDecision.Repath)
                {
                    // queued next to a busy node: wait, and ask for a (possibly freed) slot again
                    _nearWaitStalls++;
                    if (_movement != null)
                    {
                        _movement.Stop();
                        _movement.MoveTo(ApproachPoint());
                    }
                    return;
                }
                else
                {
                    _nearWaitStalls = 0;
                    RetargetOrGiveUp();
                    return;
                }
            }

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
                _nearWaitStalls = 0;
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
                _gatherSfxTimer = 0.2f;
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
        /// Stalled on the way to a node: gather if within the extended reach; if just outside it (queued behind other
        /// gatherers) wait up to <paramref name="maxNearWaits"/> windows re-requesting a slot (Repath); otherwise
        /// GiveUp on this node (= retarget, bounded).
        /// </summary>
        public static StallDecision DecideStalledApproach(float surfaceDist, float extendedReach, int nearWaitsSoFar,
            int maxNearWaits, float nearMargin)
        {
            if (surfaceDist <= extendedReach) return StallDecision.Arrive;
            if (surfaceDist <= extendedReach + nearMargin && nearWaitsSoFar < maxNearWaits) return StallDecision.Repath;
            return StallDecision.GiveUp;
        }

        /// <summary>
        /// Node to resume on after giving one up: nearest (to the worker) live node of <paramref name="type"/> within
        /// <paramref name="radius"/> of <paramref name="anchor"/> (where it last worked) that passes
        /// <paramref name="isReachable"/>; farms are never picked; at most <paramref name="maxChecks"/> path checks.
        /// </summary>
        public static ResourceNode PickResumeNode(IReadOnlyList<ResourceNode> nodes, ResourceType type, Vector3 anchor,
            Vector3 workerPos, float radius, int maxChecks, Func<ResourceNode, bool> isReachable)
        {
            if (nodes == null || isReachable == null || maxChecks <= 0) return null;
            float radiusSqr = radius * radius;
            var candidates = new List<ResourceNode>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n == null || n.IsDepleted || n.ResourceType != type || n.IsFarmField) continue;
                Vector3 d = n.transform.position - anchor;
                d.y = 0f;
                if (d.sqrMagnitude <= radiusSqr) candidates.Add(n);
            }
            candidates.Sort((a, b) =>
                (a.transform.position - workerPos).sqrMagnitude.CompareTo((b.transform.position - workerPos).sqrMagnitude));

            for (int i = 0, checks = 0; i < candidates.Count && checks < maxChecks; i++, checks++)
            {
                if (isReachable(candidates[i])) return candidates[i];
            }
            return null;
        }

        /// <summary>
        /// Instead of going Idle with no node: resume on the nearest reachable node of the last type near where the
        /// worker last worked. Bounded by <see cref="MaxResumesWithoutGain"/> until something is harvested again.
        /// </summary>
        private bool TryResumeNearLastNode()
        {
            if (_resumeCount >= MaxResumesWithoutGain) return false;
            Vector3 from = transform.position;
            Vector3 anchor = _hasLastNodePosition ? _lastNodePosition : from;
            Vector3 point = from;
            var next = PickResumeNode(ResourceNode.AllNodes, _lastGatheredType, anchor, from, ResumeSearchRadius,
                MaxReachabilityChecks, n => n.IsUsableBy(Owner) && TryFindReachableApproach(n, from, out point));
            if (next == null) return false;

            int resumes = _resumeCount + 1;
            CommandGather(next);
            if (state != GatherState.MovingToNode) return false;
            _resumeCount = resumes;
            _approachPoint = point;
            _hasApproachPoint = true;
            if (_movement != null) _movement.MoveTo(point);
            return true;
        }

        /// <summary>
        /// Stalled on the way to a drop-off: deposit if on its apron, else try the next 45 deg of the perimeter;
        /// after <paramref name="maxStalls"/> tries give up (idle, still carrying) instead of standing there "busy".
        /// </summary>
        public static StallDecision DecideStalledDropoff(float surfaceDist, float depositReach, int stallsSoFar, int maxStalls)
        {
            if (surfaceDist <= depositReach) return StallDecision.Arrive;
            return stallsSoFar < maxStalls ? StallDecision.Repath : StallDecision.GiveUp;
        }

        /// <summary>Harvesting that yields nothing (zero rate, or no gain for a long time) must end.</summary>
        public static bool HarvestTimedOut(float gatherRate, float secondsWithoutGain, float timeout)
        {
            if (gatherRate <= 0f) return true;
            return secondsWithoutGain > Mathf.Max(timeout, 3f / gatherRate);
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

        /// <summary>Reachability filter for auto-next; with no NavMesh baked at all (edit-mode tests) nothing can be judged, so allow.</summary>
        private bool NextNodeReachable(ResourceNode n, Vector3 from)
        {
            if (!NavMesh.SamplePosition(from, out _, 3f, NavMesh.AllAreas)) return true;
            return TryFindReachableApproach(n, from, out _);
        }

        private void RetargetOrGiveUp()
        {
            ResourceNode origin = _targetNode;
            // TASKS 8.8: Never retarget to another node if the current node is depleted/lost
            if (origin == null || origin.IsDepleted || !origin.IsUsableBy(Owner))
            {
                if (_movement != null) _movement.Stop();
                if (carriedAmount > 0) HeadToDropoff();   // node refs stay: the post-deposit step moves on
                else ContinueAfterNodeLost();
                return;
            }

            Vector3 from = transform.position;
            Vector3 point = from;
            ResourceNode next = null;
            if (_retargetCount < MaxRetargetsPerTrip)
            {
                _retargetCount++;
                // Only check if the SAME node has a reachable approach point; never wander to another node
                if (TryFindReachableApproach(origin, from, out point))
                {
                    next = origin;
                }
            }

            if (next == null)
            {
                // Node unreachable right now: stop cleanly instead of re-pathing forever or wandering to another node.
                if (_movement != null) _movement.Stop();
                origin.UnregisterWorker(this);
                _targetNode = null;
                _hasApproachPoint = false;
                _hasLastNodePosition = false;
                if (carriedAmount > 0) { HeadToDropoff(); return; }
                // once: try another reachable same-type node nearby before idling (boxed-in tree)
                if (_altNodeTries < 1 && !origin.IsFarmField)
                {
                    int tries = _altNodeTries + 1;
                    Vector3 here = transform.position;
                    var alt = PickNextNode(ResourceNode.AllNodes, origin.ResourceType, origin.transform.position, NextNodeRadius,
                        n => n != origin && !n.IsDepleted && n.IsUsableBy(Owner) && n.HasWorkerSlotFor(this) && IsExploredForOwner(n.transform.position),
                        n => NextNodeReachable(n, here));
                    if (alt != null)
                    {
                        CommandGather(alt);
                        if (state == GatherState.MovingToNode) { _altNodeTries = tries; return; }
                    }
                }
                GoIdle();
                return;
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

            // Rate-limited gathering swing sound (Axe chop for Wood, Pickaxe mine for Stone/Gold)
            _gatherSfxTimer -= Time.deltaTime;
            if (_gatherSfxTimer <= 0f)
            {
                _gatherSfxTimer = 1.05f;
                PlayGatherAudio(_targetNode.ResourceType);
            }

            _harvestNoGainTimer += Time.deltaTime;
            if (HarvestTimedOut(_targetNode.GatherRate, _harvestNoGainTimer, HarvestNoGainTimeout))
            {
                // A node that yields nothing: move on (next node / drop-off / idle) instead of swinging forever
                _harvestNoGainTimer = 0f;
                if (_animator != null) _animator.SetGatheringActivity(_lastGatheredType, false);
                ResourceNode stale = _targetNode;
                if (carriedAmount > 0)
                {
                    HeadToDropoff();
                    return;
                }
                var nextNode = ResourceNode.FindClosest(transform.position, _lastGatheredType, stale, Owner);
                if (nextNode != null && nextNode != stale)
                {
                    CommandGather(nextNode);
                }
                else
                {
                    stale.UnregisterWorker(this);
                    _targetNode = null;
                    GoIdle();
                }
                return;
            }

            // Tick gather progress
            float rateMult = 1.0f;
            if (TechManager.Instance != null && _unit != null)
            {
                rateMult = TechManager.Instance.GetEffects(Owner).GetGatherMultiplier(_targetNode.ResourceType);
            }
            _gatherProgressAcc += _targetNode.GatherRate * rateMult * Time.deltaTime;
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
                    if (gathered > 0)
                    {
                        // real progress: every give-up budget starts over
                        _harvestNoGainTimer = 0f;
                        _retargetCount = 0;
                        _farRepathCount = 0;
                        _nearWaitStalls = 0;
                        _resumeCount = 0;
                        _altNodeTries = 0;
                    }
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

        private void PlayGatherAudio(ResourceType rType)
        {
            var catalog = SoundEffectCatalog.Instance;
            if (catalog == null) return;

            AudioClip clip = null;
            float volume = 0.65f;
            switch (rType)
            {
                case ResourceType.Wood:
                    clip = catalog.GetRandomWoodChop();
                    break;
                case ResourceType.Stone:
                case ResourceType.Gold:
                    clip = catalog.GetRandomMine();
                    break;
                case ResourceType.Food:
                default:
                    clip = catalog.GetRandomWoodChop() ?? catalog.GetRandomMine();
                    volume = 0.5f;
                    break;
            }

            if (clip != null)
            {
                SoundEffectCatalog.PlayAtPosition(clip, transform.position, volume);
            }
        }

        private void HeadToDropoff()
        {
            _targetDropoff = DropoffLocator.FindClosest(transform.position, carriedType, Owner);
            if (_targetDropoff == null)
            {
                // No dropoff found in world; stand idle
                GoIdle();
                return;
            }

            _stuckTimer = 0f;
            _orbitAngleOffset = 0f;
            _dropoffStalls = 0;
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
                    GoIdle();
                    return;
                }
            }

            Collider col = _targetDropoff.GetComponent<Collider>();
            float surfaceDist = col != null 
                ? Vector3.Distance(transform.position, col.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, _targetDropoff.transform.position);

            // Generous arrival distance for drop-off buildings (Town Center, Camps, Mill)
            bool arrived = surfaceDist <= depositRange + 1.2f;

            // Same no-progress watchdog as on the way to a node: the orbit below only ran while the agent had a path
            if (!arrived && _moveWatchdog.Tick(transform.position, Time.deltaTime))
            {
                var stall = DecideStalledDropoff(surfaceDist, depositRange + 3.0f, _dropoffStalls, MaxDropoffStalls);
                if (stall == StallDecision.Arrive)
                {
                    arrived = true;
                }
                else if (stall == StallDecision.Repath)
                {
                    _dropoffStalls++;
                    _orbitAngleOffset = (_orbitAngleOffset + 45f) % 360f;
                    _repathTimer = 0f;
                    if (_movement != null)
                    {
                        _movement.Stop();
                        _movement.MoveTo(_targetDropoff.GetClosestDropoffPosition(transform.position, this, _orbitAngleOffset));
                    }
                    return;
                }
                else
                {
                    _targetDropoff.UnregisterWorker(this);
                    _targetDropoff = null;
                    GoIdle();   // keeps the load; the player can re-issue a deliver order
                    return;
                }
            }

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
                    ResourceDeposited?.Invoke(Owner, carriedType, carriedAmount);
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
                // AoE style: move on to the nearest explored node of the same type next to the depleted one, else idle
                ContinueAfterNodeLost();
            }
        }

        /// <summary>
        /// The target node is gone (empty hands): go on to the nearest explored node of the same resource type within
        /// <see cref="NextNodeRadius"/> of where it stood (never into fog, never a full node / farm); otherwise Idle.
        /// </summary>
        private void ContinueAfterNodeLost()
        {
            ResourceNode lost = _targetNode;
            bool autoNext = lost != null ? (lost.IsDepleted && !lost.IsFarmField) : (_hasLastNodePosition && !_lastNodeWasFarm);
            Vector3 anchor = lost != null ? lost.transform.position : (_hasLastNodePosition ? _lastNodePosition : transform.position);
            if (lost != null) lost.UnregisterWorker(this);
            _targetNode = null;
            _hasApproachPoint = false;
            _hasLastNodePosition = false;

            if (autoNext)
            {
                Vector3 here = transform.position;
                var next = PickNextNode(ResourceNode.AllNodes, _lastGatheredType, anchor, NextNodeRadius,
                    n => !n.IsDepleted && n.IsUsableBy(Owner) && n.HasWorkerSlotFor(this) && IsExploredForOwner(n.transform.position),
                    n => NextNodeReachable(n, here));
                if (next != null)
                {
                    CommandGather(next);
                    if (state == GatherState.MovingToNode) return;
                }
            }
            GoIdle();
        }

        /// <summary>
        /// Nearest (to <paramref name="anchor"/>) eligible non-farm node of <paramref name="type"/> within <paramref name="radius"/>.
        /// With <paramref name="reachable"/>, the first of the <paramref name="maxChecks"/> nearest candidates that passes wins
        /// (null if none does); without it the nearest eligible wins.
        /// </summary>
        public static ResourceNode PickNextNode(IReadOnlyList<ResourceNode> nodes, ResourceType type, Vector3 anchor,
            float radius, Func<ResourceNode, bool> eligible, Func<ResourceNode, bool> reachable = null, int maxChecks = 4)
        {
            if (nodes == null) return null;
            var cands = new List<KeyValuePair<float, ResourceNode>>();
            float radiusSqr = radius * radius;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n == null || n.ResourceType != type || n.IsFarmField) continue;
                Vector3 d = n.transform.position - anchor;
                d.y = 0f;
                float sqr = d.sqrMagnitude;
                if (sqr > radiusSqr) continue;
                if (eligible != null && !eligible(n)) continue;
                cands.Add(new KeyValuePair<float, ResourceNode>(sqr, n));
            }
            cands.Sort((a, b) => a.Key.CompareTo(b.Key));
            if (reachable == null) return cands.Count > 0 ? cands[0].Value : null;
            for (int i = 0; i < cands.Count && i < maxChecks; i++)
                if (reachable(cands[i].Value)) return cands[i].Value;
            return null;
        }

        private bool IsExploredForOwner(Vector3 pos)
        {
            var vis = VisibilityService.Instance;
            var grid = vis != null ? vis.GridOf(Owner) : null;
            return grid == null || grid.Get(pos) != FogCell.Unexplored;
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

            ContinueAfterNodeLost();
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

        /// <summary>Gatherer-initiated give-up: drop our own move order too so the worker does not keep walking (in place).</summary>
        private void GoIdle()
        {
            if (_movement != null) _movement.Stop();
            if (_animator != null) _animator.SetGatheringActivity(_lastGatheredType, false);
            state = GatherState.Idle;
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
