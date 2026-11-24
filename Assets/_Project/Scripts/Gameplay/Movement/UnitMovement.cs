using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles NavMeshAgent-based movement execution for an individual unit.
    /// Commanded centrally by SelectionManager / Command system.
    /// </summary>
    [DefaultExecutionOrder(-1000)]   // Awake before the NavMeshAgent OnEnable so the gate can hold it back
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
        private const float PreciseSlack = 0.05f;   // melee chase legs: the last half metre decides "in reach", walk it
        private bool _precise;

        /// <summary>Legs still to walk after the current one, in order.</summary>
        public IReadOnlyList<Vector3> QueuedWaypoints => _waypoints;
        /// <summary>True while a move leg (any MoveTo / queued leg) is in progress.</summary>
        public bool HasActiveLeg => _legActive;
        public Vector3 CurrentLegTarget => _legTarget;

        // 7.10: mixed-army march at the slowest member's speed (host/offline only)
        private MarchGroup _march;
        private Unit _unit;
        private float _baseSpeed;
        public bool IsMarching => _march != null;
        /// <summary>This unit's own walking speed (tech bonuses included), whatever the march currently forces.</summary>
        public float OwnSpeed => _unit != null ? _unit.CurrentMoveSpeed : (_march != null || _agent == null ? _baseSpeed : _agent.speed);

        public NavMeshAgent Agent => _agent;
        // A unit between two queued legs (new path still computing) counts as moving: combat must not auto-engage or
        // walk it back to its guard point in that instant, which would drop the rest of the Shift route.
        public bool IsMoving => (_agent != null && _agent.hasPath && !_agent.isStopped && _agent.velocity.sqrMagnitude > 0.05f)
                                || (_legActive && _waypoints.Count > 0);
        public Vector3 Destination => _agent != null ? _agent.destination : transform.position;

        private static int s_nextPrioritySeed;
        private int _priorityJitter;

        private void Awake()
        {
            NavMeshAgentGate.Attach(gameObject);   // avoids "not close enough to the NavMesh" when the surface registers later
            _agent = GetComponent<NavMeshAgent>();
            _unit = GetComponent<Unit>();
            _priorityJitter = (s_nextPrioritySeed++) % 11;
            if (_agent != null)
            {
                _agent.stoppingDistance = defaultStoppingDistance;
                // Deterministic per-unit jitter prevents symmetrical NavMeshAgent head-on deadlocks (8.7)
                _agent.avoidancePriority = 50 + _priorityJitter;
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
            if (_agent != null && _agent.enabled && !_agent.isOnNavMesh)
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
        public void MoveTo(Vector3 destination) => MoveTo(destination, false);

        /// <summary>
        /// <paramref name="precise"/>: arrive only on the point itself (melee chase to an attack slot). The normal
        /// arrival slack stops the unit up to ~0.8 m short, which for a slot just inside melee reach means never in reach.
        /// </summary>
        public void MoveTo(Vector3 destination, bool precise)
        {
            LeaveMarch();     // a new order replaces the old group order (FormationMath.Dispatch re-joins after this)
            _waypoints.Clear();   // any direct order replaces a queued route
            BeginLeg(destination);
            _precise = precise;
        }

        /// <summary>
        /// Shift order: walk to destination after the legs already queued; starts at once when the unit has no active leg.
        /// </summary>
        public void QueueMoveTo(Vector3 destination)
        {
            if (_legActive) _waypoints.Add(destination);
            else { BeginLeg(destination); _precise = false; }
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
                _precise = false;
            }
            else
            {
                _legActive = false;
                LeaveMarch();
                if (_agent != null)
                {
                    _agent.avoidancePriority = 65 + _priorityJitter;
                    if (_agent.isActiveAndEnabled && _agent.isOnNavMesh)
                    {
                        _agent.ResetPath();
                        _agent.isStopped = true;
                        _agent.velocity = Vector3.zero;
                    }
                }
            }
        }

        // ---- 7.10 march ----

        internal void JoinMarch(MarchGroup group)
        {
            if (_march == group) return;
            if (_march == null && _agent != null) _baseSpeed = _agent.speed;
            LeaveMarch();
            _march = group;
        }

        /// <summary>Leaves the group (arrival, stop, new order): back to own speed; the others re-pick the common speed.</summary>
        public void LeaveMarch()
        {
            var g = _march;
            if (g == null) return;
            DropMarch(g);
            g.Remove(this);
        }

        /// <summary>Attack order / combat: the whole group stops syncing, every member walks at its own speed again.</summary>
        public void ReleaseMarchGroup()
        {
            if (_march != null) _march.ReleaseAll();
        }

        internal void DropMarch(MarchGroup group)
        {
            if (_march != group) return;
            _march = null;
            if (_agent != null) _agent.speed = OwnSpeed;
        }

        private void OnDisable()
        {
            LeaveMarch();
        }

        private void Update()
        {
            if (_march != null)
            {
                if (_unit != null && _unit.IsDead) LeaveMarch();
                else if (_agent != null && _march.Speed > 0f) _agent.speed = _march.SpeedFor(this);
            }

            if (!_legActive || _agent == null || !_agent.isActiveAndEnabled) return;

            if (!_agent.isOnNavMesh)
            {
                EnsureOnNavMesh();
                if (!_agent.isOnNavMesh) return;
            }

            if (_agent.isStopped) { _legActive = false; _waypoints.Clear(); return; }

            // If a leg was queued before the agent was ready/on NavMesh (e.g. rally dispatch on spawn frame),
            // submit the destination now once the agent is active on the mesh.
            if (!_agent.hasPath && !_agent.pathPending)
            {
                float distToTarget = Vector3.Distance(transform.position, _legTarget);
                if (distToTarget > _agent.stoppingDistance + ArriveSlack + 0.35f)
                {
                    _requestedDestination = _legTarget;
                    _agent.isStopped = false;
                    _agent.SetDestination(_legTarget);
                    return;
                }
            }

            if (_agent.pathPending) return;

            bool arrived = !_agent.hasPath || LegArrived(_agent.remainingDistance, _agent.stoppingDistance, _precise);
            if (!arrived)
            {
                if (_waypoints.Count > 0)
                {
                    // a unit pushed around in a crowded slot never "arrives": move on when it has stood still for a while
                    _stallTimer = _agent.velocity.sqrMagnitude < 0.01f ? _stallTimer + Time.deltaTime : 0f;
                    arrived = _stallTimer >= StallSeconds;
                }
                else
                {
                    // TASKS 8.7: on a final leg, if workers/units pile onto the same crowded point and grind in place
                    // close to the target, settle cleanly instead of shoving each other forever.
                    float dx = transform.position.x - _legTarget.x;
                    float dz = transform.position.z - _legTarget.z;
                    float horizDistSqr = dx * dx + dz * dz;
                    if (horizDistSqr <= 2.8f * 2.8f && _agent.velocity.sqrMagnitude < 0.04f)
                    {
                        _stallTimer += Time.deltaTime;
                        arrived = _stallTimer >= 1.1f;
                    }
                    else
                    {
                        _stallTimer = 0f;
                    }
                }
            }
            if (arrived) CompleteCurrentLeg();
        }

        /// <summary>Has a leg with this much path left arrived? Precise (melee chase) legs walk to the point itself.</summary>
        public static bool LegArrived(float remainingDistance, float stoppingDistance, bool precise)
            => remainingDistance <= stoppingDistance + (precise ? PreciseSlack : ArriveSlack);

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
                _agent.avoidancePriority = 35 + _priorityJitter;
                _agent.isStopped = false;
                _agent.SetDestination(destination);
            }
        }

        /// <summary>
        /// Immediately stops the unit at its current position.
        /// </summary>
        public void Stop()
        {
            LeaveMarch();
            _waypoints.Clear();
            _legActive = false;
            if (_agent != null) _agent.avoidancePriority = 65 + _priorityJitter;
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