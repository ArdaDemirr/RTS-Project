using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles NavMeshAgent-based movement execution for an individual unit.
    /// Commanded centrally by SelectionManager / Command system.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class UnitMovement : MonoBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField] private float defaultStoppingDistance = 0.2f;

        private NavMeshAgent _agent;

        public NavMeshAgent Agent => _agent;
        public bool IsMoving => _agent != null && _agent.hasPath && _agent.velocity.sqrMagnitude > 0.05f;
        public Vector3 Destination => _agent != null ? _agent.destination : transform.position;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent != null)
            {
                _agent.stoppingDistance = defaultStoppingDistance;
            }
        }

        private void Start()
        {
            EnsureOnNavMesh();
        }

        private void EnsureOnNavMesh()
        {
            if (_agent != null && !_agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
                {
                    _agent.Warp(hit.position);
                }
            }
        }

        /// <summary>
        /// Commands this unit to move to a target world coordinate on the NavMesh.
        /// </summary>
        public void MoveTo(Vector3 destination)
        {
            if (_agent == null || !_agent.isActiveAndEnabled) return;

            if (!_agent.isOnNavMesh)
            {
                EnsureOnNavMesh();
            }

            if (_agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.SetDestination(destination);
            }
        }

        /// <summary>
        /// Immediately stops the unit at its current position.
        /// </summary>
        public void Stop()
        {
            if (_agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh) return;

            _agent.isStopped = true;
            _agent.ResetPath();
        }

        public void SetSpeed(float speed)
        {
            if (_agent != null)
            {
                _agent.speed = speed;
            }
        }
    }
}