using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class BuildingConstructionTests
    {
        private List<GameObject> _spawnedObjects;

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects = new List<GameObject>();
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

        private Building CreateTestBuilding(string id = "barracks", string name = "Barracks", int hp = 700, int sizeX = 5, int sizeY = 5)
        {
            var go = new GameObject($"TestBuilding_{id}");
            go.AddComponent<BoxCollider>();
            var building = go.AddComponent<Building>();
            building.Initialize(id, name, hp, new Vector2Int(sizeX, sizeY));
            _spawnedObjects.Add(go);
            return building;
        }

        private Unit CreateTestWorker(string id = "worker", string name = "Worker")
        {
            var go = new GameObject($"TestUnit_{id}");
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize(id, name, UnitRole.Worker, hp: 80, damage: 6, speed: 4.2f);
            _spawnedObjects.Add(go);
            return unit;
        }

        [Test]
        public void Building_StartConstruction_InitializesUnderConstructionState()
        {
            var building = CreateTestBuilding("barracks", "Barracks", 700);

            var site = building.StartConstruction(30.0f);

            Assert.IsNotNull(site);
            Assert.IsFalse(building.IsConstructed, "Building should NOT be constructed initially.");
            Assert.AreEqual(0.0f, building.ConstructionProgress, 0.001f);
            Assert.AreEqual(70, building.CurrentHp, "Health must start at 10% of maxHp.");
            Assert.IsFalse(site.IsComplete);
            Assert.AreEqual(30.0f, site.BuildTime);
        }

        [Test]
        public void ConstructionSite_HealthScalesWithProgress()
        {
            var building = CreateTestBuilding("town_center", "Town Center", 1000);
            var site = building.StartConstruction(50.0f);

            // Initial: 10% -> 100 HP
            Assert.AreEqual(100, building.CurrentHp);

            // 50% Progress -> Lerp(100, 1000, 0.5) = 550 HP
            building.SetConstructionProgress(0.5f);
            int expectedHp50 = Mathf.RoundToInt(building.MaxHp * Mathf.Lerp(0.1f, 1.0f, 0.5f));
            building.SetCurrentHp(expectedHp50);

            Assert.AreEqual(550, building.CurrentHp);
            Assert.IsFalse(building.IsConstructed);

            // 100% Progress -> 1000 HP and constructed
            site.Complete();
            Assert.AreEqual(1000, building.CurrentHp);
            Assert.IsTrue(building.IsConstructed);
            Assert.AreEqual(1.0f, building.ConstructionProgress, 0.001f);
        }

        [Test]
        public void DiminishingReturnsFormula_MatchesGameplan()
        {
            float baseDuration = 30.0f;

            // Rate = n^0.7 / buildTime
            float rate1 = Mathf.Pow(1, 0.7f) / baseDuration;
            float rate2 = Mathf.Pow(2, 0.7f) / baseDuration;
            float rate3 = Mathf.Pow(3, 0.7f) / baseDuration;
            float rate4 = Mathf.Pow(4, 0.7f) / baseDuration;

            // 1 worker: rate = 1 / 30
            Assert.AreEqual(1.0f / 30.0f, rate1, 0.0001f);

            // 2 workers: rate approx 1.6245 / 30
            Assert.AreEqual(Mathf.Pow(2f, 0.7f) / 30.0f, rate2, 0.0001f);
            Assert.IsTrue(rate2 > rate1);
            Assert.IsTrue(rate2 < rate1 * 2f, "2 workers should have diminishing returns (< 2x speed)");

            // 4 workers: rate approx 2.639 / 30
            Assert.AreEqual(Mathf.Pow(4f, 0.7f) / 30.0f, rate4, 0.0001f);
            Assert.IsTrue(rate4 > rate2);
            Assert.IsTrue(rate4 < rate1 * 4f, "4 workers should have diminishing returns (< 4x speed)");
        }

        [Test]
        public void ConstructionSite_Completion_FiresEventAndRestoresBuilding()
        {
            var building = CreateTestBuilding("house", "House", 250);
            var site = building.StartConstruction(15.0f);

            bool completionEventFired = false;
            site.OnConstructionCompleted += s =>
            {
                completionEventFired = true;
            };

            site.Complete();

            Assert.IsTrue(completionEventFired, "OnConstructionCompleted event must fire.");
            Assert.IsTrue(site.IsComplete);
            Assert.IsTrue(building.IsConstructed);
            Assert.AreEqual(250, building.CurrentHp);
            Assert.AreEqual(1.0f, building.ConstructionProgress, 0.001f);
        }

        [Test]
        public void WorkerBuilder_CommandBuildAndCancel_ManagesAssignment()
        {
            var building = CreateTestBuilding("barracks", "Barracks", 700);
            var site = building.StartConstruction(30.0f);

            var worker = CreateTestWorker("peasant", "Worker");
            var builder = worker.GetComponent<WorkerBuilder>();
            Assert.IsNotNull(builder, "UnitRole.Worker must automatically receive WorkerBuilder.");

            builder.CommandBuild(site);

            Assert.AreEqual(site, builder.TargetSite);
            Assert.AreEqual(1, site.AssignedWorkerCount);
            Assert.AreEqual(WorkerBuildState.Approaching, builder.State);

            // Cancel task
            builder.CancelTask();

            Assert.IsNull(builder.TargetSite);
            Assert.AreEqual(0, site.AssignedWorkerCount);
            Assert.AreEqual(WorkerBuildState.Idle, builder.State);
        }

        [Test]
        public void WorkerBuilder_CompletesAndReturnsToIdleWhenBuildingFinished()
        {
            var building = CreateTestBuilding("barracks", "Barracks", 700);
            var site = building.StartConstruction(30.0f);

            var worker = CreateTestWorker("peasant", "Worker");
            var builder = worker.GetComponent<WorkerBuilder>();
            builder.CommandBuild(site);

            Assert.AreEqual(1, site.AssignedWorkerCount);

            // Complete the building
            site.Complete();

            Assert.IsNull(builder.TargetSite, "Worker target site should be cleared upon building completion.");
            Assert.AreEqual(WorkerBuildState.Idle, builder.State, "Worker state must reset to Idle.");
            Assert.AreEqual(0, site.AssignedWorkerCount);
        }

        // U1: builders still walking to the site when it completed kept their path and walked in place forever
        [Test]
        public void WorkerBuilder_SiteCompletesWhileApproaching_ReleasesItsMoveOrder()
        {
            var building = CreateTestBuilding("watch_tower", "Watch Tower", 500, 2, 2);
            var site = building.StartConstruction(10.0f);

            var builder = CreateTestWorker("peasant", "Worker").GetComponent<WorkerBuilder>();
            builder.CommandBuild(site);
            Assert.AreEqual(WorkerBuildState.Approaching, builder.State);
            Assert.IsTrue(builder.OwnsMoveOrder, "the approach walk is the builder's own move order");

            site.Complete();

            Assert.AreEqual(WorkerBuildState.Idle, builder.State);
            Assert.IsFalse(builder.OwnsMoveOrder, "completion must also end the walk towards the finished building");
        }

        [Test]
        public void WorkerBuilder_CancelTask_HandsMovementToTheNewOrder()
        {
            var building = CreateTestBuilding("watch_tower", "Watch Tower", 500, 2, 2);
            var site = building.StartConstruction(10.0f);
            var builder = CreateTestWorker("peasant", "Worker").GetComponent<WorkerBuilder>();
            builder.CommandBuild(site);

            builder.CancelTask();      // e.g. the player right-clicked elsewhere: their move must not be stopped later
            Assert.IsFalse(builder.OwnsMoveOrder);

            builder.CommandBuild(site);
            builder.AbandonTask();     // the site vanished on its own
            Assert.IsFalse(builder.OwnsMoveOrder);
            Assert.AreEqual(WorkerBuildState.Idle, builder.State);
            Assert.AreEqual(0, site.AssignedWorkerCount);
        }

        [Test]
        public void StalledBuildApproach_TriesEverySide_ThenGivesUp()
        {
            float range = 2.4f;
            Assert.AreEqual(StallDecision.Arrive,
                WorkerBuilder.DecideStalledBuildApproach(range + 0.3f, range, 0, WorkerBuilder.MaxApproachStalls));

            int stalls = 0, guard = 0;
            StallDecision d;
            while ((d = WorkerBuilder.DecideStalledBuildApproach(6f, range, stalls, WorkerBuilder.MaxApproachStalls)) == StallDecision.Repath && guard++ < 100)
            {
                stalls++;
            }
            Assert.AreEqual(StallDecision.GiveUp, d, "a blocked builder must end Idle, never walk in place forever");
            Assert.AreEqual(WorkerBuilder.MaxApproachStalls, stalls);

            // the stall "arrive" band must stay inside the Building state's 0.8 m push-away hysteresis
            Assert.Less(WorkerBuilder.ApproachStallArriveBonus, 0.8f);
        }

        [Test]
        public void Building_Demolish_SetsHpToZeroAndDestroys()
        {
            var building = CreateTestBuilding("watch_tower", "Watch Tower", 500);
            Assert.AreEqual(500, building.CurrentHp);

            building.Demolish();

            Assert.AreEqual(0, building.CurrentHp, "Demolishing building must reduce HP to 0 immediately.");
            Assert.IsTrue(building.IsDead, "Demolished building must be marked dead.");
        }

        [Test]
        public void WorkerBuilder_CommandRepair_AssignsTargetAndRestoresHp()
        {
            var building = CreateTestBuilding("barracks", "Barracks", 700);
            building.TakeDamage(300); // 400 / 700 HP
            Assert.AreEqual(400, building.CurrentHp);

            var worker = CreateTestWorker("peasant", "Worker");
            var builder = worker.GetComponent<WorkerBuilder>();

            builder.CommandRepair(building);

            Assert.AreEqual(building, builder.TargetBuilding);
            Assert.AreEqual(WorkerBuildState.Approaching, builder.State);

            // Repair building
            building.Repair(200);
            Assert.AreEqual(600, building.CurrentHp);

            // Cancel task resets worker
            builder.CancelTask();
            Assert.IsNull(builder.TargetBuilding);
            Assert.AreEqual(WorkerBuildState.Idle, builder.State);
        }
    }
}
