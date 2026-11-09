using Emberfront.Gameplay;
using Fusion;
using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>Online: units trained on the host are spawned through Fusion so every peer gets them; deaths despawn.</summary>
    public static class NetworkSpawnHooks
    {
        public static void Install(NetworkRunner runner)
        {
            EntitySpawner.Instantiate = (prefab, pos, rot) =>
                runner.IsServer && prefab.TryGetComponent<NetworkObject>(out _)
                    ? runner.Spawn(prefab, pos, rot).gameObject
                    : Object.Instantiate(prefab, pos, rot);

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
