using System;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// How gameplay creates and removes units at runtime. Offline: plain Instantiate/Destroy.
    /// Online the network layer swaps these so spawns/despawns replicate (Gameplay stays Fusion-free, plan §6.5).
    /// </summary>
    public static class EntitySpawner
    {
        public static Func<GameObject, Vector3, Quaternion, GameObject> Instantiate = DefaultInstantiate;
        public static Action<GameObject> Destroy = DefaultDestroy;

        static GameObject DefaultInstantiate(GameObject prefab, Vector3 pos, Quaternion rot) => UnityEngine.Object.Instantiate(prefab, pos, rot);
        static void DefaultDestroy(GameObject go) { if (go != null) UnityEngine.Object.Destroy(go); }

        public static void ResetToDefaults() { Instantiate = DefaultInstantiate; Destroy = DefaultDestroy; }

        // statics survive play sessions here (domain reload is disabled)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => ResetToDefaults();
    }
}
