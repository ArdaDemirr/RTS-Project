using System.Collections.Generic;
using System.Reflection;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Building prerequisites for players (batch B #3) and Shift waypoint queuing (TASKS 3.1).</summary>
    public class BuildPrereqAndWaypointTests
    {
        class FakePlayer : IPlayerStateView
        {
            public readonly HashSet<string> Completed = new HashSet<string>();
            public int AgeValue = 1;
            public PlayerSlot Slot => PlayerSlot.P1;
            public ResourceBag Resources => new ResourceBag(9999, 9999, 9999, 9999);
            public int Population => 0;
            public int PopCap => 50;
            public int Age => AgeValue;
            public bool HasTech(string techId) => false;
            public bool HasRequiredBuilding(string id) => Completed.Contains(id);
            public IReadOnlyList<IEntityView> Buildings => new List<IEntityView>();
            public IReadOnlyList<IEntityView> Units => new List<IEntityView>();
        }

        readonly List<GameObject> _spawned = new List<GameObject>();
        PlayerState _p1;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            GameAuthority.Reset();
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
            var psGo = new GameObject("TestPlayerState_P1");
            _spawned.Add(psGo);
            _p1 = psGo.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            GameAuthority.Reset();
        }

        Building SpawnBuilding(string id, PlayerSlot owner, bool constructed)
        {
            var go = new GameObject("TestBuilding_" + id);
            _spawned.Add(go);
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 500, new Vector2Int(3, 3));
            b.SetOwner(owner);
            typeof(Building).GetField("isConstructed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(b, constructed);
            return b;
        }

        Unit NewUnit(PlayerSlot owner)
        {
            var go = new GameObject("TestUnit");
            _spawned.Add(go);
            var u = go.AddComponent<Unit>();
            u.SetOwner(owner);
            return u;
        }

        static UnitMovement Move(Unit u) => u.GetComponent<UnitMovement>();

        // ── Prerequisites ──────────────────────────────────────────────────

        [Test]
        public void GameRules_ReportsMissingBuildingAndAge()
        {
            var p = new FakePlayer { AgeValue = 2 };
            var stable = GameDatabase.Building("stable");
            Assert.AreEqual(ErrorCodes.MissingPrerequisite, GameRules.BuildPrereqProblem(p, stable, out string missing));
            Assert.AreEqual("barracks", missing);
            Assert.IsFalse(GameRules.BuildPrereqMet(p, stable));

            p.Completed.Add("barracks");
            Assert.IsNull(GameRules.BuildPrereqProblem(p, stable, out missing));
            Assert.IsTrue(GameRules.BuildPrereqMet(p, stable));

            p.AgeValue = 1;
            var church = GameDatabase.Building("church");   // age 2
            p.Completed.Add("town_center");
            Assert.AreEqual(ErrorCodes.AgeTooLow, GameRules.BuildPrereqProblem(p, church, out missing));
            Assert.AreEqual("age_2", missing);
            p.AgeValue = 2;
            Assert.IsTrue(GameRules.BuildPrereqMet(p, church));
        }

        [Test]
        public void Prereq_UnfinishedBuildingDoesNotCount_FinishedOneDoes()
        {
            _p1.SetAge(2);
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "stable", out string missing, out string code));
            Assert.AreEqual("barracks", missing);
            Assert.AreEqual(ErrorCodes.MissingPrerequisite, code);

            var barracks = SpawnBuilding("barracks", PlayerSlot.P1, constructed: false);
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "stable", out missing, out _), "a barracks under construction is not a prerequisite yet");

            SpawnBuilding("barracks", PlayerSlot.P2, constructed: true);
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "stable", out _, out _), "the enemy's barracks does not count");

            typeof(Building).GetField("isConstructed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(barracks, true);
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "stable", out missing, out code));
            Assert.IsNull(code);

            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "house", out _, out _), "house only needs the town center");
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "not_in_json_building", out _, out _), "unknown ids are never blocked");
        }

        [Test]
        public void StartPlacement_RefusesWithReason_WhenPrereqMissing()
        {
            var bpm = NewBpm(out _);

            string firedId = null, firedReason = null;
            System.Action<string, string> handler = (id, reason) => { firedId = id; firedReason = reason; };
            BuildingPlacementManager.PlacementRefused += handler;
            try
            {
                bpm.StartPlacement("stable");
            }
            finally
            {
                BuildingPlacementManager.PlacementRefused -= handler;
            }

            Assert.IsFalse(bpm.IsPlacing, "no ghost without a finished barracks");
            Assert.AreEqual("stable", firedId);
            Assert.IsNotNull(firedReason);
            Assert.AreEqual(firedReason, BuildingPlacementManager.LastRefusalReason);
            StringAssert.Contains(" için gerekli: ", firedReason);
            Assert.AreEqual("Gerekli: Çağ II", BuildingPlacementManager.PrereqReasonText("age_2"));
        }

        [Test]
        public void Host_RejectsBuildCommand_WithoutPrereq_AndAcceptsPrereqOnceBuilt()
        {
            _p1.SetAge(2);
            var cmd = new BuildCommand { Issuer = PlayerSlot.P1, BuildingDefId = "stable", Position = new Vector3(10, 0, 10) };
            var r = CommandExecutor.Execute(cmd);
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(ErrorCodes.MissingPrerequisite, r.Code);

            SpawnBuilding("barracks", PlayerSlot.P1, constructed: false);
            r = CommandExecutor.Execute(new BuildCommand { Issuer = PlayerSlot.P1, BuildingDefId = "stable", Position = new Vector3(10, 0, 10) });
            Assert.AreEqual(ErrorCodes.MissingPrerequisite, r.Code, "unfinished barracks still rejected on the host");

            SpawnBuilding("barracks", PlayerSlot.P1, constructed: true);
            r = CommandExecutor.Execute(new BuildCommand { Issuer = PlayerSlot.P1, BuildingDefId = "stable", Position = new Vector3(10, 0, 10) });
            Assert.AreNotEqual(ErrorCodes.MissingPrerequisite, r.Code, "prereq passes; later checks (catalog/spot) may still fail in an empty test scene");

            _p1.SetAge(1);
            r = CommandExecutor.Execute(new BuildCommand { Issuer = PlayerSlot.P1, BuildingDefId = "church", Position = new Vector3(10, 0, 10) });
            Assert.AreEqual(ErrorCodes.AgeTooLow, r.Code);
        }

        [Test]
        public void Prereq_DestroyedOrDeadBarracks_StopsCounting()
        {
            _p1.SetAge(2);
            var barracks = SpawnBuilding("barracks", PlayerSlot.P1, constructed: true);
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "stable", out _, out _));
            Assert.AreEqual(1, _p1.CompletedCount("barracks"));

            var second = SpawnBuilding("barracks", PlayerSlot.P1, constructed: true);
            Assert.AreEqual(2, _p1.CompletedCount("barracks"));
            Object.DestroyImmediate(second.gameObject);
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "stable", out _, out _), "one barracks left still unlocks");

            typeof(Building).GetField("currentHp", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(barracks, 0);   // dying body
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "stable", out string missing, out _), "a dead barracks no longer counts");
            Assert.AreEqual("barracks", missing);

            Object.DestroyImmediate(barracks.gameObject);
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "stable", out _, out _), "a destroyed barracks no longer counts");
        }

        [Test]
        public void Prereq_StarterSeed_OnlyUntilARealTownCenterIsSeen()
        {
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "house", out _, out _), "sandbox without a town center: seeded");
            var tc = SpawnBuilding("town_center", PlayerSlot.P1, constructed: true);
            Assert.IsFalse(BuildingPlacementManager.PrereqMissing(_p1, "house", out _, out _));
            Object.DestroyImmediate(tc.gameObject);
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "house", out string missing, out _), "lost town center: the seed does not bring it back");
            Assert.AreEqual("town_center", missing);
        }

        [Test]
        public void Placement_CancelledWithReason_WhenPrereqLostWhilePlacing()
        {
            _p1.SetAge(2);
            var bpm = NewBpm(out var entry);
            var barracks = SpawnBuilding("barracks", PlayerSlot.P1, constructed: true);
            typeof(BuildingPlacementManager).GetField("_activeEntry", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(bpm, entry);
            Assert.IsTrue(bpm.RevalidatePrereq());
            Assert.AreEqual("stable", bpm.ActiveBuildingId);

            Object.DestroyImmediate(barracks.gameObject);
            string fired = null;
            System.Action<string, string> handler = (id, reason) => fired = reason;
            BuildingPlacementManager.PlacementRefused += handler;
            try { Assert.IsFalse(bpm.RevalidatePrereq()); }
            finally { BuildingPlacementManager.PlacementRefused -= handler; }
            Assert.IsNull(bpm.ActiveBuildingId, "placement cancelled");
            Assert.IsNotNull(fired);
        }

        BuildingPlacementManager NewBpm(out BuildingPlacementEntry entry)
        {
            var bpmGo = new GameObject("TestBPM");
            _spawned.Add(bpmGo);
            var bpm = bpmGo.AddComponent<BuildingPlacementManager>();
            var prefab = new GameObject("StablePrefab");
            _spawned.Add(prefab);
            entry = new BuildingPlacementEntry { buildingId = "stable", displayName = "Ahır", prefab = prefab, size = new Vector2Int(5, 5) };
            bpm.RegisterBuilding(entry);
            return bpm;
        }

        // ── Formation helper + one formation across split commands ───────

        [Test]
        public void PushOutsideBounds_MovesInsidePointsPastNearestEdge()
        {
            var b = new Bounds(Vector3.zero, new Vector3(4f, 2f, 1f));   // thin wall: x -2..2, z -0.5..0.5
            Vector3 p = WorkerBuilder.PushOutsideBounds(new Vector3(0.5f, 0f, 0.2f), b, 0.8f);
            Assert.AreEqual(1.3f, p.z, 0.001f);
            Assert.AreEqual(0.5f, p.x, 0.001f);
            var far = new Vector3(5f, 0f, 5f);
            Assert.AreEqual(far, WorkerBuilder.PushOutsideBounds(far, b, 0.8f));
        }

        [Test]
        public void KeepUnitsIfAny_DropsBuildingsOnlyWhenUnitsPresent()
        {
            var mixed = new System.Collections.Generic.List<string> { "u1", "wall", "u2", "wall" };
            SelectionManager.KeepUnitsIfAny(mixed, s => s.StartsWith("u"));
            CollectionAssert.AreEqual(new[] { "u1", "u2" }, mixed);
            var walls = new System.Collections.Generic.List<string> { "wall", "wall" };
            SelectionManager.KeepUnitsIfAny(walls, s => s.StartsWith("u"));
            Assert.AreEqual(2, walls.Count);
        }

        [Test]
        public void FormationMath_BigGroups_StaySmall_AndDistinct()
        {
            foreach (MilitaryFormation f in System.Enum.GetValues(typeof(MilitaryFormation)))
            {
                var slots = FormationMath.Slots(43, Vector3.zero, Vector3.forward, FormationMath.DefaultSpacing, f);
                Assert.AreEqual(43, slots.Count);
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var v in slots) { minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minZ = Mathf.Min(minZ, v.z); maxZ = Mathf.Max(maxZ, v.z); }
                Assert.Less(maxX - minX, 30f, f + " width");
                Assert.Less(maxZ - minZ, 30f, f + " depth");
            }
            var line = FormationMath.Slots(43, Vector3.zero, Vector3.forward, FormationMath.DefaultSpacing, MilitaryFormation.Line);
            for (int i = 0; i < line.Count; i++)
                for (int j = i + 1; j < line.Count; j++)
                    Assert.Greater((line[i] - line[j]).magnitude, 0.5f, "line slots " + i + "," + j + " overlap");
        }

        [Test]
        public void FormationMath_SlotsAreDistinct_AndNearestAssignmentIsAPermutation()
        {
            var slots = FormationMath.Slots(10, Vector3.zero, Vector3.forward, FormationMath.DefaultSpacing, MilitaryFormation.Box);
            Assert.AreEqual(10, slots.Count);
            for (int i = 0; i < slots.Count; i++)
                for (int j = i + 1; j < slots.Count; j++)
                    Assert.Greater((slots[i] - slots[j]).sqrMagnitude, 0.01f);

            var part = FormationMath.Slots(10, Vector3.zero, Vector3.forward, FormationMath.DefaultSpacing, MilitaryFormation.Box, 4, 3);
            CollectionAssert.AreEqual(slots.GetRange(4, 3), part, "a slot range is the same slots as the full layout");

            var positions = new List<Vector3>();
            for (int i = 0; i < 10; i++) positions.Add(new Vector3(i * 3f, 0, -20));
            var assign = FormationMath.AssignNearest(positions, slots);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, assign);
        }

        [Test]
        public void SplitSelection_FormsOneFormation_NoOverlappingSlots()
        {
            var units = new List<Unit>();
            for (int i = 0; i < 70; i++)
            {
                var u = NewUnit(PlayerSlot.P1);
                u.transform.position = new Vector3((i % 10) * 2f, 0, -30 - (i / 10) * 2f);
                units.Add(u);
            }
            Vector3 target = new Vector3(0, 0, 30);
            var cmd = FormationMath.BuildGroupMove(units, target, MilitaryFormation.Line, FormationMath.DefaultSpacing, false, Vector3.forward);
            var parts = new List<MoveCommand>();
            foreach (var p in CommandBus.Split(cmd)) parts.Add((MoveCommand)p);

            Assert.AreEqual(3, parts.Count);
            CollectionAssert.AreEqual(new[] { 0, 32, 64 }, parts.ConvertAll(p => (int)p.GroupStart));
            Assert.IsTrue(parts.TrueForAll(p => p.GroupSize == 70 && p.HasFacing));

            foreach (var p in parts)
            {
                p.Issuer = PlayerSlot.P1;
                var wire = (MoveCommand)CommandCodec.Decode(CommandCodec.Encode(p));   // over the wire
                wire.Issuer = PlayerSlot.P1;
                var r = CommandExecutor.Execute(wire);
                Assert.IsTrue(r.Ok, r.Code + " " + r.Message);
            }

            var expected = FormationMath.Slots(70, target, FormationMath.ForwardFromYaw(cmd.FacingYaw), FormationMath.DefaultSpacing, MilitaryFormation.Line);
            var got = new List<Vector3>();
            foreach (var u in units) got.Add(Move(u).CurrentLegTarget);
            for (int i = 0; i < got.Count; i++)
                for (int j = i + 1; j < got.Count; j++)
                    Assert.Greater((got[i] - got[j]).sqrMagnitude, 0.01f, "two units sent to the same slot: the split parts overlapped");
            foreach (var e in expected)
                Assert.IsTrue(got.Exists(g => new Vector2(g.x - e.x, g.z - e.z).sqrMagnitude < 0.0625f), "every slot of the single 70-unit layout is used");
        }

        // ── Shift waypoints ────────────────────────────────────────────────

        [Test]
        public void Waypoints_AreWalkedInOrder()
        {
            var m = Move(NewUnit(PlayerSlot.P1));
            Vector3 a = new Vector3(1, 0, 0), b = new Vector3(2, 0, 0), c = new Vector3(3, 0, 0);

            m.QueueMoveTo(a);   // idle unit: a Shift point starts at once
            Assert.IsTrue(m.HasActiveLeg);
            Assert.AreEqual(a, m.CurrentLegTarget);
            m.QueueMoveTo(b);
            m.QueueMoveTo(c);
            CollectionAssert.AreEqual(new[] { b, c }, m.QueuedWaypoints);
            Assert.IsTrue(m.IsMoving, "a unit with legs left counts as moving (no auto-aggro between legs)");

            m.CompleteCurrentLeg();
            Assert.AreEqual(b, m.CurrentLegTarget);
            CollectionAssert.AreEqual(new[] { c }, m.QueuedWaypoints);
            m.CompleteCurrentLeg();
            Assert.AreEqual(c, m.CurrentLegTarget);
            Assert.AreEqual(0, m.QueuedWaypoints.Count);
            m.CompleteCurrentLeg();
            Assert.IsFalse(m.HasActiveLeg);
        }

        [Test]
        public void Waypoints_ClearedByPlainOrderAndStop()
        {
            var m = Move(NewUnit(PlayerSlot.P1));
            m.MoveTo(Vector3.one);
            m.QueueMoveTo(Vector3.right);
            m.QueueMoveTo(Vector3.forward);
            m.MoveTo(new Vector3(9, 0, 9));
            Assert.AreEqual(new Vector3(9, 0, 9), m.CurrentLegTarget);
            Assert.AreEqual(0, m.QueuedWaypoints.Count, "a non-Shift order replaces the route");

            m.QueueMoveTo(Vector3.right);
            m.Stop();
            Assert.IsFalse(m.HasActiveLeg);
            Assert.AreEqual(0, m.QueuedWaypoints.Count);
        }

        [Test]
        public void Executor_QueueFlagAppends_PlainMoveClears()
        {
            var u = NewUnit(PlayerSlot.P1);
            var id = EntityRegistry.IdOf(u);
            Vector3 a = new Vector3(5, 0, 0), b = new Vector3(5, 0, 5), c = new Vector3(0, 0, 5);

            Assert.IsTrue(CommandExecutor.Execute(new MoveCommand { Issuer = PlayerSlot.P1, Units = new[] { id }, Target = a }).Ok);
            Assert.IsTrue(CommandExecutor.Execute(new MoveCommand { Issuer = PlayerSlot.P1, Units = new[] { id }, Target = b, Queue = true }).Ok);
            Assert.IsTrue(CommandExecutor.Execute(new MoveCommand { Issuer = PlayerSlot.P1, Units = new[] { id }, Target = c, Queue = true }).Ok);
            var m = Move(u);
            Assert.AreEqual(a, m.CurrentLegTarget);
            CollectionAssert.AreEqual(new[] { b, c }, m.QueuedWaypoints);

            Assert.IsTrue(CommandExecutor.Execute(new MoveCommand { Issuer = PlayerSlot.P1, Units = new[] { id }, Target = c }).Ok);
            Assert.AreEqual(c, m.CurrentLegTarget);
            Assert.AreEqual(0, m.QueuedWaypoints.Count, "plain move clears the queue");
        }

        [Test]
        public void Codec_CarriesQueueFlag()
        {
            var move = (MoveCommand)CommandCodec.Decode(CommandCodec.Encode(new MoveCommand { Units = new[] { new EntityId(3) }, Target = Vector3.one, Queue = true,
                GroupSize = 70, GroupStart = 32, HasFacing = true, FacingYaw = 135f }));
            Assert.IsTrue(move.Queue);
            Assert.AreEqual(70, move.GroupSize);
            Assert.AreEqual(32, move.GroupStart);
            Assert.IsTrue(move.HasFacing);
            Assert.AreEqual(135f, move.FacingYaw);
            foreach (var part in CommandBus.Split(new MoveCommand { Units = new EntityId[40], Queue = true }))
                Assert.IsTrue(((MoveCommand)part).Queue, "split parts keep the Shift flag");
        }

        [Test]
        public void RouteBook_AppendsOnShift_ResetsOnPlainOrder_PrunesReachedPoints()
        {
            var go = new GameObject("RouteUnit");
            _spawned.Add(go);
            var sel = go.AddComponent<Selectable>();
            var units = new[] { sel };
            var book = new WaypointRouteBook();
            Vector3 a = new Vector3(10, 0, 0), b = new Vector3(20, 0, 0);

            book.Record(units, a, queue: false, arriveRadius: 2f);
            Assert.IsFalse(book.Get(sel).Queued, "plain moves are not drawn as a route");
            book.Record(units, b, queue: true, arriveRadius: 2f);
            CollectionAssert.AreEqual(new[] { a, b }, book.Get(sel).Points);
            Assert.IsTrue(book.Get(sel).Queued);

            go.transform.position = new Vector3(9.5f, 0, 0);   // reached a
            book.Prune();
            CollectionAssert.AreEqual(new[] { b }, book.Get(sel).Points);

            book.Record(units, a, queue: false, arriveRadius: 2f);
            CollectionAssert.AreEqual(new[] { a }, book.Get(sel).Points, "plain order replaces the route");
            Assert.IsFalse(book.Get(sel).Queued);

            book.Clear(units);
            Assert.IsNull(book.Get(sel));
        }
    }
}
