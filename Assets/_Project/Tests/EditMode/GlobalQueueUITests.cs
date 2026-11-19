using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;
using Entry = Emberfront.UI.TacticalHUD.GlobalQueueUI.Entry;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class GlobalQueueUITests
    {
        readonly List<GameObject> _gos = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var g in _gos) if (g != null) Object.DestroyImmediate(g);
            _gos.Clear();
        }

        Building MakeBuilding(PlayerSlot owner, params string[] unitIds)
        {
            var go = new GameObject("QB");
            _gos.Add(go);
            var q = go.AddComponent<ProductionQueue>(); // RequireComponent adds Building (Awake is not run in EditMode)
            var b = go.GetComponent<Building>();
            b.SetOwner(owner);
            var counts = new List<int>();
            foreach (var _ in unitIds) counts.Add(1);
            q.ApplyNetworkQueue(unitIds, counts, 0.5f);
            return b;
        }

        [Test]
        public void OnlyOwnBuildingsWithItems_AreListed_InOrder()
        {
            var a = MakeBuilding(PlayerSlot.P1, "worker", "worker");
            var enemy = MakeBuilding(PlayerSlot.P2, "worker");
            var idle = MakeBuilding(PlayerSlot.P1);
            var c = MakeBuilding(PlayerSlot.P1, "worker");

            var list = new List<Entry>();
            int total = GlobalQueueUI.BuildEntries(new List<Building> { a, enemy, idle, c }, PlayerSlot.P1, list);

            Assert.AreEqual(3, total);
            Assert.AreEqual(3, list.Count);
            Assert.AreSame(a, list[0].Building);
            Assert.AreEqual(0, list[0].Index);
            Assert.IsTrue(list[0].Active);
            Assert.AreEqual(0.5f, list[0].Progress, 0.01f);
            Assert.AreEqual(1, list[1].Index);
            Assert.IsFalse(list[1].Active);
            Assert.AreEqual(0f, list[1].Progress);
            Assert.AreSame(c, list[2].Building);
            Assert.IsTrue(list[2].Active);
        }

        [Test]
        public void List_IsTruncated_ButTotalIsReported()
        {
            var a = MakeBuilding(PlayerSlot.P1, "worker", "worker", "worker", "worker");
            var b = MakeBuilding(PlayerSlot.P1, "worker", "worker", "worker");
            var list = new List<Entry>();
            int total = GlobalQueueUI.BuildEntries(new List<Building> { a, b }, PlayerSlot.P1, list, 5);
            Assert.AreEqual(7, total);
            Assert.AreEqual(5, list.Count);
        }

        [Test]
        public void NullAndEmptyInput_AreSafe()
        {
            var list = new List<Entry> { new Entry() };
            Assert.AreEqual(0, GlobalQueueUI.BuildEntries(null, PlayerSlot.P1, list));
            Assert.AreEqual(0, list.Count);
            Assert.AreEqual(0, GlobalQueueUI.BuildEntries(new List<Building> { null }, PlayerSlot.P1, list));
        }

        [Test]
        public void Label_UsesTurkishName()
        {
            var a = MakeBuilding(PlayerSlot.P1, "worker");
            var list = new List<Entry>();
            GlobalQueueUI.BuildEntries(new List<Building> { a }, PlayerSlot.P1, list);
            Assert.AreEqual("İşçi", list[0].Label);
        }
    }
}
