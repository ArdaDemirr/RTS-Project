using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Stable + Farm are buildable in the main scene (catalog entry, networked prefab) and the farm is an AoE farm:
    /// an infinite food field that only its owner's workers use, and only once it is built.
    /// </summary>
    [TestFixture]
    public class StableFarmTests
    {
        const string MainScene = "Assets/_Project/Scenes/map_childroom.unity";
        const string StablePrefab = "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/stable_red.prefab";
        const string FarmPrefab = "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/farm_red.prefab";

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

        // ── Scene catalog + prefabs ───────────────────────────────────────

        [TestCase("stable", StablePrefab)]
        [TestCase("farm", FarmPrefab)]
        public void MainSceneCatalog_HasEntryWithPrefab(string id, string prefabPath)
        {
            // read-only look at the saved scene, so the test does not have to open (and replace) the editor's scene
            string scene = File.ReadAllText(MainScene);
            string guid = AssetDatabase.AssetPathToGUID(prefabPath);
            Assert.IsNotEmpty(guid, $"{prefabPath} missing");
            int at = scene.IndexOf($"- buildingId: {id}\n", System.StringComparison.Ordinal);
            if (at < 0) at = scene.IndexOf($"- buildingId: {id}\r\n", System.StringComparison.Ordinal);
            Assert.GreaterOrEqual(at, 0, $"map_childroom catalog has no '{id}' entry");
            int prefabLine = scene.IndexOf("prefab:", at, System.StringComparison.Ordinal);
            string line = scene.Substring(prefabLine, scene.IndexOf('\n', prefabLine) - prefabLine);
            StringAssert.Contains(guid, line, $"'{id}' entry must point at {prefabPath}");
        }

        [TestCase(StablePrefab, "stable")]
        [TestCase(FarmPrefab, "farm")]
        public void Prefab_IsNetworkedBuilding(string path, string canonicalId)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            var building = prefab.GetComponent<Building>();
            Assert.IsNotNull(building, "Building component");
            Assert.AreEqual(canonicalId, building.CanonicalBuildingId);
            Assert.IsTrue(HasComponentNamed(prefab, "NetworkObject"), "NetworkObject (Fusion spawn)");
            Assert.IsTrue(HasComponentNamed(prefab, "BuildingNetSync"), "BuildingNetSync like the other buildings");
            CollectionAssert.Contains(AssetDatabase.GetLabels(prefab), "FusionPrefab", "registered in Fusion's prefab table");
            Assert.IsNotNull(prefab.GetComponent<BoxCollider>(), "collider for placement/selection");
        }

        [Test]
        public void FarmPrefab_HasFiniteAoE2FoodField()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FarmPrefab);
            var node = prefab.GetComponentInChildren<ResourceNode>(true);
            Assert.IsNotNull(node, "farm needs a ResourceNode child");
            Assert.AreNotSame(prefab, node.gameObject, "field sits on a child so the building keeps its layer");
            Assert.AreEqual("farm_field", node.NodeDefId);
            Assert.AreEqual(ResourceType.Food, node.ResourceType);
            Assert.IsFalse(node.IsInfinite, "AoE2 farms must be finite (7.33)");
            Assert.Greater(node.MaxAmount, 0, "AoE2 farms must have positive finite food amount");
            Assert.IsNotNull(node.GetComponent<Collider>(), "gatherers measure distance to the field collider");
        }

        [Test]
        public void Stable_TrainsCavalryFromUnitsJson()
        {
            var go = new GameObject("TestStable");
            _objects.Add(go);
            var b = go.AddComponent<Building>();
            b.Initialize("stable", "Ahır", 650, new Vector2Int(6, 4));
            var queue = go.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue, "stable gets a production queue");
            foreach (var u in GameDatabase.Units)
                if (u.trained_at == "stable") CollectionAssert.Contains(queue.TrainableUnits, u.id);
            CollectionAssert.Contains(queue.TrainableUnits, "cavalry");
        }

        // ── Farm food ─────────────────────────────────────────────────────

        ResourceNode CreateFarm(PlayerSlot owner, Vector3 pos, bool built)
        {
            var go = new GameObject("TestFarm");
            go.transform.position = pos;
            _objects.Add(go);
            var b = go.AddComponent<Building>();
            b.SetOwner(owner);
            b.Initialize("farm", "Çiftlik", 150, new Vector2Int(5, 4));
            if (built) b.SetConstructionProgress(1f); else b.StartConstruction();

            var field = new GameObject("FarmField");
            field.transform.SetParent(go.transform, false);
            field.AddComponent<BoxCollider>().size = new Vector3(5f, 0.6f, 4f);
            var node = field.AddComponent<ResourceNode>();
            node.Initialize("farm_field", ResourceType.Food, 250, 0.8f, infinite: false);
            return node;
        }

        Gatherer CreateWorker(Vector3 pos)
        {
            var go = new GameObject("TestWorker");
            go.transform.position = pos;
            _objects.Add(go);
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 40, damage: 3, speed: 3.0f);
            return go.GetComponent<Gatherer>() ?? go.AddComponent<Gatherer>();
        }

        [Test]
        public void Farm_DepletesAfterFiniteFood_AndDestroysFarmBuilding()
        {
            var node = CreateFarm(PlayerSlot.P1, new Vector3(300, 0, 300), built: true);
            var farmGo = node.Farm.gameObject;
            int total = 0;
            for (int i = 0; i < 30; i++)
            {
                if (node == null || node.IsDepleted) break;
                total += node.Harvest(10);
            }
            Assert.AreEqual(250, total, "AoE2 farm must yield exactly its finite food total");
            Assert.IsTrue(farmGo == null, "Depleted farm building must be destroyed (7.33)");
        }

        [Test]
        public void FarmConstruction_UsesDedicatedFarmStages()
        {
            for (int i = 0; i < 5; i++)
            {
                Assert.IsNotNull(RuntimeAssetCatalog.FarmStagePrefab(i), $"RuntimeAssetCatalog.farmStagePrefabs[{i}] must be populated (7.28)");
            }

            var go = new GameObject("TestFarmConstruction");
            _objects.Add(go);
            var b = go.AddComponent<Building>();
            b.SetOwner(PlayerSlot.P1);
            b.Initialize("farm", "Çiftlik", 150, new Vector2Int(5, 4));
            var site = go.AddComponent<ConstructionSite>();
            site.Initialize(b, 15f);

            Assert.IsTrue(site.IsFarm);
            Assert.IsNotNull(go.transform.Find("FarmStageVisual_1"), "0% progress should show FarmStageVisual_1");

            site.ApplyNetworkProgress(0.65f);
            Assert.IsNotNull(go.transform.Find("FarmStageVisual_4"), "65% progress should advance to FarmStageVisual_4 (wheat stage 1)");

            site.Complete();
            Assert.IsNull(go.transform.Find("FarmStageVisual_4"), "Completed farm must clear temporary construction stage visual");
        }

        [Test]
        public void Farm_EnforcesMax4WorkersCap()
        {
            var node = CreateFarm(PlayerSlot.P1, new Vector3(310, 0, 310), built: true);
            Assert.AreEqual(4, node.MaxWorkers);

            var workers = new List<Gatherer>();
            for (int i = 0; i < 6; i++)
            {
                var w = CreateWorker(new Vector3(305 + i, 0, 305));
                w.GetComponent<Unit>().SetOwner(PlayerSlot.P1);
                workers.Add(w);
                w.CommandGather(node);
            }

            Assert.AreEqual(4, node.ActiveWorkerCount, "Farm must cap active workers at 4/4");
            Assert.AreSame(node, workers[3].TargetNode);
            Assert.IsNull(workers[4].TargetNode, "5th worker must not crowd into a full 4/4 farm");
            Assert.IsNull(workers[5].TargetNode, "6th worker must not crowd into a full 4/4 farm");
        }

        [Test]
        public void Farm_OnlyOwnerUsesIt_OnlyWhenBuilt()
        {
            var built = CreateFarm(PlayerSlot.P1, new Vector3(300, 0, 300), built: true);
            Assert.IsTrue(built.IsFarmField);
            Assert.IsTrue(built.IsUsableBy(PlayerSlot.P1));
            Assert.IsFalse(built.IsUsableBy(PlayerSlot.P2), "enemy workers cannot farm my field");

            var site = CreateFarm(PlayerSlot.P1, new Vector3(320, 0, 300), built: false);
            Assert.IsFalse(site.IsUsableBy(PlayerSlot.P1), "no food from a farm that is still being built");
        }

        [Test]
        public void FindClosest_SkipsFarmsOfOthersAndUnbuiltFarms()
        {
            var pos = new Vector3(400, 0, 400);
            var mine = CreateFarm(PlayerSlot.P1, pos + new Vector3(30, 0, 0), built: true);
            CreateFarm(PlayerSlot.P2, pos + new Vector3(2, 0, 0), built: true);
            CreateFarm(PlayerSlot.P1, pos + new Vector3(4, 0, 0), built: false);

            var forP1 = ResourceNode.FindClosest(pos, ResourceType.Food, null, PlayerSlot.P1);
            Assert.IsTrue(forP1 == mine || (forP1 != null && !forP1.IsFarmField), "P1 may only be sent to its own finished farm");
            var anyone = ResourceNode.FindClosest(pos, ResourceType.Food);
            Assert.IsTrue(anyone == null || !anyone.IsFarmField, "without an owner no farm is picked");
        }

        [Test]
        public void Worker_GathersOwnBuiltFarm_IgnoresUnbuiltOrEnemyFarm()
        {
            var worker = CreateWorker(new Vector3(500, 0, 500));
            var enemy = CreateFarm(PlayerSlot.P2, new Vector3(505, 0, 500), built: true);
            worker.CommandGather(enemy);
            Assert.AreEqual(GatherState.Idle, worker.State, "enemy farm is not ours");

            var unbuilt = CreateFarm(PlayerSlot.P1, new Vector3(505, 0, 510), built: false);
            worker.CommandGather(unbuilt);
            Assert.AreEqual(GatherState.Idle, worker.State, "farm still under construction");

            var own = CreateFarm(PlayerSlot.P1, new Vector3(495, 0, 500), built: true);
            worker.CommandGather(own);
            Assert.AreEqual(GatherState.MovingToNode, worker.State);
        }

        [Test]
        public void FarmField_SharesTheBuildingsEntityId()
        {
            var node = CreateFarm(PlayerSlot.P1, new Vector3(600, 0, 600), built: true);
            var building = node.GetComponentInParent<Building>();
            var id = EntityRegistry.IdOf(node);
            Assert.AreEqual(EntityRegistry.IdOf(building), id, "a GatherCommand names the farm by its networked building id");
            Assert.AreSame(node, EntityRegistry.Resolve<ResourceNode>(id));
            Assert.AreSame(building, EntityRegistry.Resolve<Building>(id));
        }

        [Test]
        public void GatherCommand_OnOwnFarm_StartsFarming()
        {
            var node = CreateFarm(PlayerSlot.P1, new Vector3(700, 0, 700), built: true);
            var worker = CreateWorker(new Vector3(705, 0, 700));
            var unit = worker.GetComponent<Unit>();
            var res = CommandExecutor.Execute(new GatherCommand
            {
                Issuer = unit.Owner,
                Workers = new[] { EntityRegistry.IdOf(unit) },
                Node = EntityRegistry.IdOf(node)
            });
            Assert.IsTrue(res.Ok, res.Message);
            Assert.AreEqual(GatherState.MovingToNode, worker.State);
        }

        static bool HasComponentNamed(GameObject go, string typeName)
        {
            foreach (var c in go.GetComponents<Component>())
                if (c != null && c.GetType().Name == typeName) return true;
            return false;
        }
    }
}
