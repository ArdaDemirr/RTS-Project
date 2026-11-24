using System.Collections.Generic;
using System.Linq;
using Emberfront.AI.Execution;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>GATHER_RESOURCE, ASSIST_BUILD, DEFEND_BASE, SCOUT (Laya worker/army heads): the game resolves the targets.</summary>
    public class AiLayaHeadActionsTests
    {
        class RecordingTransport : ICommandTransport
        {
            public readonly List<GameCommand> Sent = new List<GameCommand>();
            public void Send(GameCommand cmd) => Sent.Add(cmd);
        }

        AiTestWorld _world;
        RecordingTransport _transport;
        ICommandTransport _prevTransport;
        PlayerSlot _prevLocal;
        bool _prevAuthority;
        readonly List<GameObject> _extra = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _prevTransport = GameServices.Commands;
            _prevLocal = GameAuthority.LocalSlot;
            _prevAuthority = GameAuthority.IsAuthority;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            GameAuthority.IsAuthority = true;
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
            ZoneMap.SetBoundsOverride(Vector2.zero, new Vector2(90f, 90f));   // 30 m zones; no VisibilityService = everything seen
            _transport = new RecordingTransport();
            GameServices.Commands = _transport;
            _world = new AiTestWorld();
            _world.SetUp(new ResourceBag(1000, 1000, 1000), pop: 0, cap: 50);
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Commands = _prevTransport;
            GameAuthority.LocalSlot = _prevLocal;
            GameAuthority.IsAuthority = _prevAuthority;
            CommandBus.ResetForTests();
            ZoneMap.ClearOverride();
            foreach (var go in _extra) if (go != null) Object.DestroyImmediate(go);
            _extra.Clear();
            _world.TearDown();
        }

        static AiAction Act(string type, string resource = null, int? count = null) =>
            new AiAction { action_type = type, resource_type = resource, count = count, reason = "x" };

        static Unit At(Unit u, float x, float z) { u.transform.position = new Vector3(x, 0f, z); return u; }
        static Building At(Building b, float x, float z) { b.transform.position = new Vector3(x, 0f, z); return b; }

        static ActionCheck Check(ActionPlan plan) => AiPlanValidator.Validate(plan, PlayerSlot.P1).Actions.Single();

        ResourceNode Node(ResourceType type, float x, float z, int amount = 100, string def = "tree")
        {
            var go = new GameObject("AiLayaTest_node_" + type);
            _extra.Add(go);
            go.transform.position = new Vector3(x, 0f, z);
            var n = go.AddComponent<ResourceNode>();
            n.Initialize(def, type, amount, 1f);
            return n;
        }

        Unit FastUnit(string id, UnitRole role, float speed)
        {
            var go = new GameObject("AiLayaTest_" + id);
            _extra.Add(go);
            var u = go.AddComponent<Unit>();
            u.Initialize(id, id, role, 50, 5, speed, PlayerSlot.P1);
            return u;
        }

        VisibilityService Fog()
        {
            var go = new GameObject("AiLayaTest_fog");
            _extra.Add(go);
            var v = go.AddComponent<VisibilityService>();
            v.InitializeForTest(Vector2.zero, new Vector2(90f, 90f), 2f);
            return v;
        }

        // schema / json

        [Test]
        public void NewActionTypes_AreKnown_AndResourceTypeParses()
        {
            foreach (var t in new[] { "GATHER_RESOURCE", "ASSIST_BUILD", "DEFEND_BASE", "SCOUT" })
                Assert.IsTrue(AiActionTypes.IsKnown(t), t);

            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[{\"action_type\":\"GATHER_RESOURCE\",\"resource_type\":\"wood\",\"count\":3,\"reason\":\"r\"}]}";
            var r = PlanSchemaCheck.CheckJson(json);
            Assert.IsTrue(r.Ok, string.Join("; ", r.Issues));
            Assert.AreEqual("wood", r.Plan.actions[0].resource_type);
            Assert.AreEqual(3, r.Plan.actions[0].count);
        }

        [Test]
        public void BadResourceType_IsSchemaInvalid()
        {
            var r = PlanSchemaCheck.Check(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "mana")));
            Assert.AreEqual(ErrorCodes.SchemaInvalid, r.FirstFor(0).Value.Code);
            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[{\"action_type\":\"GATHER_RESOURCE\",\"resource_type\":5,\"reason\":\"r\"}]}";
            Assert.IsFalse(PlanSchemaCheck.CheckJson(json).Ok);
        }

        // GATHER_RESOURCE

        [Test]
        public void Gather_SendsEachIdleWorkerToNearestNodeOfType()
        {
            var w1 = At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            var w2 = At(_world.AddUnit("worker", UnitRole.Worker), 80, 80);
            var wood1 = Node(ResourceType.Wood, 12, 12);
            var wood2 = Node(ResourceType.Wood, 78, 78);
            Node(ResourceType.Gold, 11, 11, def: "gold_mine");   // wrong type, closer

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "wood")), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmds = _transport.Sent.OfType<GatherCommand>().ToList();
            Assert.AreEqual(2, cmds.Count);
            Assert.AreEqual(EntityRegistry.IdOf(wood1), cmds.Single(c => c.Workers.Contains(EntityRegistry.IdOf(w1))).Node);
            Assert.AreEqual(EntityRegistry.IdOf(wood2), cmds.Single(c => c.Workers.Contains(EntityRegistry.IdOf(w2))).Node);
        }

        [Test]
        public void Gather_CountLimitsWorkers_ClosestFirst_SkipsBusyAndDepleted()
        {
            var near = At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            At(_world.AddUnit("worker", UnitRole.Worker), 50, 50);
            var busy = At(_world.AddUnit("worker", UnitRole.Worker), 11, 11);
            var g = busy.GetComponent<Gatherer>() ?? busy.gameObject.AddComponent<Gatherer>();   // Unit.Initialize already adds one (DisallowMultipleComponent)
            g.CommandGather(Node(ResourceType.Wood, 40, 40));   // busy worker is not idle (its node is far, so it never wins on distance)
            Node(ResourceType.Wood, 9, 9, amount: 0);           // depleted
            var tree = Node(ResourceType.Wood, 14, 14);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "wood", count: 1)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<GatherCommand>().Single();
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(near) }, cmd.Workers);
            Assert.AreEqual(EntityRegistry.IdOf(tree), cmd.Node);
        }

        [Test]
        public void Gather_Food_CountsOwnFarm_NotEnemyFarm_NotLiveAnimal()
        {
            At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            var ownFarm = _world.AddBuilding("farm");
            var field = Node(ResourceType.Food, 20, 20, def: "farm_field");
            field.transform.SetParent(ownFarm.transform, true);
            var enemyFarm = _world.AddBuilding("farm", PlayerSlot.P2);
            var enemyField = Node(ResourceType.Food, 12, 12, def: "farm_field");
            enemyField.transform.SetParent(enemyFarm.transform, true);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "food")), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            Assert.AreEqual(EntityRegistry.IdOf(field), _transport.Sent.OfType<GatherCommand>().Single().Node);
        }

        [Test]
        public void Gather_Food_NoFarm_HuntsVisibleAnimal_ButNotWhenAFarmExists()
        {
            var w = At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            var deer = At(_world.AddUnit("deer", UnitRole.Animal, PlayerSlot.None), 15, 15);
            deer.gameObject.AddComponent<AnimalAI>();

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "food")), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var atk = _transport.Sent.OfType<AttackCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(deer), atk.Target);
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(w) }, atk.Units);
            Assert.AreEqual(0, _transport.Sent.OfType<GatherCommand>().Count());

            // a real food node wins over hunting
            _transport.Sent.Clear();
            var farm = _world.AddBuilding("farm");
            var field = Node(ResourceType.Food, 20, 20, def: "farm_field");
            field.transform.SetParent(farm.transform, true);
            AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "food")), PlayerSlot.P1);
            Assert.AreEqual(1, _transport.Sent.OfType<GatherCommand>().Count());
            Assert.AreEqual(0, _transport.Sent.OfType<AttackCommand>().Count());
        }

        [Test]
        public void Gather_OnlyExploredNodes()
        {
            var fog = Fog();
            At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            var seen = Node(ResourceType.Wood, 30, 30);
            Node(ResourceType.Wood, 12, 12);                     // closer but never explored
            fog.GridOf(PlayerSlot.P1).Reveal(seen.transform.position, 6f);
            fog.GridOf(PlayerSlot.P1).BeginRefresh();             // Visible -> Explored

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "wood")), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            Assert.AreEqual(EntityRegistry.IdOf(seen), _transport.Sent.OfType<GatherCommand>().Single().Node);
        }

        [Test]
        public void Gather_Errors()
        {
            Assert.AreEqual(ErrorCodes.SchemaInvalid, Check(AiTestWorld.Plan(Act(AiActionTypes.GatherResource))).ErrorCode, "resource_type missing");
            Assert.AreEqual(ErrorCodes.NoWorker, Check(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "wood"))).ErrorCode);
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "stone"))).ErrorCode, "no node");
            Node(ResourceType.Stone, 5, 5, def: "stone_mine");
            Assert.IsTrue(Check(AiTestWorld.Plan(Act(AiActionTypes.GatherResource, "stone"))).Ok);
        }

        // ASSIST_BUILD

        [Test]
        public void Assist_IdleWorkersHelpNearestUnfinishedOwnSite()
        {
            var w = At(_world.AddUnit("worker", UnitRole.Worker), 10, 10);
            At(_world.AddBuilding("house", constructed: false), 80, 80);
            var near = At(_world.AddBuilding("house", constructed: false), 20, 20);
            At(_world.AddBuilding("house", PlayerSlot.P2, constructed: false), 11, 11);   // enemy site never helps
            _world.AddBuilding("barracks");                                                // finished

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.AssistBuild)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<RepairCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(near), cmd.Building);
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(w) }, cmd.Workers);
        }

        [Test]
        public void Assist_Errors()
        {
            Assert.AreEqual(ErrorCodes.NoWorker, Check(AiTestWorld.Plan(Act(AiActionTypes.AssistBuild))).ErrorCode);
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.AssistBuild))).ErrorCode);
            _world.AddBuilding("house");   // finished: still nothing to help
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.AssistBuild))).ErrorCode);
        }

        // DEFEND_BASE

        [Test]
        public void Defend_NoEnemy_MilitaryMoveToOwnBase_WorkersStay()
        {
            At(_world.AddBuilding("town_center"), 15, 15);
            var spear = At(_world.AddUnit("spearman", UnitRole.Melee), 70, 70);
            var worker = _world.AddUnit("worker", UnitRole.Worker);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.DefendBase)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<MoveCommand>().Single();
            Assert.AreEqual(new Vector3(15, 0, 15), cmd.Target);
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(spear) }, cmd.Units);
            CollectionAssert.DoesNotContain(cmd.Units, EntityRegistry.IdOf(worker));
        }

        [Test]
        public void Defend_VisibleEnemyAtBase_IsAttacked_FarEnemyIgnored()
        {
            At(_world.AddBuilding("town_center"), 15, 15);
            var spear = At(_world.AddUnit("spearman", UnitRole.Melee), 70, 70);
            var raider = At(_world.AddUnit("swordsman", UnitRole.Melee, PlayerSlot.P2), 25, 20);
            At(_world.AddUnit("swordsman", UnitRole.Melee, PlayerSlot.P2), 85, 85);   // far from the base

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.DefendBase)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<AttackCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(raider), cmd.Target);
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(spear) }, cmd.Units);
        }

        [Test]
        public void Defend_FoggedEnemy_IsNotTargeted()
        {
            var fog = Fog();
            At(_world.AddBuilding("town_center"), 15, 15);
            At(_world.AddUnit("spearman", UnitRole.Melee), 70, 70);
            At(_world.AddUnit("swordsman", UnitRole.Melee, PlayerSlot.P2), 25, 20);   // inside the base but unexplored fog

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.DefendBase)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            Assert.AreEqual(0, _transport.Sent.OfType<AttackCommand>().Count());
            Assert.AreEqual(1, _transport.Sent.OfType<MoveCommand>().Count());
            Assert.IsNotNull(fog);
        }

        [Test]
        public void Defend_Errors()
        {
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.DefendBase))).ErrorCode);
            _world.AddUnit("worker", UnitRole.Worker);   // workers are not an army
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.DefendBase))).ErrorCode);
            _world.AddUnit("spearman", UnitRole.Melee);
            Assert.AreEqual(ErrorCodes.InvalidZone, Check(AiTestWorld.Plan(Act(AiActionTypes.DefendBase))).ErrorCode, "no base");
            _world.AddBuilding("town_center");
            Assert.IsTrue(Check(AiTestWorld.Plan(Act(AiActionTypes.DefendBase))).Ok);
        }

        // SCOUT

        [Test]
        public void Scout_FastestMilitaryGoesToNearestNeverSeenZone()
        {
            var fog = Fog();
            var slow = At(_world.AddUnit("spearman", UnitRole.Melee), 15, 15);
            var fast = At(FastUnit("scout", UnitRole.Cavalry, 9f), 16, 16);
            // explore the whole map except the north_east corner zone and the far east zone
            var grid = fog.GridOf(PlayerSlot.P1);
            foreach (var z in ZoneMap.Ids)
            {
                if (z == "north_east" || z == "east") continue;
                foreach (var p in AiWorldQuery.ZoneSamples(z)) grid.Reveal(p, 4f);
            }
            grid.BeginRefresh();

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.Scout)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<MoveCommand>().Single();
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(fast) }, cmd.Units);
            CollectionAssert.DoesNotContain(cmd.Units, EntityRegistry.IdOf(slow));
            Assert.IsTrue(ZoneMap.TryGetCenter("east", out var east), "east is nearer to (16,16) than north_east");
            Assert.AreEqual("east", ZoneMap.ZoneOf(cmd.Target));
            Assert.AreEqual(east, cmd.Target);
        }

        [Test]
        public void Scout_NoMilitary_UsesOneWorker()
        {
            Fog();
            _world.AddUnit("worker", UnitRole.Worker);
            _world.AddUnit("worker", UnitRole.Worker);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.Scout)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            Assert.AreEqual(1, _transport.Sent.OfType<MoveCommand>().Single().Units.Length);
        }

        [Test]
        public void Scout_PrefersLeastExploredWhenEveryZoneIsPartlySeen()
        {
            var fog = Fog();
            At(_world.AddUnit("scout", UnitRole.Cavalry), 45, 45);
            var grid = fog.GridOf(PlayerSlot.P1);
            foreach (var z in ZoneMap.Ids)
            {
                var pts = AiWorldQuery.ZoneSamples(z);
                int upto = z == "north" ? 3 : 20;   // north is the least explored
                for (int i = 0; i < upto; i++) grid.Reveal(pts[i], 1.5f);
            }
            grid.BeginRefresh();

            Assert.IsTrue(AiGoalActions.TryResolveScout(PlayerSlot.P1, out _, out var zone, out _, out _, out _));
            Assert.AreEqual("north", zone);
        }

        [Test]
        public void Scout_Errors()
        {
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.Scout))).ErrorCode);
            _world.AddUnit("scout", UnitRole.Cavalry);
            Assert.AreEqual(ErrorCodes.InvalidZone, Check(AiTestWorld.Plan(Act(AiActionTypes.Scout))).ErrorCode, "no fog system = everything explored");
            Fog();
            Assert.IsTrue(Check(AiTestWorld.Plan(Act(AiActionTypes.Scout))).Ok);
        }
    }
}
