using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// The authority's side of the single command path (plan §6.6, Task N3): validate, then apply.
    /// Runs on the host (or offline). Never trusts the client: ownership, liveness, fog visibility,
    /// match state and rate are checked here; rules that need gameplay state reuse the gameplay checks.
    /// </summary>
    public static class CommandExecutor
    {
        static readonly Dictionary<PlayerSlot, Queue<double>> _recent = new Dictionary<PlayerSlot, Queue<double>>();

        public static CommandResult Execute(GameCommand cmd)
        {
            var result = ExecuteInternal(cmd);
            if (result.Ok) { if (Debug.isDebugBuild) GameLog.Info("CMD", $"{cmd.Issuer} #{cmd.ClientSeq} {cmd.Type} ok"); }
            else if (Debug.isDebugBuild || cmd.Issuer == GameAuthority.LocalSlot) GameLog.Warn("CMD", $"{cmd.Issuer} #{cmd.ClientSeq} {cmd.Type} rejected: {result.Code} {result.Message}");
            return result;
        }

        static CommandResult ExecuteInternal(GameCommand cmd)
        {
            if (cmd == null) return CommandResult.Fail(ErrorCodes.UnknownAction, "null command");
            if (!GameAuthority.IsAuthority) return CommandResult.Fail(ErrorCodes.NotOwner, "only the authority executes commands");
            if (cmd.Issuer != PlayerSlot.P1 && cmd.Issuer != PlayerSlot.P2) return CommandResult.Fail(ErrorCodes.NotOwner, "issuer is not a player");
            if (MatchController.Instance != null && MatchController.Instance.IsOver) return CommandResult.Fail(ErrorCodes.MatchNotActive);
            if (IsRateLimited(cmd.Issuer)) return CommandResult.Fail(ErrorCodes.RateLimited);

            switch (cmd)
            {
                case MoveCommand c: return Move(c);
                case StopCommand c: return Stop(c);
                case AttackCommand c: return Attack(c);
                case GatherCommand c: return Gather(c);
                case RepairCommand c: return Repair(c);
                case BuildCommand c: return Build(c);
                case BuildLineCommand c: return BuildLine(c);
                case ConvertToGateCommand c: return ConvertToGate(c);
                case TrainCommand c: return Train(c);
                case ResearchCommand c: return Research(c);
                case CancelQueueCommand c: return CancelQueue(c);
                case SetRallyCommand c: return SetRally(c);
                case DemolishCommand c: return Demolish(c);
                case DepositCommand c: return Deposit(c);
                case SetStanceCommand c: return SetStance(c);
                case GarrisonCommand c: return Garrison(c);
                case UngarrisonCommand c: return Ungarrison(c);
                case MarketTradeCommand c: return MarketTrade(c);
                case CastAreaHealCommand c: return CastAreaHeal(c);
                case SetAutoReseedCommand c: return SetAutoReseed(c);
                case SurrenderCommand _:
                    if (MatchController.Instance == null) return CommandResult.Fail(ErrorCodes.MatchNotActive);
                    MatchController.Instance.Surrender(cmd.Issuer);
                    return CommandResult.Success();
                default:
                    // BuildCommand: building placement still runs locally in BuildingPlacementManager (next step)
                    return CommandResult.Fail(ErrorCodes.UnknownAction, cmd.Type.ToString());
            }
        }

        // ── Unit orders ────────────────────────────────────────────────────

        static CommandResult Move(MoveCommand c)
        {
            if (!OwnedUnits(c.Units, c.Issuer, out var units, out var fail)) return fail;
            foreach (var u in units)
            {
                // Shift (Queue) appends a waypoint to a unit that is only walking; a unit busy with a task (gather,
                // build, attack) drops that task and starts a fresh route, like a plain order.
                if (!c.Queue || HasTask(u))
                {
                    ClearTasks(u);
                    var m = MovementOf(u);
                    if (m != null) m.DropRoute();
                }
            }
            // formation layout is a pure Gameplay helper (no UI class on the host); a split selection keeps one layout
            Vector3? facing = c.HasFacing ? FormationMath.ForwardFromYaw(c.FacingYaw) : (Vector3?)null;
            FormationMath.Dispatch(units, c.Target, (MilitaryFormation)c.Formation, FormationMath.DefaultSpacing, c.Queue, facing, c.GroupSize, c.GroupStart);
            return CommandResult.Success();
        }

        static UnitMovement MovementOf(Unit u) => u.Movement != null ? u.Movement : u.GetComponent<UnitMovement>();

        static bool HasTask(Unit u)
        {
            var g = u.GetComponent<Gatherer>();
            if (g != null && g.State != GatherState.Idle) return true;
            var b = u.GetComponent<WorkerBuilder>();
            if (b != null && (b.TargetSite != null || b.TargetBuilding != null)) return true;
            var combat = u.GetComponent<UnitCombat>();
            return combat != null && combat.IsAttacking;
        }

        static CommandResult Stop(StopCommand c)
        {
            if (!OwnedUnits(c.Units, c.Issuer, out var units, out var fail)) return fail;
            foreach (var u in units) { ClearTasks(u); u.Movement?.Stop(); }
            return CommandResult.Success();
        }

        static CommandResult Attack(AttackCommand c)
        {
            if (!OwnedUnits(c.Units, c.Issuer, out var units, out var fail)) return fail;

            var targetUnit = EntityRegistry.Resolve<Unit>(c.Target);
            var targetBuilding = targetUnit == null ? EntityRegistry.Resolve<Building>(c.Target) : null;
            if (targetUnit == null && targetBuilding == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "target");
            if (targetUnit != null)
            {
                if (targetUnit.IsDead) return CommandResult.Fail(ErrorCodes.EntityDead, "target");
                if (targetUnit.Owner == c.Issuer && targetUnit.Role != UnitRole.Animal) return CommandResult.Fail(ErrorCodes.InvalidTarget, "own unit");
                if (!SeenBy(c.Issuer, targetUnit.transform.position, mustBeVisible: true)) return CommandResult.Fail(ErrorCodes.TargetNotVisible);
            }
            else
            {
                if (targetBuilding.IsDead) return CommandResult.Fail(ErrorCodes.EntityDead, "target");
                if (targetBuilding.Owner == c.Issuer) return CommandResult.Fail(ErrorCodes.InvalidTarget, "own building");
                if (!BuildingSeenBy(c.Issuer, targetBuilding)) return CommandResult.Fail(ErrorCodes.TargetNotVisible);
            }

            foreach (var u in units)
            {
                if (u == targetUnit) continue;
                var combat = u.GetComponent<UnitCombat>() ?? u.gameObject.AddComponent<UnitCombat>();
                if (targetUnit != null) combat.CommandAttack(targetUnit);
                else combat.CommandAttack(targetBuilding);
            }
            return CommandResult.Success();
        }

        static CommandResult Gather(GatherCommand c)
        {
            if (!OwnedUnits(c.Workers, c.Issuer, out var units, out var fail)) return fail;
            var node = EntityRegistry.Resolve<ResourceNode>(c.Node);
            if (node == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "node");
            if (node.IsDepleted) return CommandResult.Fail(ErrorCodes.InvalidTarget, "depleted");
            if (!SeenBy(c.Issuer, node.transform.position, mustBeVisible: false)) return CommandResult.Fail(ErrorCodes.TargetNotVisible);

            int assigned = 0;
            foreach (var u in units)
            {
                if (u.Role != UnitRole.Worker) continue;
                var gatherer = u.GetComponent<Gatherer>() ?? u.gameObject.AddComponent<Gatherer>();
                gatherer.CommandGather(node);
                u.GetComponent<UnitCombat>()?.SetGuardOrigin(node.transform.position);
                assigned++;
            }
            return assigned > 0 ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.InvalidTarget, "no workers in the order");
        }

        static CommandResult Repair(RepairCommand c)
        {
            if (!OwnedUnits(c.Workers, c.Issuer, out var units, out var fail)) return fail;
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "building");
            if (building.IsDead) return CommandResult.Fail(ErrorCodes.EntityDead, "building");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner, "building");

            var site = building.GetComponent<ConstructionSite>();
            bool underConstruction = site != null && !site.IsComplete;
            if (!underConstruction && building.CurrentHp >= building.MaxHp) return CommandResult.Fail(ErrorCodes.InvalidTarget, "nothing to repair");

            int assigned = 0;
            foreach (var u in units)
            {
                if (u.Role == UnitRole.Worker)
                {
                    var builder = u.GetComponent<WorkerBuilder>() ?? u.gameObject.AddComponent<WorkerBuilder>();
                    if (underConstruction) builder.CommandBuild(site); else builder.CommandRepair(building);
                    u.GetComponent<UnitCombat>()?.SetGuardOrigin(building.transform.position);
                    assigned++;
                }
                else if (underConstruction && u.Movement != null)
                {
                    u.Movement.MoveTo(site.GetClosestBuildPosition(u.transform.position));   // soldiers escort the site
                }
            }
            return assigned > 0 ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.InvalidTarget, "no workers in the order");
        }

        static CommandResult Deposit(DepositCommand c)
        {
            if (!OwnedUnits(c.Workers, c.Issuer, out var units, out var fail)) return fail;
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "building");
            if (building.IsDead) return CommandResult.Fail(ErrorCodes.EntityDead, "building");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner, "building");
            if (!building.IsConstructed) return CommandResult.Fail(ErrorCodes.InvalidTarget, "under construction");

            var dropoff = building.GetComponent<DropoffPoint>() ?? building.GetComponentInChildren<DropoffPoint>();
            if (dropoff == null) return CommandResult.Fail(ErrorCodes.InvalidTarget, "not a dropoff");

            int assigned = 0;
            foreach (var u in units)
            {
                if (u.Role != UnitRole.Worker) continue;
                var gatherer = u.GetComponent<Gatherer>() ?? u.gameObject.AddComponent<Gatherer>();
                gatherer.CommandDeliver(dropoff);
                assigned++;
            }
            return assigned > 0 ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.InvalidTarget, "no workers in the order");
        }

        static CommandResult SetStance(SetStanceCommand c)
        {
            if (c.Stance > (byte)UnitStance.Passive) return CommandResult.Fail(ErrorCodes.InvalidTarget, $"stance {c.Stance}");
            if (!OwnedUnits(c.Units, c.Issuer, out var units, out var fail)) return fail;
            int applied = 0;
            foreach (var u in units)
            {
                var combat = u.GetComponent<UnitCombat>();
                if (combat == null || u.Role == UnitRole.Animal) continue;
                combat.SetStance((UnitStance)c.Stance);
                applied++;
            }
            return applied > 0 ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.InvalidTarget, "no combat units in the order");
        }

        // ── Building orders ────────────────────────────────────────────────

        static CommandResult Build(BuildCommand c)
        {
            // TASKS 5.2: a gate dropped onto an own wall segment (e.g. by the AI) converts that segment, like the ghost snap
            if (WallGate.IsGateId(c.BuildingDefId) && BuildingPlacementManager.Instance != null)
            {
                var wall = BuildingPlacementManager.Instance.FindWallToSnap(c.Position, c.Issuer);
                if (wall != null) return ConvertWall(c.Issuer, wall, c.Workers, c.Queue);
            }

            // prerequisite verdict first, even when the worker list is bad too (PlaceOne checks it again, cheaply)
            if (BuildingPlacementManager.PrereqMissing(PlayerState.Get(c.Issuer), c.BuildingDefId, out string missing, out string prereqCode))
                return CommandResult.Fail(prereqCode, $"{c.BuildingDefId} requires {missing}");

            var workers = new List<Unit>();   // empty is allowed: the owner's nearest free worker is sent
            if (c.Workers != null && c.Workers.Length > 0 && !OwnedUnits(c.Workers, c.Issuer, out workers, out var fail)) return fail;
            return PlaceOne(c.Issuer, c.BuildingDefId, c.Position, c.Yaw, workers, c.Queue, null, out _);
        }

        /// <summary>BuildLine result code when some pieces were placed and others refused (Ok stays true).</summary>
        public const string PartialCode = "PARTIAL";

        /// <summary>
        /// One building, fully checked and charged: prerequisites/age, catalog, fog, free spot, price. TASKS 3.2/5.1:
        /// queue appends the site to the workers' build queue instead of replacing their current site.
        /// </summary>
        static CommandResult PlaceOne(PlayerSlot issuer, string defId, Vector3 position, float yaw, List<Unit> workers, bool queue,
            ICollection<Building> ignoreOverlap, out Building placed, bool gateOnWall = false)
        {
            placed = null;
            // Authoritative prerequisite check (buildings.json requires + age; only completed own buildings count).
            // Runs before the catalog lookup so it holds even where no placement manager exists.
            // gateOnWall (TASKS 5.2): a gate inside a wall line has its "requires: wall" met by that line.
            string missing, prereqCode;
            bool prereqMissing = gateOnWall
                ? BuildingPlacementManager.GatePrereqMissingOnWall(PlayerState.Get(issuer), defId, out missing, out prereqCode)
                : BuildingPlacementManager.PrereqMissing(PlayerState.Get(issuer), defId, out missing, out prereqCode);
            if (prereqMissing) return CommandResult.Fail(prereqCode, $"{defId} requires {missing}");

            var placement = BuildingPlacementManager.Instance;
            if (placement == null) return CommandResult.Fail(ErrorCodes.InternalError, "no building catalog in this scene");
            var entry = placement.FindEntry(defId);
            if (entry == null) return CommandResult.Fail(ErrorCodes.UnknownDefId, defId);

            if (!GroundExploredBy(issuer, position)) return CommandResult.Fail(ErrorCodes.TargetNotVisible, "unexplored ground");
            var rotation = Quaternion.Euler(0f, yaw, 0f);

            if (!placement.IsSpotFree(position, entry.size, rotation, ignoreOverlap)) return CommandResult.Fail(ErrorCodes.InvalidPosition);

            var player = PlayerState.Get(issuer);
            if (placement.DeductsResources && (player == null || !player.TrySpendResources(entry.CostBag)))
                return CommandResult.Fail(ErrorCodes.InsufficientResources);

            placed = placement.SpawnSite(entry, position, rotation, issuer, workers, queue);
            return CommandResult.Success();
        }

        /// <summary>
        /// Pure verdict of a wall line: all placed = Success; some = Ok with <see cref="PartialCode"/> and "placed/total"
        /// plus the first refusal; none = the first refusal.
        /// </summary>
        public static CommandResult LineResult(int placed, int total, CommandResult firstFail)
        {
            if (placed >= total) return CommandResult.Success();
            if (placed <= 0) return firstFail;
            return new CommandResult { Ok = true, Code = PartialCode, Message = $"{placed}/{total} placed; first refusal: {firstFail.Code} {firstFail.Message}" };
        }

        /// <summary>
        /// TASKS 5.1 wall line: only wall / gate pieces; each piece goes through <see cref="PlaceOne"/> (prereq, spot,
        /// price) and a failing piece is skipped. Every piece after the first placed one is queued, so the workers build
        /// them in line order. Ok when at least one piece was placed, else the first piece's failure.
        /// </summary>
        static CommandResult BuildLine(BuildLineCommand c)
        {
            int n = Mathf.Min(c.DefIds?.Length ?? 0, c.Positions?.Length ?? 0);
            if (n == 0 || n > BuildLineCommand.MaxPieces) return CommandResult.Fail(ErrorCodes.InvalidCount, "pieces");
            for (int i = 0; i < n; i++)
            {
                string id = BuildingDef.NormalizeId(c.DefIds[i]);
                if (id != "wall" && id != "wall_door") return CommandResult.Fail(ErrorCodes.InvalidTarget, $"not a wall piece: {c.DefIds[i]}");
            }

            var workers = new List<Unit>();
            if (c.Workers != null && c.Workers.Length > 0 && !OwnedUnits(c.Workers, c.Issuer, out workers, out var fail)) return fail;

            // TASKS 5.2: the line's own walls meet the gate's "requires: wall" (the first wall line may get a gate);
            // age and any other prerequisite are still checked per piece
            bool lineHasWall = false;
            for (int i = 0; i < n; i++) if (WallLineLayout.IsWallId(c.DefIds[i])) { lineHasWall = true; break; }

            int placed = 0;
            CommandResult firstFail = default;
            bool failed = false;
            // neighbours of this line touch by design: not an obstacle. TASKS 7.36: so do the own walls / gate posts /
            // towers sharing a joint with the run's outer ends (a snapped corner, T or tower), rebuilt from the command
            var lineSoFar = BuildingPlacementManager.Instance != null
                ? BuildingPlacementManager.Instance.JointNeighboursOfLine(c.Issuer, c.DefIds, c.Positions, c.Yaw)
                : new HashSet<Building>();
            for (int i = 0; i < n; i++)
            {
                bool gateOnWall = lineHasWall && WallGate.IsGateId(c.DefIds[i]);
                var r = PlaceOne(c.Issuer, c.DefIds[i], c.Positions[i], c.Yaw, workers, c.Queue || placed > 0, lineSoFar, out var b, gateOnWall);
                if (r.Ok) { placed++; if (b != null) lineSoFar.Add(b); }
                else if (!failed) { firstFail = r; failed = true; }
            }
            var result = LineResult(placed, n, firstFail);
            if (result.Ok && result.Code == PartialCode) GameLog.Warn("CMD", $"{c.Issuer} BuildLine partial: {result.Message}");
            return result;
        }

        /// <summary>
        /// TASKS 5.2: one own wall segment (finished or under construction) becomes a gate site in place. Checks owner,
        /// wall id, gate age/prerequisites (the wall itself meets "requires: wall") and the gate price; the wall is
        /// removed quietly and the gate site starts at its position and yaw (no spot check: neighbouring segments of the
        /// same line touch the gate by design).
        /// </summary>
        static CommandResult ConvertToGate(ConvertToGateCommand c)
        {
            var wall = EntityRegistry.Resolve<Building>(c.Wall);
            if (wall == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "wall");
            return ConvertWall(c.Issuer, wall, c.Workers, c.Queue);
        }

        static CommandResult ConvertWall(PlayerSlot issuer, Building wall, EntityId[] workerIds, bool queue)
        {
            if (wall.IsDead) return CommandResult.Fail(ErrorCodes.EntityDead, "wall");
            if (wall.Owner != issuer) return CommandResult.Fail(ErrorCodes.NotOwner, "wall");
            if (!WallLineLayout.IsWallId(wall.BuildingId)) return CommandResult.Fail(ErrorCodes.InvalidTarget, $"not a wall: {wall.BuildingId}");

            const string gateId = "wall_door";
            if (BuildingPlacementManager.GatePrereqMissingOnWall(PlayerState.Get(issuer), gateId, out string missing, out string prereqCode))
                return CommandResult.Fail(prereqCode, $"{gateId} requires {missing}");

            var workers = new List<Unit>();   // empty is allowed: the owner's nearest free worker is sent
            if (workerIds != null && workerIds.Length > 0 && !OwnedUnits(workerIds, issuer, out workers, out var fail)) return fail;

            var placement = BuildingPlacementManager.Instance;
            if (placement == null) return CommandResult.Fail(ErrorCodes.InternalError, "no building catalog in this scene");
            var entry = placement.FindEntry(gateId);
            if (entry == null) return CommandResult.Fail(ErrorCodes.UnknownDefId, gateId);

            var player = PlayerState.Get(issuer);
            if (placement.DeductsResources && (player == null || !player.TrySpendResources(entry.CostBag)))
                return CommandResult.Fail(ErrorCodes.InsufficientResources);

            placement.ReplaceWallWithGate(wall, entry, issuer, workers, queue);
            return CommandResult.Success();
        }

        static CommandResult Train(TrainCommand c)
        {
            if (!OwnedQueue(c.Building, c.Issuer, out var queue, out var fail)) return fail;
            if (c.Count < 1 || c.Count > 20) return CommandResult.Fail(ErrorCodes.InvalidCount);
            if (!GameDatabase.TryGetUnit(c.UnitDefId, out _)) return CommandResult.Fail(ErrorCodes.UnknownDefId, c.UnitDefId);
            for (int i = 0; i < c.Count; i++)
            {
                if (!queue.CanTrain(c.UnitDefId, out string reason)) return CommandResult.Fail(CodeFor(reason), reason);
                queue.Enqueue(c.UnitDefId);
            }
            return CommandResult.Success();
        }

        static CommandResult Research(ResearchCommand c)
        {
            if (!OwnedQueue(c.Building, c.Issuer, out var queue, out var fail)) return fail;
            if (!queue.CanResearch(c.TechId, out string reason)) return CommandResult.Fail(CodeFor(reason), reason);
            return queue.EnqueueResearch(c.TechId) ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.QueueFull);
        }

        static CommandResult CancelQueue(CancelQueueCommand c)
        {
            if (!OwnedQueue(c.Building, c.Issuer, out var queue, out var fail)) return fail;
            return queue.Cancel(c.QueueIndex) ? CommandResult.Success() : CommandResult.Fail(ErrorCodes.InvalidCount, "no such queue slot");
        }

        static CommandResult Demolish(DemolishCommand c)
        {
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null || building.IsDead) return CommandResult.Fail(ErrorCodes.EntityNotFound, "building");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner, "building");
            building.Demolish();
            return CommandResult.Success();
        }

        static CommandResult SetRally(SetRallyCommand c)
        {
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, "building");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner, "building");
            var rally = building.GetComponent<RallyPoint>();
            if (rally == null) return CommandResult.Fail(ErrorCodes.InvalidTarget, "building has no rally point");

            var node = EntityRegistry.Resolve<ResourceNode>(c.Node);
            if (node != null && SeenBy(c.Issuer, node.transform.position, mustBeVisible: false)) rally.SetRallyNode(node);
            else rally.SetRallyPoint(c.RallyPoint);
            return CommandResult.Success();
        }

        // ── Helpers ────────────────────────────────────────────────────────

        static bool OwnedUnits(EntityId[] ids, PlayerSlot issuer, out List<Unit> units, out CommandResult fail)
        {
            units = new List<Unit>();
            fail = default;
            if (ids == null || ids.Length == 0) { fail = CommandResult.Fail(ErrorCodes.InvalidCount, "no units"); return false; }
            EntityId firstMissing = default;
            bool anyMissing = false;
            foreach (var id in ids)
            {
                var u = EntityRegistry.Resolve<Unit>(id);
                if (u == null)   // despawned since the order was issued: skipped like a dead one, the rest still runs
                {
                    if (!anyMissing) firstMissing = id;
                    anyMissing = true;
                    continue;
                }
                if (u.Owner != issuer) { fail = CommandResult.Fail(ErrorCodes.NotOwner, $"unit {id.Value}"); return false; }
                if (!u.IsDead) units.Add(u);   // a unit that just died is skipped, the rest of the order still runs
            }
            if (units.Count == 0)
            {
                fail = anyMissing ? CommandResult.Fail(ErrorCodes.EntityNotFound, $"unit {firstMissing.Value}")
                                  : CommandResult.Fail(ErrorCodes.EntityDead, "all units dead");
                return false;
            }
            return true;
        }

        static bool OwnedQueue(EntityId buildingId, PlayerSlot issuer, out ProductionQueue queue, out CommandResult fail)
        {
            queue = null;
            fail = default;
            var building = EntityRegistry.Resolve<Building>(buildingId);
            if (building == null) { fail = CommandResult.Fail(ErrorCodes.EntityNotFound, "building"); return false; }
            if (building.IsDead) { fail = CommandResult.Fail(ErrorCodes.EntityDead, "building"); return false; }
            if (building.Owner != issuer) { fail = CommandResult.Fail(ErrorCodes.NotOwner, "building"); return false; }
            queue = building.GetComponent<ProductionQueue>();
            if (queue == null) { fail = CommandResult.Fail(ErrorCodes.MissingBuilding, "building cannot produce"); return false; }
            return true;
        }

        static CommandResult Garrison(GarrisonCommand c)
        {
            if (c.Units == null || c.Units.Length == 0) return CommandResult.Fail(ErrorCodes.InvalidTarget, "no units");
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null || building.IsDead || !building.IsConstructed) return CommandResult.Fail(ErrorCodes.InvalidTarget, "building not ready");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner);

            building.EnsureGarrison();
            var garrison = building.GetComponent<BuildingGarrison>();
            if (garrison == null) return CommandResult.Fail(ErrorCodes.InvalidTarget, "cannot garrison");
            if (garrison.IsFull) return CommandResult.Fail(ErrorCodes.QueueFull);

            if (!OwnedUnits(c.Units, c.Issuer, out var units, out var fail)) return fail;
            foreach (var u in units)
            {
                if (u == null || u.IsDead || u.IsGarrisoned) continue;
                if (garrison.IsFull) break;

                var ug = u.GetComponent<UnitGarrison>() ?? u.gameObject.AddComponent<UnitGarrison>();
                ug.OrderGarrison(building, garrison);
            }
            return CommandResult.Success();
        }

        static CommandResult Ungarrison(UngarrisonCommand c)
        {
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null || building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner);

            var garrison = building.GetComponent<BuildingGarrison>();
            if (garrison == null || garrison.Count == 0) return CommandResult.Fail(ErrorCodes.InvalidTarget, "garrison empty");

            if (c.Unit.Value != 0)
            {
                var targetUnit = EntityRegistry.Resolve<Unit>(c.Unit);
                // an unresolved id would make UngarrisonSingleUnit eject the last unit instead
                if (targetUnit == null) return CommandResult.Fail(ErrorCodes.EntityNotFound, $"unit {c.Unit.Value}");
                garrison.UngarrisonSingleUnit(targetUnit, backToWork: c.BackToWork);
            }
            else
            {
                garrison.Ungarrison(c.BackToWork);
            }
            return CommandResult.Success();
        }

        static CommandResult MarketTrade(MarketTradeCommand c)
        {
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null || building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner);
            if (!building.IsConstructed) return CommandResult.Fail(ErrorCodes.BuildingUnderConstruction, "under construction");
            if (building.CanonicalBuildingId != "market") return CommandResult.Fail(ErrorCodes.InvalidTarget, "not a market");

            var market = MarketService.EnsureExists();
            if (!market.TryExecuteTrade(c.Issuer, c.Resource, c.IsBuy, c.Amount, out string failReason))
            {
                return CommandResult.Fail(ErrorCodes.InsufficientResources, failReason);
            }

            return CommandResult.Success();
        }

        static CommandResult CastAreaHeal(CastAreaHealCommand c)
        {
            var building = EntityRegistry.Resolve<Building>(c.Building);
            if (building == null || building.IsDead) return CommandResult.Fail(ErrorCodes.EntityNotFound, "building");
            if (building.Owner != c.Issuer) return CommandResult.Fail(ErrorCodes.NotOwner);
            if (!building.IsConstructed) return CommandResult.Fail(ErrorCodes.BuildingUnderConstruction, "under construction");
            if (building.CanonicalBuildingId != "church") return CommandResult.Fail(ErrorCodes.InvalidTarget, "not a mosque");

            var svc = MosqueHealService.EnsureExists();
            if (!svc.TryCastAreaHeal(c.Issuer, building, c.Center, out string failReason))
            {
                string code = failReason != null && failReason.Contains("Altın") ? ErrorCodes.InsufficientResources : ErrorCodes.MissingPrerequisite;
                return CommandResult.Fail(code, failReason);
            }
            return CommandResult.Success();
        }

        static CommandResult SetAutoReseed(SetAutoReseedCommand c)
        {
            var player = PlayerState.Get(c.Issuer);
            if (player == null) return CommandResult.Fail(ErrorCodes.NotOwner);
            player.SetAutoReseedFarms(c.Enabled);
            return CommandResult.Success();
        }

        static void ClearTasks(Unit u)
        {
            u.GetComponent<WorkerBuilder>()?.CancelTask();
            u.GetComponent<Gatherer>()?.CancelGathering();
            u.GetComponent<UnitCombat>()?.CancelAttack();
            u.GetComponent<UnitGarrison>()?.CancelGarrison();
        }

        /// <summary>Build-site fog rule shared with the client preview: the ground must be explored by the issuer.</summary>
        public static bool GroundExploredBy(PlayerSlot issuer, Vector3 pos) => SeenBy(issuer, pos, mustBeVisible: false);

        /// <summary>Fog rule: units must be in a Visible cell; static things (buildings, nodes) need an Explored cell.</summary>
        static bool SeenBy(PlayerSlot issuer, Vector3 pos, bool mustBeVisible)
        {
            var grid = VisibilityService.Instance != null ? VisibilityService.Instance.GridOf(issuer) : null;
            if (grid == null) return true;   // no fog system in this scene (tests/sandbox)
            var cell = grid.Get(pos);
            return mustBeVisible ? cell == FogCell.Visible : cell != FogCell.Unexplored;
        }

        /// <summary>Buildings are big: seen (explored) when any part of the footprint is, not only the centre cell.</summary>
        static bool BuildingSeenBy(PlayerSlot issuer, Building b)
        {
            var grid = VisibilityService.Instance != null ? VisibilityService.Instance.GridOf(issuer) : null;
            if (grid == null) return true;   // no fog system in this scene (tests/sandbox)
            return VisibilityService.FootprintSeen(grid, b, FogCell.Explored);
        }

        static string CodeFor(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return ErrorCodes.MissingPrerequisite;
            string r = reason.ToLowerInvariant();
            if (r.Contains("population")) return ErrorCodes.PopCapExceeded;
            if (r.Contains("resource") || r.Contains("afford") || r.Contains("enough")) return ErrorCodes.InsufficientResources;
            if (r.Contains("age")) return ErrorCodes.AgeTooLow;
            if (r.Contains("queue")) return ErrorCodes.QueueFull;
            return ErrorCodes.MissingPrerequisite;
        }

        static bool IsRateLimited(PlayerSlot slot)
        {
            int max = GameDatabase.Config?.commands?.max_commands_per_second_per_player ?? 20;
            if (!_recent.TryGetValue(slot, out var q)) _recent[slot] = q = new Queue<double>();
            // monotonic wall clock: Unity's realtimeSinceStartup can restart between play sessions
            double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            while (q.Count > 0 && now - q.Peek() > 1.0) q.Dequeue();
            if (q.Count >= max) return true;
            q.Enqueue(now);
            return false;
        }

        // Domain reload is disabled in this project: clear per-session state at every play start.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForTests() => _recent.Clear();
    }

    /// <summary>Offline transport (plan §6.6): the command is executed in-process by the local authority.</summary>
    public class LocalCommandTransport : ICommandTransport
    {
        public void Send(GameCommand cmd) => CommandBus.ReportResult(cmd, CommandExecutor.Execute(cmd));
    }
}
