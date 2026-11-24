using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.AI.Validation
{
    /// <summary>Verdict for one action of a plan.</summary>
    [Serializable]
    public class ActionCheck
    {
        public int Index;
        public AiAction Action;
        public bool Ok;
        public string ErrorCode;   // ErrorCodes.* or "OK"
        public string Message;
        public ResourceBag Cost;   // what this action spends (0 for MOVE_GROUP or when rejected before costing)
        public int Pop;            // population it adds (TRAIN_UNIT only)

        public override string ToString() => Ok ? $"#{Index} OK {Action}" : $"#{Index} {ErrorCode} {Action}: {Message}";
    }

    /// <summary>Result of validating a plan against the live game state for one player.</summary>
    public class PlanValidationReport
    {
        public PlayerSlot Slot;
        public ActionPlan Plan;
        /// <summary>False when the plan breaks action_plan.schema.json: then nothing of it may run.</summary>
        public bool SchemaOk;
        /// <summary>Plan-level problems (schema, total cost, total population).</summary>
        public readonly List<PlanIssue> PlanIssues = new List<PlanIssue>();
        public readonly List<ActionCheck> Actions = new List<ActionCheck>();
        public ResourceBag TotalCost;
        public int TotalPop;

        /// <summary>Everything passes: schema, every action and the plan totals.</summary>
        public bool IsValid
        {
            get
            {
                if (!SchemaOk || PlanIssues.Count > 0) return false;
                foreach (var a in Actions) if (!a.Ok) return false;
                return true;
            }
        }

        public int OkCount
        {
            get { int n = 0; foreach (var a in Actions) if (a.Ok) n++; return n; }
        }
    }

    /// <summary>
    /// Validation 1 (on receipt) and 2 (right before execution) of an AI ActionPlan against live state.
    /// Mirrors the host's checks in CommandExecutor / ProductionQueue / TechManager using GameRules, but the host still
    /// validates every resulting command again. Costs and population are accumulated in plan order, so a later action
    /// that would only be affordable without the earlier ones is rejected.
    /// </summary>
    public static class AiPlanValidator
    {
        /// <summary>Validates raw plan JSON (strict: unknown fields rejected) and then the game rules.</summary>
        public static PlanValidationReport ValidateJson(string planJson, PlayerSlot slot)
        {
            return Build(PlanSchemaCheck.CheckJson(planJson), slot);
        }

        public static PlanValidationReport Validate(ActionPlan plan, PlayerSlot slot)
        {
            return Build(PlanSchemaCheck.Check(plan), slot);
        }

        static PlanValidationReport Build(SchemaCheckResult schema, PlayerSlot slot)
        {
            var report = new PlanValidationReport { Slot = slot, Plan = schema.Plan, SchemaOk = schema.Ok };
            foreach (var issue in schema.Issues) if (issue.ActionIndex < 0) report.PlanIssues.Add(issue);

            var plan = schema.Plan;
            if (plan?.actions == null) return report;

            var player = PlayerState.Get(slot);
            var remaining = player != null ? player.Resources : ResourceBag.Zero;
            int planPop = 0;
            int queuedPop = player != null ? AiWorldQuery.QueuedPopulation(slot) : 0;
            var techsInPlan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < plan.actions.Count; i++)
            {
                var action = plan.actions[i];
                var check = new ActionCheck { Index = i, Action = action, Ok = true, ErrorCode = "OK", Message = string.Empty };
                report.Actions.Add(check);

                var schemaIssue = schema.FirstFor(i);
                if (schemaIssue.HasValue) { Fail(check, schemaIssue.Value.Code, schemaIssue.Value.Message); continue; }
                if (player == null) { Fail(check, ErrorCodes.InternalError, $"no player state for {slot}"); continue; }

                switch (action.action_type)
                {
                    case AiActionTypes.TrainUnit: CheckTrain(check, slot, player, queuedPop + planPop); break;
                    case AiActionTypes.Build: CheckBuild(check, slot, player); break;
                    case AiActionTypes.MoveGroup: CheckMove(check, slot); break;
                    case AiActionTypes.Research: CheckResearch(check, slot, player, techsInPlan); break;
                    case AiActionTypes.Garrison: CheckGarrison(check, slot); break;
                    case AiActionTypes.Ungarrison: CheckUngarrison(check, slot); break;
                    case AiActionTypes.RaidEnemyVillagers: CheckRaid(check, slot); break;
                    case AiActionTypes.AttackTownCenter: CheckAttackTownCenter(check, slot); break;
                    case AiActionTypes.ExpandTerritory: CheckExpand(check, slot, player); break;
                    case AiActionTypes.ShiftToEconomy: CheckShift(check, slot, player, queuedPop + planPop); break;
                    case AiActionTypes.GatherResource: CheckGather(check, slot); break;
                    case AiActionTypes.AssistBuild: CheckAssist(check, slot); break;
                    case AiActionTypes.DefendBase: CheckDefend(check, slot); break;
                    case AiActionTypes.Scout: CheckScout(check, slot); break;
                    default: Fail(check, ErrorCodes.UnknownAction, action.action_type); break;
                }

                // plan totals count every costed action; the running budget only the accepted ones
                report.TotalCost += check.Cost;
                report.TotalPop += check.Pop;
                if (!check.Ok) continue;
                if (!remaining.Covers(check.Cost))
                {
                    Fail(check, ErrorCodes.InsufficientResources, $"gereken {Fmt(check.Cost)}, önceki eylemlerden sonra kalan {Fmt(remaining)}");
                    continue;
                }
                remaining -= check.Cost;
                planPop += check.Pop;
                if (action.action_type == AiActionTypes.Research) techsInPlan.Add(action.tech_id);
            }

            if (player != null)
            {
                if (!player.Resources.Covers(report.TotalCost))
                    report.PlanIssues.Add(new PlanIssue(-1, ErrorCodes.InsufficientResources,
                        $"Plan maliyeti: {Fmt(report.TotalCost)}, eldeki: {Fmt(player.Resources)}"));
                if (report.TotalPop > 0 && player.Population + queuedPop + report.TotalPop > player.PopCap)
                    report.PlanIssues.Add(new PlanIssue(-1, ErrorCodes.PopCapExceeded,
                        $"plan adds {report.TotalPop} pop, {player.Population + queuedPop}/{player.PopCap} used or queued"));
            }
            return report;
        }

        // ── per action ─────────────────────────────────────────────────────

        static void CheckTrain(ActionCheck c, PlayerSlot slot, PlayerState player, int reservedPop)
        {
            var a = c.Action;
            if (string.IsNullOrEmpty(a.unit_type)) { Fail(c, ErrorCodes.UnknownDefId, "unit_type is required for TRAIN_UNIT"); return; }
            if (!GameDatabase.TryGetUnit(a.unit_type, out var def)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }
            int count = a.CountOrOne;
            c.Cost = GameRules.UnitCost(def, count);
            c.Pop = def.pop * count;

            if (AiWorldQuery.QueuesThatTrain(slot, def.id).Count == 0)
                { Fail(c, ErrorCodes.MissingBuilding, $"no finished building that trains {def.id} (needs {def.trained_at})"); return; }
            if (!GameRules.AgeAllows(player, def)) { Fail(c, ErrorCodes.AgeTooLow, $"{def.id} needs age {def.age}"); return; }
            if (!GameRules.CanAfford(player, c.Cost)) { Fail(c, ErrorCodes.InsufficientResources, $"{count}x {def.id}: maliyet {Fmt(c.Cost)}, eldeki {Fmt(player.Resources)}"); return; }
            if (!GameRules.HasPopulationCapacity(player, def, count, reservedPop))
                Fail(c, ErrorCodes.PopCapExceeded, $"{count}x {def.id} needs {c.Pop} pop, {player.Population + reservedPop}/{player.PopCap} used or queued");
        }

        static void CheckBuild(ActionCheck c, PlayerSlot slot, PlayerState player)
        {
            var a = c.Action;
            if (string.IsNullOrEmpty(a.building_type)) { Fail(c, ErrorCodes.UnknownDefId, "building_type is required for BUILD"); return; }
            if (!GameDatabase.TryGetBuilding(a.building_type, out var def)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown building '{a.building_type}'"); return; }
            int count = a.CountOrOne;
            c.Cost = BuildCost(def) * count;

            if (player.Age < def.age) { Fail(c, ErrorCodes.AgeTooLow, $"{def.id} needs age {def.age}"); return; }
            if (!GameRules.BuildPrereqMet(player, def)) { Fail(c, ErrorCodes.MissingBuilding, $"{def.id} requires {string.Join(", ", def.requires)}"); return; }
            if (!string.IsNullOrEmpty(a.target_zone) && !IsZone(a.target_zone)) { Fail(c, ErrorCodes.InvalidZone, $"unknown zone '{a.target_zone}'"); return; }
            if (BuildingPlacementManager.Instance != null && AiWorldQuery.FindPlacementEntry(def.id) == null)
                { Fail(c, ErrorCodes.NoPlacement, $"{def.id} has no placeable prefab in this scene"); return; }
            if (!GameRules.CanAfford(player, c.Cost)) { Fail(c, ErrorCodes.InsufficientResources, $"{count}x {def.id}: maliyet {Fmt(c.Cost)}, eldeki {Fmt(player.Resources)}"); return; }
            if (AiWorldQuery.Workers(slot).Count == 0) { Fail(c, ErrorCodes.NoWorker, "no living worker to build it"); return; }

            // same search as the executor: needs a free spot on ground the player has explored
            var placement = BuildingPlacementManager.Instance;
            var entry = AiWorldQuery.FindPlacementEntry(def.id);
            if (placement == null || entry == null) return;
            if (!AiPlacementSearch.TryGetAnchor(slot, a, out var anchor))
                { Fail(c, ErrorCodes.NoPlacement, "no town center to build near"); return; }
            bool hasZone = !AiPlacementSearch.UsesBaseZone(a);
            var padded = new UnityEngine.Vector2Int(entry.size.x + AiPlacementSearch.FootprintPadding, entry.size.y + AiPlacementSearch.FootprintPadding);
            var rot = UnityEngine.Quaternion.Euler(0f, placement.FixedPlacementYAngle, 0f);
            float spacing = System.Math.Max(entry.size.x, entry.size.y) + AiPlacementSearch.FootprintPadding;
            if (!AiPlacementSearch.TryFindSpot(placement, slot, anchor, padded, new UnityEngine.Vector2(entry.size.x, entry.size.y), rot,
                                               hasZone ? a.target_zone : null, null, spacing, out _))
                Fail(c, ErrorCodes.NoPlacement, $"no free explored spot for {def.id} near {(hasZone ? a.target_zone : "the town center")}");
        }

        static void CheckMove(ActionCheck c, PlayerSlot slot)
        {
            var a = c.Action;
            if (string.IsNullOrEmpty(a.target_zone)) { Fail(c, ErrorCodes.InvalidZone, "target_zone is required for MOVE_GROUP"); return; }
            if (!IsZone(a.target_zone)) { Fail(c, ErrorCodes.InvalidZone, $"unknown zone '{a.target_zone}'"); return; }
            if (!string.IsNullOrEmpty(a.unit_type) && !GameDatabase.TryGetUnit(a.unit_type, out _))
                { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }
            if (AiWorldQuery.UnitsForMove(slot, a.unit_type).Count == 0)
                Fail(c, ErrorCodes.NoUnits, string.IsNullOrEmpty(a.unit_type) ? "no military units to move" : $"no own {a.unit_type} units");
        }

        static void CheckResearch(ActionCheck c, PlayerSlot slot, PlayerState player, HashSet<string> techsInPlan)
        {
            var a = c.Action;
            if (string.IsNullOrEmpty(a.tech_id)) { Fail(c, ErrorCodes.UnknownDefId, "tech_id is required for RESEARCH"); return; }
            if (!GameDatabase.TryGetTech(a.tech_id, out var def)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown tech '{a.tech_id}'"); return; }
            c.Cost = def.CostBag;

            if (AiWorldQuery.HasTech(slot, player, def.id)) { Fail(c, ErrorCodes.AlreadyResearched, $"{def.id} is already researched"); return; }
            if (AiWorldQuery.IsTechQueued(slot, def.id) || techsInPlan.Contains(def.id)) { Fail(c, ErrorCodes.AlreadyResearched, $"{def.id} is already queued"); return; }
            if (player.Age < def.requires_age) { Fail(c, ErrorCodes.AgeTooLow, $"{def.id} needs age {def.requires_age}"); return; }
            if (AiWorldQuery.QueuesThatResearch(slot, def.id).Count == 0)
                { Fail(c, ErrorCodes.MissingBuilding, $"no finished {def.researched_at} to research {def.id}"); return; }
            if (def.requires != null)
                foreach (var req in def.requires)
                    if (!string.IsNullOrEmpty(req) && !AiWorldQuery.HasTech(slot, player, req) && !player.HasRequiredBuilding(req))
                        { Fail(c, ErrorCodes.MissingPrerequisite, $"{def.id} requires {req}"); return; }
            if (!GameRules.CanAfford(player, c.Cost)) Fail(c, ErrorCodes.InsufficientResources, $"{def.id}: maliyet {Fmt(c.Cost)}, eldeki {Fmt(player.Resources)}");
        }

        /// <summary>Codes: UNKNOWN_DEF_ID (bad id), INVALID_TARGET (building cannot garrison), MISSING_BUILDING (none built), QUEUE_FULL (garrison full), NO_UNITS.</summary>
        static void CheckGarrison(ActionCheck c, PlayerSlot slot)
        {
            var a = c.Action;
            if (!CheckGarrisonBuildingType(c, slot, out var buildings)) return;
            if (!string.IsNullOrEmpty(a.unit_type) && !GameDatabase.TryGetUnit(a.unit_type, out _))
                { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }

            bool anyRoom = false;
            foreach (var b in buildings) if (AiWorldQuery.GarrisonFreeSlots(b) > 0) { anyRoom = true; break; }
            if (!anyRoom) { Fail(c, ErrorCodes.QueueFull, $"every {a.building_type} is full"); return; }

            if (AiWorldQuery.UnitsForGarrison(slot, a.unit_type).Count == 0)
                Fail(c, ErrorCodes.NoUnits, string.IsNullOrEmpty(a.unit_type) ? "no free workers to garrison" : $"no own {a.unit_type} units outside a garrison");
        }

        static void CheckUngarrison(ActionCheck c, PlayerSlot slot)
        {
            if (!CheckGarrisonBuildingType(c, slot, out var buildings)) return;
            foreach (var b in buildings) if (AiWorldQuery.GarrisonCount(b) > 0) return;
            Fail(c, ErrorCodes.InvalidTarget, $"no units are garrisoned in your {c.Action.building_type}");
        }

        static bool CheckGarrisonBuildingType(ActionCheck c, PlayerSlot slot, out List<Building> buildings)
        {
            var a = c.Action;
            buildings = null;
            if (string.IsNullOrEmpty(a.building_type)) { Fail(c, ErrorCodes.UnknownDefId, $"building_type is required for {a.action_type}"); return false; }
            if (!GameDatabase.TryGetBuilding(a.building_type, out _)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown building '{a.building_type}'"); return false; }
            if (BuildingGarrison.GetCapacityFor(Building.NormalizeBuildingId(a.building_type)) <= 0)
                { Fail(c, ErrorCodes.InvalidTarget, $"{a.building_type} cannot garrison units (only town_center, watch_tower, castle)"); return false; }
            buildings = AiWorldQuery.GarrisonBuildings(slot, a.building_type);
            if (buildings.Count == 0) { Fail(c, ErrorCodes.MissingBuilding, $"no finished {a.building_type}"); return false; }
            return true;
        }

        // ── goal-oriented actions (targets are resolved by the game, see AiGoalActions) ──

        /// <summary>RAID_ENEMY_VILLAGERS. NO_UNITS (no military), INVALID_ZONE (bad target_zone), INVALID_TARGET (no visible enemy worker and no zone fallback).</summary>
        static void CheckRaid(ActionCheck c, PlayerSlot slot)
        {
            var a = c.Action;
            if (!string.IsNullOrEmpty(a.target_zone) && !IsZone(a.target_zone)) { Fail(c, ErrorCodes.InvalidZone, $"unknown zone '{a.target_zone}'"); return; }
            if (!string.IsNullOrEmpty(a.unit_type) && !GameDatabase.TryGetUnit(a.unit_type, out _)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }
            if (AiWorldQuery.UnitsForMove(slot, a.unit_type).Count == 0) { Fail(c, ErrorCodes.NoUnits, "no military units to raid with"); return; }
            if (!AiGoalActions.TryResolveRaid(slot, a, out _, out _, out var code, out var msg)) Fail(c, code, msg);
        }

        /// <summary>ATTACK_TOWN_CENTER. NO_UNITS, INVALID_TARGET (no enemy town center seen yet).</summary>
        static void CheckAttackTownCenter(ActionCheck c, PlayerSlot slot)
        {
            var a = c.Action;
            if (!string.IsNullOrEmpty(a.unit_type) && !GameDatabase.TryGetUnit(a.unit_type, out _)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }
            var units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            if (units.Count == 0) { Fail(c, ErrorCodes.NoUnits, "no military units to attack with"); return; }
            if (AiWorldQuery.KnownEnemyTownCenters(slot, AiWorldQuery.Centroid(units)).Count == 0)
                Fail(c, ErrorCodes.InvalidTarget, "no enemy town center seen or explored yet");
        }

        /// <summary>EXPAND_TERRITORY = BUILD in a free explored zone. Codes: UNKNOWN_DEF_ID, INVALID_ZONE, INVALID_TARGET (enemy zone), NO_PLACEMENT, INSUFFICIENT_RESOURCES, NO_WORKER, AGE_TOO_LOW, MISSING_BUILDING.</summary>
        static void CheckExpand(ActionCheck c, PlayerSlot slot, PlayerState player)
        {
            if (!AiPlacementSearch.TryResolveExpansion(slot, c.Action, out var resolved, out var code, out var msg)) { Fail(c, code, msg); return; }
            var tmp = new ActionCheck { Index = c.Index, Action = resolved, Ok = true, ErrorCode = "OK", Message = string.Empty };
            CheckBuild(tmp, slot, player);
            c.Cost = tmp.Cost;
            if (!tmp.Ok) Fail(c, tmp.ErrorCode, tmp.Message);
        }

        /// <summary>SHIFT_TO_ECONOMY = train count (default 5) workers at the own town centers, same rules as TRAIN_UNIT.</summary>
        static void CheckShift(ActionCheck c, PlayerSlot slot, PlayerState player, int reservedPop)
        {
            var tmp = new ActionCheck { Index = c.Index, Action = AiGoalActions.ShiftAsTrain(c.Action), Ok = true, ErrorCode = "OK", Message = string.Empty };
            CheckTrain(tmp, slot, player, reservedPop);
            c.Cost = tmp.Cost;
            c.Pop = tmp.Pop;
            if (!tmp.Ok) Fail(c, tmp.ErrorCode, tmp.Message);
        }

        /// <summary>GATHER_RESOURCE. SCHEMA_INVALID (resource_type missing), NO_WORKER (no idle worker), INVALID_TARGET (no explored usable node).</summary>
        static void CheckGather(ActionCheck c, PlayerSlot slot)
        {
            if (!AiGoalActions.TryResolveGather(slot, c.Action, out _, out var code, out var msg)) Fail(c, code, msg);
        }

        /// <summary>ASSIST_BUILD. NO_WORKER (no idle worker), INVALID_TARGET (no unfinished own construction).</summary>
        static void CheckAssist(ActionCheck c, PlayerSlot slot)
        {
            if (!AiGoalActions.TryResolveAssist(slot, c.Action, out _, out _, out var code, out var msg)) Fail(c, code, msg);
        }

        /// <summary>DEFEND_BASE. NO_UNITS (no military), INVALID_ZONE (no own base to defend).</summary>
        static void CheckDefend(ActionCheck c, PlayerSlot slot)
        {
            var a = c.Action;
            if (!string.IsNullOrEmpty(a.unit_type) && !GameDatabase.TryGetUnit(a.unit_type, out _)) { Fail(c, ErrorCodes.UnknownDefId, $"unknown unit '{a.unit_type}'"); return; }
            if (!AiGoalActions.TryResolveDefend(slot, a, out _, out _, out _, out var code, out var msg)) Fail(c, code, msg);
        }

        /// <summary>SCOUT. NO_UNITS (no military and no worker), INVALID_ZONE (nothing left unexplored).</summary>
        static void CheckScout(ActionCheck c, PlayerSlot slot)
        {
            if (!AiGoalActions.TryResolveScout(slot, out _, out _, out _, out var code, out var msg)) Fail(c, code, msg);
        }

        // ── helpers ────────────────────────────────────────────────────────

        /// <summary>What a BUILD really spends: the placement entry's CostBag (= buildings.json price) when the scene has a catalog, else GameData.</summary>
        public static ResourceBag BuildCost(BuildingDef def)
        {
            var placement = BuildingPlacementManager.Instance;
            if (placement != null)
            {
                if (!placement.DeductsResources) return ResourceBag.Zero;
                var entry = AiWorldQuery.FindPlacementEntry(def.id);
                if (entry != null) return entry.CostBag;
            }
            return def.CostBag;
        }

        public static bool IsZone(string zoneId)
        {
            var ids = ZoneMap.Ids;
            for (int i = 0; i < ids.Count; i++) if (ids[i] == zoneId) return true;
            return false;
        }

        static void Fail(ActionCheck c, string code, string message)
        {
            c.Ok = false;
            c.ErrorCode = code;
            c.Message = message;
        }

        static string Fmt(ResourceBag b) => $"{b.Food} Yiyecek, {b.Wood} Odun, {b.Gold} Altın, {b.Stone} Taş";
    }
}
