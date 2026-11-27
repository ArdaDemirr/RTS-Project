using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class UnitProductionTests
    {
        private List<GameObject> _spawnedObjects;
        private PlayerState _player;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();

            _spawnedObjects = new List<GameObject>();

            var playerGo = new GameObject("TestPlayerState");
            _player = playerGo.AddComponent<PlayerState>();
            _player.ResetForTest(new ResourceBag(wood: 200, food: 200, gold: 100), initialPop: 0, initialCap: 10);
            _spawnedObjects.Add(playerGo);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawnedObjects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _spawnedObjects.Clear();
        }

        private Building CreateTestBuilding(string id = "town_center", string name = "Town Center")
        {
            var go = new GameObject($"TestBuilding_{id}");
            go.AddComponent<BoxCollider>();
            var building = go.AddComponent<Building>();
            building.Initialize(id, name, 1500, new Vector2Int(6, 6));
            building.SetConstructionProgress(1.0f); // fully constructed
            _spawnedObjects.Add(go);
            return building;
        }

        [Test]
        public void ProductionQueue_Enqueue_DeductsResourcesImmediately()
        {
            var tc = CreateTestBuilding("town_center");
            var queue = tc.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue);

            int startFood = _player.Resources.Food;
            bool enqueued = queue.Enqueue("worker");

            Assert.IsTrue(enqueued, "Worker should enqueue successfully.");
            Assert.AreEqual(1, queue.QueueCount);
            Assert.AreEqual(startFood - 50, _player.Resources.Food, "50 Food should be deducted immediately upon enqueue.");
        }

        [Test]
        public void ProductionQueue_MaxCapacity_EnforcesLimitOfFive()
        {
            var tc = CreateTestBuilding("town_center");
            var queue = tc.GetComponent<ProductionQueue>();

            // Give plenty of food
            _player.ResetForTest(new ResourceBag(2000, 2000, 2000), initialPop: 0, initialCap: 100);

            // First 5 workers stack into the 1st slot (Age of Empires style: x5 max per slot)
            for (int i = 0; i < ProductionQueue.MaxStackPerSlot; i++)
            {
                bool success = queue.Enqueue("worker");
                Assert.IsTrue(success, $"Queue worker {i + 1} should succeed.");
            }

            Assert.AreEqual(1, queue.QueueCount, "First 5 workers should stack into slot 1.");
            Assert.AreEqual(5, queue.TotalQueuedUnits, "Total queued units should be 5.");
            Assert.AreEqual(5, queue.Queue[0].Count, "Slot 0 count should be 5.");

            // 6th worker should advance to slot 2
            bool sixth = queue.Enqueue("worker");
            Assert.IsTrue(sixth, "6th worker should open a 2nd slot.");
            Assert.AreEqual(2, queue.QueueCount, "Queue count should now be 2 slots.");
            Assert.AreEqual(6, queue.TotalQueuedUnits, "Total queued units should be 6.");

            // Fill all remaining slots up to capacity (5 slots * 5 units = 25 units total)
            for (int i = 6; i < ProductionQueue.MaxQueueItems * ProductionQueue.MaxStackPerSlot; i++)
            {
                queue.Enqueue("worker");
            }

            Assert.AreEqual(ProductionQueue.MaxQueueItems, queue.QueueCount, "Max queue slots should be 5.");
            Assert.AreEqual(ProductionQueue.MaxQueueItems * ProductionQueue.MaxStackPerSlot, queue.TotalQueuedUnits, "All 5 slots should hold 25 total units.");

            // 26th attempt must be rejected because all slots are maxed
            bool overMax = queue.Enqueue("worker");
            Assert.IsFalse(overMax, "Attempting to exceed full capacity (5 slots x 5 items) must be rejected.");
        }

        [Test]
        public void ProductionQueue_InsufficientResources_RejectsEnqueue()
        {
            var tc = CreateTestBuilding("town_center");
            var queue = tc.GetComponent<ProductionQueue>();

            // Set food to 0
            _player.ResetForTest(new ResourceBag(0, 0, 0), initialPop: 0, initialCap: 10);

            bool success = queue.Enqueue("worker");
            Assert.IsFalse(success, "Enqueue should fail when player has 0 food.");
            Assert.AreEqual(0, queue.QueueCount);
        }

        [Test]
        public void ProductionQueue_PopCapExceeded_RejectsEnqueue()
        {
            var tc = CreateTestBuilding("town_center");
            var queue = tc.GetComponent<ProductionQueue>();

            // Pop cap of 1, already at 1 pop
            _player.ResetForTest(new ResourceBag(500, 500, 500), initialPop: 1, initialCap: 1);

            bool success = queue.Enqueue("worker");
            Assert.IsFalse(success, "Cannot train when pop cap is already reached.");
            Assert.AreEqual(0, queue.QueueCount);
        }

        [Test]
        public void ProductionQueue_Cancel_Refunds100Percent()
        {
            var tc = CreateTestBuilding("town_center");
            var queue = tc.GetComponent<ProductionQueue>();

            int startFood = _player.Resources.Food;
            queue.Enqueue("worker");
            Assert.AreEqual(startFood - 50, _player.Resources.Food);

            bool cancelled = queue.Cancel(0);
            Assert.IsTrue(cancelled, "Cancel should succeed.");
            Assert.AreEqual(0, queue.QueueCount);
            Assert.AreEqual(startFood, _player.Resources.Food, "100% of cost (50 Food) must be refunded on cancellation.");
        }

        [Test]
        public void RallyPoint_SetsAndClearsCustomRally()
        {
            var tc = CreateTestBuilding("town_center");
            var rally = tc.GetComponent<RallyPoint>();
            Assert.IsNotNull(rally);

            Assert.IsFalse(rally.HasCustomRally);

            Vector3 customPos = new Vector3(25, 0, 45);
            rally.SetRallyPoint(customPos);

            Assert.IsTrue(rally.HasCustomRally);
            Assert.AreEqual(customPos, rally.Position);

            rally.ClearRallyPoint();
            Assert.IsFalse(rally.HasCustomRally);
        }

        [Test]
        public void ProductionQueue_ArcheryRange_CanTrainRiflemanInAge3()
        {
            var tmGo = new GameObject("TestTechManager");
            var tm = tmGo.AddComponent<TechManager>();
            tm.ResetForTest(PlayerSlot.P1);
            _spawnedObjects.Add(tmGo);

            var archery = CreateTestBuilding("archery_range", "Archery Range");
            var queue = archery.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue);

            Assert.IsTrue(queue.TrainableUnits.Contains("rifleman"), "Archery Range trainable units must include rifleman.");

            // In Age 1 & Age 2, cannot train rifleman (requires Age 3)
            Assert.IsFalse(queue.CanTrain("rifleman", out string reason));
            Assert.IsTrue(reason.Contains("Age 3"));

            // Advance to Age 3
            _player.ResetForTest(new ResourceBag(food: 500, wood: 500, gold: 500), initialPop: 0, initialCap: 20);
            tm.CompleteResearch(PlayerSlot.P1, "age_2");
            Assert.IsFalse(queue.CanTrain("rifleman", out _));
            tm.CompleteResearch(PlayerSlot.P1, "age_3");

            Assert.IsTrue(queue.CanTrain("rifleman", out string successReason), $"Should train rifleman in Age 3: {successReason}");
            Assert.IsTrue(queue.Enqueue("rifleman"));
            Assert.AreEqual(1, queue.QueueCount);
        }

        [Test]
        public void ProductionQueue_Stable_CanTrainHorseUnitsInAge3()
        {
            var tmGo = new GameObject("TestTechManager");
            var tm = tmGo.AddComponent<TechManager>();
            tm.ResetForTest(PlayerSlot.P1);
            _spawnedObjects.Add(tmGo);

            var stable = CreateTestBuilding("stable", "Stable");
            var queue = stable.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue);

            Assert.IsTrue(queue.TrainableUnits.Contains("horse_archer"), "Stable must include horse_archer.");
            Assert.IsTrue(queue.TrainableUnits.Contains("horse_rifleman"), "Stable must include horse_rifleman.");

            // Advance to Age 3
            _player.ResetForTest(new ResourceBag(food: 500, wood: 500, gold: 500), initialPop: 0, initialCap: 20);
            tm.CompleteResearch(PlayerSlot.P1, "age_2");
            tm.CompleteResearch(PlayerSlot.P1, "age_3");

            Assert.IsTrue(queue.CanTrain("horse_archer", out string haReason), $"Should train horse_archer: {haReason}");
            Assert.IsTrue(queue.CanTrain("horse_rifleman", out string hrReason), $"Should train horse_rifleman: {hrReason}");
        }

        [Test]
        public void BuildingCatalogAndPlayerState_NormalizesAliases()
        {
            // Catalog entry with alias 'archery' should be found with 'archery_range'
            var bpmGo = new GameObject("TestBPM");
            var bpm = bpmGo.AddComponent<BuildingPlacementManager>();
            _spawnedObjects.Add(bpmGo);

            var entry = new BuildingPlacementEntry
            {
                buildingId = "archery",
                displayName = "Okçu Alanı",
                prefab = new GameObject("ArcheryPrefab")
            };
            _spawnedObjects.Add(entry.prefab);
            bpm.AvailableBuildingsList.Add(entry);

            Assert.IsNotNull(bpm.FindEntry("archery"));
            Assert.IsNotNull(bpm.FindEntry("archery_range"), "FindEntry should find archery_range when entry is named archery.");

            // PlayerState.HasRequiredBuilding should resolve aliases
            _player.RegisterBuildingCompleted("archery");
            Assert.IsTrue(_player.HasRequiredBuilding("archery_range"), "HasRequiredBuilding(archery_range) must return true when archery is completed.");
        }
    }
}
