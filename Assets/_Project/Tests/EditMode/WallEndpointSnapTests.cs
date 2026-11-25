using System.Collections.Generic;
using System.Reflection;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>TASKS 7.36: wall endpoint snap, seamless joints (L / diagonal / closed loop) and the Shift polyline.</summary>
    public class WallEndpointSnapTests
    {
        const float Seg = 6f;   // test prefabs have no BoxCollider: FootprintLength falls back to the catalog size.x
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
            GameServices.Commands = null;
            EntitySpawner.Instantiate = (prefab, pos, rot) => { var g = Object.Instantiate(prefab, pos, rot); _spawned.Add(g); return g; };

            var psGo = new GameObject("TestPlayerState_P1");
            _spawned.Add(psGo);
            _p1 = psGo.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var bpm in Object.FindObjectsByType<BuildingPlacementManager>()) bpm.CancelPlacement();
            SetBpmInstance(null);
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            EntitySpawner.ResetToDefaults();
            GameServices.Commands = _previousTransport;
            GameAuthority.Reset();
        }

        static void SetBpmInstance(BuildingPlacementManager bpm)
            => typeof(BuildingPlacementManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).SetValue(null, bpm);

        BuildingPlacementManager NewBpm()
        {
            var go = new GameObject("TestBPM");
            _spawned.Add(go);
            var bpm = go.AddComponent<BuildingPlacementManager>();
            var wall = new BuildingPlacementEntry { buildingId = "wall", displayName = "Sur", size = new Vector2Int(6, 2) };
            wall.prefab = new GameObject("TestPrefab_wall");
            _spawned.Add(wall.prefab);
            bpm.RegisterBuilding(wall);
            return bpm;
        }

        Building NewBuilding(string id, Vector3 pos, float yaw, PlayerSlot owner = PlayerSlot.P1)
        {
            var go = new GameObject("TestBuilding_" + id);
            _spawned.Add(go);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 500, new Vector2Int(6, 2));
            b.SetOwner(owner);
            return b;
        }

        static void AssertXZ(Vector3 expected, Vector3 actual, string msg = null, float tol = 0.001f)
        {
            Assert.AreEqual(expected.x, actual.x, tol, msg);
            Assert.AreEqual(expected.z, actual.z, tol, msg);
        }

        static float YawOf(Vector3 a, Vector3 b) => WallLineLayout.YawFor(a, b, 0f);

        /// <summary>Every piece's back end is the previous piece's front end (no gap inside the run).</summary>
        static void AssertTouching(List<WallPiece> pieces, float yaw, float seg)
        {
            for (int i = 1; i < pieces.Count; i++)
            {
                WallLineLayout.PieceEnds(pieces[i - 1].Position, yaw, seg, out _, out var prevEnd);
                WallLineLayout.PieceEnds(pieces[i].Position, yaw, seg, out var start, out _);
                Assert.LessOrEqual(Vector3.Distance(new Vector3(prevEnd.x, 0, prevEnd.z), new Vector3(start.x, 0, start.z)) - 0f, seg, "pieces overlap at most, never leave a gap");
                Assert.GreaterOrEqual(Vector3.Dot(prevEnd - start, Quaternion.Euler(0, yaw, 0) * Vector3.right), -0.001f, $"gap between piece {i - 1} and {i}");
            }
        }

        // ── pure math ──────────────────────────────────────────────────────

        [Test]
        public void PieceEnds_FollowTheYaw()
        {
            WallLineLayout.PieceEnds(new Vector3(10, 0, 0), 0f, Seg, out var a, out var b);
            AssertXZ(new Vector3(7, 0, 0), a);
            AssertXZ(new Vector3(13, 0, 0), b);

            float yawNorth = YawOf(Vector3.zero, new Vector3(0, 0, 1));
            WallLineLayout.PieceEnds(Vector3.zero, yawNorth, Seg, out a, out b);
            AssertXZ(new Vector3(0, 0, -3), a);
            AssertXZ(new Vector3(0, 0, 3), b);
        }

        [Test]
        public void NearestSnap_PicksTheClosestInsideTheRadius()
        {
            var pts = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(3, 0, 0), new Vector3(20, 0, 0) };
            Assert.AreEqual(1, WallLineLayout.NearestSnap(new Vector3(2.2f, 5f, 0), pts, 2.5f), "height is ignored");
            Assert.AreEqual(0, WallLineLayout.NearestSnap(new Vector3(0.5f, 0, 0.5f), pts, 2.5f));
            Assert.AreEqual(-1, WallLineLayout.NearestSnap(new Vector3(10, 0, 0), pts, 2.5f), "nothing within the radius");
            Assert.IsTrue(WallLineLayout.SameJoint(Vector3.zero, new Vector3(0.2f, 9f, 0.2f)));
            Assert.IsFalse(WallLineLayout.SameJoint(Vector3.zero, new Vector3(0.5f, 0, 0)));
            Assert.Greater(WallLineLayout.EndpointSnapRadius, WallLineLayout.JointEpsilon);
        }

        [Test]
        public void Anchored_FirstPieceStartsExactlyOnTheJoint_LShape()
        {
            var joint = new Vector3(12, 0, 0);
            var end = new Vector3(12, 0, 18);
            var pieces = WallLineLayout.LayoutAnchored(joint, end, Seg, 8f, false, endFixed: false);
            float yaw = YawOf(joint, end);
            Assert.AreEqual(3, pieces.Count);
            WallLineLayout.PieceEnds(pieces[0].Position, yaw, Seg, out var firstBack, out _);
            AssertXZ(joint, firstBack, "the new line shares the corner post: no gap, no second pillar");
            AssertTouching(pieces, yaw, Seg);
            WallLineLayout.LineEnds(pieces, yaw, Seg, 8f, out var ls, out var le);
            AssertXZ(joint, ls);
            AssertXZ(end, le);
        }

        [Test]
        public void Anchored_EndFixed_ReachesTheOtherJointExactly()
        {
            var a = new Vector3(0, 0, 0);
            var b = new Vector3(15, 0, 0);   // 2.5 segments: ceil to 3, last one slides back onto b
            var pieces = WallLineLayout.LayoutAnchored(a, b, Seg, 8f, false, endFixed: true);
            Assert.AreEqual(3, pieces.Count);
            WallLineLayout.LineEnds(pieces, 0f, Seg, 8f, out var ls, out var le);
            AssertXZ(a, ls, "start on the joint");
            AssertXZ(b, le, "end on the other joint (closing a loop leaves no gap)");
            AssertTouching(pieces, 0f, Seg);
            Assert.AreEqual(3f, pieces[0].Position.x, 0.001f, "pieces from the start keep their real spacing");
            Assert.AreEqual(9f, pieces[1].Position.x, 0.001f);
        }

        [Test]
        public void Anchored_Diagonal_JointsAndYaw()
        {
            var a = new Vector3(5, 0, 5);
            var b = new Vector3(5 + 12 * 0.7071068f, 0, 5 + 12 * 0.7071068f);   // 12 m at 45°
            var pieces = WallLineLayout.LayoutAnchored(a, b, Seg, 8f, false, endFixed: true);
            float yaw = YawOf(a, b);
            Assert.AreEqual(-45f, yaw, 0.01f);
            Assert.AreEqual(2, pieces.Count);
            WallLineLayout.LineEnds(pieces, yaw, Seg, 8f, out var ls, out var le);
            AssertXZ(a, ls, null, 0.01f);
            AssertXZ(b, le, null, 0.01f);
        }

        [Test]
        public void Anchored_WithGate_KeepsTheGateInTheMiddle_AndTheEnds()
        {
            var a = Vector3.zero;
            var b = new Vector3(40, 0, 0);
            var pieces = WallLineLayout.LayoutAnchored(a, b, Seg, 8f, true, endFixed: true);
            Assert.GreaterOrEqual(pieces.Count, WallLineLayout.MinSegmentsForGate);
            Assert.IsTrue(pieces[pieces.Count / 2].IsGate);
            WallLineLayout.LineEnds(pieces, 0f, Seg, 8f, out var ls, out var le);
            AssertXZ(a, ls);
            AssertXZ(b, le);
        }

        [Test]
        public void LayoutFor_PicksTheRightMode()
        {
            var a = Vector3.zero; var b = new Vector3(15, 0, 0);
            // nothing snapped: the classic centred drag (old behaviour untouched)
            var free = WallLineLayout.LayoutFor(a, b, Seg, 8f, false, false, false, false);
            CollectionAssert.AreEqual(WallLineLayout.Layout(a, b, Seg, 8f, false), free);

            // only the end snapped: the run is laid back from that joint
            var endOnly = WallLineLayout.LayoutFor(a, b, Seg, 8f, false, false, true, false);
            WallLineLayout.LineEnds(endOnly, 0f, Seg, 8f, out _, out var le);
            AssertXZ(b, le, "the run ends exactly on the snapped joint");
            Assert.Less(endOnly[0].Position.x, endOnly[endOnly.Count - 1].Position.x, "pieces stay in start->end order");

            // start snapped: anchored on it
            var startOnly = WallLineLayout.LayoutFor(a, b, Seg, 8f, false, true, false, false);
            WallLineLayout.LineEnds(startOnly, 0f, Seg, 8f, out var ls, out _);
            AssertXZ(a, ls);
        }

        [Test]
        public void Anchored_ClickWithoutDrag_IsOneSegmentStartingOnTheJoint()
        {
            var j = new Vector3(4, 0, 4);
            var one = WallLineLayout.LayoutAnchored(j, j, Seg, 8f, false, false, fallbackYaw: 0f);
            Assert.AreEqual(1, one.Count);
            AssertXZ(new Vector3(7, 0, 4), one[0].Position);
        }

        [Test]
        public void ChainClick_Rules()
        {
            var anchor = new Vector3(10, 0, 0);
            Assert.AreEqual(BuildingPlacementManager.WallChainClick.Commit, BuildingPlacementManager.DecideChainClick(false, true, false, anchor, new Vector3(10, 0, 12)));
            Assert.AreEqual(BuildingPlacementManager.WallChainClick.End, BuildingPlacementManager.DecideChainClick(false, true, false, anchor, anchor), "a click on the last corner (double click) ends");
            Assert.AreEqual(BuildingPlacementManager.WallChainClick.End, BuildingPlacementManager.DecideChainClick(false, false, true, anchor, Vector3.zero), "right click ends");
            Assert.AreEqual(BuildingPlacementManager.WallChainClick.None, BuildingPlacementManager.DecideChainClick(true, true, false, anchor, Vector3.zero), "over UI: nothing");
            Assert.AreEqual(BuildingPlacementManager.WallChainClick.None, BuildingPlacementManager.DecideChainClick(false, false, false, anchor, Vector3.zero));
        }

        // ── BPM: snap points, joint neighbours, snapped drag, polyline ─────

        [Test]
        public void SnapPoints_AreOwnWallEnds_GatePosts_AndTowers()
        {
            var bpm = NewBpm();
            NewBuilding("wall", new Vector3(10, 0, 0), 0f);
            NewBuilding("watch_tower", new Vector3(50, 0, 50), 0f);
            NewBuilding("wall", new Vector3(-30, 0, 0), 0f, PlayerSlot.P2);   // enemy: never a joint
            NewBuilding("house", new Vector3(-50, 0, 0), 0f);                 // not joinable

            var pts = new List<Vector3>();
            var owners = new List<Building>();
            bpm.CollectWallSnapPoints(PlayerSlot.P1, pts, owners);
            Assert.AreEqual(3, pts.Count, "2 wall ends + tower centre");
            Assert.AreEqual(pts.Count, owners.Count);
            Assert.IsTrue(pts.Exists(p => WallLineLayout.SameJoint(p, new Vector3(7, 0, 0))));
            Assert.IsTrue(pts.Exists(p => WallLineLayout.SameJoint(p, new Vector3(13, 0, 0))));
            Assert.IsTrue(pts.Exists(p => WallLineLayout.SameJoint(p, new Vector3(50, 0, 50))));

            Assert.IsTrue(bpm.TrySnapWallPoint(new Vector3(14.2f, 0, 1f), PlayerSlot.P1, out var s));
            AssertXZ(new Vector3(13, 0, 0), s);
            Assert.IsFalse(bpm.TrySnapWallPoint(new Vector3(14.2f, 0, 1f), PlayerSlot.P1, out _, exclude: new Vector3(13, 0, 0)), "the line's own start is never its end");
            Assert.IsFalse(bpm.TrySnapWallPoint(new Vector3(-27, 0, 0), PlayerSlot.P1, out _), "enemy wall ends do not snap");
        }

        [Test]
        public void JointNeighbours_HostRebuildsTheSameSetFromTheCommand()
        {
            var bpm = NewBpm();
            var corner = NewBuilding("wall", new Vector3(9, 0, 0), 0f);      // ends at (12,0,0)
            NewBuilding("wall", new Vector3(40, 0, 40), 0f);                  // far away

            var joint = new Vector3(12, 0, 0);
            var pieces = WallLineLayout.LayoutAnchored(joint, new Vector3(12, 0, 12), Seg, 8f, false, false);
            float yaw = YawOf(joint, new Vector3(12, 0, 12));
            WallLineLayout.LineEnds(pieces, yaw, Seg, 8f, out var ls, out var le);
            var local = bpm.JointNeighbours(PlayerSlot.P1, ls, le);
            CollectionAssert.AreEquivalent(new[] { corner }, local, "only the wall sharing the corner may touch the new line");

            var ids = new[] { "wall", "wall" };
            var pos = new[] { pieces[0].Position, pieces[1].Position };
            var host = bpm.JointNeighboursOfLine(PlayerSlot.P1, ids, pos, yaw);
            CollectionAssert.AreEquivalent(local, host, "host derives the joint set from the BuildLineCommand alone");
        }

        [Test]
        public void Drag_FromAWallEnd_SnapsTheStart_AndMakesAnLShape()
        {
            var bpm = NewBpm();
            NewBuilding("wall", new Vector3(9, 0, 0), 0f);   // ends at (6,0,0) and (12,0,0)
            bpm.StartPlacement("wall");

            bpm.BeginWallDrag(new Vector3(13.1f, 0, 0.8f));   // a near miss of the end post
            Assert.IsTrue(bpm.WallStartSnapped);
            AssertXZ(new Vector3(12, 0, 0), bpm.WallLineStart);

            bpm.UpdateWallDrag(new Vector3(12.3f, 0, 12.4f));
            Assert.AreEqual(2, bpm.WallPreviewPieces.Count);
            float yaw = YawOf(bpm.WallLineStart, new Vector3(12.3f, 0, 12.4f));
            WallLineLayout.PieceEnds(bpm.WallPreviewPieces[0].Position, yaw, Seg, out var back, out _);
            AssertXZ(new Vector3(12, 0, 0), back, "the corner is shared exactly");

            int before = _spawned.Count;
            bpm.CommitWallLine(shiftHeld: false);
            Assert.AreEqual(2, _spawned.Count - before, "each segment becomes a site");
        }

        [Test]
        public void Drag_EndingNearAWallEnd_SnapsTheEnd()
        {
            var bpm = NewBpm();
            NewBuilding("wall", new Vector3(3, 0, 20), 0f);   // ends at (0,0,20) and (6,0,20)
            bpm.StartPlacement("wall");
            bpm.BeginWallDrag(new Vector3(0, 0, 0));
            Assert.IsFalse(bpm.WallStartSnapped);
            bpm.UpdateWallDrag(new Vector3(1.2f, 0, 18.6f));
            Assert.IsTrue(bpm.WallEndSnapped);
            var p = bpm.WallPreviewPieces;
            float yaw = YawOf(Vector3.zero, new Vector3(0, 0, 20));
            WallLineLayout.LineEnds(new List<WallPiece>(p), yaw, Seg, Seg, out _, out var le);
            AssertXZ(new Vector3(0, 0, 20), le, "the run closes onto the existing post");
        }

        [Test]
        public void ShiftPolyline_ChainsCorners_AndClosingTheSquareEndsTheChain()
        {
            var bpm = NewBpm();
            bpm.StartPlacement("wall");
            int before = _spawned.Count;
            var stone = _p1.Resources.Stone;

            bpm.BeginWallDrag(Vector3.zero);
            bpm.UpdateWallDrag(new Vector3(12, 0, 0));
            bpm.CommitWallLine(shiftHeld: true);
            Assert.IsTrue(bpm.IsWallChaining, "Shift: the next line starts at this one's end");
            AssertXZ(new Vector3(12, 0, 0), bpm.WallChainAnchor);

            bpm.UpdateWallDrag(new Vector3(12, 0, 12));
            Assert.IsTrue(bpm.WallStartSnapped);
            bpm.CommitWallLine(shiftHeld: true);
            AssertXZ(new Vector3(12, 0, 12), bpm.WallChainAnchor);

            bpm.UpdateWallDrag(new Vector3(0, 0, 12));
            bpm.CommitWallLine(shiftHeld: true);
            AssertXZ(new Vector3(0, 0, 12), bpm.WallChainAnchor);

            bpm.UpdateWallDrag(new Vector3(0.8f, 0, 1.1f));   // near the first corner: snaps and closes
            Assert.IsTrue(bpm.WallEndSnapped, "the loop snaps onto its starting post");
            bpm.CommitWallLine(shiftHeld: true);

            Assert.IsFalse(bpm.IsWallChaining, "a closed loop finishes the polyline");
            Assert.IsTrue(bpm.IsPlacing, "Shift still held: wall mode stays on for the next line");
            Assert.AreEqual(8, _spawned.Count - before, "4 sides x 2 segments, each its own site");
            var wallCost = BuildingCostLookup.Resolve("wall", new ResourceBag(10, 0, 0));
            Assert.AreEqual(stone - 8 * wallCost.Stone, _p1.Resources.Stone, "every segment charged");
        }

        [Test]
        public void ShiftPolyline_CancelEndsIt()
        {
            var bpm = NewBpm();
            bpm.StartPlacement("wall");
            bpm.BeginWallDrag(Vector3.zero);
            bpm.UpdateWallDrag(new Vector3(12, 0, 0));
            bpm.CommitWallLine(shiftHeld: true);
            Assert.IsTrue(bpm.IsWallChaining);
            bpm.CancelPlacement();
            Assert.IsFalse(bpm.IsWallChaining);
            Assert.AreEqual(0, bpm.WallPreviewPieces.Count);
            Assert.IsNull(bpm.WallDragSummary());
        }

        [Test]
        public void PlainCommit_DoesNotStartAChain()
        {
            var bpm = NewBpm();
            bpm.StartPlacement("wall");
            bpm.BeginWallDrag(Vector3.zero);
            bpm.UpdateWallDrag(new Vector3(12, 0, 0));
            bpm.CommitWallLine(shiftHeld: false);
            Assert.IsFalse(bpm.IsWallChaining);
            Assert.IsFalse(bpm.IsPlacing);
        }
    }
}
