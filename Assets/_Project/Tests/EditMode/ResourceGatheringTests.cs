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

            state.AddPopCap(10); // +10 from House
            Assert.AreEqual(20, state.PopCap);

            // Cannot exceed max population (200)
            state.AddPopCap(250);
            Assert.AreEqual(200, state.PopCap);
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

        // --- U8: "gathering" worker standing still forever (no-progress watchdog) ---

        private static int TicksUntilStall(StallWatchdog w, System.Func<int, Vector3> positionAt, int maxTicks, float dt = 0.1f)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (w.Tick(positionAt(i), dt)) return i;
            }
            return -1;
        }

        [Test]
        public void StallWatchdog_StandingStill_FiresAfterWindow_ThenRearms()
        {
            var w = new StallWatchdog();
            Vector3 spot = new Vector3(10f, 0f, 4f);
            int first = TicksUntilStall(w, i => spot, 100);
            Assert.GreaterOrEqual(first, 0, "a motionless worker must be detected");
            Assert.LessOrEqual(first * 0.1f, StallWatchdog.DefaultWindow + 0.2f);

            // re-armed: fires again one window later (so the caller can escalate step by step)
            int second = TicksUntilStall(w, i => spot, 100);
            Assert.GreaterOrEqual(second, 0);
        }

        [Test]
        public void StallWatchdog_WalkingInPlaceJitter_Fires_RealWalkingNeverFires()
        {
            var jitter = new StallWatchdog();
            Assert.GreaterOrEqual(TicksUntilStall(jitter, i => new Vector3((i % 2) * 0.2f, 0f, 0f), 100), 0,
                "avoidance jitter against a blocked path is not progress");

            var walker = new StallWatchdog();
            Assert.AreEqual(-1, TicksUntilStall(walker, i => new Vector3(i * 0.35f, 0f, 0f), 300),
                "a worker that keeps walking (3.5 m/s) must never be flagged");

            var vertical = new StallWatchdog();
            Assert.GreaterOrEqual(TicksUntilStall(vertical, i => new Vector3(0f, i * 0.5f, 0f), 100), 0,
                "only ground (XZ) travel counts");
        }

        [Test]
        public void StalledApproach_ParkedOutOfReach_RetargetsInsteadOfStandingForever()
        {
            float reach = 2.4f + Gatherer.PartialPathReachBonus;
            int maxWaits = Gatherer.MaxNearWaitStalls;
            float margin = Gatherer.NearQueueMargin;
            // stalled but already within the extended reach: just start chopping
            Assert.AreEqual(StallDecision.Arrive, Gatherer.DecideStalledApproach(3.2f, reach, 0, maxWaits, margin));
            // parked far from the tree (U8: slot sampled out of reach, no path): retarget right away
            Assert.AreEqual(StallDecision.GiveUp, Gatherer.DecideStalledApproach(reach + margin + 1f, reach, 0, maxWaits, margin));
        }

        [Test]
        public void StalledApproach_QueuedNextToBusyNode_WaitsBoundedTimes_BeforeRetargeting()
        {
            float reach = 2.4f + Gatherer.PartialPathReachBonus;
            float queued = reach + 1.5f;   // behind the gatherers already chopping
            int waits = 0, guard = 0;
            StallDecision d;
            while ((d = Gatherer.DecideStalledApproach(queued, reach, waits, Gatherer.MaxNearWaitStalls, Gatherer.NearQueueMargin))
                   == StallDecision.Repath && guard++ < 100)
            {
                waits++;
            }
            Assert.AreEqual(Gatherer.MaxNearWaitStalls, waits, "waiting in the queue must not count as stuck at first");
            Assert.AreEqual(StallDecision.GiveUp, d, "but must still end (retarget) if the queue never moves");
        }

        // U8 regression: all woodcutters idled at the town center with 27 live trees within 15 m
        [Test]
        public void PickResumeNode_AfterGiveUp_FindsNearestReachableSameTypeNearLastWorkSpot()
        {
            Vector3 lastTree = new Vector3(20, 0, 0);
            Vector3 worker = new Vector3(0, 0, 0);   // at the town center after the drop-off
            var depleted = CreateTestNode("tree", ResourceType.Wood, 1, 1f, lastTree);
            depleted.Harvest(1);
            var blocked = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(14, 0, 0));
            var reachable = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(18, 0, 3));
            var farther = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(30, 0, 5));
            var gold = CreateTestNode("gold_mine", ResourceType.Gold, 100, 1f, new Vector3(10, 0, 0));
            var otherForest = CreateTestNode("tree", ResourceType.Wood, 100, 1f, new Vector3(-30, 0, 0));
            var nodes = new List<ResourceNode> { depleted, blocked, reachable, farther, gold, otherForest };

            var picked = Gatherer.PickResumeNode(nodes, ResourceType.Wood, lastTree, worker, Gatherer.ResumeSearchRadius, 8,
                n => n != blocked);
            Assert.AreSame(reachable, picked);

            Assert.IsNull(Gatherer.PickResumeNode(nodes, ResourceType.Wood, lastTree, worker, Gatherer.ResumeSearchRadius, 8,
                n => false), "nothing reachable -> only then Idle");

            var stone = CreateTestNode("rock", ResourceType.Stone, 100, 1f, new Vector3(22, 0, 0));
            Assert.AreSame(stone, Gatherer.PickResumeNode(new List<ResourceNode> { gold, stone }, ResourceType.Stone, lastTree,
                worker, Gatherer.ResumeSearchRadius, 8, n => true));
        }

        [Test]
        public void StalledDropoff_OrbitsBoundedTimes_ThenGivesUp()
        {
            float depositReach = 3.5f + 3.0f;
            Assert.AreEqual(StallDecision.Arrive, Gatherer.DecideStalledDropoff(5f, depositReach, 0, Gatherer.MaxDropoffStalls));

            int stalls = 0, guard = 0;
            StallDecision d;
            while ((d = Gatherer.DecideStalledDropoff(20f, depositReach, stalls, Gatherer.MaxDropoffStalls)) == StallDecision.Repath && guard++ < 100)
            {
                stalls++;
            }
            Assert.AreEqual(StallDecision.GiveUp, d, "an unreachable drop-off must end in Idle, not an endless 'busy' state");
            Assert.AreEqual(Gatherer.MaxDropoffStalls, stalls);
        }

        [Test]
        public void HarvestTimedOut_ZeroRateOrNoGain_EndsHarvesting()
        {
            Assert.IsTrue(Gatherer.HarvestTimedOut(0f, 0f, Gatherer.HarvestNoGainTimeout));
            Assert.IsFalse(Gatherer.HarvestTimedOut(1f, 5f, Gatherer.HarvestNoGainTimeout));
            Assert.IsTrue(Gatherer.HarvestTimedOut(1f, Gatherer.HarvestNoGainTimeout + 0.1f, Gatherer.HarvestNoGainTimeout));
            // a slow node (0.1/s -> one unit per 10 s) gets at least 3 units' worth of time
            Assert.IsFalse(Gatherer.HarvestTimedOut(0.1f, 20f, Gatherer.HarvestNoGainTimeout));
        }

        [Test]
        public void PickReachableNode_WorksForEveryResourceType()
        {
            foreach (ResourceType type in new[] { ResourceType.Wood, ResourceType.Food, ResourceType.Gold, ResourceType.Stone })
            {
                var origin = CreateTestNode("node", type, 100, 1f, new Vector3(0, 0, 0));
                var other = CreateTestNode("node", type, 100, 1f, new Vector3(3, 0, 0));
                var nodes = new List<ResourceNode> { origin, other };
                var picked = Gatherer.PickReachableNode(nodes, origin, Vector3.zero, 15f, 8, n => n != origin);
                Assert.AreSame(other, picked, $"retarget must work for {type}");
            }
        }

        [Test]
        public void DepletedNode_AfterDeposit_WorkerGoesIdle_NeverAutoReassignsToAnotherNode()
        {
            var player = PlayerState.Get(PlayerSlot.P1);
            if (player != null) player.ResetForTest(new ResourceBag(0, 0, 0, 0), 1, 10);

            var gold1 = CreateTestNode("gold_mine", ResourceType.Gold, 10, 1f, new Vector3(10, 0, 0));
            var gold2 = CreateTestNode("gold_mine", ResourceType.Gold, 500, 1f, new Vector3(40, 0, 0));

            var workerGo = CreateTestWorker(Vector3.zero);
            var gatherer = workerGo.GetComponent<Gatherer>();

            gatherer.CommandGather(gold1);
            gatherer.SetCarriedResourcesForTest(ResourceType.Gold, 10);
            gold1.Harvest(10); // deplete gold1 (EditMode destroys depleted node immediately)
            Assert.IsTrue(gold1 == null || gold1.IsDepleted);

            // Deposit final load: must NOT auto-reassign to gold2 (even though gold2 exists)
            gatherer.DepositResourcesForTest();

            Assert.AreEqual(GatherState.Idle, gatherer.State, "Worker must go Idle after depositing from depleted node (8.8)");
            Assert.IsNull(gatherer.TargetNode, "Worker must not auto-reassign to another gold mine (8.8)");
            Assert.AreNotSame(gold2, gatherer.TargetNode);
        }

        [Test]
        public void DepletedNode_WithZeroCarried_HandleNodeLost_GoesIdleWithoutAutoReassign()
        {
            var gold1 = CreateTestNode("gold_mine", ResourceType.Gold, 10, 1f, new Vector3(10, 0, 0));
            var gold2 = CreateTestNode("gold_mine", ResourceType.Gold, 500, 1f, new Vector3(25, 0, 0));

            var workerGo = CreateTestWorker(Vector3.zero);
            var gatherer = workerGo.GetComponent<Gatherer>();

            gatherer.CommandGather(gold1);
            gold1.Harvest(10);
            Assert.IsTrue(gold1 == null || gold1.IsDepleted);

            var method = typeof(Gatherer).GetMethod("HandleNodeLost",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            method.Invoke(gatherer, null);

            Assert.AreEqual(GatherState.Idle, gatherer.State, "Worker must go Idle when target node depletes (8.8)");
            Assert.IsNull(gatherer.TargetNode, "Worker must never auto-walk to another node (8.8)");
            Assert.AreNotSame(gold2, gatherer.TargetNode);
        }

        [Test]
        public void FarmField_GetHarvestSlotPosition_DistributesWorkersAcrossDistinctSpots()
        {
            var farmGo = new GameObject("Farm_8_7");
            farmGo.transform.position = new Vector3(0, 0, 0);
            var b = farmGo.AddComponent<Building>();
            b.SetOwner(PlayerSlot.P1);
            b.Initialize("farm", "Farm", 400, new Vector2Int(4, 4));
            b.SetConstructionProgress(1f);
            _spawnedObjects.Add(farmGo);

            var fieldGo = new GameObject("FarmField");
            fieldGo.transform.SetParent(farmGo.transform, false);
            var box = fieldGo.AddComponent<BoxCollider>();
            box.size = new Vector3(5f, 0.5f, 5f);
            var node = fieldGo.AddComponent<ResourceNode>();
            node.Initialize("farm_field", ResourceType.Food, 500, 1f);

            var slots = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                var wGo = new GameObject("Farmer_" + i);
                var g = wGo.AddComponent<Gatherer>();
                g.SetOwner(PlayerSlot.P1);
                _spawnedObjects.Add(wGo);
                slots.Add(node.GetHarvestSlotPosition(g));
            }

            for (int i = 0; i < slots.Count; i++)
                for (int j = i + 1; j < slots.Count; j++)
                    Assert.Greater((slots[i] - slots[j]).magnitude, 1.5f, $"farm slots {i} and {j} must be well-separated (8.7)");
        }
    }
}
