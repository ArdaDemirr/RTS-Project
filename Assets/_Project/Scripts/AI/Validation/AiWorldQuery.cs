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

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
