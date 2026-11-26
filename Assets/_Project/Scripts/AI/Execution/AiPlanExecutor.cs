using System;
using System.Collections.Generic;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.AI.Execution
{
    /// <summary>What happened to one action of an approved plan.</summary>
    [Serializable]
    public class ActionExecution
    {
        public int Index;
        public AiAction Action;
        /// <summary>At least one command went to CommandBus.Submit.</summary>
        public bool Submitted;
        /// <summary>Offline/host: the executor's verdict was seen and every command passed. Null when not known (online client).</summary>
        public bool? HostAccepted;
        public string ErrorCode;   // validation or host error, "OK" otherwise
        public string Message;
        public readonly List<GameCommand> Commands = new List<GameCommand>();

        public override string ToString() => Submitted
            ? $"#{Index} {Action} sent ({Commands.Count} cmd){(HostAccepted == false ? $", host rejected: {ErrorCode} {Message}" : "")}"
            : $"#{Index} {Action} skipped: {ErrorCode} {Message}";
    }

    public class PlanExecutionReport
    {
        public PlanValidationReport Validation;   // validation 2 (right before execution)
        public readonly List<ActionExecution> Actions = new List<ActionExecution>();

        public int SubmittedCount
        {
            get { int n = 0; foreach (var a in Actions) if (a.Submitted) n++; return n; }
        }
    }

    /// <summary>
    /// Turns an approved ActionPlan into ordinary GameCommands. It validates the plan again against the current state
    /// (validation 2) and submits only the actions that pass, through CommandBus.Submit, the same path as mouse orders,
    /// so the host checks ownership, fog, cost, queue and placement once more. Free text is never read here.
    /// </summary>
    public static class AiPlanExecutor
    {
        const int MaxGarrisonUnitsPerCommand = 32;   // GarrisonCommand.Write sends at most 32 unit ids
        const int BuildFootprintPadding = AiPlacementSearch.FootprintPadding;

        public static PlanExecutionReport Execute(ActionPlan plan, PlayerSlot slot)
        {
            var report = new PlanExecutionReport();

            // CommandBus stamps GameAuthority.LocalSlot as the issuer: a plan for another slot cannot be sent from here
            if (slot != GameAuthority.LocalSlot)
            {
                if (plan?.actions != null)
                    for (int i = 0; i < plan.actions.Count; i++)
                        report.Actions.Add(new ActionExecution
                        {
                            Index = i, Action = plan.actions[i], ErrorCode = ErrorCodes.NotOwner,
                            Message = $"plan is for {slot}, this machine plays {GameAuthority.LocalSlot}"
                        });
                return report;
            }

            report.Validation = AiPlanValidator.Validate(plan, slot);   // validation 2: state may have changed since approval
            if (!report.Validation.SchemaOk)
            {
                AddSkippedAll(report, ErrorCodes.SchemaInvalid, "plan breaks the action schema; nothing executed");
                return report;
            }

            var usedSpots = new List<Vector3>();
            foreach (var check in report.Validation.Actions)
            {
                var exec = new ActionExecution { Index = check.Index, Action = check.Action, ErrorCode = check.ErrorCode, Message = check.Message };
                report.Actions.Add(exec);
                if (!check.Ok) continue;

                List<GameCommand> commands;
                string failCode, failMessage;
                switch (check.Action.action_type)
                {
                    case AiActionTypes.TrainUnit: commands = BuildTrain(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.Research: commands = BuildResearch(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.MoveGroup: commands = BuildMove(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.Garrison: commands = BuildGarrison(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.Ungarrison: commands = BuildUngarrison(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.RaidEnemyVillagers: commands = BuildRaid(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.AttackTownCenter: commands = BuildAttackTownCenter(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.ExpandTerritory: commands = BuildExpand(check.Action, slot, usedSpots, out failCode, out failMessage); break;
                    case AiActionTypes.ShiftToEconomy: commands = BuildShift(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.GatherResource: commands = BuildGather(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.AssistBuild: commands = BuildAssist(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.DefendBase: commands = BuildDefend(check.Action, slot, out failCode, out failMessage); break;
                    case AiActionTypes.Scout: commands = BuildScout(slot, out failCode, out failMessage); break;
                    case AiActionTypes.Build: commands = BuildBuild(check.Action, slot, usedSpots, out failCode, out failMessage); break;
                    default: commands = null; failCode = ErrorCodes.UnknownAction; failMessage = check.Action.action_type; break;
                }

                if (commands == null || commands.Count == 0)
                {
                    exec.ErrorCode = failCode ?? ErrorCodes.InternalError;
                    exec.Message = failMessage ?? "no command produced";
                    continue;
                }
                Submit(exec, commands);
            }
            return report;
        }

        static void AddSkippedAll(PlanExecutionReport report, string code, string message)
        {
            foreach (var check in report.Validation.Actions)
                report.Actions.Add(new ActionExecution
                {
                    Index = check.Index, Action = check.Action,
                    ErrorCode = check.Ok ? code : check.ErrorCode,
                    Message = check.Ok ? message : check.Message
                });
        }

        /// <summary>Submits through the single command path and, offline/host, records the executor's verdict.</summary>
        static void Submit(ActionExecution exec, List<GameCommand> commands)
        {
            var results = new List<CommandResult>();
            Action<GameCommand, CommandResult> listener = (cmd, result) => results.Add(result);
            CommandBus.OnResult += listener;
            try
            {
                // online client: space the commands out (host rate limit); offline/host answers synchronously
                bool paced = GameAuthority.IsOnline && !GameAuthority.IsAuthority;
                if (paced) CommandPacerPump.Ensure();
                foreach (var cmd in commands)
                {
                    if (paced) CommandPacerPump.Pacer.Enqueue(cmd);
                    else CommandBus.Submit(cmd);
                    exec.Commands.Add(cmd);
                }
            }
            finally { CommandBus.OnResult -= listener; }

            exec.Submitted = exec.Commands.Count > 0;
            exec.ErrorCode = "OK";
            exec.Message = string.Empty;
            if (results.Count == 0) return;   // online client: the host answers later
            exec.HostAccepted = true;
            foreach (var r in results)
            {
                if (r.Ok) continue;
                exec.HostAccepted = false;
                exec.ErrorCode = r.Code;
                exec.Message = r.Message;
                break;
            }
        }

        // ── command builders ───────────────────────────────────────────────

        static List<GameCommand> BuildTrain(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var queues = AiWorldQuery.QueuesThatTrain(slot, a.unit_type);   // shortest queue first
            if (queues.Count == 0) { code = ErrorCodes.MissingBuilding; msg = $"no building trains {a.unit_type}"; return null; }
            string unitId = GameDatabase.TryGetUnit(a.unit_type, out var def) ? def.id : a.unit_type;
            return new List<GameCommand>
            {
                new TrainCommand { Building = EntityRegistry.IdOf(queues[0].GetComponent<Building>()), UnitDefId = unitId, Count = a.CountOrOne }
            };
        }

        static List<GameCommand> BuildResearch(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var queues = AiWorldQuery.QueuesThatResearch(slot, a.tech_id);
            if (queues.Count == 0) { code = ErrorCodes.MissingBuilding; msg = $"no building researches {a.tech_id}"; return null; }
            string techId = GameDatabase.TryGetTech(a.tech_id, out var def) ? def.id : a.tech_id;
            return new List<GameCommand>
            {
                new ResearchCommand { Building = EntityRegistry.IdOf(queues[0].GetComponent<Building>()), TechId = techId }
            };
        }

        static List<GameCommand> BuildMove(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            if (!ZoneMap.TryGetCenter(a.target_zone, out var center)) { code = ErrorCodes.InvalidZone; msg = a.target_zone; return null; }
            var units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            if (units.Count == 0) { code = ErrorCodes.NoUnits; msg = "no units to move"; return null; }
            if (a.count.HasValue && a.count.Value < units.Count)
            {
                units.Sort((u1, u2) => (u1.transform.position - center).sqrMagnitude.CompareTo((u2.transform.position - center).sqrMagnitude));
                units.RemoveRange(a.count.Value, units.Count - a.count.Value);   // the closest ones go
            }
            return new List<GameCommand> { new MoveCommand { Units = EntityRegistry.IdsOf(units), Target = center, Queue = false } };
        }

        // ── goal-oriented actions: the game picks targets, the plan only names the goal ──

        /// <summary>RAID: military (never workers) attack the nearest visible enemy worker; none visible = move to target_zone.</summary>
        static List<GameCommand> BuildRaid(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            if (units.Count == 0) { code = ErrorCodes.NoUnits; msg = "no military units to raid with"; return null; }
            if (!AiGoalActions.TryResolveRaid(slot, a, out var worker, out var zoneCenter, out code, out msg)) return null;
            var refPos = worker != null ? worker.transform.position : zoneCenter;
            AiWorldQuery.KeepClosest(units, refPos, a.count);
            if (units.Count > MaxGarrisonUnitsPerCommand) units.RemoveRange(MaxGarrisonUnitsPerCommand, units.Count - MaxGarrisonUnitsPerCommand);
            // aggressive stance: after a kill they auto-acquire the next enemy in sight instead of stopping
            var commands = new List<GameCommand> { new SetStanceCommand { Units = EntityRegistry.IdsOf(units), Stance = (byte)UnitStance.Aggressive } };
            if (worker == null)
            {
                commands.Add(new MoveCommand { Units = EntityRegistry.IdsOf(units), Target = zoneCenter, Queue = false });
                return commands;
            }
            // spread: each raider goes for its nearest visible enemy worker
            var targets = AiWorldQuery.VisibleEnemyWorkers(slot);
            var groups = new Dictionary<Unit, List<Unit>>();
            var order = new List<Unit>();
            foreach (var u in units)
            {
                Unit best = null; float bd = float.MaxValue;
                foreach (var t in targets)
                {
                    float d = (t.transform.position - u.transform.position).sqrMagnitude;
                    if (d < bd) { bd = d; best = t; }
                }
                if (best == null) best = worker;
                if (!groups.TryGetValue(best, out var g)) { g = new List<Unit>(); groups[best] = g; order.Add(best); }
                g.Add(u);
            }
            foreach (var t in order)
                commands.Add(new AttackCommand { Units = EntityRegistry.IdsOf(groups[t]), Target = EntityRegistry.IdOf(t) });
            return commands;
        }

        /// <summary>ATTACK_TOWN_CENTER: military attack the nearest enemy town center the issuer has seen or explored.</summary>
        static List<GameCommand> BuildAttackTownCenter(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var units = AiWorldQuery.UnitsForMove(slot, a.unit_type);
            if (units.Count == 0) { code = ErrorCodes.NoUnits; msg = "no military units to attack with"; return null; }
            var tcs = AiWorldQuery.KnownEnemyTownCenters(slot, AiWorldQuery.Centroid(units));
            if (tcs.Count == 0) { code = ErrorCodes.InvalidTarget; msg = "no enemy town center seen or explored yet"; return null; }
            var tc = tcs[0];
            AiWorldQuery.KeepClosest(units, tc.transform.position, a.count);
            if (units.Count > MaxGarrisonUnitsPerCommand) units.RemoveRange(MaxGarrisonUnitsPerCommand, units.Count - MaxGarrisonUnitsPerCommand);
            return new List<GameCommand> { new AttackCommand { Units = EntityRegistry.IdsOf(units), Target = EntityRegistry.IdOf(tc) } };
        }

        /// <summary>EXPAND_TERRITORY: BUILD (default watch_tower) in the explored enemy-free zone AiPlacementSearch picks.</summary>
        static List<GameCommand> BuildExpand(AiAction a, PlayerSlot slot, List<Vector3> usedSpots, out string code, out string msg)
        {
            if (!AiPlacementSearch.TryResolveExpansion(slot, a, out var build, out code, out msg)) return null;
            return BuildBuild(build, slot, usedSpots, out code, out msg);
        }

        // ── Laya head actions ──

        /// <summary>GATHER_RESOURCE: one GatherCommand per node, with the idle workers assigned to it.</summary>
        static List<GameCommand> BuildGather(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            if (!AiGoalActions.TryResolveGather(slot, a, out var pairs, out code, out msg)) return null;
            var byNode = new Dictionary<ResourceNode, List<Unit>>();
            var order = new List<ResourceNode>();
            var byAnimal = new Dictionary<Unit, List<Unit>>();
            var animalOrder = new List<Unit>();
            foreach (var p in pairs)
            {
                if (p.Animal != null)   // hunt: attack the animal, the worker harvests the carcass itself
                {
                    if (!byAnimal.TryGetValue(p.Animal, out var hunters)) { hunters = new List<Unit>(); byAnimal[p.Animal] = hunters; animalOrder.Add(p.Animal); }
                    hunters.Add(p.Worker);
                    continue;
                }
                if (!byNode.TryGetValue(p.Node, out var list)) { list = new List<Unit>(); byNode[p.Node] = list; order.Add(p.Node); }
                list.Add(p.Worker);
            }
            var commands = new List<GameCommand>();
            foreach (var node in order)
                commands.Add(new GatherCommand { Workers = EntityRegistry.IdsOf(byNode[node]), Node = EntityRegistry.IdOf(node) });
            foreach (var animal in animalOrder)
                commands.Add(new AttackCommand { Units = EntityRegistry.IdsOf(byAnimal[animal]), Target = EntityRegistry.IdOf(animal) });
            return commands;
        }

        /// <summary>ASSIST_BUILD: a RepairCommand on the unfinished building; the host turns it into CommandBuild for workers.</summary>
        static List<GameCommand> BuildAssist(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            if (!AiGoalActions.TryResolveAssist(slot, a, out var site, out var workers, out code, out msg)) return null;
            if (workers.Count > MaxGarrisonUnitsPerCommand) workers.RemoveRange(MaxGarrisonUnitsPerCommand, workers.Count - MaxGarrisonUnitsPerCommand);
            return new List<GameCommand> { new RepairCommand { Workers = EntityRegistry.IdsOf(workers), Building = EntityRegistry.IdOf(site) } };
        }

        /// <summary>DEFEND_BASE: attack the nearest visible enemy at the base, else move to the own base.</summary>
        static List<GameCommand> BuildDefend(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            if (!AiGoalActions.TryResolveDefend(slot, a, out var units, out var enemy, out var basePos, out code, out msg)) return null;
            if (units.Count > MaxGarrisonUnitsPerCommand) units.RemoveRange(MaxGarrisonUnitsPerCommand, units.Count - MaxGarrisonUnitsPerCommand);
            if (enemy != null)
                return new List<GameCommand> { new AttackCommand { Units = EntityRegistry.IdsOf(units), Target = EntityRegistry.IdOf(enemy) } };
            return new List<GameCommand> { new MoveCommand { Units = EntityRegistry.IdsOf(units), Target = basePos, Queue = false } };
        }

        /// <summary>SCOUT: one unit (fastest military, else a worker) moves to the nearest unexplored / least-explored zone.</summary>
        static List<GameCommand> BuildScout(PlayerSlot slot, out string code, out string msg)
        {
            if (!AiGoalActions.TryResolveScout(slot, out var scout, out _, out var dest, out code, out msg)) return null;
            return new List<GameCommand> { new MoveCommand { Units = EntityRegistry.IdsOf(new List<Unit> { scout }), Target = dest, Queue = false } };
        }

        /// <summary>SHIFT_TO_ECONOMY: train count (default 5) workers, preferring own Town Centers (shortest queue first).</summary>
        static List<GameCommand> BuildShift(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            var train = AiGoalActions.ShiftAsTrain(a);
            code = msg = null;
            var queues = AiWorldQuery.QueuesThatTrain(slot, train.unit_type);
            if (queues.Count == 0) { code = ErrorCodes.MissingBuilding; msg = "no building trains workers"; return null; }
            var q = queues[0];
            foreach (var cand in queues)
                if (cand.GetComponent<Building>().CanonicalBuildingId == "town_center") { q = cand; break; }
            return new List<GameCommand>
            {
                new TrainCommand { Building = EntityRegistry.IdOf(q.GetComponent<Building>()), UnitDefId = train.unit_type, Count = train.CountOrOne }
            };
        }

        /// <summary>
        /// GARRISON: the building of that type with free room nearest to the eligible units; the units closest to it go in,
        /// at most its free slots (and 32, the command's wire limit). The host re-checks ownership and capacity.
        /// </summary>
        static List<GameCommand> BuildGarrison(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var units = AiWorldQuery.UnitsForGarrison(slot, a.unit_type);
            if (units.Count == 0) { code = ErrorCodes.NoUnits; msg = "no units to garrison"; return null; }

            var center = Vector3.zero;
            foreach (var u in units) center += u.transform.position;
            center /= units.Count;

            Building target = null;
            float bestDist = float.MaxValue;
            foreach (var b in AiWorldQuery.GarrisonBuildings(slot, a.building_type))
            {
                if (AiWorldQuery.GarrisonFreeSlots(b) <= 0) continue;
                float d = (b.transform.position - center).sqrMagnitude;
                if (d < bestDist) { bestDist = d; target = b; }
            }
            if (target == null) { code = ErrorCodes.QueueFull; msg = $"every {a.building_type} is full"; return null; }

            var pos = target.transform.position;
            units.Sort((u1, u2) => (u1.transform.position - pos).sqrMagnitude.CompareTo((u2.transform.position - pos).sqrMagnitude));
            int take = Mathf.Min(units.Count, AiWorldQuery.GarrisonFreeSlots(target), MaxGarrisonUnitsPerCommand);
            if (a.count.HasValue) take = Mathf.Min(take, a.count.Value);
            units.RemoveRange(take, units.Count - take);
            return new List<GameCommand> { new GarrisonCommand { Units = EntityRegistry.IdsOf(units), Building = EntityRegistry.IdOf(target) } };
        }

        /// <summary>UNGARRISON: one command per own building of that type that has units inside (Unit left empty = eject everyone).</summary>
        static List<GameCommand> BuildUngarrison(AiAction a, PlayerSlot slot, out string code, out string msg)
        {
            code = msg = null;
            var commands = new List<GameCommand>();
            foreach (var b in AiWorldQuery.GarrisonBuildings(slot, a.building_type))
            {
                if (AiWorldQuery.GarrisonCount(b) <= 0) continue;
                commands.Add(new UngarrisonCommand { Building = EntityRegistry.IdOf(b), BackToWork = a.back_to_work == true });
            }
            if (commands.Count == 0) { code = ErrorCodes.InvalidTarget; msg = $"no units are garrisoned in your {a.building_type}"; }
            return commands;
        }

        /// <summary>
        /// BUILD: one BuildCommand per building with the best own worker (idle first, then nearest) and a free spot found
        /// by a ring search around the own Town Center (or around the zone center when target_zone is not the base zone).
        /// Spots must pass BuildingPlacementManager.IsSpotFree with a small padding and, if target_zone is set, lie in it.
        /// </summary>
        static List<GameCommand> BuildBuild(AiAction a, PlayerSlot slot, List<Vector3> usedSpots, out string code, out string msg)
        {
            code = msg = null;
            var placement = BuildingPlacementManager.Instance;
            var entry = AiWorldQuery.FindPlacementEntry(a.building_type);
            if (placement == null || entry == null) { code = ErrorCodes.NoPlacement; msg = $"no placeable prefab for {a.building_type}"; return null; }

            var workers = AiWorldQuery.Workers(slot);
            if (workers.Count == 0) { code = ErrorCodes.NoWorker; msg = "no worker"; return null; }

            // "center" = around the own town center (the base), never an unexplored map-center zone
            bool hasZone = !AiPlacementSearch.UsesBaseZone(a);
            if (!AiPlacementSearch.TryGetAnchor(slot, a, out var anchor)) { code = ErrorCodes.NoPlacement; msg = "no town center to build near"; return null; }

            float yaw = placement.FixedPlacementYAngle;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var padded = new Vector2Int(entry.size.x + BuildFootprintPadding, entry.size.y + BuildFootprintPadding);
            var realSize = new Vector2(entry.size.x, entry.size.y);
            float spacing = Mathf.Max(entry.size.x, entry.size.y) + BuildFootprintPadding;

            var commands = new List<GameCommand>();
            var busy = new HashSet<Unit>();
            for (int n = 0; n < a.CountOrOne; n++)
            {
                if (!AiPlacementSearch.TryFindSpot(placement, slot, anchor, padded, realSize, rotation, hasZone ? a.target_zone : null, usedSpots, spacing, out var spot)) break;
                var worker = PickWorker(workers, busy, spot);
                if (worker != null) busy.Add(worker);
                usedSpots.Add(spot);
                commands.Add(new BuildCommand
                {
                    Workers = worker != null ? new[] { EntityRegistry.IdOf(worker) } : Array.Empty<EntityId>(),
                    BuildingDefId = entry.buildingId,   // the catalog id, which the host's FindEntry resolves
                    Position = spot,
                    Yaw = yaw
                });
            }
            if (commands.Count == 0) { code = ErrorCodes.NoPlacement; msg = $"no free spot for {a.building_type} near {(hasZone ? a.target_zone : "the town center")}"; }
            return commands;
        }

        /// <summary>Idle workers first (not gathering or building), then the nearest one to the spot.</summary>
        static Unit PickWorker(List<Unit> workers, HashSet<Unit> busy, Vector3 spot)
        {
            Unit best = null;
            bool bestIdle = false;
            float bestDist = float.MaxValue;
            foreach (var w in workers)
            {
                if (busy.Contains(w)) continue;
                bool idle = IsIdle(w);
                float d = (w.transform.position - spot).sqrMagnitude;
                if (best == null || (idle && !bestIdle) || (idle == bestIdle && d < bestDist))
                {
                    best = w; bestIdle = idle; bestDist = d;
                }
            }
            return best;
        }

        static bool IsIdle(Unit w) => !AiWorldQuery.IsWorkerBusy(w);
    }
}
