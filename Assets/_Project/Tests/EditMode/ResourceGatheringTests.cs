using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class ResourceGatheringTests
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

        private ResourceNode CreateTestNode(string defId, ResourceType type, int amount, float rate, Vector3 pos)
        {
            var go = new GameObject($"TestNode_{defId}");
            go.transform.position = pos;
            var node = go.AddComponent<ResourceNode>();
            node.Initialize(defId, type, amount, rate, infinite: false);
            _spawnedObjects.Add(go);
            return node;
        }

        private DropoffPoint CreateTestDropoff(string buildingId, Vector3 pos, PlayerSlot owner = PlayerSlot.P1)
        {
            var go = new GameObject($"TestDropoff_{buildingId}");
            go.transform.position = pos;
            var building = go.AddComponent<Building>();
            building.Initialize(buildingId, buildingId, 1500, new Vector2Int(6, 6));
            building.SetConstructionProgress(1.0f); // fully constructed
            var dropoff = go.GetComponent<DropoffPoint>() ?? go.AddComponent<DropoffPoint>();
            dropoff.Configure(owner, wood: true, food: true, gold: true);
            _spawnedObjects.Add(go);
            return dropoff;
        }

        private Unit CreateTestWorker(Vector3 pos)
        {
            var go = new GameObject("TestWorker");
            go.transform.position = pos;
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 40, damage: 3, speed: 3.0f);
            _spawnedObjects.Add(go);
            return unit;
        }

        [Test]
        public void ResourceNode_InitializesAndHarvestsCorrectly()
        {
            var node = CreateTestNode("tree", ResourceType.Wood, 100, 1.0f, Vector3.zero);

            Assert.AreEqual(100, node.CurrentAmount);
            Assert.AreEqual(ResourceType.Wood, node.ResourceType);
            Assert.IsFalse(node.IsDepleted);

            int gathered = node.Harvest(15);
            Assert.AreEqual(15, gathered);
            Assert.AreEqual(85, node.CurrentAmount);
        }

        [Test]
        public void ResourceNode_DepletesWhenExhausted()
        {
            var node = CreateTestNode("berry_bush", ResourceType.Food, 20, 1.1f, Vector3.zero);

            int gathered = node.Harvest(25);
            Assert.AreEqual(20, gathered, "Should only harvest what was remaining.");
            Assert.AreEqual(0, node.CurrentAmount);
            Assert.IsTrue(node.IsDepleted, "Node should be marked depleted.");
        }

        [Test]
        public void PlayerState_ResourceTransactionsWork()
        {
            var go = new GameObject("TestPlayerState");
            var state = go.AddComponent<PlayerState>();
            _spawnedObjects.Add(go);

            state.ResetForTest(new ResourceBag(200, 200, 100));

            Assert.IsTrue(state.CanAfford(new ResourceBag(100, 50, 20)));
            Assert.IsFalse(state.CanAfford(new ResourceBag(300, 10, 0)));

            bool spent = state.TrySpendResources(new ResourceBag(50, 100, 25));
            Assert.IsTrue(spent);
            Assert.AreEqual(150, state.Resources.Wood);
            Assert.AreEqual(100, state.Resources.Food);
            Assert.AreEqual(75, state.Resources.Gold);

            state.AddResource(ResourceType.Wood, 15);
            Assert.AreEqual(165, state.Resources.Wood);
        }

        [Test]
        public void PlayerState_PopulationAndCapClamp()
        {
            var go = new GameObject("TestPlayerState");
            var state = go.AddComponent<PlayerState>();
            _spawnedObjects.Add(go);

            state.ResetForTest(new ResourceBag(200, 200, 100), initialPop: 0, initialCap: 10);

            state.AddPopulation(4);
            Assert.AreEqual(4, state.Population);

            state.AddPopCap(5); // +5 from House
            Assert.AreEqual(15, state.PopCap);

            // Cannot exceed max population (50)
            state.AddPopCap(100);
            Assert.AreEqual(50, state.PopCap);
        }

        [Test]
        public void DropoffLocator_FindsClosestMatchingDropoff()
        {
            var tcNear = CreateTestDropoff("town_center", new Vector3(5, 0, 0), PlayerSlot.P1);
            var tcFar = CreateTestDropoff("town_center", new Vector3(50, 0, 0), PlayerSlot.P1);

            var workerPos = new Vector3(2, 0, 0);
            var closest = DropoffLocator.FindClosest(workerPos, ResourceType.Wood, PlayerSlot.P1);

            Assert.IsNotNull(closest);
            Assert.AreEqual(tcNear, closest);
        }

        [Test]
        public void ResourceNode_FindClosest_FindsSameTypeNearby()
        {
            var tree1 = CreateTestNode("tree", ResourceType.Wood, 100, 1.0f, new Vector3(10, 0, 0));
            var tree2 = CreateTestNode("tree", ResourceType.Wood, 100, 1.0f, new Vector3(20, 0, 0));
            var gold1 = CreateTestNode("gold_mine", ResourceType.Gold, 800, 0.7f, new Vector3(5, 0, 0));

            var origin = Vector3.zero;

            // Nearest Wood should be tree1 (at 10m), not gold1 (at 5m)
            var closestTree = ResourceNode.FindClosest(origin, ResourceType.Wood);
            Assert.AreEqual(tree1, closestTree);

            // Nearest Gold should be gold1
            var closestGold = ResourceNode.FindClosest(origin, ResourceType.Gold);
            Assert.AreEqual(gold1, closestGold);
        }

        [Test]
        public void Gatherer_CarriedResources_LimitsToCapacity()
        {
            var worker = CreateTestWorker(Vector3.zero);
            var gatherer = worker.GetComponent<Gatherer>();
            Assert.IsNotNull(gatherer, "Worker must have Gatherer component attached.");

            gatherer.SetCarriedResourcesForTest(ResourceType.Food, 100);
            Assert.AreEqual(gatherer.MaxCarryCapacity, gatherer.CarriedAmount, "Carried amount should be clamped to max capacity.");
            Assert.IsTrue(gatherer.IsCarrying);
        }

        [Test]
        public void AnimalCarcass_ConvertsToHarvestableNode_WithHorizontalCollider()
        {
            var go = new GameObject("TestDeer");
            _spawnedObjects.Add(go);
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.925f, 0);
            col.direction = 1; // Y-axis vertical initially
            col.radius = 0.5f;
            col.height = 1.85f;

            var unit = go.AddComponent<Unit>();
            unit.Initialize("deer", "Deer", UnitRole.Animal, hp: 50, damage: 0, speed: 4f, PlayerSlot.None);

            var animalAi = go.AddComponent<AnimalAI>();
            animalAi.InitializeForTest();

            // Kill animal
            unit.TakeDamage(100);
            Assert.IsTrue(unit.IsDead, "unit.IsDead should be true");
            Assert.IsTrue(animalAi.IsCarcass, "animalAi.IsCarcass should be true");

            var node = go.GetComponent<ResourceNode>();
            Assert.IsNotNull(node, "Animal carcass must have ResourceNode component attached.");
            Assert.AreEqual(ResourceType.Food, node.ResourceType);
            Assert.AreEqual("food_carcass", node.NodeDefId);
            Assert.IsFalse(node.IsDepleted);

            // Verify collider adjusted horizontally
            Assert.IsTrue(col.enabled, "Collider must remain enabled.");
            Assert.AreEqual(2, col.direction, "Capsule direction should be horizontal (Z-axis).");
            Assert.AreEqual(0.35f, col.center.y, 0.01f, "Capsule center should be lowered to ground level.");

            // Verify NavMeshObstacle is disabled/not carving
            var obs = go.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obs != null)
            {
                Assert.IsFalse(obs.carving, "NavMeshObstacle carving must be false on carcass.");
                Assert.IsFalse(obs.enabled, "NavMeshObstacle must be disabled on carcass.");
            }

            // Worker can command gather the carcass
            var worker = CreateTestWorker(new Vector3(5, 0, 0));
            var gatherer = worker.GetComponent<Gatherer>();
            gatherer.CommandGather(node);

            Assert.AreEqual(node, gatherer.TargetNode);
            Assert.AreEqual(GatherState.MovingToNode, gatherer.State);
        }

        [Test]
        public void Gatherer_CommandDeliver_MovesToDropoffAndDeposits()
        {
            var pState = PlayerState.Get(PlayerSlot.P1);
            pState.ResetForTest(new ResourceBag(200, 200, 100));
            int initialGold = pState.Resources.Gold;

            var dropoff = CreateTestDropoff("town_center", new Vector3(10, 0, 0), PlayerSlot.P1);
            var worker = CreateTestWorker(Vector3.zero);
            var gatherer = worker.GetComponent<Gatherer>();

            gatherer.SetCarriedResourcesForTest(ResourceType.Gold, 5);
            Assert.AreEqual(5, gatherer.CarriedAmount);
            Assert.AreEqual(ResourceType.Gold, gatherer.CarriedType);

            gatherer.CommandDeliver(dropoff);
            Assert.AreEqual(GatherState.MovingToDropoff, gatherer.State);

            gatherer.DepositResourcesForTest();
            Assert.AreEqual(0, gatherer.CarriedAmount);
            Assert.AreEqual(initialGold + 5, pState.Resources.Gold, "Player gold stockpile should increase by deposited amount.");
        }

        [Test]
        public void CommandExecutor_DepositCommand_OrdersWorkerToDeliver()
        {
            var dropoff = CreateTestDropoff("town_center", new Vector3(10, 0, 0), PlayerSlot.P1);
            var worker = CreateTestWorker(Vector3.zero);
            var gatherer = worker.GetComponent<Gatherer>();
            gatherer.SetCarriedResourcesForTest(ResourceType.Gold, 8);

            var cmd = new DepositCommand
            {
                Issuer = PlayerSlot.P1,
                Workers = new[] { EntityRegistry.IdOf(worker) },
                Building = EntityRegistry.IdOf(dropoff.Building)
            };

            var res = CommandExecutor.Execute(cmd);
            Assert.IsTrue(res.Ok, res.Message);
            Assert.AreEqual(GatherState.MovingToDropoff, gatherer.State);
        }

        [Test]
        public void DropoffPoint_AcceptsOnlyConfiguredResources()
        {
            var go = new GameObject("TestMiningCamp");
            go.transform.position = new Vector3(5, 0, 0);
            var building = go.AddComponent<Building>();
            building.Initialize("minecamp", "Maden Kampı", 1500, new Vector2Int(4, 4));
            building.SetConstructionProgress(1.0f);
            var miningCamp = go.GetComponent<DropoffPoint>();
            _spawnedObjects.Add(go);

            Assert.IsNotNull(miningCamp);
            Assert.IsTrue(miningCamp.Accepts(ResourceType.Gold));
            Assert.IsFalse(miningCamp.Accepts(ResourceType.Wood));
            Assert.IsFalse(miningCamp.Accepts(ResourceType.Food));
        }

        // Interior forest trees: the path to them is partial (carved by the neighbouring trees).
        [Test]
        public void PartialPath_EndWithinExtendedReach_GathersOnceSettled()
        {
            float reach = 2.4f + Gatherer.PartialPathReachBonus;
            Assert.AreEqual(Gatherer.PartialPathDecision.Gather, Gatherer.DecidePartialPath(3.0f, 3.0f, true, reach));
            Assert.AreEqual(Gatherer.PartialPathDecision.KeepMoving, Gatherer.DecidePartialPath(3.0f, 20f, false, reach));
            Assert.AreEqual(Gatherer.PartialPathDecision.KeepMoving, Gatherer.DecidePartialPath(3.0f, 20f, true, reach));
        }

        [Test]
        public void PartialPath_EndBeyondReach_Retargets()
        {
            float reach = 2.4f + Gatherer.PartialPathReachBonus;
            Assert.AreEqual(Gatherer.PartialPathDecision.Retarget, Gatherer.DecidePartialPath(5.14f, 5.14f, true, reach));
            Assert.AreEqual(Gatherer.PartialPathDecision.Retarget, Gatherer.DecidePartialPath(float.MaxValue, 40f, false, reach));
        }

        [Test]
        public void FarPartialPath_RepathsBoundedTimes_ThenTreatsNodeAsUnreachable()
        {
            int max = Gatherer.MaxFarRepathsPerTrip;
            Assert.AreEqual(Gatherer.PartialPathDecision.KeepMoving, Gatherer.DecideFarPartialPath(false, 0, max));
            Assert.AreEqual(Gatherer.PartialPathDecision.KeepMoving, Gatherer.DecideFarPartialPath(false, max, max));

            // simulate a worker that reaches the end of a cut-off path every time: it must stop re-pathing
            int repaths = 0;
            Gatherer.PartialPathDecision d;
            int guard = 0;
            while ((d = Gatherer.DecideFarPartialPath(true, repaths, max)) == Gatherer.PartialPathDecision.Repath && guard++ < 100)
            {
                repaths++;
            }
            Assert.AreEqual(Gatherer.PartialPathDecision.Retarget, d);
            Assert.AreEqual(max, repaths);
        }

        [Test]
        public void PickReachableNode_PrefersOriginWhenReachable()
        {
            var origin = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(0, 0, 0));
            var near = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(2, 0, 0));
            var nodes = new List<ResourceNode> { origin, near };

            var picked = Gatherer.PickReachableNode(nodes, origin, new Vector3(5, 0, 0), 15f, 8, n => true);
            Assert.AreSame(origin, picked);
        }

        [Test]
        public void PickReachableNode_PicksNearestReachableSameTypeInForest()
        {
            var origin = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(0, 0, 0));
            var interior = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(3, 0, 0));    // nearest, blocked
            var edge = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(-3, 0, 0));       // reachable
            var edgeFar = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(-6, 0, 0));    // reachable, farther
            var gold = CreateTestNode("gold_mine", ResourceType.Gold, 100, 1f, new Vector3(1, 0, 0));   // wrong type
            var otherForest = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(40, 0, 0)); // outside radius
            var nodes = new List<ResourceNode> { origin, interior, edge, edgeFar, gold, otherForest };
            var blocked = new HashSet<ResourceNode> { origin, interior };

            var picked = Gatherer.PickReachableNode(nodes, origin, new Vector3(2, 0, 0), 15f, 8, n => !blocked.Contains(n));
            Assert.AreSame(edge, picked);
        }

        [Test]
        public void PickReachableNode_NothingReachableOrCheckBudgetUsed_ReturnsNull()
        {
            var origin = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(0, 0, 0));
            var a = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(2, 0, 0));
            var b = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(4, 0, 0));
            var nodes = new List<ResourceNode> { origin, a, b };

            Assert.IsNull(Gatherer.PickReachableNode(nodes, origin, Vector3.zero, 15f, 8, n => false));

            int checks = 0;
            Assert.IsNull(Gatherer.PickReachableNode(nodes, origin, Vector3.zero, 15f, 2, n => { checks++; return n == b; }));
            Assert.AreEqual(2, checks);
        }
    }
}
