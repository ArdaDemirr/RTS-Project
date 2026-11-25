using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>One piece of a dragged wall line: a wall segment or the auto gate.</summary>
    public struct WallPiece
    {
        public Vector3 Position;
        public bool IsGate;
    }

    public enum WallDragPhase { Idle, Dragging, CancelledHeld }
    public enum WallDragEvent { None, Begin, Update, Commit, CancelDrag, CancelPlacement }

    /// <summary>
    /// Pure wall-drag state machine. A cancel while dragging drops the whole line (CancelDrag) and swallows the
    /// still-held left button (CancelledHeld) so its release can never commit anything.
    /// </summary>
    public static class WallDragMachine
    {
        public static WallDragEvent Step(WallDragPhase phase, bool leftPressedThisFrame, bool leftHeld, bool cancelPressed, out WallDragPhase next)
        {
            next = phase;
            switch (phase)
            {
                case WallDragPhase.Dragging:
                    if (cancelPressed) { next = leftHeld ? WallDragPhase.CancelledHeld : WallDragPhase.Idle; return WallDragEvent.CancelDrag; }
                    if (!leftHeld) { next = WallDragPhase.Idle; return WallDragEvent.Commit; }
                    return WallDragEvent.Update;
                case WallDragPhase.CancelledHeld:
                    if (!leftHeld) next = WallDragPhase.Idle;
                    return WallDragEvent.None;
                default:
                    if (cancelPressed) return WallDragEvent.CancelPlacement;
                    if (leftPressedThisFrame) { next = WallDragPhase.Dragging; return WallDragEvent.Begin; }
                    return WallDragEvent.None;
            }
        }
    }

    /// <summary>
    /// TASKS 5.1, pure math for the AoE-style wall drag: lays wall segments along a straight line from the press point
    /// to the release point, snapped at the segment length and centred on the line; a line of at least
    /// <see cref="MinSegmentsForGate"/> segments gets a gate in the middle. Wall prefabs are long along local +X.
    /// </summary>
    public static class WallLineLayout
    {
        public const int MinSegmentsForGate = 5;
        public const int MaxPieces = 40;   // one drag; BuildLineCommand serializes at most 255

        /// <summary>True for the plain wall segment id (not the gate).</summary>
        public static bool IsWallId(string buildingId) => BuildingDef.NormalizeId(buildingId) == "wall";

        /// <summary>Yaw (degrees) that turns the prefab's local +X along start->end; fallbackYaw for a click without drag.</summary>
        public static float YawFor(Vector3 start, Vector3 end, float fallbackYaw)
        {
            float dx = end.x - start.x, dz = end.z - start.z;
            if (dx * dx + dz * dz < 0.0001f) return fallbackYaw;
            return Mathf.Atan2(-dz, dx) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Pieces from start to end. Segment count = round(length / segmentLength), at least 1, at most MaxPieces.
        /// With allowGate and enough segments the middle segment becomes a gate (gateLength long).
        /// </summary>
        public static List<WallPiece> Layout(Vector3 start, Vector3 end, float segmentLength, float gateLength, bool allowGate, float fallbackYaw = 0f)
        {
            var pieces = new List<WallPiece>();
            if (segmentLength <= 0.01f) segmentLength = 1f;
            if (gateLength <= 0.01f) gateLength = segmentLength;

            Vector3 flat = end - start; flat.y = 0f;
            float length = flat.magnitude;
            float yaw = YawFor(start, end, fallbackYaw);
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

            int count = Mathf.Clamp(Mathf.RoundToInt(length / segmentLength), 1, MaxPieces);
            int gateIndex = allowGate && count >= MinSegmentsForGate ? count / 2 : -1;

            float total = 0f;
            for (int i = 0; i < count; i++) total += i == gateIndex ? gateLength : segmentLength;

            // centre the run on the dragged line (a click without drag puts one segment under the cursor)
            Vector3 mid = (start + end) * 0.5f;
            float along = -total * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float len = i == gateIndex ? gateLength : segmentLength;
                float t = length > 0.001f ? Mathf.Clamp01((along + len * 0.5f + length * 0.5f) / length) : 0.5f;
                Vector3 p = mid + dir * (along + len * 0.5f);
                p.y = Mathf.Lerp(start.y, end.y, t);
                pieces.Add(new WallPiece { Position = p, IsGate = i == gateIndex });
                along += len;
            }
            return pieces;
        }

        // ── TASKS 7.36 endpoint snap + joints ──────────────────────────────

        /// <summary>How far (m) from an own wall end / gate post / tower the cursor snaps onto it (~1/3 wall segment).</summary>
        public const float EndpointSnapRadius = 2.5f;
        /// <summary>A line end this close (m, ground plane) to a snap point shares that joint (host + preview overlap rule).</summary>
        public const float JointEpsilon = 0.35f;

        /// <summary>The two ends of a wall piece (centre, yaw, long along local +X) on the ground plane.</summary>
        public static void PieceEnds(Vector3 center, float yaw, float length, out Vector3 a, out Vector3 b)
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            a = center - dir * (length * 0.5f);
            b = center + dir * (length * 0.5f);
        }

        /// <summary>Index of the snap point closest to point (ground plane) within radius, or -1.</summary>
        public static int NearestSnap(Vector3 point, IReadOnlyList<Vector3> snapPoints, float radius)
        {
            if (snapPoints == null) return -1;
            int best = -1;
            float bestSq = radius * radius;
            for (int i = 0; i < snapPoints.Count; i++)
            {
                float dx = snapPoints[i].x - point.x, dz = snapPoints[i].z - point.z;
                float sq = dx * dx + dz * dz;
                if (sq <= bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        /// <summary>True when a and b are the same joint on the ground plane (within <see cref="JointEpsilon"/>).</summary>
        public static bool SameJoint(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz <= JointEpsilon * JointEpsilon;
        }

        /// <summary>
        /// TASKS 7.36: pieces laid from start towards end with the first piece's end exactly ON start (a snapped joint:
        /// it shares the existing post, no gap, no second pillar). Pieces keep their real length and touch end to end.
        /// endFixed (the end is snapped too, e.g. closing a loop): the run is ceil'd to reach end and the last piece is
        /// slid back so its far end lands exactly on end (one overlap inside the run, none at the joints).
        /// Otherwise the count is rounded and the run ends where the pieces end (see <see cref="LineEnds"/>).
        /// </summary>
        public static List<WallPiece> LayoutAnchored(Vector3 start, Vector3 end, float segmentLength, float gateLength, bool allowGate, bool endFixed, float fallbackYaw = 0f)
        {
            var pieces = new List<WallPiece>();
            if (segmentLength <= 0.01f) segmentLength = 1f;
            if (gateLength <= 0.01f) gateLength = segmentLength;

            Vector3 flat = end - start; flat.y = 0f;
            float length = flat.magnitude;
            float yaw = YawFor(start, end, fallbackYaw);
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

            int count = endFixed
                ? Mathf.CeilToInt(length / segmentLength - 0.02f)   // reach the fixed end (2% slack: no near-empty piece)
                : Mathf.RoundToInt(length / segmentLength);
            count = Mathf.Clamp(count, 1, MaxPieces);
            int gateIndex = allowGate && count >= MinSegmentsForGate ? count / 2 : -1;

            float along = 0f;
            for (int i = 0; i < count; i++)
            {
                float len = i == gateIndex ? gateLength : segmentLength;
                float centre = along + len * 0.5f;
                if (endFixed && i == count - 1 && length > 0.001f) centre = length - len * 0.5f;   // slide the last piece onto end
                if (endFixed && centre - len * 0.5f < 0f) centre = len * 0.5f;                       // never back past start
                Vector3 p = start + dir * centre;
                float t = length > 0.001f ? Mathf.Clamp01(centre / length) : 0f;
                p.y = Mathf.Lerp(start.y, end.y, t);
                pieces.Add(new WallPiece { Position = p, IsGate = i == gateIndex });
                along += len;
            }
            return pieces;
        }

        /// <summary>Outer ends of a laid run (first piece's back end, last piece's front end) along yaw.</summary>
        public static void LineEnds(IReadOnlyList<WallPiece> pieces, float yaw, float segmentLength, float gateLength, out Vector3 lineStart, out Vector3 lineEnd)
        {
            lineStart = lineEnd = Vector3.zero;
            if (pieces == null || pieces.Count == 0) return;
            var first = pieces[0];
            var last = pieces[pieces.Count - 1];
            PieceEnds(first.Position, yaw, first.IsGate ? gateLength : segmentLength, out lineStart, out _);
            PieceEnds(last.Position, yaw, last.IsGate ? gateLength : segmentLength, out _, out lineEnd);
        }

        /// <summary>Use the anchored layout when an end is snapped or the line continues a Shift chain; else the centred drag.</summary>
        public static List<WallPiece> LayoutFor(Vector3 start, Vector3 end, float segmentLength, float gateLength, bool allowGate,
            bool startSnapped, bool endSnapped, bool chained, float fallbackYaw = 0f)
        {
            if (startSnapped || chained) return LayoutAnchored(start, end, segmentLength, gateLength, allowGate, endSnapped, fallbackYaw);
            if (endSnapped)
            {
                // lay from the snapped end back to the press point, then flip into start->end order (same yaw)
                var back = LayoutAnchored(end, start, segmentLength, gateLength, allowGate, false, fallbackYaw + 180f);
                back.Reverse();
                return back;
            }
            return Layout(start, end, segmentLength, gateLength, allowGate, fallbackYaw);
        }

        /// <summary>How far (m) across a wall's long axis the cursor may be and still snap a gate onto it.</summary>
        public const float GateSnapTolerance = 2f;

        /// <summary>
        /// TASKS 5.2: gate prerequisite verdict for a gate that sits on a wall (a dragged line with walls, or a gate put on /
        /// converted from an existing wall). The gate's "requires: wall" is about having walls to put it in, so it is met
        /// by the wall the gate goes into, finished or not; any other problem (age, another missing building) still holds.
        /// prereqCode/missingId come from GameRules.BuildPrereqProblem (null code = no problem).
        /// </summary>
        public static bool GateAllowedOnWall(string prereqCode, string missingId)
        {
            if (prereqCode == null) return true;
            return prereqCode == ErrorCodes.MissingPrerequisite && IsWallId(missingId);
        }

        /// <summary>
        /// TASKS 5.2: index of the wall segment a gate placed at point snaps onto, or -1. A segment (centre, yaw; long
        /// along local +X, wallLength long) catches the point when it lies within half the length along it and within
        /// tolerance across it; the segment closest across wins.
        /// </summary>
        public static int SnapToWall(Vector3 point, IReadOnlyList<Vector3> wallCenters, IReadOnlyList<float> wallYaws, float wallLength, float tolerance)
        {
            if (wallCenters == null || wallYaws == null) return -1;
            int best = -1;
            float bestAcross = float.MaxValue;
            float halfLen = Mathf.Max(0.01f, wallLength) * 0.5f;
            int n = Mathf.Min(wallCenters.Count, wallYaws.Count);
            for (int i = 0; i < n; i++)
            {
                var rot = Quaternion.Euler(0f, wallYaws[i], 0f);
                Vector3 d = point - wallCenters[i]; d.y = 0f;
                float along = Mathf.Abs(Vector3.Dot(d, rot * Vector3.right));
                float across = Mathf.Abs(Vector3.Dot(d, rot * Vector3.forward));
                if (along > halfLen || across > tolerance) continue;
                if (across < bestAcross) { bestAcross = across; best = i; }
            }
            return best;
        }

        /// <summary>Total price of the pieces (gate charged as a gate).</summary>
        public static ResourceBag TotalCost(IReadOnlyList<WallPiece> pieces, ResourceBag wallCost, ResourceBag gateCost)
        {
            var sum = ResourceBag.Zero;
            if (pieces == null) return sum;
            for (int i = 0; i < pieces.Count; i++) sum = sum + (pieces[i].IsGate ? gateCost : wallCost);
            return sum;
        }

        /// <summary>
        /// Which pieces get placed: valid ones while the running total stays affordable, in line order.
        /// valid[i] = the spot is free; returns the indices to place.
        /// </summary>
        public static List<int> AffordablePrefix(IReadOnlyList<WallPiece> pieces, IReadOnlyList<bool> valid, ResourceBag have, ResourceBag wallCost, ResourceBag gateCost)
        {
            var take = new List<int>();
            var left = have;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (valid != null && i < valid.Count && !valid[i]) continue;
                var cost = pieces[i].IsGate ? gateCost : wallCost;
                if (!left.Covers(cost)) continue;   // e.g. no stone for the gate: the cheaper walls still go down
                left = left - cost;
                take.Add(i);
            }
            return take;
        }
    }
}
