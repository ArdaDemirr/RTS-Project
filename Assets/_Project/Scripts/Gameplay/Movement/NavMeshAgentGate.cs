using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Keeps a NavMeshAgent switched off until the NavMesh under it exists, then warps it onto the mesh and enables it.
    /// Scene-baked units/animals have their agents enabled in OnEnable, which can run before the NavMeshSurface registers
    /// its data; Unity then logs "Failed to create agent because it is not close enough to the NavMesh".
    /// Attach early (an Awake of a component with a negative DefaultExecutionOrder) so the agent is off before its OnEnable.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-32000)]
    public class NavMeshAgentGate : MonoBehaviour
    {
        public const float SampleRadius = 5f;
        public const float TimeoutSeconds = 10f;

        NavMeshAgent _agent;
        bool _wasEnabled;
        float _waited;
        bool _networkProxy;

        /// <summary>True when this object is a client's view of a networked unit (the gate will never enable the agent).</summary>
        public bool IsNetworkProxy => _networkProxy;

        /// <summary>
        /// Client view of a networked unit (UnitNetSync): the host moves it and the network transform places it, so the
        /// agent must stay off. Without this the gate's Start switched it back on for units spawned during a match, and
        /// UnitMovement.LateUpdate then pinned them to the stale agent position (frozen at their building).
        /// </summary>
        public static void MarkNetworkProxy(GameObject go)
        {
            if (go != null && go.TryGetComponent<NavMeshAgentGate>(out var gate)) gate._networkProxy = true;
        }

        /// <summary>Adds the gate (agent is disabled right away). No-op without an enabled agent or when already gated.</summary>
        public static NavMeshAgentGate Attach(GameObject go)
        {
            if (go == null || !Application.isPlaying) return null;
            if (go.TryGetComponent<NavMeshAgentGate>(out var existing)) return existing;
            if (!go.TryGetComponent<NavMeshAgent>(out _)) return null;
            return go.AddComponent<NavMeshAgentGate>();
        }

        /// <summary>Pure decision: enable once the mesh is found, or after the timeout (so a mapless scene still works).</summary>
        public static bool ShouldEnable(bool meshFound, float waited) => meshFound || waited >= TimeoutSeconds;

        /// <summary>Same, but a network proxy never gets its agent back.</summary>
        public static bool ShouldEnable(bool meshFound, float waited, bool networkProxy) => !networkProxy && ShouldEnable(meshFound, waited);

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent == null) { Destroy(this); return; }
            _wasEnabled = true;   // agents ship disabled (NavMeshAgentsStartDisabled editor tool): the gate owns enabling
            _agent.enabled = false;
        }

        void Start() => TryEnable();

        void Update()
        {
            _waited += Time.unscaledDeltaTime;
            TryEnable();
        }

        void TryEnable()
        {
            if (_agent == null) { Destroy(this); return; }
            if (!_wasEnabled) { Destroy(this); return; }   // somebody else owns the enabled state (dead unit etc.)
            if (_networkProxy) { Destroy(this); return; }  // client view: the host simulates, the agent stays off

            bool found = NavMesh.SamplePosition(transform.position, out NavMeshHit hit, SampleRadius, NavMesh.AllAreas);
            if (!ShouldEnable(found, _waited)) return;

            if (found) transform.position = hit.position;
            _agent.enabled = true;
            if (found && _agent.isOnNavMesh) _agent.Warp(hit.position);
            Destroy(this);
        }
    }
}
