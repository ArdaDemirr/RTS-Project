using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum WorkerBuildState
    {
        Idle,
        Approaching,
        Building,
        Repairing
    }

    /// <summary>
    /// Handles RTS worker construction and building repair behavior.
    /// When assigned to an under-construction building:
    /// 1. Navigates to the building's perimeter.
    /// 2. Stops, faces the building, and triggers the Work animation (UnitAnimator.SetWorking(true)).
    /// 3. Contributes progress per second to the ConstructionSite.
    /// 4. Ceases hammering and returns to Idle when the building completes or when a new command is issued.
    /// When assigned to a damaged constructed building:
    /// 1. Navigates to the building perimeter.
    /// 2. Continuously restores building HP with hammer animation and spark VFX.
    /// 3. Automatically returns to Idle when building reaches 100% max HP.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class WorkerBuilder : MonoBehaviour
    {
        [Header("Tuning")]
        [Tooltip("Maximum distance from building surface to begin hammering")]
        [SerializeField] private float buildRange = 1.0f;

        [Tooltip("Seconds between hammer spark VFX")]
        [SerializeField] private float hammerEffectInterval = 1.2f;

        [Tooltip("HP repaired per second when fixing damaged buildings")]
        [SerializeField] private int repairHpPerSecond = 25;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;

        private ConstructionSite _targetSite;
        private Building _targetBuilding;
        private WorkerBuildState _state = WorkerBuildState.Idle;
        private float _hammerTimer = 0f;
        private float _repathTimer = 0f;
        private float _repairAcc = 0f;

        // U1: the builder's own move order must end with its task, and an approach that makes no progress must end too.
        public const int MaxApproachStalls = 6;            // 6 x 60 deg = every side of the building
        public const float ApproachStallArriveBonus = 0.6f; // < the 0.8 m "pushed away" hysteresis of the Building state
        private readonly StallWatchdog _approachWatchdog = new StallWatchdog();
        private WorkerBuildState _watchedState = WorkerBuildState.Idle;
        private int _approachStalls;
        private float _approachAngle;
        private bool _ownsMoveOrder;

        // TASKS 3.2 / 5.1: sites placed with Shift (or the rest of a wall line), built one after another in placement order
        private readonly List<ConstructionSite> _buildQueue = new List<ConstructionSite>();

        /// <summary>Sites waiting after the current one, in placement order.</summary>
        public IReadOnlyList<ConstructionSite> QueuedSites => _buildQueue;

        public WorkerBuildState State => _state;
        /// <summary>True while a move order issued by this builder is outstanding (cleared when the task ends).</summary>
        public bool OwnsMoveOrder => _ownsMoveOrder;
        public ConstructionSite TargetSite => _targetSite;
        public Building TargetBuilding => _targetBuilding;
        public bool IsActivelyBuilding => _state == WorkerBuildState.Building && _targetSite != null && !_targetSite.IsComplete;
        public bool IsActivelyRepairing => _state == WorkerBuildState.Repairing && _targetBuilding != null && _targetBuilding.CurrentHp < _targetBuilding.MaxHp;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();
        }

        private void Update()
        {
            if (_state != _watchedState)
            {
                _watchedState = _state;
                _approachWatchdog.Reset(transform.position);
            }

            if (_targetBuilding != null)
            {
                HandleRepairLifecycle();
                return;
            }

            if (_targetSite == null)
            {
                if (_state != WorkerBuildState.Idle)
                {
                    // the site was destroyed under us: also drop our walk towards it, then go on with the queue
                    AbandonTask();
                }
                return;
            }

            if (_targetSite.IsComplete || _targetSite.gameObject == null)
            {
                OnSiteCompleted();
                return;
            }

            switch (_state)
            {
                case WorkerBuildState.Approaching:
                    HandleApproachingState();
                    break;

                case WorkerBuildState.Building:
                    HandleBuildingState();
                    break;
            }
        }

        private void HandleApproachingState()
        {
            float dist = _targetSite.GetDistanceToSite(transform.position);

            bool arrived = dist <= buildRange;
            if (!arrived && _approachWatchdog.Tick(transform.position, Time.deltaTime))
            {
                // Blocked (other builders on the slot of a small footprint) or parked out of range with no path
                var stall = DecideStalledBuildApproach(dist, buildRange, _approachStalls, MaxApproachStalls);
                if (stall == StallDecision.Arrive)
                {
                    arrived = true;
                }
                else if (stall == StallDecision.Repath)
                {
                    _approachStalls++;
                    _approachAngle = (_approachAngle + 60f) % 360f;
                    _repathTimer = 0f;
                    if (_movement != null) _movement.Stop();
                    IssueMove(BuildApproachDestination());
                    return;
                }
                else
                {
                    AbandonTask();   // unreachable site: skip to the next queued one
                    return;
                }
            }

            if (arrived)
            {
                // Arrived at the construction site
                if (_movement != null) _movement.Stop();
                _ownsMoveOrder = false;

                FaceTargetBuilding();

                if (_animator != null)
                {
                    _animator.SetBuildingActivity(true);
                }

                _state = WorkerBuildState.Building;
                _hammerTimer = Random.Range(0.2f, 0.8f); // Stagger initial hammer effects
            }
            else
            {
                // Recheck path every 1.5s to ensure agent hasn't stalled
                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 1.5f)
                {
                    _repathTimer = 0f;
                    IssueMove(BuildApproachDestination());
                }
            }
        }

        /// <summary>Perimeter point to build from; after a stall the query point is rotated to try another side.</summary>
        private Vector3 BuildApproachDestination()
        {
            Vector3 query = transform.position;
            if (_approachAngle != 0f && _targetSite != null)
            {
                Vector3 center = _targetSite.transform.position;
                query = center + Quaternion.Euler(0f, _approachAngle, 0f) * (transform.position - center);
            }
            return _targetSite != null ? _targetSite.GetClosestBuildPosition(query) : transform.position;
        }

        /// <summary>
        /// Approach (build or repair) that made no progress for a watchdog window: start working if nearly in range,
        /// else try another side; after <paramref name="maxStalls"/> tries give up (Idle) instead of walking in place.
        /// </summary>
        public static StallDecision DecideStalledBuildApproach(float distToSite, float buildRange, int stallsSoFar, int maxStalls)
        {
            if (distToSite <= buildRange + ApproachStallArriveBonus) return StallDecision.Arrive;
            return stallsSoFar < maxStalls ? StallDecision.Repath : StallDecision.GiveUp;
        }

        private void IssueMove(Vector3 destination)
        {
            _ownsMoveOrder = true;
            if (_movement != null) _movement.MoveTo(destination);
        }

        /// <summary>Stops the agent only if the current move order is ours (never cancels a newer player order).</summary>
        private void HaltOwnMove()
        {
            if (_ownsMoveOrder && _movement != null) _movement.Stop();
            _ownsMoveOrder = false;
        }

        private void HandleBuildingState()
        {
            // Continuously face the construction site
            FaceTargetBuilding();

            // Check if worker was pushed away from the site
            float dist = _targetSite.GetDistanceToSite(transform.position);
            if (dist > buildRange + 0.8f)
            {
                if (_animator != null)
                {
                    _animator.SetBuildingActivity(false);
                }
                _state = WorkerBuildState.Approaching;
                IssueMove(BuildApproachDestination());
                return;
            }

            // Periodic hammer spark visual feedback
            _hammerTimer -= Time.deltaTime;
            if (_hammerTimer <= 0f)
            {
                _hammerTimer = hammerEffectInterval;
                Vector3 sparkPos = transform.position + transform.forward * 0.8f + Vector3.up * 0.4f;
                ConstructionVFX.SpawnHammerSparks(sparkPos);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomBuildingHammer(), sparkPos, 0.72f);
            }
        }

        private void FaceTargetBuilding()
        {
            if (_targetSite == null) return;

            Vector3 toBuilding = _targetSite.transform.position - transform.position;
            toBuilding.y = 0f;

            if (toBuilding.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toBuilding.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 10f);
            }
        }

        /// <summary>
        /// Commands this worker to construct the specified target building.
        /// </summary>
        public void CommandBuild(ConstructionSite site)
        {
            if (site == null || site.IsComplete) return;
            _buildQueue.Clear();   // a plain order replaces any Shift-queued sites
            StartBuild(site);
        }

        /// <summary>
        /// TASKS 3.2 Shift placement: a busy builder appends the site to its queue (built in placement order after
        /// the current one); a builder with no build/repair task starts it at once.
        /// </summary>
        public void QueueBuild(ConstructionSite site)
        {
            if (site == null || site.IsComplete) return;
            if (site == _targetSite || _buildQueue.Contains(site)) return;
            bool busy = (_targetSite != null && !_targetSite.IsComplete) || _targetBuilding != null;
            if (busy) _buildQueue.Add(site);
            else StartBuild(site);
        }

        /// <summary>Pops the next queued site that still needs building (placement order) and starts it.</summary>
        public bool StartNextQueued()
        {
            while (_buildQueue.Count > 0)
            {
                var next = _buildQueue[0];
                _buildQueue.RemoveAt(0);
                if (next != null && !next.IsComplete)
                {
                    StartBuild(next);
                    return true;
                }
            }
            return false;
        }

        private void StartBuild(ConstructionSite site)
        {
            if (site == null || site.IsComplete) return;

            // Cancel any active gathering
            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null && gatherer.State != GatherState.Idle)
            {
                gatherer.CancelGathering();
            }

            // If already building this site, ignore duplicate command
            if (_targetSite == site && _state != WorkerBuildState.Idle) return;

            // Unassign from previous site if any
            if (_targetSite != null && _targetSite != site)
            {
                _targetSite.UnassignWorker(this);
            }

            _targetSite = site;
            _targetSite.AssignWorker(this);
            _approachStalls = 0;
            _approachAngle = 0f;

            IssueMove(BuildApproachDestination());

            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            _state = WorkerBuildState.Approaching;
            _repathTimer = 0f;
        }

        /// <summary>
        /// Commands this worker to repair a damaged constructed building.
        /// </summary>
        public void CommandRepair(Building building)
        {
            if (building == null || building.CurrentHp >= building.MaxHp || building.CurrentHp <= 0) return;
            _buildQueue.Clear();   // a plain order replaces any Shift-queued sites

            // Cancel any active gathering
            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null && gatherer.State != GatherState.Idle)
            {
                gatherer.CancelGathering();
            }

            // Unassign from previous construction site if any
            if (_targetSite != null)
            {
                _targetSite.UnassignWorker(this);
                _targetSite = null;
            }

            _targetBuilding = building;
            _state = WorkerBuildState.Approaching;
            _repairAcc = 0f;
            _repathTimer = 0f;
            _approachStalls = 0;
            _approachAngle = 0f;

            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            var col = building.GetComponent<Collider>();
            Vector3 dest = col != null ? col.ClosestPoint(transform.position) : building.transform.position;
            IssueMove(dest);
        }

        private Vector3 RepairApproachDestination(Collider col, Vector3 center)
        {
            Vector3 query = transform.position;
            if (_approachAngle != 0f)
            {
                query = center + Quaternion.Euler(0f, _approachAngle, 0f) * (transform.position - center);
            }
            return col != null ? col.ClosestPoint(query) : center;
        }

        private void HandleRepairLifecycle()
        {
            if (_targetBuilding == null || _targetBuilding.gameObject == null || _targetBuilding.CurrentHp <= 0)
            {
                HaltOwnMove();
                CancelTask();
                return;
            }

            // If fully repaired, job is done!
            if (_targetBuilding.CurrentHp >= _targetBuilding.MaxHp)
            {
                OnRepairCompleted();
                return;
            }

            var col = _targetBuilding.GetComponent<Collider>();
            Vector3 center = _targetBuilding.transform.position;
            float dist = col != null 
                ? Vector3.Distance(transform.position, col.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, center);

            if (dist <= buildRange + 0.35f)
            {
                if (_state != WorkerBuildState.Repairing)
                {
                    if (_movement != null) _movement.Stop();
                    _ownsMoveOrder = false;
                    FaceBuilding(center);
                    if (_animator != null) _animator.SetBuildingActivity(true);
                    _state = WorkerBuildState.Repairing;
                    _hammerTimer = 0.3f;
                }

                FaceBuilding(center);

                // Add HP over time
                _repairAcc += repairHpPerSecond * Time.deltaTime;
                if (_repairAcc >= 1f)
                {
                    int hpToAdd = Mathf.FloorToInt(_repairAcc);
                    _targetBuilding.Repair(hpToAdd);
                    _repairAcc -= hpToAdd;
                }

                // Periodic sparks VFX
                _hammerTimer -= Time.deltaTime;
                if (_hammerTimer <= 0f)
                {
                    _hammerTimer = hammerEffectInterval;
                    Vector3 sparkPos = transform.position + transform.forward * 0.8f + Vector3.up * 0.4f;
                    ConstructionVFX.SpawnHammerSparks(sparkPos);
                    SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomBuildingHammer(), sparkPos, 0.72f);
                }
            }
            else
            {
                // Moving towards damaged building
                if (_state != WorkerBuildState.Approaching)
                {
                    _state = WorkerBuildState.Approaching;
                    if (_animator != null) _animator.SetBuildingActivity(false);
                }

                if (_approachWatchdog.Tick(transform.position, Time.deltaTime))
                {
                    // never "arrive" here: repairing needs the tighter range checked above
                    var stall = DecideStalledBuildApproach(float.MaxValue, buildRange, _approachStalls, MaxApproachStalls);
                    if (stall == StallDecision.GiveUp)
                    {
                        HaltOwnMove();
                        CancelTask();
                        return;
                    }
                    _approachStalls++;
                    _approachAngle = (_approachAngle + 60f) % 360f;
                    _repathTimer = 0f;
                    if (_movement != null) _movement.Stop();
                    IssueMove(RepairApproachDestination(col, center));
                    return;
                }

                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 1.2f)
                {
                    _repathTimer = 0f;
                    IssueMove(RepairApproachDestination(col, center));
                }
            }
        }

        private void FaceBuilding(Vector3 center)
        {
            Vector3 dir = center - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 10f);
            }
        }

        private void OnRepairCompleted()
        {
            HaltOwnMove();
            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }
            _targetBuilding = null;
            _repairAcc = 0f;
            _state = WorkerBuildState.Idle;
            StartNextQueued();
        }

        /// <summary>
        /// The target went away on its own (site destroyed): cancel and also stop our own walk towards it.
        /// Unlike <see cref="CancelTask"/>, which callers use right before issuing their own move.
        /// </summary>
        public void AbandonTask()
        {
            HaltOwnMove();
            DropCurrent();
            StartNextQueued();   // Shift-queued sites survive a vanished one
        }

        /// <summary>
        /// Cancels current construction or repair order (e.g. ordered to move, attack, or died), and the build queue.
        /// </summary>
        public void CancelTask()
        {
            _buildQueue.Clear();
            DropCurrent();
        }

        private void DropCurrent()
        {
            if (_targetSite != null)
            {
                _targetSite.UnassignWorker(this);
                _targetSite = null;
            }

            _targetBuilding = null;
            _repairAcc = 0f;
            // Ownership only: the caller (a new order) is about to issue its own move, so do not stop the agent here
            _ownsMoveOrder = false;

            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            _state = WorkerBuildState.Idle;
        }

        /// <summary>
        /// Called by ConstructionSite when construction reaches 100%.
        /// Automatically chains to the closest unfinished player construction site (Age of Empires style).
        /// </summary>
        public void OnSiteCompleted()
        {
            // U1: a builder still Approaching (crowded off the small tower's perimeter) kept its NavMeshAgent path
            // after completion; nothing re-visited it once Idle, so it walked in place at the finished building forever.
            HaltOwnMove();

            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            var finishedSite = _targetSite;
            _targetSite = null;
            _state = WorkerBuildState.Idle;
            StepOutOfFootprint(finishedSite);

            // TASKS 3.2 / 5.1: Shift-queued sites come first, in placement order
            if (StartNextQueued()) return;

            var owner = _unit != null ? _unit.Owner : Core.PlayerSlot.P1;

            // AoE farm: the worker who finished a farm starts farming it
            // (includeInactive: the field child may still be switched off at this instant; a full 4/4 farm just refuses)
            var field = finishedSite != null ? finishedSite.GetComponentInChildren<ResourceNode>(true) : null;
            var gatherer = GetComponent<Gatherer>();
            if (field != null && field.IsFarmField && field.IsUsableBy(owner) && gatherer != null)
            {
                gatherer.CommandGather(field);
                if (gatherer.State == GatherState.MovingToNode) return;   // farm full: fall through to chaining
            }

            // Auto-Chain Construction (Age of Empires style):
            // Search for the closest nearby incomplete construction site belonging to our player
            var nextSite = ConstructionSite.FindClosestIncomplete(transform.position, owner, 45f);
            if (nextSite != null)
            {
                CommandBuild(nextSite);
            }
        }

        /// <summary>Pure: a point inside the footprint bounds is moved (XZ) just past the nearest edge; outside points are unchanged.</summary>
        public static Vector3 PushOutsideBounds(Vector3 pos, Bounds b, float margin)
        {
            if (pos.x < b.min.x || pos.x > b.max.x || pos.z < b.min.z || pos.z > b.max.z) return pos;
            float dl = pos.x - b.min.x, dr = b.max.x - pos.x, db = pos.z - b.min.z, dt = b.max.z - pos.z;
            float m = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
            if (m == dl) pos.x = b.min.x - margin;
            else if (m == dr) pos.x = b.max.x + margin;
            else if (m == db) pos.z = b.min.z - margin;
            else pos.z = b.max.z + margin;
            return pos;
        }

        /// <summary>A builder left standing inside the finished footprint (walls) walks to the nearest free NavMesh point outside it.</summary>
        private void StepOutOfFootprint(ConstructionSite site)
        {
            if (site == null || _movement == null) return;
            var col = site.GetComponentInChildren<Collider>(true);
            Bounds b;
            if (col != null && col.enabled) b = col.bounds;
            else
            {
                var rend = site.GetComponentInChildren<Renderer>(true);
                if (rend == null) return;
                b = rend.bounds;
            }
            b.Expand(new Vector3(0.2f, 0f, 0.2f));
            Vector3 pos = transform.position;
            Vector3 outside = PushOutsideBounds(pos, b, 0.8f);
            if (outside == pos) return;
            if (UnityEngine.AI.NavMesh.SamplePosition(outside, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) outside = hit.position;
            _movement.MoveTo(outside);
        }

        private void OnDisable()
        {
            CancelTask();
        }

        private void OnDestroy()
        {
            CancelTask();
        }
    }
}
