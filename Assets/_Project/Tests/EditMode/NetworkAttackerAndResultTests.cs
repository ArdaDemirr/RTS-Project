using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Batch D4 network gaps: replicated attacker slot (client SFX filter, killing-blow alert), host rejections sent back
    /// to the issuing client, and the gate prefab id mapping.
    /// </summary>
    public class NetworkAttackerAndResultTests
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        ICommandTransport _previousTransport;
        PlayerSlot _previousLocal;

        class RecordingTransport : ICommandTransport
        {
            public readonly List<GameCommand> Sent = new List<GameCommand>();
            public void Send(GameCommand cmd) => Sent.Add(cmd);
        }

        [SetUp]
        public void SetUp()
        {
            _previousTransport = GameServices.Commands;
            _previousLocal = GameAuthority.LocalSlot;
            CommandBus.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Commands = _previousTransport;
            GameAuthority.LocalSlot = _previousLocal;
            CommandBus.ResetForTests();
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        Building NewBuilding(PlayerSlot owner)
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            var go = new GameObject("NetBuilding");
            _spawned.Add(go);
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Building>();
            b.Initialize("barracks", "Barracks", 500, new Vector2Int(2, 2));
            b.SetOwner(owner);
            return b;
        }

        // ---- item 4: gate prefab id ----

        [TestCase("walltowers_door_firstage", "wall_door")]
        [TestCase("WallTowers_Door_SecondAge", "wall_door")]
        [TestCase("P_UF_WallTowers_DoorClosed_FirstAge", "wall_door")]
        [TestCase("Wall_Door_Age_1", "wall_door")]
        [TestCase("walldoor", "wall_door")]
        [TestCase("WallTowers_FirstAge", "wall")]
        [TestCase("Wall_Age_1", "wall")]
        [TestCase("watchtower_B_red", "watch_tower")]
        [TestCase("watch_tower", "watch_tower")]
        [TestCase("home_tower", "town_center")]
        public void NormalizeId_MapsWallPiecesBeforeTowers(string raw, string expected)
        {
            Assert.AreEqual(expected, BuildingDef.NormalizeId(raw));
        }

        // ---- item 1: attacker slot ----

        [Test]
        public void InvolvesLocal_UsesVictimOrAttackerSlot()
        {
            Assert.IsTrue(SfxService.InvolvesLocal(PlayerSlot.P2, PlayerSlot.P1, PlayerSlot.P2), "own unit hit");
            Assert.IsTrue(SfxService.InvolvesLocal(PlayerSlot.None, PlayerSlot.P2, PlayerSlot.P2), "client's hunt kill");
            Assert.IsTrue(SfxService.InvolvesLocal(PlayerSlot.P1, PlayerSlot.P2, PlayerSlot.P2), "client hits enemy building");
            Assert.IsFalse(SfxService.InvolvesLocal(PlayerSlot.None, PlayerSlot.P1, PlayerSlot.P2), "other player's hunt");
            Assert.IsFalse(SfxService.InvolvesLocal(PlayerSlot.None, PlayerSlot.None, PlayerSlot.P2), "unknown attacker");
            Assert.IsFalse(SfxService.InvolvesLocal(PlayerSlot.None, PlayerSlot.None, PlayerSlot.None), "None never matches");
        }

        [Test]
        public void Unit_ReplicatedDamage_CarriesAttackerSlot()
        {
            var go = new GameObject("NetAnimal");
            _spawned.Add(go);
            var deer = go.AddComponent<Unit>();
            deer.Initialize("deer", "Deer", UnitRole.Animal, 20, 0, 1f, PlayerSlot.None);
            Assert.AreEqual(PlayerSlot.None, deer.LastAttackerSlot);

            PlayerSlot seen = PlayerSlot.None;
            Unit seenAttacker = deer;
            System.Action<Unit, int, Unit> h = (v, d, a) => { if (v == deer) { seen = Unit.AttackerSlotOf(v, a); seenAttacker = a; } };
            Unit.OnAnyUnitDamaged += h;
            try
            {
                deer.TakeDamage(5, PlayerSlot.P2);   // UnitNetSync path on a client: no attacker Unit, only its slot
                Assert.IsNull(seenAttacker);
                Assert.AreEqual(PlayerSlot.P2, seen, "slot is set before the event fires");
                Assert.AreEqual(PlayerSlot.P2, deer.LastAttackerSlot);

                deer.TakeDamage(1, (Unit)null);      // host path with unknown attacker
                Assert.AreEqual(PlayerSlot.None, deer.LastAttackerSlot);
            }
            finally { Unit.OnAnyUnitDamaged -= h; }
        }

        [Test]
        public void Building_InferAttackerSlot_IsOpponent()
        {
            Assert.AreEqual(PlayerSlot.P2, Building.InferAttackerSlot(PlayerSlot.P1));
            Assert.AreEqual(PlayerSlot.P1, Building.InferAttackerSlot(PlayerSlot.P2));
            Assert.AreEqual(PlayerSlot.None, Building.InferAttackerSlot(PlayerSlot.None));
        }

        [Test]
        public void Building_HostHitSetsSlot_DemolishClearsIt()
        {
            var b = NewBuilding(PlayerSlot.P1);
            b.TakeDamage(10);
            Assert.AreEqual(PlayerSlot.P2, b.LastAttackerSlot);
            b.Demolish();
            Assert.AreEqual(PlayerSlot.None, b.LastAttackerSlot, "demolish replicates as 'no attacker'");
        }

        // ---- item 2: killing blow alert on the client ----

        [TestCase(500, 400, false, PlayerSlot.None, true)]   // standing hit
        [TestCase(500, 0, false, PlayerSlot.P2, true)]      // killing blow / one-shot
        [TestCase(500, 0, false, PlayerSlot.None, false)]   // demolish
        [TestCase(500, 400, true, PlayerSlot.P2, false)]    // first sync
        [TestCase(300, 450, false, PlayerSlot.P2, false)]   // repair
        public void IsReplicatedHit_Rule(int current, int next, bool first, PlayerSlot slot, bool expected)
        {
            Assert.AreEqual(expected, Building.IsReplicatedHit(current, next, first, slot));
        }

        [Test]
        public void ApplyReplicatedHp_KillingBlowRaisesDamageEvent()
        {
            var b = NewBuilding(PlayerSlot.P1);
            b.ApplyReplicatedHp(400, firstSync: true);
            int events = 0;
            PlayerSlot slot = PlayerSlot.None;
            System.Action<Building, int> h = (x, d) => { if (x == b) { events++; slot = x.LastAttackerSlot; } };
            Building.OnAnyBuildingDamaged += h;
            try
            {
                b.ApplyReplicatedHp(0, firstSync: false, attackerSlot: PlayerSlot.P2);
                Assert.AreEqual(0, b.CurrentHp);
                Assert.AreEqual(1, events, "owner gets the under-attack event for the killing blow");
                Assert.AreEqual(PlayerSlot.P2, slot);
            }
            finally { Building.OnAnyBuildingDamaged -= h; }
        }

        // ---- item 3: rejection back to the client ----

        [Test]
        public void ResultCodec_RoundTripAndMalformed()
        {
            var bytes = CommandResultCodec.Encode(77u, CommandResult.Fail(ErrorCodes.InvalidPosition, new string('x', 500)));
            Assert.IsTrue(CommandResultCodec.TryDecode(bytes, out uint seq, out var r));
            Assert.AreEqual(77u, seq);
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(ErrorCodes.InvalidPosition, r.Code);
            Assert.AreEqual(CommandResultCodec.MaxMessageChars, r.Message.Length);

            var cut = new byte[bytes.Length - 3];
            System.Array.Copy(bytes, cut, cut.Length);
            Assert.IsFalse(CommandResultCodec.TryDecode(cut, out _, out _));
            Assert.IsFalse(CommandResultCodec.TryDecode(null, out _, out _));
        }

        [Test]
        public void RemoteResult_MatchesSentCommandOnce()
        {
            var t = new RecordingTransport();
            GameServices.Commands = t;
            GameAuthority.LocalSlot = PlayerSlot.P2;
            CommandBus.Submit(new BuildCommand { BuildingDefId = "house", Position = Vector3.zero });
            uint seq = t.Sent[0].ClientSeq;

            var got = new List<GameCommand>();
            CommandBus.OnResult += (c, r) => got.Add(c);
            Assert.IsFalse(CommandBus.ReportRemoteResult(seq + 1, CommandResult.Fail(ErrorCodes.InvalidPosition)), "unknown seq ignored");
            Assert.IsTrue(CommandBus.ReportRemoteResult(seq, CommandResult.Fail(ErrorCodes.InvalidPosition)));
            Assert.IsFalse(CommandBus.ReportRemoteResult(seq, CommandResult.Fail(ErrorCodes.InvalidPosition)), "one verdict per command");
            Assert.AreEqual(1, got.Count);
            Assert.AreSame(t.Sent[0], got[0]);
            Assert.AreEqual(PlayerSlot.P2, got[0].Issuer, "local issuer, so the notification filter accepts it");
        }

        [Test]
        public void RejectionText_OnlyForBuildAndQueueOrders()
        {
            Assert.IsNotNull(NotificationFeedUI.RejectionText(new BuildCommand(), ErrorCodes.InvalidPosition));
            Assert.IsNotNull(NotificationFeedUI.RejectionText(new BuildLineCommand(), ErrorCodes.TargetNotVisible));
            Assert.IsNotNull(NotificationFeedUI.RejectionText(new TrainCommand(), ErrorCodes.QueueFull));
            Assert.IsNotNull(NotificationFeedUI.RejectionText(new ResearchCommand(), ErrorCodes.AgeTooLow));
            Assert.IsNull(NotificationFeedUI.RejectionText(new AttackCommand(), ErrorCodes.TargetNotVisible));
            Assert.IsNull(NotificationFeedUI.RejectionText(new MoveCommand(), ErrorCodes.EntityDead));
            Assert.IsNull(NotificationFeedUI.RejectionText(new TrainCommand(), ErrorCodes.EntityDead));
        }
    }
}
