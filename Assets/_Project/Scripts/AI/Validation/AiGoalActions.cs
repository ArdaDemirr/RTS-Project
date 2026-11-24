using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.AI.Validation
{
    /// <summary>
    /// Deterministic target resolution for the goal actions (RAID_ENEMY_VILLAGERS, SHIFT_TO_ECONOMY...), shared by validator
    /// and executor. The LLM only names the action; which unit/building/position it means is decided here from the
    /// issuer's own fog knowledge.
    /// </summary>
    public static class AiGoalActions
    {
        /// <summary>
        /// RAID: the visible enemy worker nearest to the raiding army wins; if none is visible but target_zone is a real zone,
        /// the army moves there. Otherwise INVALID_TARGET (INVALID_ZONE for an unknown zone).
        /// </summary>
        public static bool TryResolveRaid(PlayerSlot slot, AiAction a, out Unit worker, out Vector3 zoneCenter, out string code, out string message)
        {
            worker = null; zoneCenter = default; code = null; message = null;
            var units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            worker = AiWorldQuery.NearestVisibleEnemyWorker(slot, AiWorldQuery.Centroid(units));
            if (worker != null) return true;
            if (!string.IsNullOrEmpty(a.target_zone))
            {
                if (ZoneMap.TryGetCenter(a.target_zone, out zoneCenter)) return true;
                code = ErrorCodes.InvalidZone; message = $"unknown zone '{a.target_zone}'"; return false;
            }
            code = ErrorCodes.InvalidTarget;
            message = "no enemy worker is visible (give a target_zone to scout)";
            return false;
        }

        // ── Laya head actions ──

        /// <summary>One idle worker and the node it will gather.</summary>
        public struct GatherAssignment
        {
            public Unit Worker;
            public ResourceNode Node;
            /// <summary>Food fallback: a live huntable animal the worker attacks (then harvests the carcass). Node is null then.</summary>
            public Unit Animal;
        }

        /// <summary>
        /// GATHER_RESOURCE: count idle workers (default all) each go to the nearest explored, usable, non-full node of the type.
        /// SCHEMA_INVALID (resource_type missing/unknown), NO_WORKER (no idle worker), INVALID_TARGET (no such node explored).
        /// </summary>
        public static bool TryResolveGather(PlayerSlot slot, AiAction a, out List<GatherAssignment> result, out string code, out string message)
        {
            result = new List<GatherAssignment>(); code = null; message = null;
            if (string.IsNullOrEmpty(a.resource_type)) { code = ErrorCodes.SchemaInvalid; message = "resource_type is required for GATHER_RESOURCE"; return false; }
            if (!AiResourceTypes.TryParse(a.resource_type, out var type)) { code = ErrorCodes.SchemaInvalid; message = $"unknown resource_type '{a.resource_type}'"; return false; }

            var idle = AiWorldQuery.IdleWorkers(slot);
            if (idle.Count == 0) { code = ErrorCodes.NoWorker; message = "no idle worker"; return false; }
            var nodes = AiWorldQuery.GatherableNodes(slot, type);
            if (nodes.Count == 0 && type == ResourceType.Food) return ResolveHunt(idle, slot, a, result, out code, out message);
            if (nodes.Count == 0) { code = ErrorCodes.InvalidTarget; message = $"no explored {a.resource_type} node to gather"; return false; }

            // workers closest to any node go first, so a small count uses the best-placed ones
            var load = new Dictionary<ResourceNode, int>();
            var ranked = new List<KeyValuePair<Unit, float>>();
            foreach (var w in idle)
            {
                float best = float.MaxValue;
                foreach (var n in nodes) best = Mathf.Min(best, (n.transform.position - w.transform.position).sqrMagnitude);
                ranked.Add(new KeyValuePair<Unit, float>(w, best));
            }
            ranked.Sort((x, y) => x.Value.CompareTo(y.Value));

            int max = a.count ?? int.MaxValue;
            foreach (var kv in ranked)
            {
                if (result.Count >= max) break;
                var w = kv.Key;
                ResourceNode pick = null;
                float bd = float.MaxValue;
                foreach (var n in nodes)
                {
                    load.TryGetValue(n, out int planned);
                    if (n.ActiveWorkerCount + planned >= n.MaxWorkers) continue;
                    float d = (n.transform.position - w.transform.position).sqrMagnitude;
                    if (d < bd) { bd = d; pick = n; }
                }
                if (pick == null) continue;
                load.TryGetValue(pick, out int p);
                load[pick] = p + 1;
                result.Add(new GatherAssignment { Worker = w, Node = pick });
            }
            if (result.Count == 0) { code = ErrorCodes.InvalidTarget; message = $"every {a.resource_type} node is full"; return false; }
            return true;
        }

        const int MaxHuntersPerAnimal = 3;

        /// <summary>No farm/berries: idle workers hunt the visible huntable animals like a player right-click (attack, then they harvest the carcass).</summary>
        static bool ResolveHunt(List<Unit> idle, PlayerSlot slot, AiAction a, List<GatherAssignment> result, out string code, out string message)
        {
            code = null; message = null;
            var animals = AiWorldQuery.HuntableAnimals(slot);
            if (animals.Count == 0) { code = ErrorCodes.InvalidTarget; message = "no explored food node and no huntable animal in sight"; return false; }
            var load = new Dictionary<Unit, int>();
            int max = a.count ?? int.MaxValue;
            var ranked = new List<KeyValuePair<Unit, float>>();
            foreach (var w in idle)
            {
                float best = float.MaxValue;
                foreach (var an in animals) best = Mathf.Min(best, (an.transform.position - w.transform.position).sqrMagnitude);
                ranked.Add(new KeyValuePair<Unit, float>(w, best));
            }
            ranked.Sort((x, y) => x.Value.CompareTo(y.Value));
            foreach (var kv in ranked)
            {
                if (result.Count >= max) break;
                Unit pick = null;
                float bd = float.MaxValue;
                foreach (var an in animals)
                {
                    load.TryGetValue(an, out int planned);
                    if (planned >= MaxHuntersPerAnimal) continue;
                    float d = (an.transform.position - kv.Key.transform.position).sqrMagnitude;
                    if (d < bd) { bd = d; pick = an; }
                }
                if (pick == null) break;
                load.TryGetValue(pick, out int p);
                load[pick] = p + 1;
                result.Add(new GatherAssignment { Worker = kv.Key, Animal = pick });
            }
            if (result.Count == 0) { code = ErrorCodes.InvalidTarget; message = "no huntable animal in reach"; return false; }
            return true;
        }

        /// <summary>
        /// ASSIST_BUILD: the unfinished own building nearest to the idle workers; the count (default all) closest workers help.
        /// NO_WORKER (no idle worker), INVALID_TARGET (nothing under construction).
        /// </summary>
        public static bool TryResolveAssist(PlayerSlot slot, AiAction a, out Building site, out List<Unit> workers, out string code, out string message)
        {
            site = null; code = null; message = null;
            workers = AiWorldQuery.IdleWorkers(slot);
            if (workers.Count == 0) { code = ErrorCodes.NoWorker; message = "no idle worker to help build"; return false; }
            var sites = AiWorldQuery.UnfinishedOwnBuildings(slot);
            if (sites.Count == 0) { code = ErrorCodes.InvalidTarget; message = "no unfinished construction site"; return false; }
            var from = AiWorldQuery.Centroid(workers);
            float bd = float.MaxValue;
            foreach (var s in sites)
            {
                float d = (s.transform.position - from).sqrMagnitude;
                if (d < bd) { bd = d; site = s; }
            }
            AiWorldQuery.KeepClosest(workers, site.transform.position, a.count);
            return true;
        }

        /// <summary>Radius around the own base in which a visible enemy counts as attacking it.</summary>
        public const float BaseDefenseRadius = 40f;

        /// <summary>
        /// DEFEND_BASE: own military (not sheltered) go to the own base; a visible enemy in the base zone or within
        /// BaseDefenseRadius of the town center (nearest first) becomes the attack target, else they just move there.
        /// NO_UNITS, INVALID_ZONE (no own building to defend).
        /// </summary>
        public static bool TryResolveDefend(PlayerSlot slot, AiAction a, out List<Unit> units, out Unit enemy, out Vector3 basePos, out string code, out string message)
        {
            enemy = null; basePos = default; code = null; message = null;
            units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            units.RemoveAll(u => u.IsGarrisoned);
            if (units.Count == 0) { code = ErrorCodes.NoUnits; message = "no military units to defend with"; return false; }

            var anchor = AiWorldQuery.TownCenter(slot);
            if (anchor == null) foreach (var b in AiWorldQuery.OwnBuildings(slot, constructedOnly: false)) { anchor = b; break; }
            if (anchor == null) { code = ErrorCodes.InvalidZone; message = "no own base to defend"; return false; }
            basePos = anchor.transform.position;
            string zone = ZoneMap.ZoneOf(basePos);

            foreach (var e in AiWorldQuery.VisibleEnemyUnits(slot, basePos))
            {
                if (ZoneMap.ZoneOf(e.transform.position) == zone || (e.transform.position - basePos).sqrMagnitude <= BaseDefenseRadius * BaseDefenseRadius)
                { enemy = e; break; }
            }
            AiWorldQuery.KeepClosest(units, enemy != null ? enemy.transform.position : basePos, a.count);
            return true;
        }

        /// <summary>
        /// SCOUT: the fastest own military unit (else one worker, idle preferred) goes to the nearest never-seen zone;
        /// if every zone was seen at least a bit, to the least-explored one. Destination = zone center when unexplored,
        /// else the unexplored sample point of that zone nearest to the scout. NO_UNITS, INVALID_ZONE (all explored).
        /// </summary>
        public static bool TryResolveScout(PlayerSlot slot, out Unit scout, out string zone, out Vector3 dest, out string code, out string message)
        {
            scout = null; zone = null; dest = default; code = null; message = null;
            float bestSpeed = -1f;
            foreach (var u in AiWorldQuery.OwnUnits(slot))
            {
                if (u.IsGarrisoned || !AiWorldQuery.IsMilitary(u)) continue;
                if (u.CurrentMoveSpeed > bestSpeed) { bestSpeed = u.CurrentMoveSpeed; scout = u; }
            }
            if (scout == null)
            {
                foreach (var w in AiWorldQuery.Workers(slot))
                {
                    if (w.IsGarrisoned) continue;
                    if (scout == null || (AiWorldQuery.IsIdleWorker(w) && !AiWorldQuery.IsIdleWorker(scout))) scout = w;
                }
            }
            if (scout == null) { code = ErrorCodes.NoUnits; message = "no unit to scout with"; return false; }

            var from = scout.transform.position;
            float bestFrac = 2f, bestDist = float.MaxValue;
            foreach (var z in ZoneMap.Ids)
            {
                float frac = AiWorldQuery.ZoneExploredFraction(slot, z);
                if (frac >= 1f) continue;
                ZoneMap.TryGetCenter(z, out var zc);
                float d = (zc - from).sqrMagnitude;
                // a never-seen zone wins over partly seen ones; ties go to the nearest
                bool better = frac < bestFrac - 1e-4f || (Mathf.Abs(frac - bestFrac) <= 1e-4f && d < bestDist);
                if (frac <= 0f && bestFrac > 0f) better = true;
                else if (frac > 0f && bestFrac <= 0f) better = false;
                if (better) { bestFrac = frac; bestDist = d; zone = z; }
            }
            if (zone == null) { code = ErrorCodes.InvalidZone; message = "every zone is already explored"; return false; }

            ZoneMap.TryGetCenter(zone, out dest);
            if (AiWorldQuery.IsExplored(slot, dest))
            {
                float bd = float.MaxValue;
                foreach (var p in AiWorldQuery.ZoneSamples(zone))
                {
                    if (AiWorldQuery.IsExplored(slot, p)) continue;
                    float d = (p - from).sqrMagnitude;
                    if (d < bd) { bd = d; dest = p; }
                }
            }
            return true;
        }

        /// <summary>SHIFT_TO_ECONOMY as the TRAIN_UNIT it becomes: count workers, default 5.</summary>
        public static AiAction ShiftAsTrain(AiAction a) => new AiAction
        {
            action_type = AiActionTypes.TrainUnit,
            unit_type = "worker",
            count = a.count ?? AiPlanLimits.DefaultShiftVillagers,
            reason = a.reason
        };
    }
}
