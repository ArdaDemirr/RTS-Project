using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.AI.Validation
{
    /// <summary>
    /// Read-only lookups of the live world used by the plan validator and executor (own buildings, queues, units).
    /// In play mode it walks Building.Active / Unit.Active; in EditMode tests (no OnEnable) it scans the scene.
    /// </summary>
    public static class AiWorldQuery
    {
        public static IEnumerable<Building> OwnBuildings(PlayerSlot slot, bool constructedOnly = true)
        {
            IReadOnlyList<Building> all = Application.isPlaying ? Building.Active : UnityEngine.Object.FindObjectsByType<Building>();
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (b == null || b.Owner != slot || b.IsDead) continue;
                if (constructedOnly && !b.IsConstructed) continue;
                yield return b;
            }
        }

        public static IEnumerable<Unit> OwnUnits(PlayerSlot slot)
        {
            IReadOnlyList<Unit> all = Application.isPlaying ? Unit.Active : UnityEngine.Object.FindObjectsByType<Unit>();
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u == null || u.Owner != slot || u.IsDead || u.Role == UnitRole.Animal) continue;
                yield return u;
            }
        }

        public static bool IsWorker(Unit u) => u != null && (u.Role == UnitRole.Worker || string.Equals(u.UnitId, "worker", StringComparison.OrdinalIgnoreCase));

        public static bool IsMilitary(Unit u) => u != null && !IsWorker(u) && u.Role != UnitRole.Animal;

        /// <summary>Own units for MOVE_GROUP: of unitType if given, else all military units.</summary>
        public static List<Unit> UnitsForMove(PlayerSlot slot, string unitType)
        {
            var list = new List<Unit>();
            foreach (var u in OwnUnits(slot))
            {
                if (string.IsNullOrEmpty(unitType) ? IsMilitary(u) : string.Equals(u.UnitId, unitType, StringComparison.OrdinalIgnoreCase))
                    list.Add(u);
            }
            return list;
        }

        /// <summary>Own constructed buildings of buildingType that accept a garrison (Town Center, Watch Tower, Castle).</summary>
        public static List<Building> GarrisonBuildings(PlayerSlot slot, string buildingType)
        {
            var list = new List<Building>();
            string id = Building.NormalizeBuildingId(buildingType);
            if (BuildingGarrison.GetCapacityFor(id) <= 0) return list;
            foreach (var b in OwnBuildings(slot))
                if (b.CanonicalBuildingId == id) list.Add(b);
            return list;
        }

        public static int GarrisonCount(Building b)
        {
            var g = b != null ? b.GetComponent<BuildingGarrison>() : null;
            return g != null ? g.Count : 0;
        }

        /// <summary>Free garrison slots of a building (works before Unity has added the BuildingGarrison component).</summary>
        public static int GarrisonFreeSlots(Building b)
        {
            if (b == null) return 0;
            var g = b.GetComponent<BuildingGarrison>();
            int cap = g != null && g.Capacity > 0 ? g.Capacity : BuildingGarrison.GetCapacityFor(b.CanonicalBuildingId);
            return Math.Max(0, cap - (g != null ? g.Count : 0));
        }

        /// <summary>Own units for GARRISON: of unitType if given, else workers; never wildlife or units already inside.</summary>
        public static List<Unit> UnitsForGarrison(PlayerSlot slot, string unitType)
        {
            var list = new List<Unit>();
            foreach (var u in OwnUnits(slot))
            {
                if (u.IsGarrisoned || u.Role == UnitRole.Beast) continue;
                if (string.IsNullOrEmpty(unitType) ? IsWorker(u) : string.Equals(u.UnitId, unitType, StringComparison.OrdinalIgnoreCase))
                    list.Add(u);
            }
            return list;
        }

        public static List<Unit> Workers(PlayerSlot slot)
        {
            var list = new List<Unit>();
            foreach (var u in OwnUnits(slot)) if (IsWorker(u)) list.Add(u);
            return list;
        }

        /// <summary>Constructed own production queues that can train unitId, shortest queue first.</summary>
        public static List<ProductionQueue> QueuesThatTrain(PlayerSlot slot, string unitId)
        {
            var list = new List<ProductionQueue>();
            foreach (var b in OwnBuildings(slot))
            {
                var q = b.GetComponent<ProductionQueue>();
                if (q != null && Contains(q.TrainableUnits, unitId)) list.Add(q);
            }
            list.Sort((a, c) => a.TotalQueuedUnits.CompareTo(c.TotalQueuedUnits));
            return list;
        }

        /// <summary>Constructed own production queues that list techId as researchable, shortest queue first.</summary>
        public static List<ProductionQueue> QueuesThatResearch(PlayerSlot slot, string techId)
        {
            var list = new List<ProductionQueue>();
            foreach (var b in OwnBuildings(slot))
            {
                var q = b.GetComponent<ProductionQueue>();
                if (q != null && Contains(q.ResearchableTechs, techId)) list.Add(q);
            }
            list.Sort((a, c) => a.QueueCount.CompareTo(c.QueueCount));
            return list;
        }

        public static bool IsTechQueued(PlayerSlot slot, string techId)
        {
            foreach (var b in OwnBuildings(slot, constructedOnly: false))
            {
                var q = b.GetComponent<ProductionQueue>();
                if (q != null && q.IsTechQueued(techId)) return true;
            }
            return false;
        }

        /// <summary>Population already reserved by units waiting in own queues.</summary>
        public static int QueuedPopulation(PlayerSlot slot)
        {
            int total = 0;
            foreach (var b in OwnBuildings(slot, constructedOnly: false))
            {
                var q = b.GetComponent<ProductionQueue>();
                if (q != null) total += q.QueuedPopulation;
            }
            return total;
        }

        public static bool HasTech(PlayerSlot slot, IPlayerStateView player, string techId)
        {
            if (player != null && player.HasTech(techId)) return true;
            var tm = TechManager.Instance != null ? TechManager.Instance : UnityEngine.Object.FindAnyObjectByType<TechManager>();
            return tm != null && tm.GetEffects(slot).HasTech(techId);
        }

        public static Building TownCenter(PlayerSlot slot)
        {
            foreach (var b in OwnBuildings(slot, constructedOnly: false))
                if (b.CanonicalBuildingId == "town_center") return b;
            return null;
        }

        /// <summary>The placement catalog entry for a GameData building id (catalog ids can differ, e.g. "archery").</summary>
        public static BuildingPlacementEntry FindPlacementEntry(string buildingDefId)
        {
            var placement = BuildingPlacementManager.Instance;
            if (placement == null || string.IsNullOrEmpty(buildingDefId)) return null;
            var entry = placement.FindEntry(buildingDefId);
            if (entry != null) return entry;
            foreach (var e in placement.AvailableBuildings)
                if (e != null && e.prefab != null && Building.NormalizeBuildingId(e.buildingId) == buildingDefId) return e;
            return null;
        }

        // ── enemy lookups for the goal-oriented actions (fog-fair: only what the issuer has seen) ──

        public static PlayerSlot EnemyOf(PlayerSlot slot) => slot == PlayerSlot.P1 ? PlayerSlot.P2 : PlayerSlot.P1;

        static FogGrid GridOf(PlayerSlot slot) => VisibilityService.Instance != null ? VisibilityService.Instance.GridOf(slot) : null;

        /// <summary>Enemy workers standing in a Visible cell right now (no fog system in the scene = all of them, like the host rule).</summary>
        public static List<Unit> VisibleEnemyWorkers(PlayerSlot slot)
        {
            var list = new List<Unit>();
            var grid = GridOf(slot);
            foreach (var u in OwnUnits(EnemyOf(slot)))
            {
                if (!IsWorker(u) || u.IsGarrisoned) continue;
                if (grid != null && grid.Get(u.transform.position) != FogCell.Visible) continue;
                list.Add(u);
            }
            return list;
        }

        /// <summary>Enemy town centers the issuer has seen (any part of the footprint explored), nearest to from first.</summary>
        public static List<Building> KnownEnemyTownCenters(PlayerSlot slot, Vector3 from)
        {
            var list = new List<Building>();
            var grid = GridOf(slot);
            foreach (var b in OwnBuildings(EnemyOf(slot), constructedOnly: false))
            {
                if (b.CanonicalBuildingId != "town_center") continue;
                if (grid != null && !VisibilityService.FootprintSeen(grid, b, FogCell.Explored)) continue;
                list.Add(b);
            }
            list.Sort((x, y) => (x.transform.position - from).sqrMagnitude.CompareTo((y.transform.position - from).sqrMagnitude));
            return list;
        }

        /// <summary>True when any enemy building stands in the zone (a zone with enemy buildings is not free to expand into).</summary>
        public static bool EnemyBuildingInZone(PlayerSlot slot, string zone)
        {
            foreach (var b in OwnBuildings(EnemyOf(slot), constructedOnly: false))
                if (ZoneMap.ZoneOf(b.transform.position) == zone) return true;
            return false;
        }

        public static Vector3 Centroid(List<Unit> units)
        {
            var c = Vector3.zero;
            if (units == null || units.Count == 0) return c;
            foreach (var u in units) c += u.transform.position;
            return c / units.Count;
        }

        /// <summary>Keeps the max closest units to point (all when max is null or not smaller).</summary>
        public static void KeepClosest(List<Unit> units, Vector3 point, int? max)
        {
            if (!max.HasValue || max.Value >= units.Count) return;
            units.Sort((a, b) => (a.transform.position - point).sqrMagnitude.CompareTo((b.transform.position - point).sqrMagnitude));
            units.RemoveRange(max.Value, units.Count - max.Value);
        }

        /// <summary>The enemy worker nearest to point among the visible ones, or null.</summary>
        public static Unit NearestVisibleEnemyWorker(PlayerSlot slot, Vector3 point)
        {
            Unit best = null;
            float bd = float.MaxValue;
            foreach (var w in VisibleEnemyWorkers(slot))
            {
                float d = (w.transform.position - point).sqrMagnitude;
                if (d < bd) { bd = d; best = w; }
            }
            return best;
        }

        // ── Laya head actions: workers / army lookups (fog-fair) ──

        /// <summary>Own worker that is free: not sheltered, not gathering, not building/repairing.</summary>
        public static bool IsIdleWorker(Unit w)
        {
            if (w == null || w.IsDead || w.IsGarrisoned || !IsWorker(w)) return false;
            return !IsWorkerBusy(w);
        }

        /// <summary>
        /// Worker has an order. Online client: Gatherer/WorkerBuilder are off, so the host's replicated flag decides
        /// (same rule as SelectionManager.GetIdleWorkers); otherwise the local components.
        /// </summary>
        public static bool IsWorkerBusy(Unit w)
        {
            if (w.TryGetComponent<ReplicatedWorkerBusy>(out var remote) && remote.HasValue) return remote.IsBusy;
            var g = w.GetComponent<Gatherer>();
            if (g != null && g.State != GatherState.Idle) return true;
            var b = w.GetComponent<WorkerBuilder>();
            return b != null && b.State != WorkerBuildState.Idle;
        }

        public static List<Unit> IdleWorkers(PlayerSlot slot)
        {
            var list = new List<Unit>();
            foreach (var u in OwnUnits(slot)) if (IsIdleWorker(u)) list.Add(u);
            return list;
        }

        /// <summary>True when the issuer has explored the ground at pos (no fog system = everything).</summary>
        public static bool IsExplored(PlayerSlot slot, Vector3 pos)
        {
            var grid = GridOf(slot);
            return grid == null || grid.Get(pos) != FogCell.Unexplored;
        }

        /// <summary>Non-depleted nodes of type the issuer has explored and may use (own farms count as food; live animals do not).</summary>
        public static List<ResourceNode> GatherableNodes(PlayerSlot slot, ResourceType type)
        {
            var list = new List<ResourceNode>();
            IReadOnlyList<ResourceNode> all = Application.isPlaying ? ResourceNode.AllNodes : UnityEngine.Object.FindObjectsByType<ResourceNode>();
            for (int i = 0; i < all.Count; i++)
            {
                var n = all[i];
                if (n == null || n.ResourceType != type || n.IsDepleted) continue;
                if (n.GetComponent<AnimalAI>() != null || !n.IsUsableBy(slot)) continue;
                if (!IsExplored(slot, n.transform.position)) continue;
                list.Add(n);
            }
            return list;
        }

        /// <summary>Visible, living, huntable wild animals (a worker kills them, then harvests the carcass). Beasts and carcasses excluded.</summary>
        public static List<Unit> HuntableAnimals(PlayerSlot slot)
        {
            var list = new List<Unit>();
            var grid = GridOf(slot);
            IReadOnlyList<Unit> all = Application.isPlaying ? Unit.Active : UnityEngine.Object.FindObjectsByType<Unit>();
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u == null || u.IsDead || u.Role == UnitRole.Beast) continue;
                var animal = u.GetComponent<AnimalAI>();
                if (animal == null || !animal.IsHuntable || animal.IsCarcass) continue;
                if (grid != null && grid.Get(u.transform.position) != FogCell.Visible) continue;
                list.Add(u);
            }
            return list;
        }

        /// <summary>Own buildings still under construction.</summary>
        public static List<Building> UnfinishedOwnBuildings(PlayerSlot slot)
        {
            var list = new List<Building>();
            foreach (var b in OwnBuildings(slot, constructedOnly: false))
            {
                if (b.IsConstructed) continue;
                var site = b.GetComponent<ConstructionSite>();
                if (site != null && site.IsComplete) continue;
                list.Add(b);
            }
            return list;
        }

        /// <summary>Enemy non-animal units standing in a Visible cell, nearest to point first.</summary>
        public static List<Unit> VisibleEnemyUnits(PlayerSlot slot, Vector3 point)
        {
            var list = new List<Unit>();
            var grid = GridOf(slot);
            foreach (var u in OwnUnits(EnemyOf(slot)))
            {
                if (u.IsGarrisoned) continue;
                if (grid != null && grid.Get(u.transform.position) != FogCell.Visible) continue;
                list.Add(u);
            }
            list.Sort((x, y) => (x.transform.position - point).sqrMagnitude.CompareTo((y.transform.position - point).sqrMagnitude));
            return list;
        }

        /// <summary>Share (0..1) of a zone's sample points the issuer has explored. No fog system = 1.</summary>
        public static float ZoneExploredFraction(PlayerSlot slot, string zone)
        {
            var grid = GridOf(slot);
            if (grid == null) return 1f;
            int seen = 0, total = 0;
            foreach (var p in ZoneSamples(zone)) { total++; if (grid.Get(p) != FogCell.Unexplored) seen++; }
            return total == 0 ? 1f : (float)seen / total;
        }

        /// <summary>5x5 ground sample points inside a zone (zone size derived from neighbouring zone centers, no new ZoneMap API).</summary>
        public static List<Vector3> ZoneSamples(string zone)
        {
            var pts = new List<Vector3>();
            if (!ZoneMap.TryGetCenter(zone, out var c)) return pts;
            ZoneMap.TryGetCenter("center", out var mid);
            ZoneMap.TryGetCenter("east", out var east);
            ZoneMap.TryGetCenter("north", out var north);
            float w = Mathf.Abs(east.x - mid.x), h = Mathf.Abs(north.z - mid.z);
            const int n = 5;
            for (int ix = 0; ix < n; ix++)
                for (int iz = 0; iz < n; iz++)
                    pts.Add(new Vector3(c.x + ((ix + 0.5f) / n - 0.5f) * w, c.y, c.z + ((iz + 0.5f) / n - 0.5f) * h));
            return pts;
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
