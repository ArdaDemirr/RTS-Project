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
    /// <summary>TASKS 3.2 Shift multi-placement + worker build queue, TASKS 5.1 wall drag layout / gate / batch command.</summary>
    public class MultiPlacementAndWallTests
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        PlayerState _p1;
        ICommandTransport _previousTransport;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            GameAuthority.Reset();
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
            _previousTransport = GameServices.Commands;
            GameServices.Commands = null;   // BPM places directly (no transport) in these tests
            EntitySpawner.Instantiate = (prefab, pos, rot) => { var g = Object.Instantiate(prefab, pos, rot); _spawned.Add(g); return g; };

            var psGo = new GameObject("TestPlayerState_P1");
            _spawned.Add(psGo);
            _p1 = psGo.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var bpm in Object.FindObjectsByType<BuildingPlacementManager>(FindObjectsSortMode.None)) bpm.CancelPlacement();
            SetBpmInstance(null);
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            EntitySpawner.ResetToDefaults();
            GameServices.Commands = _previousTransport;
            GameAuthority.Reset();
        }

        static void SetBpmInstance(BuildingPlacementManager bpm)
            => typeof(BuildingPlacementManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).SetValue(null, bpm);

        BuildingPlacementManager NewBpm(params BuildingPlacementEntry[] entries)
        {
            var go = new GameObject("TestBPM");
            _spawned.Add(go);
            var bpm = go.AddComponent<BuildingPlacementManager>();
            foreach (var e in entries)
            {
                if (e.prefab == null) { e.prefab = new GameObject("TestPrefab_" + e.buildingId); _spawned.Add(e.prefab); }
                bpm.RegisterBuilding(e);
            }
            return bpm;
        }

        static BuildingPlacementEntry HouseEntry() => new BuildingPlacementEntry { buildingId = "house", displayName = "Ev", size = new Vector2Int(3, 3) };
        static BuildingPlacementEntry WallEntry() => new BuildingPlacementEntry { buildingId = "wall", displayName = "Sur", size = new Vector2Int(6, 2) };
        static BuildingPlacementEntry GateEntry() => new BuildingPlacementEntry { buildingId = "walldoor", displayName = "Sur Kapısı", size = new Vector2Int(8, 3) };

        ConstructionSite NewSite(string id, Vector3 pos)
        {
            var go = new GameObject("TestSite_" + id);
            _spawned.Add(go);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 500, new Vector2Int(3, 3));
            b.SetOwner(PlayerSlot.P1);
            return b.StartConstruction(10f);
        }

        WorkerBuilder NewBuilder()
        {
            var go = new GameObject("TestWorker");
            _spawned.Add(go);
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            go.AddComponent<UnitMovement>();
            go.AddComponent<UnitAnimator>();
            go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 80, damage: 6, speed: 4.2f);
            unit.SetOwner(PlayerSlot.P1);
            return unit.GetComponent<WorkerBuilder>() ?? go.AddComponent<WorkerBuilder>();
        }

        // ── 5.1 wall layout (pure) ─────────────────────────────────────────

        [Test]
        public void WallLayout_SnapsSegmentsAlongTheLine_CentredOnIt()
        {
            var pieces = WallLineLayout.Layout(Vector3.zero, new Vector3(30, 0, 0), 6f, 8f, allowGate: false);
            Assert.AreEqual(5, pieces.Count);
            float[] xs = { 3, 9, 15, 21, 27 };
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(xs[i], pieces[i].Position.x, 0.001f);
                Assert.AreEqual(0f, pieces[i].Position.z, 0.001f);
                Assert.IsFalse(pieces[i].IsGate);
            }
            Assert.AreEqual(0f, WallLineLayout.YawFor(Vector3.zero, new Vector3(30, 0, 0), 99f), 0.001f);
        }

        [Test]
        public void WallLayout_FollowsAnyDirection_AndAClickIsOneSegment()
        {
            float yaw = WallLineLayout.YawFor(Vector3.zero, new Vector3(0, 0, 12), 0f);
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Assert.AreEqual(1f, along.z, 0.001f, "the prefab's long axis (+X) is turned along the drag");

            var line = WallLineLayout.Layout(Vector3.zero, new Vector3(0, 0, 12), 6f, 8f, false);
            Assert.AreEqual(2, line.Count);
            Assert.AreEqual(3f, line[0].Position.z, 0.001f);
            Assert.AreEqual(9f, line[1].Position.z, 0.001f);

            var click = WallLineLayout.Layout(new Vector3(5, 0, 5), new Vector3(5, 0, 5), 6f, 8f, true);
            Assert.AreEqual(1, click.Count);
            Assert.AreEqual(new Vector3(5, 0, 5), click[0].Position);
            Assert.AreEqual(-45f, WallLineLayout.YawFor(Vector3.one, Vector3.one, -45f), "no drag keeps the placement yaw");
        }

        [Test]
        public void WallLayout_LongLineGetsAGateInTheMiddle_ShortLineDoesNot()
        {
            var shortLine = WallLineLayout.Layout(Vector3.zero, new Vector3(24, 0, 0), 6f, 8f, allowGate: true);
            Assert.AreEqual(4, shortLine.Count);
            Assert.IsFalse(shortLine.Exists(p => p.IsGate), "under 5 segments: no gate");

            var longLine = WallLineLayout.Layout(Vector3.zero, new Vector3(30, 0, 0), 6f, 8f, allowGate: true);
            Assert.AreEqual(WallLineLayout.MinSegmentsForGate, longLine.Count);
            Assert.AreEqual(1, longLine.FindAll(p => p.IsGate).Count);
            Assert.IsTrue(longLine[2].IsGate, "gate is the middle piece");
            Assert.AreEqual(15f, longLine[2].Position.x, 0.001f, "gate sits on the line's midpoint");
            // gate (8) and its neighbours (6) touch without overlapping: 15 - 7 = 8, 15 + 7 = 22
            Assert.AreEqual(8f, longLine[1].Position.x, 0.001f);
            Assert.AreEqual(22f, longLine[3].Position.x, 0.001f);

            var noGateAllowed = WallLineLayout.Layout(Vector3.zero, new Vector3(30, 0, 0), 6f, 8f, allowGate: false);
            Assert.IsFalse(noGateAllowed.Exists(p => p.IsGate), "gate prerequisite missing: plain wall");
        }

        [Test]
        public void WallLayout_CostTotal_ChargesTheGateAsAGate_AndTakesWhatIsAffordable()
        {
            var wall = new ResourceBag(0, 0, 0, 5);
            var gate = new ResourceBag(0, 0, 0, 30);
            var pieces = WallLineLayout.Layout(Vector3.zero, new Vector3(30, 0, 0), 6f, 8f, true);
            Assert.AreEqual(new ResourceBag(0, 0, 0, 4 * 5 + 30), WallLineLayout.TotalCost(pieces, wall, gate));

            var allValid = new List<bool> { true, true, true, true, true };
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, WallLineLayout.AffordablePrefix(pieces, allValid, new ResourceBag(0, 0, 0, 40), wall, gate));

            var blocked = new List<bool> { true, false, true, true, true };
            CollectionAssert.AreEqual(new[] { 0, 2, 3 }, WallLineLayout.AffordablePrefix(pieces, blocked, new ResourceBag(0, 0, 0, 40), wall, gate),
                "a blocked segment is skipped, the rest still go down while the stone lasts");

            CollectionAssert.AreEqual(new[] { 0, 1, 3, 4 }, WallLineLayout.AffordablePrefix(pieces, allValid, new ResourceBag(0, 0, 0, 20), wall, gate),
                "no stone for the gate: the walls are still placed");
        }

        [Test]
        public void WallLayout_GateWiderThanWall_LeavesNoGapAndNoOverlap()
        {
            const float wall = 6.76f, gate = 9.71f;   // real prefab collider lengths (catalog says 6 and 8)
            var pieces = WallLineLayout.Layout(Vector3.zero, new Vector3(45, 0, 0), wall, gate, allowGate: true);
            Assert.GreaterOrEqual(pieces.Count, WallLineLayout.MinSegmentsForGate);
            Assert.AreEqual(1, pieces.FindAll(p => p.IsGate).Count);
            for (int i = 0; i + 1 < pieces.Count; i++)
            {
                float a = pieces[i].IsGate ? gate : wall;
                float b = pieces[i + 1].IsGate ? gate : wall;
                Assert.AreEqual((a + b) * 0.5f, pieces[i + 1].Position.x - pieces[i].Position.x, 0.001f,
                    $"pieces {i} and {i + 1} must touch exactly (no hole, no overlap)");
            }
        }

        [Test]
        public void FootprintLength_UsesThePrefabCollider_ElseCatalogSize()
        {
            var gate = GateEntry();
            gate.prefab = new GameObject("TestGatePrefab");
            _spawned.Add(gate.prefab);
            gate.prefab.AddComponent<BoxCollider>().size = new Vector3(9.71f, 3.36f, 1.57f);
            Assert.AreEqual(9.71f, BuildingPlacementManager.FootprintLength(gate), 0.001f);

            var plain = WallEntry();
            Assert.AreEqual(6f, BuildingPlacementManager.FootprintLength(plain), 0.001f, "no prefab collider: catalog size");
        }

        [Test]
        public void LineResult_ReportsPartialPlacement()
        {
            var fail = CommandResult.Fail(ErrorCodes.InvalidPosition);
            Assert.AreEqual("OK", CommandExecutor.LineResult(5, 5, default).Code);
            var partial = CommandExecutor.LineResult(5, 6, fail);
            Assert.IsTrue(partial.Ok);
            Assert.AreEqual(CommandExecutor.PartialCode, partial.Code);
            StringAssert.Contains("5/6", partial.Message);
            StringAssert.Contains(ErrorCodes.InvalidPosition, partial.Message);
            Assert.AreEqual(ErrorCodes.InvalidPosition, CommandExecutor.LineResult(0, 6, fail).Code);
        }

        [Test]
        public void BuildingNames_ComeFromOneSource()
        {
            Assert.AreEqual("Gözetleme Kulesi", Emberfront.UI.TacticalHUD.UiNames.BuildingName("watch_tower"));
            foreach (var id in new[] { "watch_tower", "watchtower", "farm", "lumber_camp", "wall_door", "walldoor", "barracks" })
                Assert.AreEqual(Emberfront.UI.TacticalHUD.UiNames.BuildingName(id),
                    Emberfront.UI.TacticalHUD.NotificationFeedUI.NameOf(id, null), $"notification name of {id}");
            Assert.AreEqual("Okçu", Emberfront.UI.TacticalHUD.NotificationFeedUI.NameOf("archer", null), "units too");
        }

        [Test]
        public void Preview_UsesTheHostFogRule()
        {
            Assert.IsTrue(CommandExecutor.GroundExploredBy(PlayerSlot.P1, Vector3.zero), "no fog system in the test scene: explored");
        }

        [Test]
        public void WallLayout_LengthIsCapped()
        {
            var pieces = WallLineLayout.Layout(Vector3.zero, new Vector3(10000, 0, 0), 6f, 8f, true);
            Assert.AreEqual(WallLineLayout.MaxPieces, pieces.Count);
            Assert.LessOrEqual(pieces.Count, BuildLineCommand.MaxPieces);
        }

        // ── 5.1 BPM wall drag (offline) ────────────────────────────────────

        [Test]
        public void WallDrag_PlacesEverySegmentInOrder_ChargesEach_AndEndsWithoutShift()
        {
            var wall = WallEntry();
            var bpm = NewBpm(wall);
            bpm.StartPlacement("wall");
            Assert.IsTrue(bpm.IsPlacing);

            var before = _p1.Resources;
            bpm.BeginWallDrag(Vector3.zero);
            Assert.IsTrue(bpm.IsDraggingWall);
            bpm.UpdateWallDrag(new Vector3(24, 0, 0));
            Assert.AreEqual(4, bpm.WallPreviewPieces.Count);
            StringAssert.Contains("4/4", bpm.WallDragSummary());

            int spawnedBefore = _spawned.Count;
            bpm.CommitWallLine(shiftHeld: false);

            Assert.AreEqual(4, _spawned.Count - spawnedBefore, "one site per segment");
            Assert.AreEqual(before.Stone - 4 * wall.CostBag.Stone, _p1.Resources.Stone, "each segment charged");
            Assert.IsFalse(bpm.IsDraggingWall);
            Assert.IsFalse(bpm.IsPlacing, "no Shift: placement mode ends");
        }

        [Test]
        public void WallDrag_WithShift_KeepsWallPlacementOn()
        {
            var bpm = NewBpm(WallEntry());
            bpm.StartPlacement("wall");
            bpm.BeginWallDrag(Vector3.zero);
            bpm.UpdateWallDrag(new Vector3(12, 0, 0));
            bpm.CommitWallLine(shiftHeld: true);
            Assert.IsTrue(bpm.IsPlacing);
            Assert.IsTrue(bpm.IsShiftChaining);
        }

        // ── 5.1 host batch command ─────────────────────────────────────────

        [Test]
        public void BuildLineCommand_RoundTripsOverTheWire()
        {
            var cmd = new BuildLineCommand
            {
                Workers = new[] { new EntityId(7), new EntityId(9) },
                DefIds = new[] { "wall", "walldoor", "wall" },
                Positions = new[] { new Vector3(1, 0, 2), new Vector3(3, 0, 4), new Vector3(5, 0, 6) },
                Yaw = 33f,
                Queue = true
            };
            var back = (BuildLineCommand)CommandCodec.Decode(CommandCodec.Encode(cmd));
            CollectionAssert.AreEqual(cmd.DefIds, back.DefIds);
            CollectionAssert.AreEqual(cmd.Positions, back.Positions);
            Assert.AreEqual(2, back.Workers.Length);
            Assert.AreEqual(33f, back.Yaw);
            Assert.IsTrue(back.Queue);

            var build = (BuildCommand)CommandCodec.Decode(CommandCodec.Encode(new BuildCommand { BuildingDefId = "house", Queue = true }));
            Assert.IsTrue(build.Queue, "Shift flag survives the wire");
        }

        [Test]
        public void Host_BuildLine_OnlyWallPieces_AndChecksEachPiece()
        {
            var bpm = NewBpm(WallEntry(), GateEntry(), HouseEntry());
            SetBpmInstance(bpm);

            var houses = CommandExecutor.Execute(new BuildLineCommand { Issuer = PlayerSlot.P1, DefIds = new[] { "house" }, Positions = new[] { Vector3.zero } });
            Assert.AreEqual(ErrorCodes.InvalidTarget, houses.Code, "a line is walls and gates only (no batching houses past the rate limit)");

            var empty = CommandExecutor.Execute(new BuildLineCommand { Issuer = PlayerSlot.P1 });
            Assert.AreEqual(ErrorCodes.InvalidCount, empty.Code);

            var gateOnly = CommandExecutor.Execute(new BuildLineCommand { Issuer = PlayerSlot.P1, DefIds = new[] { "walldoor" }, Positions = new[] { Vector3.zero } });
            Assert.AreEqual(ErrorCodes.MissingPrerequisite, gateOnly.Code, "gate prerequisite (a finished wall) is checked per piece on the host");

            var walls = CommandExecutor.Execute(new BuildLineCommand { Issuer = PlayerSlot.P1, DefIds = new[] { "wall", "wall" }, Positions = new[] { Vector3.zero, new Vector3(6, 0, 0) } });
            Assert.AreNotEqual(ErrorCodes.InvalidTarget, walls.Code, "wall pieces pass the id check (the spot check needs a NavMesh, absent here)");
        }

        // ── 3.2 Shift multi-placement ──────────────────────────────────────

        [Test]
        public void ShiftChain_Rules()
        {
            Assert.IsTrue(BuildingPlacementManager.KeepPlacingAfterConfirm(shiftHeld: true, affordable: true));
            Assert.IsFalse(BuildingPlacementManager.KeepPlacingAfterConfirm(shiftHeld: false, affordable: true));
            Assert.IsFalse(BuildingPlacementManager.KeepPlacingAfterConfirm(shiftHeld: true, affordable: false), "out of resources ends the chain");

            Assert.IsTrue(BuildingPlacementManager.ShouldEndShiftChain(chainActive: true, shiftHeld: false, draggingWall: false), "Shift released");
            Assert.IsFalse(BuildingPlacementManager.ShouldEndShiftChain(true, true, false));
            Assert.IsFalse(BuildingPlacementManager.ShouldEndShiftChain(false, false, false), "a normal placement does not need Shift");
            Assert.IsFalse(BuildingPlacementManager.ShouldEndShiftChain(true, false, true), "not in the middle of a wall drag");
        }

        [Test]
        public void ShiftPlacement_KeepsPlacing_ChargesEach_PlainOneEnds()
        {
            var house = HouseEntry();
            var bpm = NewBpm(house);
            bpm.StartPlacement("house");
            Assert.IsTrue(bpm.IsPlacing);
            var cost = house.CostBag;
            var start = _p1.Resources;

            bpm.ConfirmPlacement(shiftHeld: true);
            Assert.IsTrue(bpm.IsPlacing, "Shift keeps placement mode on");
            Assert.IsTrue(bpm.IsShiftChaining);
            bpm.ConfirmPlacement(shiftHeld: true);
            Assert.IsTrue(bpm.IsPlacing);
            Assert.AreEqual(start - cost - cost, _p1.Resources, "every foundation is charged");

            bpm.ConfirmPlacement(shiftHeld: false);
            Assert.IsFalse(bpm.IsPlacing, "a placement without Shift ends placement mode");
        }

        [Test]
        public void ShiftPlacement_RefusedWhenResourcesRunOut()
        {
            var house = HouseEntry();
            var bpm = NewBpm(house);
            _p1.ResetForTest(house.CostBag, initialPop: 0, initialCap: 50);   // exactly one house
            bpm.StartPlacement("house");

            string reason = null;
            System.Action<string, string> handler = (id, r) => reason = r;
            BuildingPlacementManager.PlacementRefused += handler;
            try
            {
                bpm.ConfirmPlacement(shiftHeld: true);
                Assert.IsTrue(bpm.IsPlacing);
                Assert.IsNull(reason);
                bpm.ConfirmPlacement(shiftHeld: true);
            }
            finally { BuildingPlacementManager.PlacementRefused -= handler; }

            Assert.IsNotNull(reason);
            StringAssert.StartsWith("Yetersiz kaynak", reason);
            Assert.IsFalse(bpm.IsPlacing, "out of resources: placement ends");
        }

        // ── 3.2 worker build queue ─────────────────────────────────────────

        [Test]
        public void WorkerQueue_BuildsInPlacementOrder_SkipsFinished_ThenIdles()
        {
            var a = NewSite("house", new Vector3(0, 0, 0));
            var b = NewSite("house", new Vector3(40, 0, 0));   // far: placement order wins over nearest
            var c = NewSite("house", new Vector3(5, 0, 0));
            var d = NewSite("house", new Vector3(8, 0, 0));
            var builder = NewBuilder();

            builder.QueueBuild(a);   // idle builder: starts at once
            builder.QueueBuild(b);
            builder.QueueBuild(c);
            builder.QueueBuild(d);
            builder.QueueBuild(c);   // duplicate ignored
            Assert.AreEqual(a, builder.TargetSite);
            CollectionAssert.AreEqual(new[] { b, c, d }, builder.QueuedSites);

            a.Complete();
            Assert.AreEqual(b, builder.TargetSite, "next in placement order");
            CollectionAssert.AreEqual(new[] { c, d }, builder.QueuedSites);

            c.Complete();            // finished by someone else while still queued
            b.Complete();
            Assert.AreEqual(d, builder.TargetSite, "finished queued sites are skipped");
            Assert.AreEqual(0, builder.QueuedSites.Count);

            d.Complete();
            Assert.IsNull(builder.TargetSite);
            Assert.AreEqual(WorkerBuildState.Idle, builder.State);
        }

        [Test]
        public void WorkerQueue_AbandonedSiteGoesToNext_PlainOrderClearsQueue()
        {
            var a = NewSite("house", new Vector3(0, 0, 0));
            var b = NewSite("house", new Vector3(10, 0, 0));
            var c = NewSite("house", new Vector3(20, 0, 0));
            var builder = NewBuilder();

            builder.QueueBuild(a);
            builder.QueueBuild(b);
            builder.QueueBuild(c);
            builder.AbandonTask();   // a vanished / unreachable
            Assert.AreEqual(b, builder.TargetSite);
            CollectionAssert.AreEqual(new[] { c }, builder.QueuedSites);

            builder.CommandBuild(a);   // a plain (non-Shift) order replaces the queue
            Assert.AreEqual(a, builder.TargetSite);
            Assert.AreEqual(0, builder.QueuedSites.Count);

            builder.QueueBuild(b);
            builder.CancelTask();      // e.g. a move order
            Assert.IsNull(builder.TargetSite);
            Assert.AreEqual(0, builder.QueuedSites.Count);
        }

        [Test]
        public void SpawnSite_QueueFlag_AppendsForBusyWorkers()
        {
            var house = HouseEntry();
            var prefab = new GameObject("TestHouseWithBuilding");
            _spawned.Add(prefab);
            prefab.AddComponent<BoxCollider>();
            prefab.AddComponent<Building>();
            house.prefab = prefab;
            var bpm = NewBpm(house);
            var builder = NewBuilder();
            var workers = new List<Unit> { builder.GetComponent<Unit>() };

            var first = bpm.SpawnSite(house, Vector3.zero, Quaternion.identity, PlayerSlot.P1, workers, queue: false);
            var second = bpm.SpawnSite(house, new Vector3(10, 0, 0), Quaternion.identity, PlayerSlot.P1, workers, queue: true);
            Assert.AreEqual(first.GetComponent<ConstructionSite>(), builder.TargetSite, "the Shift site does not steal the worker");
            CollectionAssert.AreEqual(new[] { second.GetComponent<ConstructionSite>() }, builder.QueuedSites);

            var third = bpm.SpawnSite(house, new Vector3(20, 0, 0), Quaternion.identity, PlayerSlot.P1, workers, queue: false);
            Assert.AreEqual(third.GetComponent<ConstructionSite>(), builder.TargetSite, "a plain placement still redirects");
            Assert.AreEqual(0, builder.QueuedSites.Count);
        }

        [Test]
        public void Gate_OpensOnlyWhenFinishedAndAnOwnUnitIsNear()
        {
            Assert.IsTrue(WallGate.ShouldOpen(constructed: true, ownUnitNear: true));
            Assert.IsFalse(WallGate.ShouldOpen(constructed: true, ownUnitNear: false));
            Assert.IsFalse(WallGate.ShouldOpen(constructed: false, ownUnitNear: true));
            Assert.IsTrue(WallGate.IsGateId("walldoor"));
            Assert.IsTrue(WallGate.IsGateId("wall_door"));
            Assert.IsFalse(WallGate.IsGateId("wall"));
            Assert.IsTrue(WallLineLayout.IsWallId("wall"));
            Assert.IsFalse(WallLineLayout.IsWallId("walldoor"));
        }

        [Test]
        public void Wall_ConstructionSite_RisesFromGroundTrenchWithoutHouseScaffolding()
        {
            var wallGo = new GameObject("TestWallSite");
            _spawned.Add(wallGo);
            var col = wallGo.AddComponent<BoxCollider>();
            col.size = new Vector3(1f, 3f, 1f);

            var visual = new GameObject("Visual");
            visual.transform.SetParent(wallGo.transform);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(visual.transform);

            var b = wallGo.AddComponent<Building>();
            b.Initialize("wall", "Wall", 500, new Vector2Int(1, 1));

            var site = wallGo.AddComponent<ConstructionSite>();
            site.Initialize(b, 20f);

            Assert.IsTrue(site.IsWallOrGate, "Wall must be identified as wall or gate");
            Assert.IsTrue(visual.activeSelf, "Wall visual should stay active during trench rise");
            Assert.Less(visual.transform.localPosition.y, 0f, "Wall visual starts submerged in the trench");

            site.Complete();
            Assert.AreEqual(0f, visual.transform.localPosition.y, 0.01f, "Completed wall returns to level position");
        }
    }
}
