using System.Collections.Generic;
using System.Linq;
using Emberfront.AI.Execution;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.Tests.EditMode.AI;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    /// <summary>GARRISON / UNGARRISON plan actions (TASKS 3.6): schema, validation codes and the commands they become.</summary>
    public class AiGarrisonPlanTests
    {
        class RecordingTransport : ICommandTransport
        {
            public readonly List<GameCommand> Sent = new List<GameCommand>();
            public void Send(GameCommand cmd) => Sent.Add(cmd);
        }

        AiTestWorld _world;
        ICommandTransport _previousTransport;
        PlayerSlot _previousLocal;
        bool _previousAuthority;

        [SetUp]
        public void SetUp()
        {
            _previousTransport = GameServices.Commands;
            _previousLocal = GameAuthority.LocalSlot;
            _previousAuthority = GameAuthority.IsAuthority;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            GameAuthority.IsAuthority = true;
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();

            _world = new AiTestWorld();
            _world.SetUp(new ResourceBag(1000, 1000, 1000), pop: 0, cap: 20);
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Commands = _previousTransport;
            GameAuthority.LocalSlot = _previousLocal;
            GameAuthority.IsAuthority = _previousAuthority;
            CommandBus.ResetForTests();
            _world.TearDown();
        }

        static AiAction Garrison(string building, string unit = null, int? count = null) => new AiAction
            { action_type = AiActionTypes.Garrison, building_type = building, unit_type = unit, count = count, reason = "x" };

        static AiAction Ungarrison(string building, bool? backToWork = null) => new AiAction
            { action_type = AiActionTypes.Ungarrison, building_type = building, back_to_work = backToWork, reason = "x" };

        static string Check(AiAction action) =>
            AiPlanValidator.Validate(AiTestWorld.Plan(action), PlayerSlot.P1).Actions[0].ErrorCode;

        // ── schema ─────────────────────────────────────────────────────────

        [Test]
        public void Json_WithGarrisonAndBackToWork_PassesTheSchema()
        {
            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[" +
                "{\"action_type\":\"GARRISON\",\"building_type\":\"town_center\",\"unit_type\":\"worker\",\"count\":4,\"reason\":\"r\"}," +
                "{\"action_type\":\"UNGARRISON\",\"building_type\":\"town_center\",\"back_to_work\":true,\"reason\":\"r\"}]}";
            var schema = PlanSchemaCheck.CheckJson(json);
            Assert.IsTrue(schema.Ok, string.Join("; ", schema.Issues));
            Assert.AreEqual(true, schema.Plan.actions[1].back_to_work);
            Assert.IsNull(schema.Plan.actions[0].back_to_work);
        }

        [Test]
        public void Json_BackToWorkMustBeBoolean()
        {
            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[" +
                "{\"action_type\":\"UNGARRISON\",\"building_type\":\"castle\",\"back_to_work\":\"yes\",\"reason\":\"r\"}]}";
            var schema = PlanSchemaCheck.CheckJson(json);
            Assert.IsFalse(schema.Ok);
            Assert.AreEqual(ErrorCodes.SchemaInvalid, schema.FirstFor(0).Value.Code);
        }

        // ── validation ─────────────────────────────────────────────────────

        [Test]
        public void Garrison_OfWorkers_IntoOwnTownCenter_IsValid()
        {
            _world.AddBuilding("town_center");
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual("OK", Check(Garrison("town_center")));
        }

        [Test]
        public void Garrison_BuildingThatCannotShelter_IsInvalidTarget()
        {
            _world.AddBuilding("barracks");
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(Garrison("barracks")));
        }

        [Test]
        public void Garrison_UnknownBuilding_IsUnknownDefId()
        {
            Assert.AreEqual(ErrorCodes.UnknownDefId, Check(Garrison("death_star")));
        }

        [Test]
        public void Garrison_WithoutFinishedBuilding_IsMissingBuilding()
        {
            _world.AddBuilding("watch_tower", constructed: false);
            _world.AddBuilding("town_center", PlayerSlot.P2);
            _world.AddUnit("worker", UnitRole.Worker);
            Assert.AreEqual(ErrorCodes.MissingBuilding, Check(Garrison("watch_tower")));
            Assert.AreEqual(ErrorCodes.MissingBuilding, Check(Garrison("town_center")), "an enemy building does not count");
        }

        [Test]
        public void Garrison_WithoutEligibleUnits_IsNoUnits()
        {
            _world.AddBuilding("town_center");
            _world.AddUnit("spearman", UnitRole.Melee);   // default group is workers
            _world.AddUnit("worker", UnitRole.Worker, PlayerSlot.P2);
            Assert.AreEqual(ErrorCodes.NoUnits, Check(Garrison("town_center")));
            Assert.AreEqual(ErrorCodes.NoUnits, Check(Garrison("town_center", "archer")));
        }

        [Test]
        public void Garrison_UnknownUnit_IsUnknownDefId()
        {
            _world.AddBuilding("town_center");
            Assert.AreEqual(ErrorCodes.UnknownDefId, Check(Garrison("town_center", "dragon")));
        }

        [Test]
        public void Garrison_FullBuilding_IsQueueFull()
        {
            var tower = _world.AddBuilding("watch_tower");
            tower.EnsureGarrison();
            var garrison = tower.GetComponent<BuildingGarrison>();
            for (int i = 0; i < garrison.Capacity; i++) Assert.IsTrue(garrison.GarrisonUnit(_world.AddUnit("worker", UnitRole.Worker)));
            _world.AddUnit("worker", UnitRole.Worker);   // one more outside
            Assert.AreEqual(ErrorCodes.QueueFull, Check(Garrison("watch_tower")));
        }

        [Test]
        public void Ungarrison_EmptyBuilding_IsInvalidTarget_AndOccupiedOneIsValid()
        {
            var tc = _world.AddBuilding("town_center");
            Assert.AreEqual(ErrorCodes.InvalidTarget, Check(Ungarrison("town_center")));

            tc.EnsureGarrison();
            Assert.IsTrue(tc.GetComponent<BuildingGarrison>().GarrisonUnit(_world.AddUnit("worker", UnitRole.Worker)));
            Assert.AreEqual("OK", Check(Ungarrison("town_center", true)));
        }

        [Test]
        public void Ungarrison_WithoutBuilding_IsMissingBuilding()
        {
            Assert.AreEqual(ErrorCodes.MissingBuilding, Check(Ungarrison("castle")));
        }

        // ── execution ──────────────────────────────────────────────────────

        [Test]
        public void Garrison_BecomesGarrisonCommand_ForTheRequestedCount()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            var tc = _world.AddBuilding("town_center");
            for (int i = 0; i < 3; i++) _world.AddUnit("worker", UnitRole.Worker);
            var spear = _world.AddUnit("spearman", UnitRole.Melee);

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Garrison("town_center", "worker", 2)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = transport.Sent.OfType<GarrisonCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(tc), cmd.Building);
            Assert.AreEqual(2, cmd.Units.Length);
            CollectionAssert.DoesNotContain(cmd.Units, EntityRegistry.IdOf(spear), "soldiers are not part of the default group");
        }

        [Test]
        public void Garrison_Execution_NeverSendsMoreUnitsThanFreeSlots()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            _world.AddBuilding("watch_tower");   // capacity 5
            for (int i = 0; i < 8; i++) _world.AddUnit("worker", UnitRole.Worker);

            AiPlanExecutor.Execute(AiTestWorld.Plan(Garrison("watch_tower")), PlayerSlot.P1);

            Assert.AreEqual(5, transport.Sent.OfType<GarrisonCommand>().Single().Units.Length);
        }

        [Test]
        public void Ungarrison_BecomesUngarrisonCommand_WithBackToWork()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            var tc = _world.AddBuilding("town_center");
            tc.EnsureGarrison();
            tc.GetComponent<BuildingGarrison>().GarrisonUnit(_world.AddUnit("worker", UnitRole.Worker));

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(Ungarrison("town_center", true)), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = transport.Sent.OfType<UngarrisonCommand>().Single();
            Assert.AreEqual(EntityRegistry.IdOf(tc), cmd.Building);
            Assert.IsTrue(cmd.BackToWork);
            Assert.AreEqual(0, cmd.Unit.Value, "no single unit: eject everyone");
        }
    }
}
