using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Stone is a real 4th resource: data, bag maths, nodes, drop-off, deposit and UI texts.</summary>
    [TestFixture]
    public class StoneResourceTests
    {
        readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [Test]
        public void ResourceBag_StoneTakesPartInMaths()
        {
            var have = new ResourceBag(10, 10, 10, 50);
            Assert.IsTrue(have.Covers(new ResourceBag(0, 0, 0, 50)));
            Assert.IsFalse(have.Covers(new ResourceBag(0, 0, 0, 51)));
            Assert.AreEqual(new ResourceBag(10, 10, 10, 20), have - new ResourceBag(0, 0, 0, 30));
            Assert.AreEqual(new ResourceBag(20, 20, 20, 100), have * 2);
            Assert.AreEqual(50, have.Get(ResourceType.Stone));
            Assert.AreNotEqual(new ResourceBag(1, 1, 1, 0), new ResourceBag(1, 1, 1, 1));
            Assert.IsTrue(ResourceBag.Zero.IsZero);
            Assert.IsFalse(new ResourceBag(0, 0, 0, 1).IsZero);
        }

        [Test]
        public void GameData_HasStoneNode_StartStone_AndStoneDropoffs()
        {
            Assert.IsTrue(GameDatabase.TryGetResourceNode("stone_mine", out var node));
            Assert.AreEqual("stone", node.resource);
            Assert.Greater(GameDatabase.Config.match.start_resources.stone, 0, "players start with some stone");
            CollectionAssert.Contains(GameDatabase.Building("town_center").dropoff, "stone");
            CollectionAssert.Contains(GameDatabase.Building("mining_camp").dropoff, "stone");
            Assert.AreEqual(125, GameDatabase.Building("watch_tower").CostBag.Stone);
        }

        [Test]
        public void Dropoffs_TownCenterAndMiningCampAcceptStone_LumberCampDoesNot()
        {
            Assert.IsTrue(MakeDropoff("town_center").Accepts(ResourceType.Stone));
            Assert.IsTrue(MakeDropoff("minecamp").Accepts(ResourceType.Stone));
            Assert.IsFalse(MakeDropoff("lumbermill").Accepts(ResourceType.Stone));
        }

        [Test]
        public void Configure_StoneFollowsGoldByDefault()
        {
            var d = MakeDropoff("town_center");
            d.Configure(PlayerSlot.P1, wood: true, food: true, gold: true);
            Assert.IsTrue(d.Accepts(ResourceType.Stone));
            d.Configure(PlayerSlot.P1, wood: true, food: false, gold: false);
            Assert.IsFalse(d.Accepts(ResourceType.Stone));
            d.Configure(PlayerSlot.P1, wood: false, food: false, gold: false, stone: true);
            Assert.IsTrue(d.Accepts(ResourceType.Stone));
        }

        [Test]
        public void StoneNode_IsFoundAndHarvested()
        {
            var go = new GameObject("TestStoneNode");
            _objects.Add(go);
            go.transform.position = new Vector3(3, 0, 0);
            var node = go.AddComponent<ResourceNode>();
            node.Initialize("stone_mine", ResourceType.Stone, 600, 0.7f);
            Assert.AreEqual(ResourceType.Stone, node.ResourceType);
            Assert.AreEqual(10, node.Harvest(10));
            Assert.AreEqual(590, node.CurrentAmount);
            Assert.AreEqual(node, ResourceNode.FindClosest(Vector3.zero, ResourceType.Stone));
        }

        [Test]
        public void Worker_DepositsStone_IntoPlayerStockpile()
        {
            var p = PlayerState.Get(PlayerSlot.P1);
            p.ResetForTest(new ResourceBag(200, 200, 100, 40));
            var dropoff = MakeDropoff("town_center", new Vector3(10, 0, 0));

            var wgo = new GameObject("TestWorker");
            _objects.Add(wgo);
            wgo.AddComponent<UnityEngine.AI.NavMeshAgent>();
            wgo.AddComponent<UnitMovement>();
            wgo.AddComponent<UnitAnimator>();
            wgo.AddComponent<Selectable>();
            var unit = wgo.AddComponent<Unit>();
            unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 40, damage: 3, speed: 3.0f);
            var gatherer = wgo.GetComponent<Gatherer>();

            gatherer.SetCarriedResourcesForTest(ResourceType.Stone, 7);
            gatherer.CommandDeliver(dropoff);
            gatherer.DepositResourcesForTest();
            Assert.AreEqual(47, p.Resources.Stone);
            Assert.AreEqual(100, p.Resources.Gold, "stone does not leak into gold");
        }

        [Test]
        public void MiningAnimation_ReplicatesStoneActivity_AndCountersReadIt()
        {
            var go = new GameObject("TestAnim");
            _objects.Add(go);
            var anim = go.AddComponent<UnitAnimator>();
            anim.SetGatheringActivity(ResourceType.Stone, true);
            Assert.AreEqual(6, anim.ActivityCode);
            Assert.AreEqual(WorkerJob.Stone, WorkerCounts.FromReplicated(anim.ActivityCode, 0f));
            Assert.AreEqual(WorkerJob.Stone, WorkerCounts.FromResource(ResourceType.Stone));
        }

        [Test]
        public void ShortageText_ListsMissingStone()
        {
            string text = NotificationFeedUI.ShortageText("Kale", new ResourceBag(0, 0, 0, 650), new ResourceBag(0, 0, 0, 600), true);
            StringAssert.Contains("50", text);
            StringAssert.Contains("Taş", text);
            Assert.IsNull(NotificationFeedUI.ShortageText("Kale", new ResourceBag(0, 0, 0, 650), new ResourceBag(0, 0, 0, 650), true));
        }

        DropoffPoint MakeDropoff(string buildingId, Vector3 pos = default)
        {
            var go = new GameObject("TestDropoff_" + buildingId);
            _objects.Add(go);
            go.transform.position = pos;
            var b = go.AddComponent<Building>();
            b.Initialize(buildingId, buildingId, 1500, new Vector2Int(4, 4));
            b.SetConstructionProgress(1.0f);
            return go.GetComponent<DropoffPoint>() ?? go.AddComponent<DropoffPoint>();
        }
    }
}
