using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>The game charges building prices from buildings.json, not from the scene catalog fields.</summary>
    [TestFixture]
    public class BuildingCostTests
    {
        readonly List<GameObject> _objects = new List<GameObject>();
        BuildingPlacementManager _bpm;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            var go = new GameObject("TestBPM");
            _objects.Add(go);
            _bpm = go.AddComponent<BuildingPlacementManager>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        BuildingPlacementEntry AddEntry(string catalogId, int wrongWood)
        {
            // Catalog fields deliberately differ from the json price (like the old map_childroom values).
            var prefab = new GameObject(catalogId + "_Prefab");   // FindEntry skips entries without a prefab
            _objects.Add(prefab);
            var entry = new BuildingPlacementEntry { buildingId = catalogId, displayName = catalogId, woodCost = wrongWood, prefab = prefab };
            _bpm.AvailableBuildingsList.Add(entry);
            return entry;
        }

        [TestCase("house", "house")]
        [TestCase("barracks", "barracks")]
        [TestCase("watchtower", "watch_tower")]
        [TestCase("castle", "castle")]
        public void ChargedCost_EqualsBuildingsJson(string catalogId, string jsonId)
        {
            AddEntry(catalogId, 999);
            var expected = GameDatabase.Building(jsonId).CostBag;
            var entry = _bpm.FindEntry(jsonId);
            Assert.IsNotNull(entry, $"catalog entry '{catalogId}' must match json id '{jsonId}'");
            Assert.AreEqual(expected, entry.CostBag, $"{jsonId} must cost what buildings.json says");

            var player = new GameObject("TestPlayer").AddComponent<PlayerState>();
            _objects.Add(player.gameObject);
            var start = new ResourceBag(wood: 2000, food: 2000, gold: 2000, stone: 2000);
            player.ResetForTest(start, initialPop: 0, initialCap: 10);
            Assert.IsTrue(player.TrySpendResources(entry.CostBag));
            Assert.AreEqual(start - expected, player.Resources, $"{jsonId}: deducted amount");
        }

        [Test]
        public void JsonPrices_StoneBuildingsChargeStone()
        {
            Assert.AreEqual(new ResourceBag(wood: 50, food: 0, gold: 0, stone: 125), AddEntry("watchtower", 125).CostBag);
            Assert.AreEqual(new ResourceBag(wood: 0, food: 0, gold: 0, stone: 650), AddEntry("castle", 350).CostBag);
            Assert.AreEqual(new ResourceBag(wood: 1000, food: 0, gold: 1000, stone: 1000), AddEntry("wonder", 1000).CostBag);
            Assert.AreEqual(new ResourceBag(wood: 0, food: 0, gold: 0, stone: 5), AddEntry("wall", 10).CostBag);
            Assert.AreEqual(new ResourceBag(wood: 0, food: 0, gold: 0, stone: 30), AddEntry("walldoor", 50).CostBag);
            Assert.AreEqual("50 Odun | 125 Taş", _bpm.FindEntry("watch_tower").CostText, "UI line shows the charged price");
        }

        [Test]
        public void WatchTower_NeedsStone_AndChargesIt()
        {
            var entry = AddEntry("watchtower", 125);
            var player = new GameObject("TestPlayer").AddComponent<PlayerState>();
            _objects.Add(player.gameObject);
            player.ResetForTest(new ResourceBag(wood: 500, food: 500, gold: 500, stone: 100), initialPop: 0, initialCap: 10);
            Assert.IsFalse(player.TrySpendResources(entry.CostBag), "100 stone is not enough for a 125-stone tower");
            player.AddResource(ResourceType.Stone, 25);
            Assert.IsTrue(player.TrySpendResources(entry.CostBag));
            Assert.AreEqual(new ResourceBag(wood: 450, food: 500, gold: 500, stone: 0), player.Resources);
        }

        [Test]
        public void UnknownBuilding_FallsBackToCatalog_WithWarning()
        {
            LogAssert.Expect(LogType.Warning, new Regex(@"\[BuildingCost\] 'test_only_shed_.*' has no price"));
            var entry = AddEntry("test_only_shed_" + System.Guid.NewGuid().ToString("N"), 42);
            Assert.AreEqual(new ResourceBag(wood: 42, food: 0, gold: 0), entry.CostBag);
        }
    }
}
