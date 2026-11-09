using System.Collections.Generic;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Stable integer ids for units, buildings and resource nodes, so commands can name entities (plan §6.4.4).
    /// Ids are handed out lazily the first time an entity is referenced; 0 means "none".
    /// </summary>
    // shortcut: ids are local to this process. Online, host and client must agree on ids: N4 (UnitNetSync) will
    // carry a [Networked] id and register it here via Assign(); scene objects (trees) need a deterministic id then.
    public static class EntityRegistry
    {
        // Reference identity, not UnityEngine.Object equality: with domain/scene reload disabled a restored scene
        // object can share the instance id of a destroyed one, and Unity's Equals would then match the dead entry.
        sealed class ByReference : IEqualityComparer<Object>
        {
            public bool Equals(Object a, Object b) => ReferenceEquals(a, b);
            public int GetHashCode(Object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        static readonly Dictionary<Object, int> _ids = new Dictionary<Object, int>(new ByReference());
        static readonly Dictionary<int, Object> _objects = new Dictionary<int, Object>();
        static int _next = 1;

        // The project disables domain reload (Enter Play Mode Options): statics survive between play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => Clear();

        public static EntityId IdOf(Component c)
        {
            if (c == null) return EntityId.None;
            if (_ids.TryGetValue(c, out int id)) return new EntityId(id);
            id = _next++;
            _ids[c] = id;
            _objects[id] = c;
            return new EntityId(id);
        }

        /// <summary>Binds an externally chosen id (e.g. replicated by the network) to an entity.</summary>
        public static void Assign(Component c, EntityId id)
        {
            if (c == null || id == EntityId.None) return;
            _ids[c] = id.Value;
            _objects[id.Value] = c;
            if (id.Value >= _next) _next = id.Value + 1;
        }

        /// <summary>The entity's component of type T, or null if the id is unknown, destroyed or of another kind.</summary>
        public static T Resolve<T>(EntityId id) where T : Component
        {
            if (id == EntityId.None || !_objects.TryGetValue(id.Value, out var obj)) return null;
            if (obj == null) { _objects.Remove(id.Value); return null; }   // destroyed since
            return obj as T ?? (obj as Component)?.GetComponent<T>();
        }

        public static EntityId[] IdsOf<T>(IReadOnlyList<T> components) where T : Component
        {
            var ids = new List<EntityId>(components.Count);
            for (int i = 0; i < components.Count; i++)
                if (components[i] != null) ids.Add(IdOf(components[i]));
            return ids.ToArray();
        }

        public static void Clear() { _ids.Clear(); _objects.Clear(); _next = 1; }
    }
}
