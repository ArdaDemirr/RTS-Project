using System.Collections.Generic;
using System.Linq;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Single command path (Task N3): CommandBus → transport → CommandExecutor.</summary>
    public class CommandPathTests
    {
        class RecordingTransport : ICommandTransport
        {
            public readonly List<GameCommand> Sent = new List<GameCommand>();
            public void Send(GameCommand cmd) => Sent.Add(cmd);
        }

        readonly List<GameObject> _spawned = new List<GameObject>();
        ICommandTransport _previousTransport;
        PlayerSlot _previousLocal;

        [SetUp]
        public void SetUp()
        {
            _previousTransport = GameServices.Commands;
            _previousLocal = GameAuthority.LocalSlot;
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Commands = _previousTransport;
            GameAuthority.LocalSlot = _previousLocal;
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        Unit NewUnit(PlayerSlot owner)
        {
            var go = new GameObject("TestUnit");
            _spawned.Add(go);
            var u = go.AddComponent<Unit>();
            u.SetOwner(owner);
            return u;
        }

        static T RoundTrip<T>(T cmd) where T : GameCommand => (T)CommandCodec.Decode(CommandCodec.Encode(cmd));

        [Test]
        public void Codec_RoundTrips_NewFields()
        {
            var move = RoundTrip(new MoveCommand { Units = new[] { new EntityId(7), new EntityId(9) }, Target = new Vector3(1, 0, 2), Formation = 3 });
            Assert.AreEqual(3, move.Formation);
            Assert.AreEqual(9, move.Units[1].Value);

            var rally = RoundTrip(new SetRallyCommand { Building = new EntityId(4), RallyPoint = Vector3.one, Node = new EntityId(12) });
            Assert.AreEqual(12, rally.Node.Value);

            var repair = RoundTrip(new RepairCommand { Workers = new[] { new EntityId(5) }, Building = new EntityId(6) });
            Assert.AreEqual(CommandType.Repair, repair.Type);
            Assert.AreEqual(5, repair.Workers[0].Value);
            Assert.AreEqual(6, repair.Building.Value);

            var demolish = RoundTrip(new DemolishCommand { Building = new EntityId(8) });
            Assert.AreEqual(CommandType.Demolish, demolish.Type);
            Assert.AreEqual(8, demolish.Building.Value);

            var deposit = RoundTrip(new DepositCommand { Workers = new[] { new EntityId(3) }, Building = new EntityId(11) });
            Assert.AreEqual(CommandType.Deposit, deposit.Type);
            Assert.AreEqual(3, deposit.Workers[0].Value);
            Assert.AreEqual(11, deposit.Building.Value);
        }

        [Test]
        public void Bus_StampsIssuerAndSequence_AndUsesTransport()
        {
            var t = new RecordingTransport();
            GameServices.Commands = t;
            GameAuthority.LocalSlot = PlayerSlot.P2;

            CommandBus.Submit(new StopCommand { Units = new[] { new EntityId(1) } });
            CommandBus.Submit(new SurrenderCommand());

            Assert.AreEqual(2, t.Sent.Count);
            Assert.IsTrue(t.Sent.All(c => c.Issuer == PlayerSlot.P2));
            Assert.AreEqual(1u, t.Sent[0].ClientSeq);
            Assert.AreEqual(2u, t.Sent[1].ClientSeq);
        }

        [Test]
        public void Bus_SplitsSelectionsLargerThan32()
        {
            var t = new RecordingTransport();
            GameServices.Commands = t;
            var ids = Enumerable.Range(1, 70).Select(i => new EntityId(i)).ToArray();

            CommandBus.Submit(new MoveCommand { Units = ids, Target = Vector3.zero, Formation = 2 });

            CollectionAssert.AreEqual(new[] { 32, 32, 6 }, t.Sent.Cast<MoveCommand>().Select(m => m.Units.Length).ToArray());
            Assert.IsTrue(t.Sent.Cast<MoveCommand>().All(m => m.Formation == 2));
            Assert.AreEqual(70, t.Sent.Cast<MoveCommand>().SelectMany(m => m.Units).Distinct().Count(), "no unit lost or duplicated");
        }

        [Test]
        public void Executor_RejectsOrdersForTheOpponentsUnits()
        {
            var enemy = NewUnit(PlayerSlot.P2);
            var r = CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.P1, Units = new[] { EntityRegistry.IdOf(enemy) } });
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(ErrorCodes.NotOwner, r.Code);
        }

        [Test]
        public void Executor_RejectsUnknownEntities_AndAcceptsOwnUnits()
        {
            var r = CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.P1, Units = new[] { new EntityId(987654) } });
            Assert.AreEqual(ErrorCodes.EntityNotFound, r.Code);

            var mine = NewUnit(PlayerSlot.P1);
            r = CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.P1, Units = new[] { EntityRegistry.IdOf(mine) } });
            Assert.IsTrue(r.Ok, r.Code + " " + r.Message);
        }

        [Test]
        public void Executor_RejectsNonPlayerIssuer()
        {
            var mine = NewUnit(PlayerSlot.P1);
            var r = CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.None, Units = new[] { EntityRegistry.IdOf(mine) } });
            Assert.AreEqual(ErrorCodes.NotOwner, r.Code);
        }

        [Test]
        public void Executor_RateLimitsCommandFloods()
        {
            var mine = NewUnit(PlayerSlot.P1);
            var id = EntityRegistry.IdOf(mine);
            int rejected = 0;
            for (int i = 0; i < 40; i++)
                if (CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.P1, Units = new[] { id } }).Code == ErrorCodes.RateLimited) rejected++;
            Assert.Greater(rejected, 0, "40 commands in one instant must exceed max_commands_per_second_per_player (20)");
        }

        [Test]
        public void Registry_IdsAreStable_AndResolveByKind()
        {
            var u = NewUnit(PlayerSlot.P1);
            var a = EntityRegistry.IdOf(u);
            Assert.AreEqual(a, EntityRegistry.IdOf(u));
            Assert.AreSame(u, EntityRegistry.Resolve<Unit>(a));
            Assert.IsNull(EntityRegistry.Resolve<Building>(a), "a unit id does not resolve to a building");
        }

        [Test]
        public void Registry_SceneIds_DoNotDependOnListOrder()
        {
            var nodes = new List<Transform>();
            foreach (var pos in new[] { new Vector3(5, 0, 1), new Vector3(1, 0, 9), new Vector3(1, 0, 2) })
            {
                var go = new GameObject("Tree"); _spawned.Add(go);
                go.transform.position = pos;
                nodes.Add(go.transform);
            }

            EntityRegistry.AssignSceneIds(nodes);
            var first = nodes.Select(n => EntityRegistry.IdOf(n).Value).ToArray();
            nodes.Reverse();                               // the other peer may enumerate the scene differently
            EntityRegistry.AssignSceneIds(nodes);
            nodes.Reverse();
            CollectionAssert.AreEqual(first, nodes.Select(n => EntityRegistry.IdOf(n).Value).ToArray());
            Assert.That(EntityRegistry.IdOf(nodes[2]).Value, Is.InRange(EntityRegistry.SceneIdBase, EntityRegistry.NetworkIdBase - 1), "scene ids live in their own range");
        }
    }
}
