using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Back to Work: a job captured before OrderGarrison cancels it must survive into the garrison record.</summary>
    public class GarrisonBackToWorkTests
    {
        readonly List<GameObject> _gos = new List<GameObject>();

        [SetUp] public void SetUp() => GameAuthority.Reset();

        [TearDown]
        public void TearDown()
        {
            GameAuthority.Reset();
            foreach (var g in _gos) if (g != null) Object.DestroyImmediate(g);
            _gos.Clear();
        }

        T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _gos.Add(go);
            return go.AddComponent<T>();
        }

        Unit MakeWorker()
        {
            var u = Make<Unit>("Worker");
            u.Initialize("worker", "worker", UnitRole.Worker, 100, 10, 5f, PlayerSlot.P1);
            return u;
        }

        BuildingGarrison MakeTownCenter()
        {
            var b = Make<Building>("TownCenter");
            b.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
            b.SetOwner(PlayerSlot.P1);
            var g = b.GetComponent<BuildingGarrison>() ?? b.gameObject.AddComponent<BuildingGarrison>();
            g.SetCapacity(15);
            return g;
        }

        [Test]
        public void CapturedGatherJob_IsKeptWhenTheUnitIsIdleOnEntry()
        {
            var g = MakeTownCenter();
            var u = MakeWorker();
            var node = Make<ResourceNode>("Tree");
            var captured = new GarrisonRecord { Unit = u, PreviousGatherNode = node };

            Assert.IsTrue(g.GarrisonUnit(u, captured));
            Assert.AreSame(node, g.GarrisonedUnits[0].PreviousGatherNode);
            Assert.IsNull(g.GarrisonedUnits[0].PreviousBuildSite);
        }

        [Test]
        public void CapturedBuildJob_IsKeptWhenTheUnitIsIdleOnEntry()
        {
            var g = MakeTownCenter();
            var u = MakeWorker();
            var site = Make<ConstructionSite>("Site");
            var captured = new GarrisonRecord { Unit = u, PreviousBuildSite = site };

            Assert.IsTrue(g.GarrisonUnit(u, captured));
            Assert.AreSame(site, g.GarrisonedUnits[0].PreviousBuildSite);
            Assert.IsNull(g.GarrisonedUnits[0].PreviousGatherNode);
        }

        [Test]
        public void NoCapturedJob_LeavesTheRecordEmpty()
        {
            var g = MakeTownCenter();
            var u = MakeWorker();

            Assert.IsTrue(g.GarrisonUnit(u));
            Assert.IsNull(g.GarrisonedUnits[0].PreviousGatherNode);
            Assert.IsNull(g.GarrisonedUnits[0].PreviousBuildSite);
            Assert.IsNull(g.GarrisonedUnits[0].PreviousRepairBuilding);
        }
    }
}
