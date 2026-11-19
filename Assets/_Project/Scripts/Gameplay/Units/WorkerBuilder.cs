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

        public WorkerBuildState State => _state;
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
            if (_targetBuilding != null)
            {
                HandleRepairLifecycle();
                return;
            }

            if (_targetSite == null)
            {
                if (_state != WorkerBuildState.Idle)
                {
                    CancelTask();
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

            if (dist <= buildRange)
            {
                // Arrived at the construction site
                if (_movement != null)
                {
                    _movement.Stop();
                }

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
                    Vector3 dest = _targetSite.GetClosestBuildPosition(transform.position);
                    if (_movement != null)
                    {
                        _movement.MoveTo(dest);
                    }
                }
            }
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
                Vector3 dest = _targetSite.GetClosestBuildPosition(transform.position);
                if (_movement != null)
                {
                    _movement.MoveTo(dest);
                }
                return;
            }

            // Periodic hammer spark visual feedback
            _hammerTimer -= Time.deltaTime;
            if (_hammerTimer <= 0f)
            {
                _hammerTimer = hammerEffectInterval;
                Vector3 sparkPos = transform.position + transform.forward * 0.8f + Vector3.up * 0.4f;
                ConstructionVFX.SpawnHammerSparks(sparkPos);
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

            Vector3 dest = _targetSite.GetClosestBuildPosition(transform.position);
            if (_movement != null)
            {
                _movement.MoveTo(dest);
            }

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

            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            var col = building.GetComponent<Collider>();
            Vector3 dest = col != null ? col.ClosestPoint(transform.position) : building.transform.position;
            if (_movement != null)
            {
                _movement.MoveTo(dest);
            }
        }

        private void HandleRepairLifecycle()
        {
            if (_targetBuilding == null || _targetBuilding.gameObject == null || _targetBuilding.CurrentHp <= 0)
            {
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

                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 1.2f)
                {
                    _repathTimer = 0f;
                    Vector3 dest = col != null ? col.ClosestPoint(transform.position) : center;
                    if (_movement != null) _movement.MoveTo(dest);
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
            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }
            _targetBuilding = null;
            _repairAcc = 0f;
            _state = WorkerBuildState.Idle;
        }

        /// <summary>
        /// Cancels current construction or repair order (e.g. ordered to move, attack, or died).
        /// </summary>
        public void CancelTask()
        {
            if (_targetSite != null)
            {
                _targetSite.UnassignWorker(this);
                _targetSite = null;
            }

            _targetBuilding = null;
            _repairAcc = 0f;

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
            if (_animator != null)
            {
                _animator.SetBuildingActivity(false);
            }

            var finishedSite = _targetSite;
            _targetSite = null;
            _state = WorkerBuildState.Idle;

            var owner = _unit != null ? _unit.Owner : Core.PlayerSlot.P1;

            // AoE farm: the worker who finished a farm starts farming it
            var field = finishedSite != null ? finishedSite.GetComponentInChildren<ResourceNode>() : null;
            var gatherer = GetComponent<Gatherer>();
            if (field != null && field.IsFarmField && field.IsUsableBy(owner) && gatherer != null)
            {
                gatherer.CommandGather(field);
                return;
            }

            // Auto-Chain Construction (Age of Empires style):
            // Search for the closest nearby incomplete construction site belonging to our player
            var nextSite = ConstructionSite.FindClosestIncomplete(transform.position, owner, 45f);
            if (nextSite != null)
            {
                CommandBuild(nextSite);
            }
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
