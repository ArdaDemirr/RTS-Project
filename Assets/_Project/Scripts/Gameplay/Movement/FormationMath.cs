using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Emberfront.Core;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    public enum MilitaryFormation
    {
        Default = 0,       // AoE varsayılan taktik düzen: atlı yakın -> atlı menzilli -> yaya yakın -> yaya menzilli -> işçi
        Line = 1,          // Tek bir düz çizgi
        Box = 2,           // İçi dolu dikdörtgen
        Circle = 3,        // Komple bir daire
        HollowSquare = 4,  // İçi boş bir kare
        Flank = 5,         // Kanat
        Staggered = 6      // Dağınık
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
        public const float DefaultSpacing = 1.65f;    // clears foot selection ring diameter (1.44 m) with zero overlap (8.6)
        public const float MountedUnitSpacing = 2.65f;// clears mounted selection ring diameter (2.36 m) with zero overlap (8.6)
        public const float TierGap = 0.65f;           // extra tactical separation between front-to-back tiers in Default formation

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

        /// <summary>True for mounted units (cavalry, knight with Cavalry role, horse_archer, horse_rifleman).</summary>
        public static bool IsMounted(Unit u)
        {
            if (u == null) return false;
            if (u.Role == UnitRole.Cavalry) return true;
            if (string.IsNullOrEmpty(u.UnitId)) return false;
            string id = u.UnitId.ToLowerInvariant();
            return id.Contains("horse") || id == "cavalry";
        }

        /// <summary>True for ranged units (archer, rifleman, horse_archer, horse_rifleman, mage).</summary>
        public static bool IsRanged(Unit u)
        {
            if (u == null) return false;
            if (u.Role == UnitRole.Ranged || u.Role == UnitRole.Mage) return true;
            if (u.AttackRange >= 3.0f) return true;
            if (string.IsNullOrEmpty(u.UnitId)) return false;
            string id = u.UnitId.ToLowerInvariant();
            return id.Contains("archer") || id.Contains("rifle");
        }

        /// <summary>
        /// AoE-style 5-tier front-to-back hierarchy (7.10 / 8.6):
        /// 0 = Melee Cavalry (atlı kılıçlı/mızraklı: cavalry, knight)
        /// 1 = Ranged Cavalry (atlı tüfekli/okçu: horse_archer, horse_rifleman)
        /// 2 = Melee Infantry (yaya kılıçlı/mızraklı: spearman, swordsman)
        /// 3 = Ranged Infantry (yaya tüfekli/okçu: archer, rifleman, mage)
        /// 4 = Workers / Support (işçi)
        /// </summary>
        public static int FormationTier(Unit u)
        {
            if (u == null) return 2;
            if (u.Role == UnitRole.Worker) return 4;
            bool mounted = IsMounted(u);
            bool ranged = IsRanged(u);
            if (mounted) return ranged ? 1 : 0;
            return ranged ? 3 : 2;
        }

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

        /// <summary>
        /// Builds AoE-style tiered rectangular blocks for <see cref="MilitaryFormation.Default"/>:
        /// Melee Cavalry (0) -> Ranged Cavalry (1) -> Melee Infantry (2) -> Ranged Infantry (3) -> Workers (4),
        /// using mounted spacing for mounted rows and foot spacing for foot rows so selection rings never overlap.
        /// </summary>
        public static List<Vector3> DefaultTierSlots(IReadOnlyList<int> unitTiers, Vector3 center, Vector3 forward,
                                                     float footSpacing, float mountedSpacing, out int[] slotTiers)
        {
            int total = unitTiers.Count;
            slotTiers = new int[total];
            var slots = new List<Vector3>(total);
            if (total == 0) return slots;
            if (total == 1)
            {
                slots.Add(center);
                slotTiers[0] = unitTiers[0];
                return slots;
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            var counts = new int[5];
            for (int i = 0; i < total; i++)
            {
                int t = Mathf.Clamp(unitTiers[i], 0, 4);
                counts[t]++;
            }

            // Build rows from front (z = 0) toward back (z > 0 along -forward)
            var rawLocal = new List<(float x, float z, int tier)>(total);
            float cursorZ = 0f;
            float prevHalfDepth = 0f;
            bool hasPrevTier = false;

            for (int t = 0; t <= 4; t++)
            {
                int cCount = counts[t];
                if (cCount == 0) continue;

                bool mounted = (t == 0 || t == 1);
                float sp = mounted ? mountedSpacing : footSpacing;
                float halfDepth = sp * 0.5f;

                if (hasPrevTier)
                {
                    cursorZ += prevHalfDepth + halfDepth + TierGap;
                }

                int cols = mounted
                    ? Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(cCount * 2.0f)), 2, 6)
                    : Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(cCount * 2.2f)), 3, 8);
                if (cCount < cols) cols = cCount;
                int rows = Mathf.CeilToInt(cCount / (float)cols);

                for (int i = 0; i < cCount; i++)
                {
                    int r = i / cols;
                    int c = i % cols;
                    int inRow = Mathf.Min(cols, cCount - r * cols);
                    float x = (c - (inRow - 1) * 0.5f) * sp;
                    float z = cursorZ + r * sp;
                    rawLocal.Add((x, z, t));
                }

                cursorZ += (rows - 1) * sp;
                prevHalfDepth = halfDepth;
                hasPrevTier = true;
            }

            // Center the entire multi-tier block around target center along forward/back
            float midZ = cursorZ * 0.5f;
            for (int i = 0; i < rawLocal.Count; i++)
            {
                var item = rawLocal[i];
                slots.Add(center + right * item.x - forward * (item.z - midZ));
                slotTiers[i] = item.tier;
            }
            return slots;
        }

        /// <summary>Assigns each unit in tier t to the nearest slot belonging to tier t.</summary>
        public static int[] AssignByTier(IReadOnlyList<Vector3> unitPositions, IReadOnlyList<int> unitTiers,
                                         IReadOnlyList<Vector3> slots, IReadOnlyList<int> slotTiers)
        {
            int n = unitPositions.Count;
            var result = new int[n];
            for (int i = 0; i < n; i++) result[i] = -1;

            for (int t = 0; t <= 4; t++)
            {
                var us = new List<int>();
                var ss = new List<int>();
                for (int i = 0; i < n; i++) if (Mathf.Clamp(unitTiers[i], 0, 4) == t) us.Add(i);
                for (int s = 0; s < slots.Count; s++) if (slotTiers[s] == t) ss.Add(s);
                if (us.Count == 0 || ss.Count == 0) continue;

                var subPos = new List<Vector3>(us.Count);
                var subSlots = new List<Vector3>(ss.Count);
                for (int k = 0; k < us.Count; k++) subPos.Add(unitPositions[us[k]]);
                for (int k = 0; k < ss.Count; k++) subSlots.Add(slots[ss[k]]);

                int[] sub = AssignNearest(subPos, subSlots);
                for (int k = 0; k < us.Count; k++)
                    if (sub[k] >= 0) result[us[k]] = ss[sub[k]];
            }
            return result;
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
            var tiers = new int[count];
            bool anyMounted = false;
            Vector3 center = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = movers[i] != null ? movers[i].transform.position : target;
                positions.Add(p);
                center += p;
                var u = movers[i] != null ? movers[i].GetComponent<Unit>() : null;
                tiers[i] = FormationTier(u);
                if (IsMounted(u)) anyMounted = true;
            }
            center /= count;

            Vector3 fwd = forward ?? Facing(center, target, movers[0] != null ? movers[0].transform.forward : Vector3.forward);
            bool partOfGroup = groupSize > count && groupStart >= 0 && groupStart + count <= groupSize;
            float footSp = Mathf.Max(spacing, DefaultSpacing);
            float mountSp = Mathf.Max(spacing, MountedUnitSpacing);

            List<Vector3> slots;
            int[] slotOf;
            if (formation == MilitaryFormation.Default && !partOfGroup)
            {
                slots = DefaultTierSlots(tiers, target, fwd, footSp, mountSp, out int[] slotTiers);
                for (int i = 0; i < slots.Count; i++)
                    if (NavMesh.SamplePosition(slots[i], out NavMeshHit hit, 4.0f, NavMesh.AllAreas)) slots[i] = hit.position;
                slotOf = AssignByTier(positions, tiers, slots, slotTiers);
            }
            else
            {
                float effSp = anyMounted ? mountSp : footSp;
                slots = partOfGroup ? Slots(groupSize, target, fwd, effSp, formation, groupStart, count)
                                    : Slots(count, target, fwd, effSp, formation);
                for (int i = 0; i < slots.Count; i++)
                    if (NavMesh.SamplePosition(slots[i], out NavMeshHit hit, 4.0f, NavMesh.AllAreas)) slots[i] = hit.position;
                bool mixed = IsMixed(tiers);
                slotOf = mixed ? AssignByRole(positions, tiers, slots, fwd) : AssignNearest(positions, slots);
            }

            var marchers = new List<UnitMovement>(count);
            for (int i = 0; i < count; i++)
            {
                if (movers[i] == null || slotOf[i] < 0) continue;
                Vector3 slot = slots[slotOf[i]];
                var move = MovementOf(movers[i]);
                if (move != null)
                {
                    if (queue) move.QueueMoveTo(slot); else move.MoveTo(slot);
                    marchers.Add(move);
                }
                var combat = movers[i].GetComponent<UnitCombat>();
                if (combat != null) combat.SetGuardOrigin(slot);
            }

            // 7.10: common speed for the whole marching group (syncs any speed differences);
            // released automatically by attack orders, combat, arrival, stop, a new order or death.
            if (marchers.Count >= 2) MarchGroup.Form(marchers);
        }

        // ---- 7.10: mixed-army march (role ordering + common speed) ----

        /// <summary>Legacy 3-tier role rank: 0 = cavalry (front), 1 = infantry/others (middle), 2 = ranged/mage (back).</summary>
        public static int RoleRank(UnitRole role)
        {
            switch (role)
            {
                case UnitRole.Cavalry: return 0;
                case UnitRole.Ranged:
                case UnitRole.Mage: return 2;
                default: return 1;
            }
        }

        /// <summary>True when the ranks are not all the same (a pure group keeps the plain nearest assignment).</summary>
        public static bool IsMixed(IReadOnlyList<int> ranks)
        {
            for (int i = 1; i < ranks.Count; i++) if (ranks[i] != ranks[0]) return true;
            return false;
        }

        /// <summary>The march speed of a group: its slowest member.</summary>
        public static float CommonSpeed(IReadOnlyList<float> speeds)
        {
            float min = float.MaxValue;
            for (int i = 0; i < speeds.Count; i++) if (speeds[i] > 0f && speeds[i] < min) min = speeds[i];
            return min == float.MaxValue ? 0f : min;
        }

        /// <summary>
        /// Like <see cref="AssignNearest"/> but the front-most slots (largest distance along forward) go to rank 0,
        /// then rank 1, 2, 3, 4; inside a rank the nearest pairing is used. result[unitIndex] = slot index.
        /// </summary>
        public static int[] AssignByRole(IReadOnlyList<Vector3> unitPositions, IReadOnlyList<int> ranks, IReadOnlyList<Vector3> slots, Vector3 forward)
        {
            int n = unitPositions.Count;
            var result = new int[n];
            for (int i = 0; i < n; i++) result[i] = -1;

            var order = new List<int>(slots.Count);
            for (int s = 0; s < slots.Count; s++) order.Add(s);
            order.Sort((a, b) =>
            {
                int da = Mathf.RoundToInt(Vector3.Dot(slots[a], forward) * 100f);
                int db = Mathf.RoundToInt(Vector3.Dot(slots[b], forward) * 100f);
                return da != db ? db.CompareTo(da) : a.CompareTo(b);   // front first, stable
            });

            int next = 0;
            for (int rank = 0; rank <= 4; rank++)
            {
                var us = new List<int>();
                for (int i = 0; i < n; i++) if (ranks[i] == rank) us.Add(i);
                int take = Mathf.Min(us.Count, order.Count - next);
                if (take <= 0) continue;
                var subSlots = new List<Vector3>(take);
                var subPos = new List<Vector3>(us.Count);
                for (int k = 0; k < take; k++) subSlots.Add(slots[order[next + k]]);
                for (int k = 0; k < us.Count; k++) subPos.Add(unitPositions[us[k]]);
                int[] sub = AssignNearest(subPos, subSlots);
                for (int k = 0; k < us.Count; k++)
                    if (sub[k] >= 0) result[us[k]] = order[next + sub[k]];
                next += take;
            }
            return result;
        }

        /// <summary>
        /// Issuer side: a MoveCommand for the whole selection with unit ids sorted by their slot in ONE layout and the
        /// facing/group size filled in, so the parts CommandBus splits off (32 ids each) take consecutive slot ranges.
        /// </summary>
        public static MoveCommand BuildGroupMove(IReadOnlyList<Unit> units, Vector3 target, MilitaryFormation formation, float spacing, bool queue, Vector3 fallbackForward)
        {
            int n = units.Count;
            var positions = new List<Vector3>(n);
            var tiers = new int[n];
            bool anyMounted = false;
            Vector3 center = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = units[i] != null ? units[i].transform.position : target;
                positions.Add(p);
                center += p;
                tiers[i] = FormationTier(units[i]);
                if (IsMounted(units[i])) anyMounted = true;
            }
            if (n > 0) center /= n;
            Vector3 fwd = Facing(center, target, fallbackForward);

            float footSp = Mathf.Max(spacing, DefaultSpacing);
            float mountSp = Mathf.Max(spacing, MountedUnitSpacing);

            int[] slotOf;
            if (formation == MilitaryFormation.Default)
            {
                var slots = DefaultTierSlots(tiers, target, fwd, footSp, mountSp, out int[] slotTiers);
                slotOf = AssignByTier(positions, tiers, slots, slotTiers);
            }
            else
            {
                float effSp = anyMounted ? mountSp : footSp;
                var slots = Slots(n, target, fwd, effSp, formation);
                slotOf = IsMixed(tiers) ? AssignByRole(positions, tiers, slots, fwd) : AssignNearest(positions, slots);
            }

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
                case MilitaryFormation.Default:
                {
                    // Varsayılan AoE blok düzeni (when queried without per-unit tier info, e.g. split groups)
                    int columns = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(total * 1.8f)), 2, 10);
                    int rows = Mathf.CeilToInt((float)total / columns);
                    int r = index / columns;
                    int c = index % columns;
                    int inRow = Mathf.Min(columns, total - r * columns);
                    float xOffset = (c - (inRow - 1) * 0.5f) * spacing;
                    float zOffset = (r - (rows - 1) * 0.5f) * spacing;
                    return center + (right * xOffset) - (forward * zOffset);
                }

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
                    int inRow = Mathf.Min(columns, total - r * columns);
                    float xOffset = (c - (inRow - 1) * 0.5f) * spacing;
                    float zOffset = (r - (rows - 1) * 0.5f) * spacing;
                    return center + (right * xOffset) - (forward * zOffset);
                }

                case MilitaryFormation.Circle:
                {
                    // Komple bir daire (Full circular ring)
                    float effectiveSpacing = spacing * 1.12f;
                    float minRadius = spacing * 1.8f;
                    float radius = Mathf.Max(minRadius, (total * effectiveSpacing) / (2f * Mathf.PI));
                    float angle = (index * 360f / total) * Mathf.Deg2Rad;
                    return center + (right * (Mathf.Sin(angle) * radius)) + (forward * (Mathf.Cos(angle) * radius));
                }

                case MilitaryFormation.HollowSquare:
                {
                    // İçi boş bir kare (Hollow square perimeter)
                    if (total <= 4)
                    {
                        float halfS = spacing * 1.3f;
                        Vector3[] cSlots = new Vector3[] {
                            center - right * halfS + forward * halfS,
                            center + right * halfS + forward * halfS,
                            center + right * halfS - forward * halfS,
                            center - right * halfS - forward * halfS
                        };
                        return cSlots[index % 4];
                    }

                    int perSide = Mathf.CeilToInt((total + 4) / 4f);
                    float effectiveSpacing = spacing * 1.15f;
                    float minHalf = spacing * 1.5f;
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
                    float flankGap = spacing * 1.8f;
                    float sideSign = isLeftWing ? -1f : 1f;
                    int col = rank % 2;
                    int row = rank / 2;
                    float sideDist = flankGap + col * spacing;
                    return center + (right * (sideSign * sideDist)) - (forward * (row * spacing));
                }

                case MilitaryFormation.Staggered:
                {
                    // Dağınık / Seyrek dama tahtası (Dispersed)
                    int columns = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(total) * 1.3f));
                    int r = index / columns;
                    int c = index % columns;
                    float stagger = (r % 2 == 1) ? (spacing * 0.65f) : 0f;
                    float x = (c - (columns - 1) * 0.5f) * (spacing * 1.35f) + stagger;
                    float z = r * (spacing * 1.3f);
                    return center + (right * x) - (forward * z);
                }

                default:
                    return center;
            }
        }
    }

    /// <summary>
    /// 7.10: units of one move order walking at the slowest member's speed. Members apply <see cref="Speed"/> in
    /// UnitMovement.Update and restore their own speed when they leave (arrival, stop, new order, death) or the group is
    /// released (attack order / combat). Host/offline only; never replicated.
    /// </summary>
    public sealed class MarchGroup
    {
        private readonly List<UnitMovement> _members = new List<UnitMovement>();
        public float Speed { get; private set; }
        public int Count => _members.Count;

        /// <summary>Forms a group of 2+ movers (each leaves its previous group first); a single mover needs no sync.</summary>
        public static MarchGroup Form(IReadOnlyList<UnitMovement> movers)
        {
            if (movers.Count < 2) return null;
            var g = new MarchGroup();
            for (int i = 0; i < movers.Count; i++)
                if (movers[i] != null) { movers[i].JoinMarch(g); g._members.Add(movers[i]); }
            g.Recompute();
            return g;
        }

        internal void Remove(UnitMovement m)
        {
            _members.Remove(m);
            Recompute();
        }

        private void Recompute()
        {
            if (_members.Count < 2) { ReleaseAll(); return; }
            var speeds = new List<float>(_members.Count);
            for (int i = 0; i < _members.Count; i++) speeds.Add(_members[i].OwnSpeed);
            Speed = FormationMath.CommonSpeed(speeds);
        }

        /// <summary>
        /// Dynamic formation pacing speed for a specific member:
        /// - Members trailing behind their formation slot (e.g. cavalry after a 180° turn) accelerate up to OwnSpeed
        ///   so they swing swiftly to the front vanguard, then smoothly lock back to <see cref="Speed"/>.
        /// - Members temporarily ahead of the slowest unit's progress ease slightly (down to 78%) while the vanguard passes.
        /// </summary>
        public float SpeedFor(UnitMovement member)
        {
            if (member == null || Speed <= 0f || _members.Count < 2 || !member.HasActiveLeg) return Speed;

            // Reference remaining distance: the slowest active member's distance to its own formation slot.
            float slowestOwn = float.MaxValue;
            float refRem = -1f;
            for (int i = 0; i < _members.Count; i++)
            {
                var m = _members[i];
                if (m == null || !m.HasActiveLeg) continue;
                float rem = HorizontalDist(m.transform.position, m.CurrentLegTarget);
                if (m.OwnSpeed < slowestOwn - 0.05f || (Mathf.Abs(m.OwnSpeed - slowestOwn) <= 0.05f && rem > refRem))
                {
                    slowestOwn = m.OwnSpeed;
                    refRem = rem;
                }
            }
            if (refRem < 0f) return Speed;

            float myRem = HorizontalDist(member.transform.position, member.CurrentLegTarget);
            float lag = myRem - refRem;

            if (lag > 0.35f && member.OwnSpeed > Speed)
            {
                float t = Mathf.Clamp01((lag - 0.35f) / 2.5f);
                return Mathf.Lerp(Speed, member.OwnSpeed, t);
            }
            if (lag < -0.75f)
            {
                float t = Mathf.Clamp01((-lag - 0.75f) / 3.0f);
                return Mathf.Lerp(Speed, Speed * 0.78f, t);
            }
            return Speed;
        }

        private static float HorizontalDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Everyone back to their own speed (attack order / combat started).</summary>
        public void ReleaseAll()
        {
            var copy = _members.ToArray();
            _members.Clear();
            for (int i = 0; i < copy.Length; i++) if (copy[i] != null) copy[i].DropMarch(this);
        }
    }
}
