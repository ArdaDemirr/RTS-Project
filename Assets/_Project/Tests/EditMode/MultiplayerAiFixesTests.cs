using System.Collections.Generic;
using Emberfront.AI.Execution;
using Emberfront.AI.Gateway;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Batch fixes: despawned-unit orders (M5), ungarrison guard (L6), client worker-busy flag (H2), command pacing (H2), Laya route (card).</summary>
    public class MultiplayerAiFixesTests
    {
        readonly List<GameObject> _gos = new List<GameObject>();

        [SetUp] public void SetUp() { GameAuthority.Reset(); CommandBus.ResetForTests(); CommandExecutor.ResetForTests(); }

        [TearDown]
        public void TearDown()
        {
            GameAuthority.Reset();
            foreach (var g in _gos) if (g != null) Object.DestroyImmediate(g);
            _gos.Clear();
        }

        T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _gos.Add(go);
            return go.AddComponent<T>();
        }

        Unit MakeWorker()
        {
            var u = Make<Unit>("Worker");
            u.Initialize("worker", "worker", UnitRole.Worker, 100, 10, 5f, PlayerSlot.P1);
            return u;
        }

        // ── M5 ──

        [Test]
        public void Order_SkipsUnitThatNoLongerResolves_AndStillRuns()
        {
            var mine = MakeWorker();
            var r = CommandExecutor.Execute(new StopCommand
            {
                Issuer = PlayerSlot.P1, Units = new[] { new EntityId(987654), EntityRegistry.IdOf(mine) }
            });
            Assert.IsTrue(r.Ok, r.Code);
        }

        [Test]
        public void Order_FailsOnlyWhenNoUnitRemains()
        {
            var r = CommandExecutor.Execute(new StopCommand { Issuer = PlayerSlot.P1, Units = new[] { new EntityId(987654) } });
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(ErrorCodes.EntityNotFound, r.Code);
        }

        // ── L6 ──

        [Test]
        public void Ungarrison_UnresolvedUnit_RejectedAndGarrisonKeepsItsUnit()
        {
            var b = Make<Building>("TownCenter");
            b.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
            b.SetOwner(PlayerSlot.P1);
            var g = b.GetComponent<BuildingGarrison>() ?? b.gameObject.AddComponent<BuildingGarrison>();
            g.SetCapacity(15);
            var u = MakeWorker();
            Assert.IsTrue(g.GarrisonUnit(u));

            var r = CommandExecutor.Execute(new UngarrisonCommand
            {
                Issuer = PlayerSlot.P1, Building = EntityRegistry.IdOf(b), Unit = new EntityId(987654)
            });
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(1, g.Count, "the last unit must not be ejected");
        }

        // ── H2: replicated busy flag ──

        [Test]
        public void WorkerBusy_UsesReplicatedFlagWhenPresent()
        {
            var w = MakeWorker();
            Assert.IsFalse(AiWorldQuery.IsWorkerBusy(w), "no replica, idle components");
            Assert.IsTrue(AiWorldQuery.IsIdleWorker(w));

            var rep = w.gameObject.AddComponent<ReplicatedWorkerBusy>();
            rep.HasValue = true; rep.IsBusy = true;
            Assert.IsTrue(AiWorldQuery.IsWorkerBusy(w));
            Assert.IsFalse(AiWorldQuery.IsIdleWorker(w));

            rep.IsBusy = false;
            Assert.IsFalse(AiWorldQuery.IsWorkerBusy(w));

            rep.HasValue = false;   // no host value yet: fall back to local components
            rep.IsBusy = true;
            Assert.IsFalse(AiWorldQuery.IsWorkerBusy(w));
        }

        // ── H2: command pacing ──

        [Test]
        public void Pacer_NeverSendsMoreThanBudgetPerSecond_AndKeepsOrder()
        {
            double now = 0;
            var sent = new List<GameCommand>();
            var pacer = new CommandPacer(() => now, sent.Add, 5);
            var all = new List<GameCommand>();
            for (int i = 0; i < 12; i++)
            {
                var c = new StopCommand { Units = new[] { new EntityId(i + 1) } };
                all.Add(c);
                pacer.Enqueue(c);
            }
            Assert.AreEqual(5, sent.Count);
            Assert.AreEqual(7, pacer.Pending);

            now = 0.5; pacer.Pump();
            Assert.AreEqual(5, sent.Count, "window not over yet");
            now = 1.1; pacer.Pump();
            Assert.AreEqual(10, sent.Count);
            now = 2.3; pacer.Pump();
            Assert.AreEqual(12, sent.Count);
            Assert.AreEqual(0, pacer.Pending);
            CollectionAssert.AreEqual(all, sent);
        }

        // ── Laya route ──

        [Test]
        public void LayaRoute_ParsedAndGatesTheCard()
        {
            const string heads = "\"heads\":{\"production\":\"NONE\",\"workers\":\"GATHER_WOOD\",\"army\":\"HOLD\"}";
            Assert.IsTrue(LayaResponse.Parse("{" + heads + "}").IsGameRoute, "missing route = game");
            Assert.IsTrue(LayaResponse.Parse("{" + heads + ",\"route\":\"game\"}").IsGameRoute);
            Assert.IsTrue(LayaResponse.Parse("{" + heads + ",\"route\":\"GAME\"}").IsGameRoute);
            var blocked = LayaResponse.Parse("{" + heads + ",\"route\":\"blocked\"}");
            Assert.AreEqual("blocked", blocked.Route);
            Assert.IsFalse(blocked.IsGameRoute);
            Assert.IsFalse(LayaResponse.Parse("{" + heads + ",\"route\":\"off_topic\"}").IsGameRoute);
            Assert.IsTrue(LayaResponse.Parse("{" + heads + ",\"route\":null}").IsGameRoute);
        }
    }
}
