using System.Collections.Generic;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Non-networked entities (trees, mines, stone, scene buildings) must get the same id on host and every client,
    /// so a client's gather/attack order names the same object on the host.
    /// Each "build" below plays one peer: fresh registry, freshly created objects.
    /// </summary>
    public class EntityRegistrySceneIdTests
    {
        static readonly Vector3[] Positions =
        {
            new Vector3(12.5f, 0f, -3f), new Vector3(-40.01f, 0.5f, 7.25f), new Vector3(3f, 0f, 3f),
            new Vector3(3f, 0f, 3.01f), new Vector3(100f, 2f, -100f),
        };

        readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp] public void SetUp() => EntityRegistry.Clear();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            EntityRegistry.SceneHashOverrideForTests = null;
            EntityRegistry.Clear();
        }

        Transform Spawn(int index)
        {
            var go = new GameObject(index % 2 == 0 ? "Tree" : "Rock");
            go.transform.position = Positions[index];
            _spawned.Add(go);
            return go.transform;
        }

        // one peer: creates the given entities in the given order, numbers them, returns position index -> id
        Dictionary<int, int> Build(int[] creationOrder, int destroyBeforeNumbering = -1, bool bulkPass = true)
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            EntityRegistry.Clear();

            var created = new Dictionary<int, Transform>();
            foreach (int i in creationOrder) created[i] = Spawn(i);
            if (destroyBeforeNumbering >= 0)
            {
                Object.DestroyImmediate(created[destroyBeforeNumbering].gameObject);   // e.g. a tree already depleted
                created.Remove(destroyBeforeNumbering);
            }

            var list = new List<Transform>(created.Values);
            if (bulkPass) EntityRegistry.AssignSceneIds(list);

            var ids = new Dictionary<int, int>();
            foreach (var kv in created) ids[kv.Key] = EntityRegistry.IdOf(kv.Value).Value;
            return ids;
        }

        [Test]
        public void SceneIds_SameAcrossPeers_WithDifferentCreationOrder()
        {
            var host = Build(new[] { 0, 1, 2, 3, 4 });
            var client = Build(new[] { 4, 2, 0, 3, 1 });
            CollectionAssert.AreEquivalent(host, client);
            foreach (int id in host.Values)
                Assert.That(id, Is.InRange(EntityRegistry.SceneIdBase, EntityRegistry.NetworkIdBase - 1));
            Assert.AreEqual(host.Count, new HashSet<int>(host.Values).Count, "ids are unique");
        }

        [Test]
        public void SceneIds_DestroyedEntity_DoesNotShiftOtherIds()
        {
            var full = Build(new[] { 0, 1, 2, 3, 4 });
            var missingOne = Build(new[] { 3, 1, 4, 0, 2 }, destroyBeforeNumbering: 2);

            Assert.AreEqual(4, missingOne.Count);
            foreach (var kv in missingOne) Assert.AreEqual(full[kv.Key], kv.Value, $"entity {kv.Key} kept its id");
        }

        [Test]
        public void LazyIdOf_MatchesBulkPass()
        {
            var bulk = Build(new[] { 0, 1, 2, 3, 4 });
            var lazy = Build(new[] { 1, 3, 0, 4, 2 }, bulkPass: false);   // a peer that never ran the scene-load pass
            CollectionAssert.AreEquivalent(bulk, lazy);
        }

        [Test]
        public void SceneId_Resolves_AndDestroyedEntityResolvesToNull()
        {
            var ids = Build(new[] { 0, 1, 2 });
            var t = _spawned[1];
            Assert.AreSame(t.transform, EntityRegistry.Resolve<Transform>(new EntityId(ids[1])));
            Object.DestroyImmediate(t);
            Assert.IsNull(EntityRegistry.Resolve<Transform>(new EntityId(ids[1])));
        }

        [Test]
        public void IdenticalDuplicates_GetDistinctIds()
        {
            var a = new GameObject("Tree"); var b = new GameObject("Tree");
            _spawned.Add(a); _spawned.Add(b);
            a.transform.position = b.transform.position = new Vector3(5f, 0f, 5f);

            EntityRegistry.AssignSceneIds(new[] { a.transform, b.transform });
            var ia = EntityRegistry.IdOf(a.transform);
            var ib = EntityRegistry.IdOf(b.transform);
            Assert.AreNotEqual(ia, ib);
            Assert.AreSame(a.transform, EntityRegistry.Resolve<Transform>(ia));
            Assert.AreSame(b.transform, EntityRegistry.Resolve<Transform>(ib));
        }

        [Test]
        public void HashCollision_ResolvedTheSame_InBothRegistrationOrders()
        {
            // every unsalted key hashes to the same slot; salted probes use the real hash
            EntityRegistry.SceneHashOverrideForTests = key => key.Contains("#") ? (int?)null : 7;

            int[] Register(bool aFirst, bool bulk)
            {
                foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
                _spawned.Clear();
                EntityRegistry.Clear();
                var a = new GameObject("Mine"); var b = new GameObject("Tree");
                _spawned.Add(a); _spawned.Add(b);
                a.transform.position = new Vector3(1f, 0f, 1f);
                b.transform.position = new Vector3(2f, 0f, 2f);
                var order = aFirst ? new[] { a.transform, b.transform } : new[] { b.transform, a.transform };
                if (bulk) EntityRegistry.AssignSceneIds(order);
                else foreach (var t in order) EntityRegistry.IdOf(t);
                return new[] { EntityRegistry.IdOf(a.transform).Value, EntityRegistry.IdOf(b.transform).Value };
            }

            var reference = Register(aFirst: true, bulk: false);
            Assert.AreNotEqual(reference[0], reference[1], "colliding entities never share an id");
            Assert.AreEqual(EntityRegistry.SceneIdBase + 7, reference[0], "the smaller key (\"Mine\") keeps the hashed slot");
            CollectionAssert.AreEqual(reference, Register(aFirst: false, bulk: false));
            CollectionAssert.AreEqual(reference, Register(aFirst: true, bulk: true));
            CollectionAssert.AreEqual(reference, Register(aFirst: false, bulk: true));
        }

        [Test]
        public void NetworkId_Wins_OverSceneId()
        {
            var t = Spawn(0);
            var sceneId = EntityRegistry.IdOf(t);
            var netId = new EntityId(EntityRegistry.NetworkIdBase + 42);
            EntityRegistry.Assign(t, netId);

            Assert.AreEqual(netId, EntityRegistry.IdOf(t));
            Assert.AreSame(t, EntityRegistry.Resolve<Transform>(netId));
            Assert.IsNull(EntityRegistry.Resolve<Transform>(sceneId), "the old scene slot is released");
        }

        [Test]
        public void UnitsWithoutNetworkId_KeepCounterIds()
        {
            var go = new GameObject("TestUnit"); _spawned.Add(go);
            var u = go.AddComponent<Unit>();
            Assert.That(EntityRegistry.IdOf(u).Value, Is.InRange(1, EntityRegistry.SceneIdBase - 1));
        }
    }
}
