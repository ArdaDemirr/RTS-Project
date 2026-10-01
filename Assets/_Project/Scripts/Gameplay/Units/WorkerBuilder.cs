using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum WorkerBuildState
    {
        Idle,
        Approaching,
        Building
    }

    /// <summary>
    /// Handles RTS worker construction behavior.
    /// When assigned to an under-construction building:
    /// 1. Navigates to the building's perimeter.
    /// 2. Stops, faces the building, and triggers the Work animation (UnitAnimator.SetWorking(true)).
    /// 3. Contributes progress per second to the ConstructionSite.
    /// 4. Ceases hammering and returns to Idle when the building completes or when a new command is issued.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class WorkerBuilder : MonoBehaviour
    {
        [Header("Tuning")]
        [Tooltip("Maximum distance from building surface to begin hammering")]
        [SerializeField] private float buildRange = 2.4f;

        [Tooltip("Seconds between hammer spark VFX")]
        [SerializeField] private float hammerEffectInterval = 1.2f;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;

        private ConstructionSite _targetSite;
        private WorkerBuildState _state = WorkerBuildState.Idle;
        private float _hammerTimer = 0f;
        private float _repathTimer = 0f;

        public WorkerBuildState State => _state;
        public ConstructionSite TargetSite => _targetSite;
        public bool IsActivelyBuilding => _state == WorkerBuildState.Building && _targetSite != null && !_targetSite.IsComplete;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();
        }

        private void Update()
        {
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
                    _animator.SetWorking(true);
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
            if (dist > buildRange + 1.2f)
            {
                if (_animator != null)
                {
                    _animator.SetWorking(false);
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
                _animator.SetWorking(false);
            }

            _state = WorkerBuildState.Approaching;
            _repathTimer = 0f;
        }

        /// <summary>
        /// Cancels current construction order (e.g. ordered to move, attack, or died).
        /// </summary>
        public void CancelTask()
        {
            if (_targetSite != null)
            {
                _targetSite.UnassignWorker(this);
                _targetSite = null;
            }

            if (_animator != null)
            {
                _animator.SetWorking(false);
            }

            _state = WorkerBuildState.Idle;
        }

        /// <summary>
        /// Called by ConstructionSite when construction reaches 100%.
        /// </summary>
        public void OnSiteCompleted()
        {
            if (_animator != null)
            {
                _animator.SetWorking(false);
            }

            _targetSite = null;
            _state = WorkerBuildState.Idle;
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
