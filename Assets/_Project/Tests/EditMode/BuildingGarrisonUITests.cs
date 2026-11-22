using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class BuildingGarrisonUITests
    {
        private readonly List<GameObject> _gos = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in _gos)
            {
                if (g != null) Object.DestroyImmediate(g);
            }
            _gos.Clear();
        }

        private Unit CreateUnit(string unitDefId, PlayerSlot owner = PlayerSlot.P1)
        {
            var go = new GameObject($"Unit_{unitDefId}");
            _gos.Add(go);
            var u = go.AddComponent<Unit>();
            var role = unitDefId == "archer" ? UnitRole.Ranged : UnitRole.Worker;
            u.Initialize(unitDefId, unitDefId, role, 100, 10, 5f, owner);
            return u;
        }

        [Test]
        public void GroupGarrisonUnits_NullOrEmpty_ReturnsEmpty()
        {
            var result = new List<BuildingGarrisonUI.GarrisonSlotData>();
            BuildingGarrisonUI.GroupGarrisonUnits(null, result);
            Assert.AreEqual(0, result.Count);

            BuildingGarrisonUI.GroupGarrisonUnits(new List<GarrisonRecord>(), result);
            Assert.AreEqual(0, result.Count);
        }

        [Test]
        public void GroupGarrisonUnits_MaxFivePerSlot_SplitsIntoMultipleSlots()
        {
            var records = new List<GarrisonRecord>();
            for (int i = 0; i < 7; i++)
            {
                var u = CreateUnit("worker");
                records.Add(new GarrisonRecord { Unit = u });
            }

            var result = new List<BuildingGarrisonUI.GarrisonSlotData>();
            BuildingGarrisonUI.GroupGarrisonUnits(records, result);

            // 7 workers should be split into Slot 0: 5 workers, Slot 1: 2 workers
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("worker", result[0].UnitId);
            Assert.AreEqual(5, result[0].Units.Count);
            Assert.AreEqual("worker", result[1].UnitId);
            Assert.AreEqual(2, result[1].Units.Count);
        }

        [Test]
        public void GroupGarrisonUnits_DifferentTypes_GroupedSeparately()
        {
            var records = new List<GarrisonRecord>();
            for (int i = 0; i < 3; i++)
            {
                records.Add(new GarrisonRecord { Unit = CreateUnit("worker") });
            }
            for (int i = 0; i < 2; i++)
            {
                records.Add(new GarrisonRecord { Unit = CreateUnit("archer") });
            }

            var result = new List<BuildingGarrisonUI.GarrisonSlotData>();
            BuildingGarrisonUI.GroupGarrisonUnits(records, result);

            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("worker", result[0].UnitId);
            Assert.AreEqual(3, result[0].Units.Count);
            Assert.AreEqual("archer", result[1].UnitId);
            Assert.AreEqual(2, result[1].Units.Count);
        }

        [Test]
        public void BuildingGarrison_UngarrisonSingleUnit_EjectsOnlyOneUnit()
        {
            var bGo = new GameObject("TownCenter");
            _gos.Add(bGo);
            var b = bGo.AddComponent<Building>();
            b.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
            b.SetOwner(PlayerSlot.P1);

            var garrison = bGo.GetComponent<BuildingGarrison>() ?? bGo.AddComponent<BuildingGarrison>();
            garrison.SetCapacity(15);

            var u1 = CreateUnit("worker");
            var u2 = CreateUnit("worker");
            bool g1 = garrison.GarrisonUnit(u1);
            bool g2 = garrison.GarrisonUnit(u2);
            Assert.IsTrue(g1);
            Assert.IsTrue(g2);

            Assert.AreEqual(2, garrison.Count);

            var ejected = garrison.UngarrisonSingleUnit();
            Assert.IsNotNull(ejected);
            Assert.AreEqual(1, garrison.Count);
            Assert.IsFalse(ejected.IsGarrisoned);
        }
    }
}
