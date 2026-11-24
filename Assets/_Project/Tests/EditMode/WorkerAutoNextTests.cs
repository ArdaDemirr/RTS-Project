using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// AoE-style worker flow: a depleted node sends its worker on to the nearest same-type node close by
    /// (Gatherer.NextNodeRadius), and the builder of a farm starts farming it (4-worker cap respected).
    /// </summary>
    [TestFixture]
    public class WorkerAutoNextTests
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

        ResourceNode Node(ResourceType type, int amount, Vector3 pos, string def = "tree")
        {
            var go = new GameObject("Node_" + def);
            go.transform.position = pos;
            _objects.Add(go);
            var node = go.AddComponent<ResourceNode>();
            node.Initialize(def, type, amount, 1f);
            return node;
        }

        Gatherer Worker(Vector3 pos)
        {
            var go = new GameObject("Worker");
            go.transform.position = pos;
            _objects.Add(go);
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 40, damage: 3, speed: 3f);
            unit.SetOwner(PlayerSlot.P1);
            return go.GetComponent<Gatherer>() ?? go.AddComponent<Gatherer>();
        }

        static void Tick(Gatherer g) =>
            typeof(Gatherer).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(g, null);

        [Test]
        public void PickNextNode_NearestSameTypeWithinRadius_SkipsOthers()
        {
            var anchor = new Vector3(1000, 0, 1000);
            var far = Node(ResourceType.Wood, 50, anchor + new Vector3(Gatherer.NextNodeRadius + 2f, 0, 0));
            var near = Node(ResourceType.Wood, 50, anchor + new Vector3(3, 0, 0));
            var nearer = Node(ResourceType.Wood, 50, anchor + new Vector3(2, 0, 0));
            var gold = Node(ResourceType.Gold, 50, anchor + new Vector3(1, 0, 0), "gold_mine");
            var all = new List<ResourceNode> { far, near, nearer, gold };

            Assert.AreSame(nearer, Gatherer.PickNextNode(all, ResourceType.Wood, anchor, Gatherer.NextNodeRadius, null));
            Assert.AreSame(near, Gatherer.PickNextNode(all, ResourceType.Wood, anchor, Gatherer.NextNodeRadius, n => n != nearer),
                "ineligible nodes (fog / full) are skipped");
            Assert.IsNull(Gatherer.PickNextNode(all, ResourceType.Wood, anchor, Gatherer.NextNodeRadius, n => n == far),
                "a node beyond the radius is never picked");
        }

        [Test]
        public void PickNextNode_SkipsUnreachableCandidates()
        {
            var anchor = new Vector3(1000, 0, 1000);
            var boxed = Node(ResourceType.Wood, 50, anchor + new Vector3(1, 0, 0));
            var open = Node(ResourceType.Wood, 50, anchor + new Vector3(4, 0, 0));
            var all = new List<ResourceNode> { boxed, open };
            Assert.AreSame(open, Gatherer.PickNextNode(all, ResourceType.Wood, anchor, Gatherer.NextNodeRadius, null, n => n != boxed));
            Assert.IsNull(Gatherer.PickNextNode(all, ResourceType.Wood, anchor, Gatherer.NextNodeRadius, null, n => false));
        }

        [Test]
        public void DepletedTree_WorkerMovesOnToNearbyTree()
        {
            var basePos = new Vector3(1100, 0, 1100);
            var tree1 = Node(ResourceType.Wood, 10, basePos);
            var tree2 = Node(ResourceType.Wood, 100, basePos + new Vector3(5, 0, 0));
            var worker = Worker(basePos + new Vector3(0, 0, 2));
            worker.CommandGather(tree1);
            Assert.AreSame(tree1, worker.TargetNode);

            tree1.Harvest(10);   // depletes (EditMode: the object is destroyed immediately)
            Tick(worker);

            Assert.AreSame(tree2, worker.TargetNode, "AoE: carry on with the next tree");
            Assert.AreEqual(GatherState.MovingToNode, worker.State);
        }

        [Test]
        public void DepletedTree_NothingWithinRadius_WorkerGoesIdle()
        {
            var basePos = new Vector3(1200, 0, 1200);
            var tree1 = Node(ResourceType.Wood, 10, basePos);
            Node(ResourceType.Wood, 100, basePos + new Vector3(Gatherer.NextNodeRadius + 4f, 0, 0));
            Node(ResourceType.Gold, 100, basePos + new Vector3(2, 0, 0), "gold_mine");
            var worker = Worker(basePos + new Vector3(0, 0, 2));
            worker.CommandGather(tree1);

            tree1.Harvest(10);
            Tick(worker);

            Assert.IsNull(worker.TargetNode);
            Assert.AreEqual(GatherState.Idle, worker.State);
        }

        [Test]
        public void AfterDropoff_DepletedNode_ContinuesOnNearbyNode()
        {
            var pState = PlayerState.Get(PlayerSlot.P1);
            pState.ResetForTest(new ResourceBag(0, 0, 0));
            var basePos = new Vector3(1300, 0, 1300);
            var tree1 = Node(ResourceType.Wood, 10, basePos);
            var tree2 = Node(ResourceType.Wood, 100, basePos + new Vector3(4, 0, 3));
            var worker = Worker(basePos + new Vector3(0, 0, 2));
            worker.CommandGather(tree1);
            worker.SetCarriedResourcesForTest(ResourceType.Wood, 5);
            tree1.Harvest(10);

            worker.DepositResourcesForTest();

            Assert.AreEqual(0, worker.CarriedAmount);
            Assert.AreSame(tree2, worker.TargetNode);
            Assert.AreEqual(GatherState.MovingToNode, worker.State);
        }

        // ── Builder starts farming the farm it built ──────────────────────

        (Building farm, ResourceNode field, ConstructionSite site) NewFarmSite(Vector3 pos)
        {
            var go = new GameObject("FarmSite");
            go.transform.position = pos;
            _objects.Add(go);
            var b = go.AddComponent<Building>();
            b.SetOwner(PlayerSlot.P1);
            b.Initialize("farm", "Farm", 150, new Vector2Int(5, 4));
            b.StartConstruction();

            var fieldGo = new GameObject("FarmField");
            fieldGo.transform.SetParent(go.transform, false);
            fieldGo.AddComponent<BoxCollider>().size = new Vector3(5f, 0.6f, 4f);
            var field = fieldGo.AddComponent<ResourceNode>();
            field.Initialize("farm_field", ResourceType.Food, 250, 0.8f);

            var site = go.GetComponent<ConstructionSite>() ?? go.AddComponent<ConstructionSite>();
            return (b, field, site);
        }

        WorkerBuilder Builder(Gatherer g) => g.GetComponent<WorkerBuilder>() ?? g.gameObject.AddComponent<WorkerBuilder>();

        [Test]
        public void FarmBuilder_StartsFarmingTheFinishedFarm()
        {
            var (_, field, site) = NewFarmSite(new Vector3(1400, 0, 1400));
            var worker = Worker(new Vector3(1394, 0, 1400));
            var builder = Builder(worker);
            builder.CommandBuild(site);

            site.Complete();

            Assert.AreSame(field, worker.TargetNode);
            Assert.AreEqual(GatherState.MovingToNode, worker.State);
        }

        [Test]
        public void FarmBuilder_FullFarm_DoesNotExceedFourWorkers()
        {
            var (_, field, site) = NewFarmSite(new Vector3(1500, 0, 1500));
            var builderWorker = Worker(new Vector3(1494, 0, 1500));
            Builder(builderWorker).CommandBuild(site);
            site.Complete();   // builder takes slot 1 of 4
            for (int i = 0; i < 3; i++) Worker(new Vector3(1490 + i, 0, 1490)).CommandGather(field);
            Assert.AreEqual(4, field.ActiveWorkerCount);

            var late = Worker(new Vector3(1480, 0, 1480));
            late.CommandGather(field);

            Assert.AreEqual(4, field.ActiveWorkerCount, "farm stays capped at 4/4");
            Assert.IsNull(late.TargetNode);
        }
    }
}
