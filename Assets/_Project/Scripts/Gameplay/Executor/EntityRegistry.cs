using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Stable integer ids for units, buildings and resource nodes, so commands can name entities (plan §6.4.4).
    /// 0 means "none". Three ranges that never overlap:
    /// - NetworkIdBase and up: networked units/buildings (Fusion NetworkId, same on every peer) via Assign().
    /// - SceneIdBase..NetworkIdBase-1: non-networked entities (trees, mines, stone, scene buildings). The id is a hash
    ///   of the entity's own scene/type/name/position, so every peer computes the same id by itself, whatever the
    ///   creation order and whichever other entities were already destroyed (late join, depleted trees).
    /// - 1..SceneIdBase-1: per-process counter ids, only for units that have no network id (offline play, tests).
    /// </summary>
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
        // scene-numbered entities: their key and which probe of it they hold (collision handling)
        static readonly Dictionary<Object, KeyValuePair<string, int>> _scene = new Dictionary<Object, KeyValuePair<string, int>>(new ByReference());
        static int _next = 1;

        /// <summary>Tests only: forces scene hash values (return null to use the real hash).</summary>
        public static System.Func<string, int?> SceneHashOverrideForTests;

        /// <summary>Ids at or above this come from the network.</summary>
        public const int NetworkIdBase = 1 << 30;
        /// <summary>Non-networked (scene) entities get hashed ids in [SceneIdBase, NetworkIdBase); counter ids stay below.</summary>
        public const int SceneIdBase = 1 << 29;
        const int SceneIdMask = SceneIdBase - 1;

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
            // units move, so a position hash would not match between peers: they rely on their network id online
            if (unit != null)
            {
                id = _next++;
                Bind(c, id);
                return new EntityId(id);
            }
            return new EntityId(PlaceScene(c, KeyOf(c)));
        }

        /// <summary>Binds an externally chosen id (e.g. replicated by the network) to an entity.</summary>
        public static void Assign(Component c, EntityId id)
        {
            if (c == null || id == EntityId.None) return;
            Bind(c, id.Value);
            if (id.Value >= _next && id.Value < SceneIdBase) _next = id.Value + 1;
        }

        /// <summary>The entity's component of type T, or null if the id is unknown, destroyed or of another kind.</summary>
        public static T Resolve<T>(EntityId id) where T : Component
        {
            if (id == EntityId.None) return null;
            if (!_objects.TryGetValue(id.Value, out var obj))
            {
                // a scene entity this peer has not numbered yet (e.g. enabled after the scene-load pass)
                if (!IsSceneId(id.Value) || !RegisterUnnumberedSceneEntities() || !_objects.TryGetValue(id.Value, out obj)) return null;
            }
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
        /// Numbers non-networked scene objects (trees, mines, stone...) from their own scene/type/name/position, so
        /// every peer (same scene file) agrees on their ids without making each of the ~1000 nodes a network object.
        /// Entities missing on one peer do not shift anyone else's id. Call once right after the scene loads.
        /// Carcass and farm-field nodes are skipped: they share the id of their networked unit/building.
        /// </summary>
        public static void AssignSceneIds<T>(IReadOnlyList<T> objects) where T : Component
        {
            var batch = new List<KeyValuePair<Component, string>>();
            for (int i = 0; i < objects.Count; i++)
            {
                var c = objects[i];
                if (c == null || !TakesSceneId(c)) continue;
                if (_ids.TryGetValue(c, out int have) && (!IsSceneId(have) || ReferenceEquals(Live(have), c))) continue;   // already numbered
                batch.Add(new KeyValuePair<Component, string>(c, KeyOf(c)));
            }
            BindBatch(batch);
        }

        public static void Clear() { _ids.Clear(); _objects.Clear(); _scene.Clear(); _next = 1; }

        // ---- scene ids ----

        static bool IsSceneId(int id) => id >= SceneIdBase && id < NetworkIdBase;

        static bool TakesSceneId(Component c)
        {
            if (c.TryGetComponent<Unit>(out _)) return false;                                  // networked unit (carcass)
            if (c is ResourceNode && c.GetComponentInParent<Building>() != null) return false;  // farm field
            return true;
        }

        /// <summary>Stable key from data both peers load from the same scene file. Culture-invariant.</summary>
        static string KeyOf(Component c)
        {
            Vector3 p = c.transform.position;
            var inv = CultureInfo.InvariantCulture;
            return string.Concat(
                c.gameObject.scene.name, "|", c.GetType().FullName, "|", c.gameObject.name, "|",
                Mathf.RoundToInt(p.x * 100f).ToString(inv), ",",
                Mathf.RoundToInt(p.y * 100f).ToString(inv), ",",
                Mathf.RoundToInt(p.z * 100f).ToString(inv));
        }

        /// <summary>FNV-1a (string.GetHashCode is not guaranteed stable across processes).</summary>
        static int SceneHash(string key)
        {
            var forced = SceneHashOverrideForTests?.Invoke(key);
            if (forced.HasValue) return SceneIdBase + (forced.Value & SceneIdMask);
            unchecked
            {
                uint h = 2166136261;
                for (int i = 0; i < key.Length; i++)
                {
                    char ch = key[i];
                    h = (h ^ (byte)ch) * 16777619u;
                    h = (h ^ (byte)(ch >> 8)) * 16777619u;
                }
                return SceneIdBase + (int)(h & SceneIdMask);
            }
        }

        // probe n of a key: the plain hash first, then hashes of the key salted with n
        static int Slot(string key, int probe) =>
            SceneHash(probe == 0 ? key : string.Concat(key, "#", probe.ToString(CultureInfo.InvariantCulture)));

        // Live object currently holding an id (null if free or its holder was destroyed).
        static Object Live(int id) => _objects.TryGetValue(id, out var o) && o != null ? o : null;

        // Ordinal key order, then hierarchy path for exact duplicates: the smaller entity keeps a contested slot.
        static int Priority(string keyA, Component a, string keyB, Component b)
        {
            int r = string.CompareOrdinal(keyA, keyB);
            return r != 0 ? r : string.CompareOrdinal(HierarchyPath(a.transform), HierarchyPath(b.transform));
        }

        /// <summary>
        /// Gives c its scene id. On a collision the entity with the smaller key keeps the slot and the other one moves
        /// to its next salted probe (displacing a held entity if needed). The result depends only on the set of
        /// entities, never on registration order, so peers that see the same entities end with the same ids.
        /// </summary>
        static int PlaceScene(Component c, string key)
        {
            Component original = c;
            int probe = 0;
            for (int guard = 0; guard < 1024; guard++)
            {
                int id = Slot(key, probe);
                var holder = Live(id) as Component;
                if (holder == null || ReferenceEquals(holder, c) || !_scene.TryGetValue(holder, out var held))
                {
                    if (holder == null || ReferenceEquals(holder, c)) { Bind(c, id); _scene[c] = new KeyValuePair<string, int>(key, probe); break; }
                    probe++;   // slot held by a non-scene entity (explicitly assigned): skip it
                    continue;
                }
                Debug.LogWarning($"[EntityRegistry] scene id collision on {id}: '{key}' vs '{held.Key}'");
                if (Priority(key, c, held.Key, holder) < 0)
                {
                    Bind(c, id);
                    _scene[c] = new KeyValuePair<string, int>(key, probe);
                    c = holder; key = held.Key; probe = held.Value + 1;   // the displaced entity moves on
                }
                else probe++;
            }
            return _ids.TryGetValue(original, out int result) ? result : 0;
        }

        static void BindBatch(List<KeyValuePair<Component, string>> batch)
        {
            foreach (var e in batch) PlaceScene(e.Key, e.Value);
        }

        static string HierarchyPath(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.GetSiblingIndex().ToString(CultureInfo.InvariantCulture));
            parts.Reverse();
            return string.Join("/", parts);
        }

        // Numbers resource nodes and buildings that have no id yet. Returns true if any were added.
        static bool RegisterUnnumberedSceneEntities()
        {
            var batch = new List<KeyValuePair<Component, string>>();
            Collect(ResourceNode.AllNodes, batch);
            Collect(Building.Active, batch);
            BindBatch(batch);
            return batch.Count > 0;
        }

        static void Collect<T>(IReadOnlyList<T> list, List<KeyValuePair<Component, string>> batch) where T : Component
        {
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c != null && !_ids.ContainsKey(c) && TakesSceneId(c)) batch.Add(new KeyValuePair<Component, string>(c, KeyOf(c)));
            }
        }

        static void Bind(Component c, int id)
        {
            // drop the entity's previous slot (e.g. a scene hash taken before its network id arrived)
            if (_ids.TryGetValue(c, out int old) && old != id && _objects.TryGetValue(old, out var o) && ReferenceEquals(o, c)) _objects.Remove(old);
            _ids[c] = id;
            _objects[id] = c;
        }
    }
}
