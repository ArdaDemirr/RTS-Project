using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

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
            if (node == null || node.IsDepleted) return;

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

            if (_animator != null)
            {
                _animator.SetWorking(false);
                _animator.SetGatheringActivity(_lastGatheredType, false);
            }

            Vector3 dest = _targetNode.GetHarvestSlotPosition(this);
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

        private void HandleMovingToNode()
        {
            if (_targetNode == null || _targetNode.IsDepleted)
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
                if (agent.hasPath && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.35f && surfaceDist <= harvestRange + 0.6f)
                {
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
                            Vector3 dest = _targetNode.GetHarvestSlotPosition(this);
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
                    Vector3 dest = _targetNode.GetHarvestSlotPosition(this);
                    if (_movement != null)
                    {
                        _movement.MoveTo(dest);
                    }
                }
            }
        }

        private void HandleHarvesting()
        {
            if (_targetNode == null || _targetNode.IsDepleted)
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
                Vector3 dest = _targetNode.GetHarvestSlotPosition(this);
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
            if (_targetNode != null && !_targetNode.IsDepleted)
            {
                Vector3 dest = _targetNode.GetHarvestSlotPosition(this);
                if (_movement != null)
                {
                    _movement.MoveTo(dest);
                }
                state = GatherState.MovingToNode;
                _repathTimer = 0f;
            }
            else
            {
                if (_targetNode != null)
                {
                    // Node was depleted while delivering; search for closest same type
                    var nextNode = ResourceNode.FindClosest(transform.position, _lastGatheredType, _targetNode);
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

            var nextNode = ResourceNode.FindClosest(transform.position, _lastGatheredType, _targetNode);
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
