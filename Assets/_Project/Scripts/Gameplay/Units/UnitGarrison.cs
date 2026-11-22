using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles a unit approaching and entering a garrisonable building (Town Center, Watch Tower, Castle).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class UnitGarrison : MonoBehaviour
    {
        private Unit _unit;
        private UnitMovement _movement;
        private Building _targetBuilding;
        private BuildingGarrison _targetGarrison;
        private GarrisonRecord _capturedJob;

        public bool IsApproachingGarrison => _targetBuilding != null;
        public Building TargetBuilding => _targetBuilding;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
        }

        public void OrderGarrison(Building building, BuildingGarrison garrison)
        {
            if (building == null || garrison == null || garrison.IsFull) return;
            _targetBuilding = building;
            _targetGarrison = garrison;

            // Remember the current job first: Back to Work resumes it after the cancels below
            _capturedJob = BuildingGarrison.CaptureJob(_unit);

            // Clear current actions
            GetComponent<WorkerBuilder>()?.CancelTask();
            GetComponent<Gatherer>()?.CancelGathering();
            GetComponent<UnitCombat>()?.CancelAttack();

            float dist = GetDistanceToBuilding();
            if (dist <= 2.2f)
            {
                EnterGarrison();
                return;
            }

            if (_movement != null)
            {
                Vector3 dest = building.transform.position;
                if (building.TryGetComponent<Collider>(out var col))
                {
                    Vector3 closest = col.ClosestPoint(transform.position);
                    closest.y = transform.position.y;
                    Vector3 dir = transform.position - closest;
                    dir.y = 0f;
                    if (dir.sqrMagnitude > 0.01f) dir.Normalize();
                    else dir = transform.forward;
                    dest = closest + dir * 0.8f;
                }
                _movement.MoveTo(dest);
            }
        }

        public void CancelGarrison()
        {
            _targetBuilding = null;
            _targetGarrison = null;
            _capturedJob = null;
        }

        private void Update()
        {
            if (_targetBuilding == null || _targetGarrison == null) return;

            if (_targetBuilding.IsDead || _targetGarrison.IsFull)
            {
                CancelGarrison();
                _movement?.Stop();
                return;
            }

            float dist = GetDistanceToBuilding();
            if (dist <= 2.2f)
            {
                EnterGarrison();
            }
        }

        private void EnterGarrison()
        {
            if (_targetGarrison != null && !_targetGarrison.IsFull)
            {
                _targetGarrison.GarrisonUnit(_unit, _capturedJob);
            }
            CancelGarrison();
        }

        private float GetDistanceToBuilding()
        {
            if (_targetBuilding == null) return float.MaxValue;
            if (_targetBuilding.TryGetComponent<Collider>(out var col) && col.enabled)
            {
                Vector3 closest = col.ClosestPoint(transform.position);
                closest.y = transform.position.y;
                return Vector3.Distance(transform.position, closest);
            }
            return Vector3.Distance(transform.position, _targetBuilding.transform.position);
        }
    }
}
