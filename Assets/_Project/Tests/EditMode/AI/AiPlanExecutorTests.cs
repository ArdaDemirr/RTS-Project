using System.Collections.Generic;
using System.Linq;
using Emberfront.AI.Execution;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>Approved AI actions go through CommandBus → transport → CommandExecutor, like player orders.</summary>
    public class AiPlanExecutorTests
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

        [Test]
        public void ApprovedTrain_BecomesTrainCommand_AndReachesTheQueueOffline()
        {
            GameServices.Commands = new LocalCommandTransport();
            _world.AddBuilding("barracks");
            int foodBefore = _world.Player.Resources.Food;

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(AiTestWorld.Train("spearman", 2)), PlayerSlot.P1);

            var exec = report.Actions.Single();
            Assert.IsTrue(exec.Submitted, exec.ToString());
            Assert.AreEqual(true, exec.HostAccepted, exec.ToString());
            var train = exec.Commands.OfType<TrainCommand>().Single();
            Assert.AreEqual("spearman", train.UnitDefId);
            Assert.AreEqual(2, train.Count);
            Assert.AreEqual(PlayerSlot.P1, train.Issuer, "CommandBus stamped the local issuer");

            var queue = EntityRegistry.Resolve<Building>(train.Building).GetComponent<ProductionQueue>();
            Assert.IsTrue(queue.Queue.Any(q => !q.IsTech && q.Id == "spearman" && q.Count == 2), "the host executor queued the units");
            Assert.AreEqual(foodBefore - 120, _world.Player.Resources.Food, "the host spent the cost, not the AI layer");
        }

        [Test]
        public void InvalidAction_IsNotSubmitted_ValidOneIs()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            _world.AddBuilding("barracks");

            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(AiTestWorld.Train("dragon", 1), AiTestWorld.Train("spearman", 1)), PlayerSlot.P1);

            Assert.IsFalse(report.Actions[0].Submitted);
            Assert.AreEqual(ErrorCodes.UnknownDefId, report.Actions[0].ErrorCode);
            Assert.IsTrue(report.Actions[1].Submitted);
            Assert.AreEqual(1, transport.Sent.Count);
            Assert.AreEqual("spearman", ((TrainCommand)transport.Sent[0]).UnitDefId);
        }

        [Test]
        public void SchemaInvalidPlan_SubmitsNothing()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            _world.AddBuilding("barracks");

            var plan = AiTestWorld.Plan(AiTestWorld.Train("spearman", 1), AiTestWorld.Train("spearman", -2));
            var report = AiPlanExecutor.Execute(plan, PlayerSlot.P1);

            Assert.AreEqual(0, transport.Sent.Count, "one schema error rejects the whole plan");
            Assert.AreEqual(0, report.SubmittedCount);
            Assert.AreEqual(ErrorCodes.InvalidCount, report.Actions[1].ErrorCode);
        }

        [Test]
        public void MoveGroup_SendsOwnMilitaryUnits_ToTheZoneCenter()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            var spear = _world.AddUnit("spearman", UnitRole.Melee);
            var worker = _world.AddUnit("worker", UnitRole.Worker);
            _world.AddUnit("spearman", UnitRole.Melee, PlayerSlot.P2);

            var move = new AiAction { action_type = AiActionTypes.MoveGroup, target_zone = "north", reason = "x" };
            var report = AiPlanExecutor.Execute(AiTestWorld.Plan(move), PlayerSlot.P1);

            Assert.IsTrue(report.Actions[0].Submitted, report.Actions[0].ToString());
            var cmd = transport.Sent.OfType<MoveCommand>().Single();
            CollectionAssert.Contains(cmd.Units, EntityRegistry.IdOf(spear));
            CollectionAssert.DoesNotContain(cmd.Units, EntityRegistry.IdOf(worker), "workers are not part of the army");
            Assert.IsTrue(ZoneMap.TryGetCenter("north", out var center));
            Assert.AreEqual(center, cmd.Target);
        }

        [Test]
        public void PlanForTheOtherSlot_IsNotSent()
        {
            var transport = new RecordingTransport();
            GameServices.Commands = transport;
            _world.AddBuilding("barracks", PlayerSlot.P2);

            AiPlanExecutor.Execute(AiTestWorld.Plan(AiTestWorld.Train("spearman", 1)), PlayerSlot.P2);
            Assert.AreEqual(0, transport.Sent.Count);
        }
    }
}
