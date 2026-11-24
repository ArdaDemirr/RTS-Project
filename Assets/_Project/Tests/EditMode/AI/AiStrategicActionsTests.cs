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
    /// <summary>RAID_ENEMY_VILLAGERS, ATTACK_TOWN_CENTER, EXPAND_TERRITORY, SHIFT_TO_ECONOMY: the game resolves the targets.</summary>
    public class AiStrategicActionsTests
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
            _world.TearDown();
        }

        static AiAction Act(string type, string zone = null, string building = null, int? count = null) =>
            new AiAction { action_type = type, target_zone = zone, building_type = building, count = count, reason = "x" };

        static Unit At(Unit u, float x, float z) { u.transform.position = new Vector3(x, 0f, z); return u; }
        static Building At(Building b, float x, float z) { b.transform.position = new Vector3(x, 0f, z); return b; }

        static ActionCheck Check(ActionPlan plan) => AiPlanValidator.Validate(plan, PlayerSlot.P1).Actions.Single();

        // schema

        [Test]
        public void NewActionTypes_AreKnown_AndSchemaOk()
        {
            foreach (var t in new[] { "RAID_ENEMY_VILLAGERS", "ATTACK_TOWN_CENTER", "EXPAND_TERRITORY", "SHIFT_TO_ECONOMY" })
                Assert.IsTrue(AiActionTypes.IsKnown(t), t);
            var r = PlanSchemaCheck.Check(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy), Act(AiActionTypes.AttackTownCenter)));
            Assert.IsTrue(r.Ok);
        }

        // RAID

        [Test]
        public void Raid_AttacksNearestVisibleEnemyWorker_WithMilitaryOnly()
        {
            var spear = At(_world.AddUnit("spearman", UnitRole.Melee), 10, 10);
            var ownWorker = _world.AddUnit("worker", UnitRole.Worker);
            At(_world.AddUnit("worker", UnitRole.Worker, PlayerSlot.P2), 80, 80);
            var near = At(_world.AddUnit("worker", UnitRole.Worker, PlayerSlot.P2), 30, 30);
            _world.AddUnit("spearman", UnitRole.Melee, PlayerSlot.P2);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<AttackCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(near), cmd.Target);
            CollectionAssert.AreEqual(new[] { EntityRegistry.IdOf(spear) }, cmd.Units);
            CollectionAssert.DoesNotContain(cmd.Units, EntityRegistry.IdOf(ownWorker));
        }

        [Test]
        public void Raid_NoVisibleWorker_WithZone_MovesThere()
        {
            _world.AddUnit("spearman", UnitRole.Melee);
            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers, zone: "north_east")), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<MoveCommand>().Single();
            Assert.IsTrue(ZoneMap.TryGetCenter("north_east", out var c));
            Assert.AreEqual(c, cmd.Target);
        }

        [Test]
        public void Raid_Errors()
        {
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers))).ErrorCode);
            _world.AddUnit("worker", UnitRole.Worker);   // workers are not an army
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers))).ErrorCode);
            _world.AddUnit("spearman", UnitRole.Melee);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers))).ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidZone, Check(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers, zone: "mars"))).ErrorCode);
        }

        // ATTACK_TOWN_CENTER

        [Test]
        public void AttackTownCenter_TargetsNearestKnownEnemyTc()
        {
            var spear = At(_world.AddUnit("spearman", UnitRole.Melee), 10, 10);
            At(_world.AddBuilding("town_center", PlayerSlot.P2), 85, 85);
            var near = At(_world.AddBuilding("town_center", PlayerSlot.P2), 45, 45);
            _world.AddBuilding("barracks", PlayerSlot.P2);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.AttackTownCenter)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<AttackCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(near), cmd.Target);
            CollectionAssert.Contains(cmd.Units, EntityRegistry.IdOf(spear));
        }

        [Test]
        public void AttackTownCenter_Errors()
        {
            Assert.AreEqual(ErrorCodes.NoUnits, Check(AiTestWorld.Plan(Act(AiActionTypes.AttackTownCenter))).ErrorCode);
            _world.AddUnit("spearman", UnitRole.Melee);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.AttackTownCenter))).ErrorCode, "no enemy TC known");
            _world.AddBuilding("town_center", PlayerSlot.P1);   // own TC is no target
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.AttackTownCenter))).ErrorCode);
        }

        // EXPAND_TERRITORY

        [Test]
        public void Expand_PicksNearestFreeZone_NotBaseNorEnemyZone_Deterministically()
        {
            At(_world.AddBuilding("town_center"), 15, 15);                       // south_west
            At(_world.AddBuilding("town_center", PlayerSlot.P2), 75, 75);        // north_east
            _world.AddUnit("worker", UnitRole.Worker);

            Assert.IsTrue(AiPlacementSearch.TryResolveExpansion(PlayerSlot.P1, Act(AiActionTypes.ExpandTerritory), out var b1, out _, out _));
            Assert.IsTrue(AiPlacementSearch.TryResolveExpansion(PlayerSlot.P1, Act(AiActionTypes.ExpandTerritory), out var b2, out _, out _));
            Assert.AreEqual(AiActionTypes.Build, b1.action_type);
            Assert.AreEqual("watch_tower", b1.building_type);
            Assert.AreEqual("south", b1.target_zone, "south and west tie, ordinal order decides");
            Assert.AreEqual(b1.target_zone, b2.target_zone);
        }

        [Test]
        public void Expand_ExplicitCenter_IsTheMapCenterZone_NotTheOwnBase()
        {
            At(_world.AddBuilding("town_center"), 15, 15);   // own base in south_west
            _world.AddUnit("worker", UnitRole.Worker);

            Assert.IsTrue(AiPlacementSearch.TryResolveExpansion(PlayerSlot.P1, Act(AiActionTypes.ExpandTerritory, zone: "center"), out var b, out _, out _));
            Assert.AreEqual("center", b.target_zone);
            Assert.IsTrue(b.zone_literal);
            Assert.IsFalse(AiPlacementSearch.UsesBaseZone(b), "literal center must not search around the own base");
            Assert.IsTrue(AiPlacementSearch.TryGetAnchor(PlayerSlot.P1, b, out var anchor));
            Assert.IsTrue(ZoneMap.TryGetCenter("center", out var zc));
            Assert.AreEqual(zc.x, anchor.x, 0.01f);
            Assert.AreEqual(zc.z, anchor.z, 0.01f);

            // plain BUILD keeps "center" = own base
            var plain = Act(AiActionTypes.Build, zone: "center", building: "house");
            Assert.IsTrue(AiPlacementSearch.UsesBaseZone(plain));
        }

        [Test]
        public void Raid_SpreadsRaidersOverWorkers_AndSetsAggressiveStance()
        {
            var s1 = At(_world.AddUnit("spearman", UnitRole.Melee), 10, 10);
            var s2 = At(_world.AddUnit("spearman", UnitRole.Melee), 80, 80);
            var w1 = At(_world.AddUnit("worker", UnitRole.Worker, PlayerSlot.P2), 14, 14);
            var w2 = At(_world.AddUnit("worker", UnitRole.Worker, PlayerSlot.P2), 76, 76);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.RaidEnemyVillagers)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var attacks = _transport.Sent.OfType<AttackCommand>().ToList();
            Assert.AreEqual(2, attacks.Count);
            Assert.AreEqual(EntityRegistry.IdOf(w1), attacks.Single(c => c.Units.Contains(EntityRegistry.IdOf(s1))).Target);
            Assert.AreEqual(EntityRegistry.IdOf(w2), attacks.Single(c => c.Units.Contains(EntityRegistry.IdOf(s2))).Target);
            Assert.AreEqual((byte)UnitStance.Aggressive, _transport.Sent.OfType<SetStanceCommand>().Single().Stance);
        }

        [Test]
        public void Expand_ExplicitEnemyZone_IsInvalidTarget_BadZone_IsInvalidZone()
        {
            At(_world.AddBuilding("town_center"), 15, 15);
            At(_world.AddBuilding("barracks", PlayerSlot.P2), 75, 75);
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(AiTestWorld.Plan(Act(AiActionTypes.ExpandTerritory, zone: "north_east"))).ErrorCode);
            Assert.AreEqual(ErrorCodes.InvalidZone, Check(AiTestWorld.Plan(Act(AiActionTypes.ExpandTerritory, zone: "mars"))).ErrorCode);
            Assert.AreEqual(ErrorCodes.UnknownDefId, Check(AiTestWorld.Plan(Act(AiActionTypes.ExpandTerritory, building: "death_star"))).ErrorCode);
        }

        [Test]
        public void Expand_NoWorker_Fails_NoResources_Fails()
        {
            _world.Player.ResetForTest(new ResourceBag(1000, 1000, 1000, 1000), 0, 50);   // watch_tower costs stone; cost is checked before the worker
            At(_world.AddBuilding("town_center"), 15, 15);
            Assert.AreEqual(ErrorCodes.NoWorker, Check(AiTestWorld.Plan(Act(AiActionTypes.ExpandTerritory))).ErrorCode);
            _world.AddUnit("worker", UnitRole.Worker);
            _world.Player.ResetForTest(new ResourceBag(0, 0, 0), 0, 50);
            Assert.AreEqual(ErrorCodes.InsufficientResources, Check(AiTestWorld.Plan(Act(AiActionTypes.ExpandTerritory))).ErrorCode);
        }

        // SHIFT_TO_ECONOMY

        [Test]
        public void Shift_TrainsFiveWorkersByDefault_AtTownCenter()
        {
            var tc = _world.AddBuilding("town_center");
            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = _transport.Sent.OfType<TrainCommand>().Single();
            Assert.AreEqual("worker", cmd.UnitDefId);
            Assert.AreEqual(5, cmd.Count);
            Assert.AreEqual(EntityRegistry.IdOf(tc), cmd.Building);
        }

        [Test]
        public void Shift_RespectsCountPopAndResources()
        {
            _world.AddBuilding("town_center");
            var ok = AiPlanValidator.Validate(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy, count: 3)), PlayerSlot.P1);
            Assert.IsTrue(ok.IsValid, string.Join("; ", ok.Actions.Select(a => a.ToString())));
            Assert.AreEqual(3, ok.TotalPop);
            Assert.AreEqual(150, ok.TotalCost.Food);

            _world.Player.ResetForTest(new ResourceBag(1000, 1000, 1000), 18, 20);
            Assert.AreEqual(ErrorCodes.PopCapExceeded, Check(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy))).ErrorCode);
            _world.Player.ResetForTest(new ResourceBag(10, 0, 0), 0, 50);
            Assert.AreEqual(ErrorCodes.InsufficientResources, Check(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy))).ErrorCode);
        }

        [Test]
        public void Shift_WithoutTownCenter_IsMissingBuilding()
        {
            Assert.AreEqual(ErrorCodes.MissingBuilding, Check(AiTestWorld.Plan(Act(AiActionTypes.ShiftToEconomy))).ErrorCode);
        }
    }
}
