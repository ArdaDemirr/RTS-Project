using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Client mirror of the host's garrison list (BuildingNetSync -> BuildingGarrison.ApplyNetworkGarrison).</summary>
    public class GarrisonNetSyncTests
    {
        readonly List<GameObject> _gos = new List<GameObject>();
        int _events;

        [SetUp]
        public void SetUp()
        {
            GameAuthority.Reset();
            _events = 0;
            BuildingGarrison.OnAnyGarrisonChanged += Count;
        }

        [TearDown]
        public void TearDown()
        {
            BuildingGarrison.OnAnyGarrisonChanged -= Count;
            GameAuthority.Reset();
            foreach (var g in _gos) if (g != null) Object.DestroyImmediate(g);
            _gos.Clear();
        }

        void Count(BuildingGarrison g) => _events++;

        // EditMode does not run Unit.Awake, so read the agent component directly
        static NavMeshAgent Agent(Unit u) => u.GetComponent<NavMeshAgent>();

        Unit MakeUnit(string id = "worker")
        {
            var go = new GameObject("Unit_" + id);
            _gos.Add(go);
            var u = go.AddComponent<Unit>();
            u.Initialize(id, id, id == "archer" ? UnitRole.Ranged : UnitRole.Worker, 100, 10, 5f, PlayerSlot.P1);
            return u;
        }

        BuildingGarrison MakeTownCenter()
        {
            var go = new GameObject("TownCenter");
            _gos.Add(go);
            var b = go.AddComponent<Building>();
            b.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
            b.SetOwner(PlayerSlot.P1);
            var g = go.GetComponent<BuildingGarrison>() ?? go.AddComponent<BuildingGarrison>();
            g.SetCapacity(15);
            return g;
        }

        [Test]
        public void SameUnits_ComparesOrderAndSkipsNulls()
        {
            var a = MakeUnit(); var b = MakeUnit();
            var recs = new List<GarrisonRecord> { new GarrisonRecord { Unit = a }, null, new GarrisonRecord { Unit = b } };
            Assert.IsTrue(BuildingGarrison.SameUnits(recs, new List<Unit> { a, null, b }));
            Assert.IsFalse(BuildingGarrison.SameUnits(recs, new List<Unit> { b, a }));
            Assert.IsFalse(BuildingGarrison.SameUnits(recs, new List<Unit> { a }));
            Assert.IsTrue(BuildingGarrison.SameUnits(null, null));
            Assert.IsTrue(BuildingGarrison.SameUnits(new List<GarrisonRecord>(), new List<Unit>()));
        }

        [Test]
        public void Client_ApplyList_HidesUnitsAndFillsList_WithoutEnablingAgent()
        {
            GameAuthority.IsAuthority = false;
            var g = MakeTownCenter();
            var u1 = MakeUnit(); var u2 = MakeUnit("archer");
            Agent(u1).enabled = false; Agent(u2).enabled = false;   // client: UnitNetSync switched the agents off

            Assert.IsTrue(g.ApplyNetworkGarrison(new List<Unit> { u1, u2 }));
            Assert.AreEqual(2, g.Count);
            Assert.IsTrue(u1.IsGarrisoned && u2.IsGarrisoned);
            Assert.IsFalse(u1.gameObject.activeSelf, "hidden like on the host");
            Assert.AreEqual(1, _events);

            Assert.IsFalse(g.ApplyNetworkGarrison(new List<Unit> { u1, u2 }), "same list = no change, no event");
            Assert.AreEqual(1, _events);

            Assert.IsTrue(g.ApplyNetworkGarrison(new List<Unit> { u2 }));
            Assert.AreEqual(1, g.Count);
            Assert.IsFalse(u1.IsGarrisoned);
            Assert.IsTrue(u1.gameObject.activeSelf);
            Assert.IsFalse(Agent(u1).enabled, "client agent stays off (NetworkTransform places the unit)");
            Assert.IsTrue(u2.IsGarrisoned);
        }

        [Test]
        public void Client_LocalGarrisonAndEject_AreHostOnly()
        {
            GameAuthority.IsAuthority = false;
            var g = MakeTownCenter();
            var u = MakeUnit();
            Assert.IsFalse(g.GarrisonUnit(u));
            Assert.IsFalse(u.IsGarrisoned);

            g.ApplyNetworkGarrison(new List<Unit> { u });
            Assert.IsNull(g.UngarrisonSingleUnit(u), "client sends UngarrisonCommand instead");
            Assert.IsTrue(u.IsGarrisoned);

            // client-side Building.Die / despawn: show the units again, the host decides where they go
            var ejected = g.Ungarrison();
            Assert.AreEqual(0, ejected.Count);
            Assert.AreEqual(0, g.Count);
            Assert.IsFalse(u.IsGarrisoned);
        }

        [Test]
        public void Client_ReleaseAndDestroyedUnits()
        {
            GameAuthority.IsAuthority = false;
            var g = MakeTownCenter();
            var u1 = MakeUnit(); var u2 = MakeUnit();
            g.ApplyNetworkGarrison(new List<Unit> { u1, u2 });

            Object.DestroyImmediate(u1.gameObject);   // despawned while listed
            Assert.IsTrue(g.ApplyNetworkGarrison(new List<Unit> { u2 }), "dead record purged");
            Assert.AreEqual(1, g.Count);

            g.ReleaseNetworkGarrison();
            Assert.AreEqual(0, g.Count);
            Assert.IsFalse(u2.IsGarrisoned);
        }

        [Test]
        public void ApplyNetworkGarrisoned_IsNoOpWhenUnchanged()
        {
            var u = MakeUnit();
            Agent(u).enabled = false;
            u.ApplyNetworkGarrisoned(false);
            Assert.IsFalse(u.IsGarrisoned);
            Assert.IsTrue(u.gameObject.activeSelf);
            Assert.IsFalse(Agent(u).enabled);
        }

        [Test]
        public void Host_GarrisonStillWorks()
        {
            var g = MakeTownCenter();
            var u = MakeUnit();
            Assert.IsTrue(g.GarrisonUnit(u));
            Assert.IsTrue(u.IsGarrisoned);
            Assert.AreEqual(1, g.Count);
            Assert.AreSame(u, g.UngarrisonSingleUnit(u));
            Assert.IsFalse(u.IsGarrisoned);
        }
    }
}
