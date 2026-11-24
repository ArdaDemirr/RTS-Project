using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Newtonsoft.Json;
using UnityEngine;

namespace Emberfront.AI.Snapshot
{
    /// <summary>
    /// Builds the fog-filtered snapshot of ONE player (ai/contracts/snapshot.schema.json). Each section is gathered by its
    /// own method; enemies are only included when currently visible to the slot, and only as kind + def_id + zone + count.
    /// Works on any peer for its own slot (reads the local, mirrored scene state).
    /// </summary>
    public static class AiSnapshotBuilder
    {
        const int MaxArmy = 32, MaxEnemies = 64, MaxBuildings = 32, MaxEvents = 50, MaxMatchId = 64;

        static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.None
        };

        public static string BuildJson(PlayerSlot slot, string matchId) =>
            JsonConvert.SerializeObject(Build(slot, matchId), JsonSettings);

        public static AiSafeSnapshot Build(PlayerSlot slot, string matchId)
        {
            if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2)
                throw new ArgumentException("AI snapshots exist only for P1 or P2.", nameof(slot));

            string id = matchId ?? string.Empty;
            if (id.Length > MaxMatchId) id = id.Substring(0, MaxMatchId);

            return new AiSafeSnapshot
            {
                match_id = id,
                slot = (int)slot,
                game_time = Math.Round(GameTime(), 1),
                resources = BuildResources(slot),
                population = BuildPopulation(slot),
                own_army = BuildArmy(slot),
                visible_enemies = BuildVisibleEnemies(slot),
                tech = BuildTech(slot),
                buildings = BuildBuildings(slot),
                recent_events = BuildRecentEvents(slot),
                enemy_town_center = BuildEnemyTownCenter(slot)
            };
        }

        // Last-seen enemy town center (only ever filled from a currently visible sighting). One per observing slot.
        sealed class TcMemory { public int Hp; public string Zone; public Vector3 Pos; public Building Ref; }
        static readonly Dictionary<PlayerSlot, TcMemory> _tcMemory = new Dictionary<PlayerSlot, TcMemory>();

        internal static void ResetMemory() => _tcMemory.Clear();

        internal static IVisibilityService Vis() => GameServices.Visibility ?? (IVisibilityService)VisibilityService.Instance;

        /// <summary>
        /// Enemy town center: visible now (hp from the live building) or remembered from the last sighting (visible=false).
        /// Null when none was ever seen. Never reads hp of a building the slot cannot currently see.
        /// </summary>
        public static EnemyTownCenterDto BuildEnemyTownCenter(PlayerSlot slot)
        {
            IVisibilityService vis = Vis();
            if (vis == null || !IsPlayer(slot)) return null;

            Building best = null;
            int bestHp = 101;
            var buildings = AllBuildings();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner == slot || !IsPlayer(b.Owner)) continue;
                if (b.CanonicalBuildingId != "town_center") continue;
                if (!(vis is VisibilityService vs ? vs.IsBuildingVisibleTo(slot, b) : vis.IsVisibleTo(slot, b.transform.position))) continue;
                int hp = b.MaxHp > 0 ? Mathf.Clamp(Mathf.RoundToInt((float)b.CurrentHp / b.MaxHp * 100f), 0, 100) : 0;
                if (hp < bestHp) { best = b; bestHp = hp; }
            }

            if (best != null)
            {
                string zone = ZoneMap.ZoneOf(best.transform.position);
                _tcMemory[slot] = new TcMemory { Hp = bestHp, Zone = zone, Pos = best.transform.position, Ref = best };
                return new EnemyTownCenterDto { hp_pct = bestHp, zone = zone, visible = true };
            }

            if (!_tcMemory.TryGetValue(slot, out var mem)) return null;
            // we saw it die (its cell is visible and the building is gone): forget it
            bool gone = mem.Ref == null || mem.Ref.IsDead;
            if (gone && vis.IsVisibleTo(slot, mem.Pos)) { _tcMemory.Remove(slot); return null; }
            return new EnemyTownCenterDto { hp_pct = mem.Hp, zone = mem.Zone, visible = false };
        }

        /// <summary>Seconds since the scene (match) started. Same clock the event recorder uses.</summary>
        public static float GameTime() => AiEventRecorder.Now();

        // Play mode: the cheap Active lists. EditMode tests: OnEnable never runs, so scan the scene instead.
        internal static IReadOnlyList<Unit> AllUnits() =>
            Application.isPlaying ? Unit.Active : (IReadOnlyList<Unit>)UnityEngine.Object.FindObjectsByType<Unit>();

        internal static IReadOnlyList<Building> AllBuildings() =>
            Application.isPlaying ? Building.Active : (IReadOnlyList<Building>)UnityEngine.Object.FindObjectsByType<Building>();

        static bool IsPlayer(PlayerSlot s) => s == PlayerSlot.P1 || s == PlayerSlot.P2;

        public static ResourcesDto BuildResources(PlayerSlot slot)
        {
            var ps = PlayerState.Get(slot);
            if (ps == null) return new ResourcesDto();
            var r = ps.Resources;
            return new ResourcesDto { wood = Mathf.Max(0, r.Wood), food = Mathf.Max(0, r.Food), gold = Mathf.Max(0, r.Gold), stone = Mathf.Max(0, r.Stone) };
        }

        public static PopulationDto BuildPopulation(PlayerSlot slot)
        {
            var ps = PlayerState.Get(slot);
            if (ps == null) return new PopulationDto();
            return new PopulationDto { current = Mathf.Max(0, ps.Population), cap = Mathf.Max(0, ps.PopCap) };
        }

        public static List<ArmyGroupDto> BuildArmy(PlayerSlot slot)
        {
            var groups = new Dictionary<string, ArmyAcc>();
            var units = AllUnits();
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || u.Owner != slot || string.IsNullOrEmpty(u.UnitId)) continue;
                if (!groups.TryGetValue(u.UnitId, out var acc)) groups[u.UnitId] = acc = new ArmyAcc();
                acc.Count++;
                acc.HpSum += u.MaxHp > 0 ? Mathf.Clamp01((float)u.CurrentHp / u.MaxHp) : 0f;
                acc.Zones.Add(ZoneMap.ZoneOf(u.transform.position));
                var combat = u.GetComponent<UnitCombat>();
                if (combat != null)
                {
                    string st = StanceName(combat.Stance);
                    acc.Stances.TryGetValue(st, out int sn);
                    acc.Stances[st] = sn + 1;
                }
            }

            var result = new List<ArmyGroupDto>(groups.Count);
            foreach (var kv in groups)
            {
                var zones = new List<string>(kv.Value.Zones);
                zones.Sort(StringComparer.Ordinal);
                result.Add(new ArmyGroupDto
                {
                    unit_id = kv.Key,
                    count = kv.Value.Count,
                    avg_hp_pct = Mathf.Clamp(Mathf.RoundToInt(kv.Value.HpSum / kv.Value.Count * 100f), 0, 100),
                    zones = zones,
                    stances = kv.Value.Stances.Count > 0 ? kv.Value.Stances : null
                });
            }
            result.Sort((a, b) => string.CompareOrdinal(a.unit_id, b.unit_id));
            if (result.Count > MaxArmy) result.RemoveRange(MaxArmy, result.Count - MaxArmy);
            return result;
        }

        /// <summary>Snake_case stance id used in the snapshot (ai/contracts/snapshot.schema.json).</summary>
        public static string StanceName(UnitStance stance)
        {
            switch (stance)
            {
                case UnitStance.Defensive: return "defensive";
                case UnitStance.StandGround: return "stand_ground";
                case UnitStance.Passive: return "passive";
                default: return "aggressive";
            }
        }

        /// <summary>Enemy units and buildings standing in a currently visible cell. No positions, only zone + type + count.</summary>
        public static List<VisibleEnemyDto> BuildVisibleEnemies(PlayerSlot slot)
        {
            var result = new List<VisibleEnemyDto>();
            IVisibilityService vis = GameServices.Visibility;
            if (vis == null) vis = VisibilityService.Instance;
            if (vis == null) return result;   // no fog service: reveal nothing

            var counts = new Dictionary<(string kind, string def, string zone), int>();
            var units = AllUnits();
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || u.Owner == slot || !IsPlayer(u.Owner) || string.IsNullOrEmpty(u.UnitId)) continue;
                Vector3 p = u.transform.position;
                if (!vis.IsVisibleTo(slot, p)) continue;
                Add(counts, ("unit", u.UnitId, ZoneMap.ZoneOf(p)));
            }
            var buildings = AllBuildings();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner == slot || !IsPlayer(b.Owner)) continue;
                string def = b.CanonicalBuildingId;
                if (string.IsNullOrEmpty(def)) continue;
                Vector3 p = b.transform.position;
                if (!(vis is VisibilityService vs ? vs.IsBuildingVisibleTo(slot, b) : vis.IsVisibleTo(slot, p))) continue;
                Add(counts, ("building", def, ZoneMap.ZoneOf(p)));
            }

            foreach (var kv in counts)
                result.Add(new VisibleEnemyDto { kind = kv.Key.kind, def_id = kv.Key.def, zone = kv.Key.zone, count = kv.Value });
            result.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.kind, b.kind);
                if (c == 0) c = string.CompareOrdinal(a.zone, b.zone);
                if (c == 0) c = string.CompareOrdinal(a.def_id, b.def_id);
                return c;
            });
            if (result.Count > MaxEnemies) result.RemoveRange(MaxEnemies, result.Count - MaxEnemies);
            return result;
        }

        public static TechDto BuildTech(PlayerSlot slot)
        {
            var tech = new TechDto();
            var ps = PlayerState.Get(slot);
            if (ps != null)
            {
                tech.age = Mathf.Max(1, ps.Age);
                if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
                foreach (var t in GameDatabase.Techs)
                    if (t != null && !string.IsNullOrEmpty(t.id) && ps.HasTech(t.id)) tech.researched.Add(t.id);
                tech.researched.Sort(StringComparer.Ordinal);
            }

            var buildings = AllBuildings();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner != slot) continue;
                var q = b.GetComponent<ProductionQueue>();
                if (q == null) continue;
                float eta = 0f;
                for (int k = 0; k < q.Queue.Count; k++)
                {
                    var item = q.Queue[k];
                    if (item == null) continue;
                    float own = Mathf.Max(0f, item.RemainingTime);
                    if (item.IsTech)
                        tech.researching.Add(new ResearchingDto { tech_id = item.Id, eta_s = Math.Round(eta + own, 1) });
                    // a stacked slot trains Count units one after another
                    eta += own + Mathf.Max(0, item.Count - 1) * Mathf.Max(0f, item.TotalTime);
                }
            }
            tech.researching.Sort((a, b) => a.eta_s.CompareTo(b.eta_s));
            return tech;
        }

        public static List<BuildingGroupDto> BuildBuildings(PlayerSlot slot)
        {
            var groups = new Dictionary<string, BuildingAcc>();
            var buildings = AllBuildings();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner != slot) continue;
                string def = b.CanonicalBuildingId;
                if (string.IsNullOrEmpty(def)) continue;
                if (!groups.TryGetValue(def, out var acc)) groups[def] = acc = new BuildingAcc();
                acc.Count++;
                if (!b.IsConstructed) acc.Unfinished++;
                acc.HpSum += b.MaxHp > 0 ? Mathf.Clamp01((float)b.CurrentHp / b.MaxHp) : 0f;
                var q = b.GetComponent<ProductionQueue>();
                if (q != null)
                    for (int k = 0; k < q.Queue.Count; k++)
                    {
                        var item = q.Queue[k];
                        if (item == null || string.IsNullOrEmpty(item.Id)) continue;
                        for (int n = 0; n < Mathf.Max(1, item.Count); n++) acc.Training.Add(item.Id);
                    }
            }

            var result = new List<BuildingGroupDto>(groups.Count);
            foreach (var kv in groups)
                result.Add(new BuildingGroupDto
                {
                    def_id = kv.Key,
                    count = kv.Value.Count,
                    hp_pct = Mathf.Clamp(Mathf.RoundToInt(kv.Value.HpSum / kv.Value.Count * 100f), 0, 100),
                    under_construction = kv.Value.Unfinished,
                    training = kv.Value.Training
                });
            result.Sort((a, b) => string.CompareOrdinal(a.def_id, b.def_id));
            if (result.Count > MaxBuildings) result.RemoveRange(MaxBuildings, result.Count - MaxBuildings);
            return result;
        }

        /// <summary>Last 120 s of the local player's events, newest first, at most 50. Empty for a non-local slot.</summary>
        public static List<RecentEventDto> BuildRecentEvents(PlayerSlot slot)
        {
            AiEventRecorder.PollNow();
            return AiEventRecorder.GetRecent(slot, MaxEvents);
        }

        static void Add(Dictionary<(string kind, string def, string zone), int> d, (string, string, string) key)
        {
            var k = (key.Item1, key.Item2, key.Item3);
            d.TryGetValue(k, out int n);
            d[k] = n + 1;
        }

        sealed class ArmyAcc
        {
            public int Count;
            public float HpSum;
            public readonly HashSet<string> Zones = new HashSet<string>();
            public readonly Dictionary<string, int> Stances = new Dictionary<string, int>();
        }

        sealed class BuildingAcc
        {
            public int Count, Unfinished;
            public float HpSum;
            public readonly List<string> Training = new List<string>();
        }
    }
}
