using System.Collections.Generic;
using System.Linq;
using Emberfront.AI.Gateway;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>Course rule: every plan validates before execution; one valid and several rejected plans.</summary>
    public class AiPlanValidatorTests
    {
        AiTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            _world = new AiTestWorld();
            _world.SetUp(new ResourceBag(1000, 1000, 1000), pop: 0, cap: 20);
        }

        [TearDown]
        public void TearDown() => _world.TearDown();

        static string ExamplePlanJson()
        {
            var env = AiEnvelope.Parse(AiTestWorld.ReadRepoFile("ai/contracts/envelope.example.json"));
            return env.RawPlanJson;
        }

        // ── structural (schema) ────────────────────────────────────────────

        [Test]
        public void ExamplePlan_PassesSchema()
        {
            var r = PlanSchemaCheck.CheckJson(ExamplePlanJson());
            Assert.IsTrue(r.Ok, string.Join("; ", r.Issues));
            Assert.AreEqual(3, r.Plan.actions.Count);
            Assert.AreEqual(4, r.Plan.actions[0].count);
        }

        [Test]
        public void ExamplePlan_PassesFullValidation_InAMatchingWorld()
        {
            _world.AddBuilding("town_center");
            _world.AddBuilding("barracks");
            _world.AddUnit("spearman", UnitRole.Melee);

            var report = AiPlanValidator.ValidateJson(ExamplePlanJson(), PlayerSlot.P1);

            Assert.IsTrue(report.SchemaOk);
            Assert.IsTrue(report.IsValid, string.Join("; ", report.Actions.Select(a => a.ToString()).Concat(report.PlanIssues.Select(i => i.ToString()))));
            Assert.AreEqual(new ResourceBag(0, 540, 230), report.TotalCost, "4 spearmen (240f 80g) + age_2 (300f 150g)");
        }

        [Test]
        public void UnknownActionType_IsRejected_WithUnknownAction()
        {
            var report = AiPlanValidator.ValidateJson(AiTestWorld.ReadRepoFile("ai/fixtures/plans/invalid_unknown_action.json"), PlayerSlot.P1);
            Assert.IsFalse(report.SchemaOk);
            Assert.IsFalse(report.IsValid);
            Assert.AreEqual(ErrorCodes.UnknownAction, report.Actions[0].ErrorCode);

            var typed = AiPlanValidator.Validate(AiTestWorld.Plan(new AiAction { action_type = "DELETE_ENEMY", reason = "x" }), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.UnknownAction, typed.Actions[0].ErrorCode);
        }

        [Test]
        public void NegativeCount_IsRejected_WithInvalidCount()
        {
            var report = AiPlanValidator.ValidateJson(AiTestWorld.ReadRepoFile("ai/fixtures/plans/invalid_negative_count.json"), PlayerSlot.P1);
            Assert.IsFalse(report.SchemaOk);
            Assert.AreEqual(ErrorCodes.InvalidCount, report.Actions[0].ErrorCode);

            var typed = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("spearman", -2)), PlayerSlot.P1);
            Assert.IsFalse(typed.SchemaOk);
            Assert.AreEqual(ErrorCodes.InvalidCount, typed.Actions[0].ErrorCode);

            var tooMany = PlanSchemaCheck.Check(AiTestWorld.Plan(AiTestWorld.Train("spearman", 21)));
            Assert.AreEqual(ErrorCodes.InvalidCount, tooMany.FirstFor(0)?.Code);
        }

        [Test]
        public void MissingReason_IsRejected()
        {
            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"unit_type\":\"spearman\",\"count\":1}]}";
            var r = PlanSchemaCheck.CheckJson(json);
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(ErrorCodes.SchemaInvalid, r.FirstFor(0)?.Code);
            StringAssert.Contains("reason", r.FirstFor(0)?.Message);
        }

        [Test]
        public void MoreThanEightActions_IsRejected()
        {
            var actions = Enumerable.Range(0, 9).Select(_ => AiTestWorld.Train("spearman")).ToArray();
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(actions), PlayerSlot.P1);
            Assert.IsFalse(report.SchemaOk);
            Assert.IsTrue(report.PlanIssues.Any(i => i.Code == ErrorCodes.SchemaInvalid));
        }

        [Test]
        public void UnknownFields_AndFreeText_AreRejected()
        {
            const string json = "{\"summary\":\"s\",\"confidence\":0.5,\"actions\":[{\"action_type\":\"MOVE_GROUP\",\"target_zone\":\"north\",\"reason\":\"r\",\"script\":\"Destroy(all)\"}],\"note\":\"x\"}";
            var r = PlanSchemaCheck.CheckJson(json);
            Assert.IsFalse(r.Ok);
            Assert.IsTrue(r.Issues.Any(i => i.ActionIndex == -1 && i.Message.Contains("note")));
            Assert.IsTrue(r.Issues.Any(i => i.ActionIndex == 0 && i.Message.Contains("script")));

            Assert.IsFalse(PlanSchemaCheck.CheckJson("Train 5 knights and attack!").Ok, "free text is not a plan");
        }

        // ── game rules ─────────────────────────────────────────────────────

        [Test]
        public void UnknownUnitId_IsRejected_WithUnknownDefId()
        {
            _world.AddBuilding("barracks");
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("dragon", 2)), PlayerSlot.P1);
            Assert.IsTrue(report.SchemaOk, "an unknown id is a game-rule error, not a schema error");
            Assert.AreEqual(ErrorCodes.UnknownDefId, report.Actions[0].ErrorCode);
        }

        [Test]
        public void Unaffordable_IsRejected_WithInsufficientResources()
        {
            _world.AddBuilding("barracks");
            _world.Player.ResetForTest(new ResourceBag(0, 100, 20), 0, 20);   // 1 spearman = 60f 20g

            var report = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("spearman", 3)), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.InsufficientResources, report.Actions[0].ErrorCode);
            Assert.IsTrue(report.PlanIssues.Any(i => i.Code == ErrorCodes.InsufficientResources), "plan-level total cost check");
        }

        [Test]
        public void Budget_IsShared_AcrossActionsInPlanOrder()
        {
            _world.AddBuilding("barracks");
            _world.Player.ResetForTest(new ResourceBag(0, 120, 40), 0, 20);   // exactly 2 spearmen

            var report = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("spearman", 2), AiTestWorld.Train("spearman", 1)), PlayerSlot.P1);
            Assert.IsTrue(report.Actions[0].Ok, report.Actions[0].ToString());
            Assert.AreEqual(ErrorCodes.InsufficientResources, report.Actions[1].ErrorCode);
        }

        [Test]
        public void TrainWithoutProducer_IsRejected_WithMissingBuilding()
        {
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("horse_archer", 1)), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.MissingBuilding, report.Actions[0].ErrorCode);
        }

        [Test]
        public void PopCap_IsChecked()
        {
            _world.AddBuilding("barracks");
            _world.Player.ResetForTest(new ResourceBag(5000, 5000, 5000), 9, 10);
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(AiTestWorld.Train("spearman", 3)), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.PopCapExceeded, report.Actions[0].ErrorCode);
        }

        [Test]
        public void MoveGroup_UnknownZone_IsRejected_WithInvalidZone()
        {
            _world.AddUnit("spearman", UnitRole.Melee);
            var move = new AiAction { action_type = AiActionTypes.MoveGroup, target_zone = "enemy_base", reason = "x" };
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(move), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.InvalidZone, report.Actions[0].ErrorCode);
        }

        [Test]
        public void Research_AgeTooLow_IsRejected()
        {
            _world.AddBuilding("barracks");
            var research = new AiAction { action_type = AiActionTypes.Research, tech_id = "iron_weapons", reason = "x" };
            var report = AiPlanValidator.Validate(AiTestWorld.Plan(research), PlayerSlot.P1);
            Assert.AreEqual(ErrorCodes.AgeTooLow, report.Actions[0].ErrorCode);
        }

        // ── fixtures for the demo replay tool ──────────────────────────────

        [Test]
        public void FixturePlans_ValidPassesSchema_InvalidOnesFail()
        {
            Assert.IsTrue(PlanSchemaCheck.CheckJson(AiTestWorld.ReadRepoFile("ai/fixtures/plans/valid_plan.json")).Ok);
            Assert.IsFalse(PlanSchemaCheck.CheckJson(AiTestWorld.ReadRepoFile("ai/fixtures/plans/invalid_unknown_action.json")).Ok);
            Assert.IsFalse(PlanSchemaCheck.CheckJson(AiTestWorld.ReadRepoFile("ai/fixtures/plans/invalid_negative_count.json")).Ok);
        }
    }
}
