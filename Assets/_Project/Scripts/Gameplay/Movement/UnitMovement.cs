using System.Collections.Generic;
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
        private Vector3 _requestedDestination;   // what callers asked for; agent.destination is the reachable end of the path

        // Shift waypoints (TASKS 3.1): the leg being walked now + the legs queued after it (host/offline only).
        private readonly List<Vector3> _waypoints = new List<Vector3>();
        private bool _legActive;
        private Vector3 _legTarget;
        private float _stallTimer;
        private const float ArriveSlack = 0.6f;     // metres past stoppingDistance that count as "arrived"
        private const float StallSeconds = 1.5f;    // a crowded formation slot may never be reached exactly

        /// <summary>Legs still to walk after the current one, in order.</summary>
        public IReadOnlyList<Vector3> QueuedWaypoints => _waypoints;
        /// <summary>True while a move leg (any MoveTo / queued leg) is in progress.</summary>
        public bool HasActiveLeg => _legActive;
        public Vector3 CurrentLegTarget => _legTarget;

        public NavMeshAgent Agent => _agent;
        // A unit between two queued legs (new path still computing) counts as moving: combat must not auto-engage or
        // walk it back to its guard point in that instant, which would drop the rest of the Shift route.
        public bool IsMoving => (_agent != null && _agent.hasPath && !_agent.isStopped && _agent.velocity.sqrMagnitude > 0.05f)
                                || (_legActive && _waypoints.Count > 0);
        public Vector3 Destination => _agent != null ? _agent.destination : transform.position;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent != null)
            {
                _agent.stoppingDistance = defaultStoppingDistance;
                // We copy the agent position to the transform ourselves (LateUpdate). On an online host the network
                // transform rewrites the transform with the last tick's state every rendered frame; with updatePosition
                // on, the agent took that older position back, so at high FPS units walked ~4x slower.
                _agent.updatePosition = false;
            }
        }

        private void LateUpdate()
        {
            if (_agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
            {
                if (_agent.isStopped)
                {
                    _agent.nextPosition = transform.position;
                    // Crowd avoidance keeps writing a velocity into stopped agents even though they never move; it
                    // drove the walk animation and the replicated Speed (UnitNetSync) of idle units ("walk in place").
                    _agent.velocity = Vector3.zero;
                }
                else
                {
                    transform.position = _agent.nextPosition;
                }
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
            _waypoints.Clear();   // any direct order replaces a queued route
            BeginLeg(destination);
        }

        /// <summary>
        /// Shift order: walk to destination after the legs already queued; starts at once when the unit has no active leg.
        /// </summary>
        public void QueueMoveTo(Vector3 destination)
        {
            if (_legActive) _waypoints.Add(destination);
            else BeginLeg(destination);
        }

        /// <summary>Forgets the queued route without stopping the agent (the caller issues its own move next).</summary>
        public void DropRoute()
        {
            _waypoints.Clear();
            _legActive = false;
        }

        /// <summary>Current leg reached: start the next queued one, or end the route. Called from Update; public for tests.</summary>
        public void CompleteCurrentLeg()
        {
            _stallTimer = 0f;
            if (_waypoints.Count > 0)
            {
                var next = _waypoints[0];
                _waypoints.RemoveAt(0);
                BeginLeg(next);
            }
            else
            {
                _legActive = false;
            }
        }

        private void Update()
        {
            if (!_legActive || _agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh || _agent.pathPending) return;
            if (_agent.isStopped) { _legActive = false; _waypoints.Clear(); return; }

            bool arrived = !_agent.hasPath || _agent.remainingDistance <= _agent.stoppingDistance + ArriveSlack;
            if (!arrived && _waypoints.Count > 0)
            {
                // a unit pushed around in a crowded slot never "arrives": move on when it has stood still for a while
                _stallTimer = _agent.velocity.sqrMagnitude < 0.01f ? _stallTimer + Time.deltaTime : 0f;
                arrived = _stallTimer >= StallSeconds;
            }
            if (arrived) CompleteCurrentLeg();
        }

        private void BeginLeg(Vector3 destination)
        {
            _legActive = true;
            _legTarget = destination;
            _stallTimer = 0f;
            if (_agent == null || !_agent.isActiveAndEnabled) return;

            if (!_agent.isOnNavMesh)
            {
                EnsureOnNavMesh();
            }

            if (_agent.isOnNavMesh)
            {
                // Re-requesting the same target drops the current path while the new one computes and the unit stands
                // still meanwhile (gatherers repath every 1.5 s: stop-and-go). Keep the path we already have.
                // Compare with the last requested point: when the target sits next to an obstacle the agent's own
                // destination is clamped to the reachable end, which never matches and would re-trigger the repath.
                bool sameTarget = (_agent.hasPath || _agent.pathPending) && !_agent.isStopped &&
                                  (_requestedDestination - destination).sqrMagnitude < 0.25f;
                if (sameTarget) return;

                _requestedDestination = destination;
                _agent.isStopped = false;
                _agent.SetDestination(destination);
            }
        }

        /// <summary>
        /// Immediately stops the unit at its current position.
        /// </summary>
        public void Stop()
        {
            _waypoints.Clear();
            _legActive = false;
            if (_agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh) return;

            // In Unity NavMeshAgent, ResetPath() resets isStopped to false; call ResetPath before isStopped = true.
            _agent.ResetPath();
            _agent.isStopped = true;
            _agent.velocity = Vector3.zero;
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