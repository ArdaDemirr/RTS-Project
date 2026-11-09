using Emberfront.Gameplay;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Network.Sync
{
    /// <summary>Online: units trained on the host are spawned through Fusion so every peer gets them; deaths despawn.</summary>
    public static class NetworkSpawnHooks
    {
        public static void Install(NetworkRunner runner)
        {
            EntitySpawner.Instantiate = (prefab, pos, rot) =>
            {
                if (!runner.IsServer || !prefab.TryGetComponent<NetworkObject>(out _)) return Object.Instantiate(prefab, pos, rot);
                var go = runner.Spawn(prefab, pos, rot).gameObject;
                // Fusion creates the instance first and moves it afterwards; a NavMeshAgent stays glued to where it was
                // created (near the map origin), so trained units appeared in the wrong base. Teleport the agent too.
                if (go.TryGetComponent<NavMeshAgent>(out var agent) && agent.isActiveAndEnabled) agent.Warp(pos);
                return go;
            };

            EntitySpawner.Destroy = go =>
            {
                if (go == null) return;
                if (go.TryGetComponent<NetworkObject>(out var no) && no.IsValid)
                {
                    if (no.HasStateAuthority) runner.Despawn(no);   // clients wait for the host's despawn
                    return;
                }
                Object.Destroy(go);
            };
        }
    }
}
