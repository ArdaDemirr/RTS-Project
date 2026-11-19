using System.Collections.Generic;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Stable integer ids for units, buildings and resource nodes, so commands can name entities (plan §6.4.4).
    /// Ids are handed out lazily the first time an entity is referenced; 0 means "none".
    /// </summary>
    // Networked units get ids from their Fusion NetworkId (NetworkIdBase + raw, same on every peer) via Assign().
    // shortcut: buildings, trees and other non-networked entities still get per-process lazy ids, so a client's
    // gather/attack-building orders can name the wrong entity until N5 gives them networked ids too.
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

        /// <summary>Ids at or above this come from the network; lazy local ids stay below SceneIdBase.</summary>
        public const int NetworkIdBase = 1 << 30;
        /// <summary>Static scene objects (trees, mines) get ids from here, in the same order on every peer.</summary>
        public const int SceneIdBase = 1 << 29;

        // The project disables domain reload (Enter Play Mode Options): statics survive between play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => Clear();

        public static EntityId IdOf(Component c)
        {
            if (c == null) return EntityId.None;
            if (_ids.TryGetValue(c, out int id)) return new EntityId(id);
            // a hunted animal's carcass node lives on the (networked) unit: share the unit's id
            if (c.TryGetComponent<Unit>(out var unit) && !ReferenceEquals(unit, c) && _ids.TryGetValue(unit, out id)) return new EntityId(id);
            // a farm's field node sits on a child of the (networked) farm building: share the building's id
            if (c is ResourceNode && c.GetComponentInParent<Building>() is Building farm && farm != null) return IdOf(farm);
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
            if (id.Value >= _next && id.Value < SceneIdBase) _next = id.Value + 1;
        }

        /// <summary>The entity's component of type T, or null if the id is unknown, destroyed or of another kind.</summary>
        public static T Resolve<T>(EntityId id) where T : Component
        {
            if (id == EntityId.None || !_objects.TryGetValue(id.Value, out var obj)) return null;
            if (obj == null) { _objects.Remove(id.Value); return null; }   // destroyed since
            var comp = obj as Component;
            var found = obj as T ?? comp?.GetComponent<T>();
            // a farm building's id also names its field node (child object)
            if (found == null && comp != null && typeof(T) == typeof(ResourceNode)) found = comp.GetComponentInChildren<T>();
            return found;
        }

        public static EntityId[] IdsOf<T>(IReadOnlyList<T> components) where T : Component
        {
            var ids = new List<EntityId>(components.Count);
            for (int i = 0; i < components.Count; i++)
                if (components[i] != null) ids.Add(IdOf(components[i]));
            return ids.ToArray();
        }

        /// <summary>
        /// Numbers static scene objects by position, so both peers (same scene file) agree on their ids
        /// without making each of the ~1000 trees a network object. Call once right after the scene loads.
        /// </summary>
        public static void AssignSceneIds<T>(IReadOnlyList<T> objects) where T : Component
        {
            var sorted = new List<T>();
            for (int i = 0; i < objects.Count; i++) if (objects[i] != null) sorted.Add(objects[i]);
            sorted.Sort((a, b) =>
            {
                Vector3 pa = a.transform.position, pb = b.transform.position;
                int c = Mathf.RoundToInt(pa.x * 100f).CompareTo(Mathf.RoundToInt(pb.x * 100f));
                if (c == 0) c = Mathf.RoundToInt(pa.z * 100f).CompareTo(Mathf.RoundToInt(pb.z * 100f));
                if (c == 0) c = Mathf.RoundToInt(pa.y * 100f).CompareTo(Mathf.RoundToInt(pb.y * 100f));
                if (c == 0) c = string.CompareOrdinal(a.name, b.name);
                return c;
            });
            for (int i = 0; i < sorted.Count; i++) Assign(sorted[i], new EntityId(SceneIdBase + i));
        }

        public static void Clear() { _ids.Clear(); _objects.Clear(); _next = 1; }
    }
}
