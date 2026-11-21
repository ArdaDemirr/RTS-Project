using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Emberfront.Core;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    public enum MilitaryFormation
    {
        Line,          // Tek bir düz çizgi
        Box,           // İçi dolu dikdörtgen
        Circle,        // Komple bir daire
        HollowSquare,  // İçi boş bir kare
        Flank,         // Kanat
        Staggered      // Dağınık
    }

    /// <summary>
    /// Formation layout shared by the issuing UI (SelectionManager orders unit ids by slot) and the host executor
    /// (CommandExecutor lays the slots out and moves the units). No UI dependency: runs on a headless host too.
    /// A selection larger than one command (CommandBus splits at 32) carries GroupSize/GroupStart/facing so every part
    /// takes its own range of ONE shared slot layout instead of forming up again around the same point.
    /// </summary>
    public static class FormationMath
    {
        public const int LineMaxPerRow = 12;          // a Line wider than this wraps into ranks (43 units were a 60 m row)
        public const float DefaultSpacing = 1.3f;   // matches SelectionManager.unitFormationSpacing in the scene

        /// <summary>Facing from the group centre to the target (flattened); fallback when they (almost) coincide.</summary>
        public static Vector3 Facing(Vector3 groupCenter, Vector3 target, Vector3 fallback)
        {
            Vector3 f = target - groupCenter;
            f.y = 0f;
            if (f.sqrMagnitude < 0.04f)
            {
                fallback.y = 0f;
                return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
            }
            return f.normalized;
        }

        public static float YawOf(Vector3 forward) => Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        public static Vector3 ForwardFromYaw(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        /// <summary>Pure slot positions [start, start+count) of a formation of groupSize units (no NavMesh snapping).</summary>
        public static List<Vector3> Slots(int groupSize, Vector3 center, Vector3 forward, float spacing, MilitaryFormation formation, int start = 0, int count = -1)
        {
            if (count < 0) count = groupSize - start;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            var slots = new List<Vector3>(Mathf.Max(0, count));
            for (int i = start; i < start + count && i < groupSize; i++)
                slots.Add(SlotOffset(i, groupSize, center, forward, right, spacing, formation));
            return slots;
        }

        /// <summary>Greedy nearest pairing (closest unit/slot pair first). result[unitIndex] = slot index.</summary>
        public static int[] AssignNearest(IReadOnlyList<Vector3> unitPositions, IReadOnlyList<Vector3> slots)
        {
            int n = unitPositions.Count;
            var result = new int[n];
            for (int i = 0; i < n; i++) result[i] = -1;
            var unitFree = new bool[n];
            var slotFree = new bool[slots.Count];
            for (int i = 0; i < n; i++) unitFree[i] = true;
            for (int i = 0; i < slots.Count; i++) slotFree[i] = true;

            int pairs = Mathf.Min(n, slots.Count);
            for (int k = 0; k < pairs; k++)
            {
                float best = float.MaxValue; int bu = -1, bs = -1;
                for (int u = 0; u < n; u++)
                {
                    if (!unitFree[u]) continue;
                    for (int s = 0; s < slots.Count; s++)
                    {
                        if (!slotFree[s]) continue;
                        float d = (unitPositions[u] - slots[s]).sqrMagnitude;
                        if (d < best) { best = d; bu = u; bs = s; }
                    }
                }
                if (bu < 0) break;
                result[bu] = bs; unitFree[bu] = false; slotFree[bs] = false;
            }
            return result;
        }

        /// <summary>
        /// Lays out the formation around target and sends each mover to its slot (Shift: queued as a waypoint) and sets
        /// its guard point. groupSize &gt; 0: these movers are part [groupStart, groupStart+count) of a larger selection.
        /// </summary>
        public static void Dispatch(IReadOnlyList<Component> movers, Vector3 target, MilitaryFormation formation, float spacing,
                                    bool queue = false, Vector3? forward = null, int groupSize = 0, int groupStart = 0)
        {
            int count = movers.Count;
            if (count == 0) return;

            var positions = new List<Vector3>(count);
            Vector3 center = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = movers[i] != null ? movers[i].transform.position : target;
                positions.Add(p);
                center += p;
            }
            center /= count;

            Vector3 fwd = forward ?? Facing(center, target, movers[0] != null ? movers[0].transform.forward : Vector3.forward);
            bool partOfGroup = groupSize > count && groupStart >= 0 && groupStart + count <= groupSize;
            var slots = partOfGroup ? Slots(groupSize, target, fwd, spacing, formation, groupStart, count)
                                    : Slots(count, target, fwd, spacing, formation);
            for (int i = 0; i < slots.Count; i++)
                if (NavMesh.SamplePosition(slots[i], out NavMeshHit hit, 4.0f, NavMesh.AllAreas)) slots[i] = hit.position;

            int[] slotOf = AssignNearest(positions, slots);
            for (int i = 0; i < count; i++)
            {
                if (movers[i] == null || slotOf[i] < 0) continue;
                Vector3 slot = slots[slotOf[i]];
                var move = MovementOf(movers[i]);
                if (move != null)
                {
                    if (queue) move.QueueMoveTo(slot); else move.MoveTo(slot);
                }
                var combat = movers[i].GetComponent<UnitCombat>();
                if (combat != null) combat.SetGuardOrigin(slot);
            }
        }

        /// <summary>
        /// Issuer side: a MoveCommand for the whole selection with unit ids sorted by their slot in ONE layout and the
        /// facing/group size filled in, so the parts CommandBus splits off (32 ids each) take consecutive slot ranges.
        /// </summary>
        public static MoveCommand BuildGroupMove(IReadOnlyList<Unit> units, Vector3 target, MilitaryFormation formation, float spacing, bool queue, Vector3 fallbackForward)
        {
            int n = units.Count;
            var positions = new List<Vector3>(n);
            Vector3 center = Vector3.zero;
            for (int i = 0; i < n; i++) { Vector3 p = units[i] != null ? units[i].transform.position : target; positions.Add(p); center += p; }
            if (n > 0) center /= n;
            Vector3 fwd = Facing(center, target, fallbackForward);

            var slots = Slots(n, target, fwd, spacing, formation);
            int[] slotOf = AssignNearest(positions, slots);
            var ordered = new EntityId[n];
            var filled = new bool[n];
            int extra = 0;
            for (int i = 0; i < n; i++)
            {
                int s = slotOf[i];
                if (s >= 0 && !filled[s]) { ordered[s] = EntityRegistry.IdOf(units[i]); filled[s] = true; }
            }
            for (int i = 0; i < n; i++)   // safety: anything unassigned fills the gaps
                if (slotOf[i] < 0) { while (extra < n && filled[extra]) extra++; if (extra < n) { ordered[extra] = EntityRegistry.IdOf(units[i]); filled[extra] = true; } }

            return new MoveCommand
            {
                Units = ordered, Target = target, Queue = queue, Formation = (byte)formation,
                GroupSize = (ushort)n, GroupStart = 0, HasFacing = true, FacingYaw = YawOf(fwd)
            };
        }

        static UnitMovement MovementOf(Component c)
        {
            if (c is Selectable s && s.Movement != null) return s.Movement;
            if (c is Unit u && u.Movement != null) return u.Movement;
            return c.GetComponent<UnitMovement>();
        }

        public static Vector3 SlotOffset(int index, int total, Vector3 center, Vector3 forward, Vector3 right, float spacing, MilitaryFormation formation)
        {
            if (total <= 1) return center;

            switch (formation)
            {
                case MilitaryFormation.Line:
                {
                    // Çizgi: one rank up to LineMaxPerRow wide, bigger groups stack into balanced ranks behind it
                    int rowsL = Mathf.CeilToInt(total / (float)LineMaxPerRow);
                    int colsL = Mathf.CeilToInt(total / (float)rowsL);
                    int rL = index / colsL;
                    int inRow = Mathf.Min(colsL, total - rL * colsL);   // the last rank may be short: centre it
                    float colOffset = (index % colsL - (inRow - 1) * 0.5f) * spacing;
                    float rowOffset = (rL - (rowsL - 1) * 0.5f) * spacing;
                    return center + (right * colOffset) - (forward * rowOffset);
                }

                case MilitaryFormation.Box:
                {
                    // İçi dolu dikdörtgen (Solid rectangle / ranks)
                    int columns = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(total * 1.5f)));
                    int rows = Mathf.CeilToInt((float)total / columns);
                    int r = index / columns;
                    int c = index % columns;
                    float xOffset = (c - (columns - 1) * 0.5f) * spacing;
                    float zOffset = (r - (rows - 1) * 0.5f) * spacing;
                    return center + (right * xOffset) - (forward * zOffset);
                }

                case MilitaryFormation.Circle:
                {
                    // Komple bir daire (Full circular ring with wide, spacious interior)
                    float effectiveSpacing = spacing * 1.45f;
                    float minRadius = spacing * 2.2f;
                    float radius = Mathf.Max(minRadius, (total * effectiveSpacing) / (2f * Mathf.PI));
                    float angle = (index * 360f / total) * Mathf.Deg2Rad;
                    return center + (right * (Mathf.Sin(angle) * radius)) + (forward * (Mathf.Cos(angle) * radius));
                }

                case MilitaryFormation.HollowSquare:
                {
                    // İçi boş bir kare (Hollow square perimeter with wide, open interior)
                    if (total <= 4)
                    {
                        float halfS = spacing * 1.6f;
                        Vector3[] cSlots = new Vector3[] {
                            center - right * halfS + forward * halfS,
                            center + right * halfS + forward * halfS,
                            center + right * halfS - forward * halfS,
                            center - right * halfS - forward * halfS
                        };
                        return cSlots[index % 4];
                    }

                    int perSide = Mathf.CeilToInt((total + 4) / 4f);
                    float effectiveSpacing = spacing * 1.45f;
                    float minHalf = spacing * 1.8f;
                    float sideLen = Mathf.Max(minHalf * 2f, (perSide - 1) * effectiveSpacing);
                    float half = sideLen * 0.5f;

                    int side = index / (perSide - 1);
                    int posOnSide = index % (perSide - 1);
                    float frac = (float)posOnSide / Mathf.Max(1, perSide - 1);

                    switch (side % 4)
                    {
                        case 0: return center + forward * half + right * Mathf.Lerp(-half, half, frac); // North
                        case 1: return center + right * half - forward * Mathf.Lerp(-half, half, frac); // East
                        case 2: return center - forward * half - right * Mathf.Lerp(-half, half, frac); // South
                        case 3: return center - right * half + forward * Mathf.Lerp(-half, half, frac); // West
                        default: return center;
                    }
                }

                case MilitaryFormation.Flank:
                {
                    // Kanat: Two wings on left and right with open center corridor
                    bool isLeftWing = (index % 2 == 0);
                    int rank = index / 2;
                    float flankGap = spacing * 2.4f;
                    float sideSign = isLeftWing ? -1f : 1f;
                    int col = rank % 2;
                    int row = rank / 2;
                    float sideDist = flankGap + col * (spacing * 1.0f);
                    return center + (right * (sideSign * sideDist)) - (forward * (row * spacing));
                }

                case MilitaryFormation.Staggered:
                {
                    // Dağınık / Seyrek dama tahtası (Dispersed)
                    int columns = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(total) * 1.3f));
                    int r = index / columns;
                    int c = index % columns;
                    float stagger = (r % 2 == 1) ? (spacing * 0.75f) : 0f;
                    float x = (c - (columns - 1) * 0.5f) * (spacing * 1.6f) + stagger;
                    float z = r * (spacing * 1.5f);
                    return center + (right * x) - (forward * z);
                }

                default:
                    return center;
            }
        }
    }
}
