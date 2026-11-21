using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Client-side holder of the replicated job (plain component, no Fusion types, so UI code can read it).
    /// Added by <see cref="UnitNetSync"/> on clients; <see cref="HasValue"/> is false until the host's first state.
    /// </summary>
    public class WorkerJobReplica : MonoBehaviour
    {
        public NetWorkerJob Job { get; set; }
        public bool HasValue { get; set; }
    }
}
