using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.AI.Snapshot
{
    /// <summary>
    /// Keeps the last 120 s of gameplay events of the LOCAL player only. The game publishes almost nothing on the EventBus
    /// (only ResourceDepleted / MatchEnded, neither is in the snapshot schema), so events are derived by diffing the local
    /// player's scene state every 0.5 s. That also works on an online client, which only has mirrored state.
    /// </summary>
    public static class AiEventRecorder
    {
        public const float RetentionSeconds = 120f;
        const float PollInterval = 0.5f;
        const float UnderAttackCooldown = 5f;     // per zone
        const float EnemySpottedCooldown = 10f;   // per kind+def+zone, so vision-edge flicker does not spam
        const int MaxStored = 200;

        sealed class Entry { public string Type, Zone, DefId; public float Time; }
        const float ArmyDestroyedWindow = 30f;
        sealed class UnitRec { public string Def, Zone; public int Hp; public bool Military; }
        sealed class BuildingRec { public string Def, Zone; public int Hp; public bool Constructed; }

        static readonly List<Entry> _events = new List<Entry>();
        static Dictionary<Unit, UnitRec> _units = new Dictionary<Unit, UnitRec>();
        static Dictionary<Building, BuildingRec> _buildings = new Dictionary<Building, BuildingRec>();
        static readonly HashSet<string> _researched = new HashSet<string>();
        static readonly HashSet<string> _enemiesNow = new HashSet<string>();
        static readonly Dictionary<string, float> _lastSpotted = new Dictionary<string, float>();
        static readonly Dictionary<string, float> _lastAttack = new Dictionary<string, float>();
        static Dictionary<Unit, UnitRec> _enemyVisible = new Dictionary<Unit, UnitRec>();
        static int _enemyMilitary, _age;
        static PlayerSlot _slot = PlayerSlot.None;
        static bool _baselined, _popCapped;
        static float _lastPoll = float.NegativeInfinity;
        static Driver _driver;

        /// <summary>Clock for event timestamps; tests replace it. Default: seconds since the scene loaded.</summary>
        public static Func<float> TimeSource;

        public static float Now() => TimeSource != null ? TimeSource() : Time.timeSinceLevelLoad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Reset();
            TimeSource = null;
            _driver = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartDriver()
        {
            if (_driver != null) return;
            var go = new GameObject("AiEventRecorder") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            _driver = go.AddComponent<Driver>();
        }

        /// <summary>Forgets all events and baselines (new match, tests).</summary>
        public static void Reset()
        {
            _events.Clear();
            _units.Clear();
            _buildings.Clear();
            _researched.Clear();
            _enemiesNow.Clear();
            _lastSpotted.Clear();
            _lastAttack.Clear();
            _enemyVisible.Clear();
            _enemyMilitary = 0;
            _age = 0;
            AiSnapshotBuilder.ResetMemory();
            _slot = PlayerSlot.None;
            _baselined = false;
            _popCapped = false;
            _lastPoll = float.NegativeInfinity;
        }

        /// <summary>Diffs the local player's state against the previous poll and records what changed.</summary>
        public static void PollNow()
        {
            var local = GameAuthority.LocalSlot;
            if (local != PlayerSlot.P1 && local != PlayerSlot.P2) return;
            float now = Now();
            if (local != _slot)
            {
                Reset();                 // the local slot changed (online client got its slot): start over
                _slot = local;
            }
            else if (_baselined && now < _lastPoll)
            {
                Reset();                 // clock went backwards: a new scene/match started
                _slot = local;
            }
            _lastPoll = now;
            Diff(local, now);
            Prune(now);
        }

        /// <summary>Events of the local player, newest first. A snapshot for another slot gets none.</summary>
        public static List<RecentEventDto> GetRecent(PlayerSlot slot, int max)
        {
            var result = new List<RecentEventDto>();
            if (slot != _slot) return result;
            float now = Now();
            Prune(now);
            for (int i = _events.Count - 1; i >= 0 && result.Count < max; i--)
            {
                var e = _events[i];
                result.Add(new RecentEventDto
                {
                    type = e.Type,
                    zone = string.IsNullOrEmpty(e.Zone) ? null : e.Zone,
                    def_id = string.IsNullOrEmpty(e.DefId) ? null : e.DefId,
                    seconds_ago = Math.Round(Math.Max(0f, now - e.Time), 1)
                });
            }
            return result;
        }

        static void Prune(float now)
        {
            int drop = 0;
            while (drop < _events.Count && now - _events[drop].Time > RetentionSeconds) drop++;
            if (_events.Count - drop > MaxStored) drop = _events.Count - MaxStored;
            if (drop > 0) _events.RemoveRange(0, drop);
        }

        static void Record(string type, string zone, string def, float now) =>
            _events.Add(new Entry { Type = type, Zone = zone, DefId = def, Time = now });

        static void Diff(PlayerSlot slot, float now)
        {
            bool baseline = !_baselined;

            // Units: new = training_completed, gone/dead = unit_lost, hp drop = under_attack
            var units = new Dictionary<Unit, UnitRec>(_units.Count + 8);
            var active = AiSnapshotBuilder.AllUnits();
            for (int i = 0; i < active.Count; i++)
            {
                var u = active[i];
                if (u == null || u.IsDead || u.Owner != slot || string.IsNullOrEmpty(u.UnitId)) continue;
                var rec = new UnitRec { Def = u.UnitId, Zone = ZoneMap.ZoneOf(u.transform.position), Hp = u.CurrentHp };
                units[u] = rec;
                if (baseline) continue;
                if (_units.TryGetValue(u, out var old))
                {
                    if (rec.Hp < old.Hp) NoteAttack(rec.Zone, now);
                }
                else Record("training_completed", rec.Zone, rec.Def, now);
            }
            if (!baseline)
                foreach (var kv in _units)
                    if (!units.ContainsKey(kv.Key))
                    {
                        NoteAttack(kv.Value.Zone, now);   // something killed it: also an attack on that zone
                        Record("unit_lost", kv.Value.Zone, kv.Value.Def, now);
                    }
            _units = units;

            // Buildings: finished = building_completed, gone/dead = building_lost, hp drop = under_attack
            var buildings = new Dictionary<Building, BuildingRec>(_buildings.Count + 4);
            var bActive = AiSnapshotBuilder.AllBuildings();
            for (int i = 0; i < bActive.Count; i++)
            {
                var b = bActive[i];
                if (b == null || b.IsDead || b.Owner != slot) continue;
                string def = b.CanonicalBuildingId;
                if (string.IsNullOrEmpty(def)) continue;
                var rec = new BuildingRec { Def = def, Zone = ZoneMap.ZoneOf(b.transform.position), Hp = b.CurrentHp, Constructed = b.IsConstructed };
                buildings[b] = rec;
                if (baseline) continue;
                if (_buildings.TryGetValue(b, out var old))
                {
                    if (!old.Constructed && rec.Constructed) Record("building_completed", rec.Zone, rec.Def, now);
                    if (rec.Hp < old.Hp && rec.Constructed) NoteAttack(rec.Zone, now);
                }
            }
            if (!baseline)
                foreach (var kv in _buildings)
                    if (!buildings.ContainsKey(kv.Key)) Record("building_lost", kv.Value.Zone, kv.Value.Def, now);
            _buildings = buildings;

            // Research: a tech that was not researched before
            var ps = PlayerState.Get(slot);
            if (ps != null)
            {
                if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
                foreach (var t in GameDatabase.Techs)
                {
                    if (t == null || string.IsNullOrEmpty(t.id) || !ps.HasTech(t.id)) continue;
                    if (_researched.Add(t.id) && !baseline) Record("research_completed", null, t.id, now);
                }

                int age = Mathf.Max(1, ps.Age);
                if (_age > 0 && age > _age && !baseline) Record("age_up", null, "age_" + age, now);
                _age = age;

                bool capped = ps.PopCap > 0 && ps.Population >= ps.PopCap;
                if (capped && !_popCapped && !baseline) Record("pop_cap_reached", null, null, now);
                _popCapped = capped;
            }

            // Enemies that just came into view (same fog-filtered list the snapshot uses)
            DiffEnemyKills(slot, now, baseline);
            AiSnapshotBuilder.BuildEnemyTownCenter(slot);   // refreshes the last-seen town center memory

            _enemiesNow.Clear();
            foreach (var e in AiSnapshotBuilder.BuildVisibleEnemies(slot))
            {
                string key = e.kind + "|" + e.def_id + "|" + e.zone;
                _enemiesNow.Add(key);
                if (baseline) { _lastSpotted[key] = now; continue; }
                bool wasVisible = _lastSpotted.TryGetValue(key, out float last) && now - last <= EnemySpottedCooldown;
                _lastSpotted[key] = now;
                if (!wasVisible) Record("enemy_spotted", e.zone, e.def_id, now);
            }

            _baselined = true;
        }

        /// <summary>
        /// Enemy units that were visible at the previous poll and are now dead/destroyed = enemy_unit_killed (a unit that merely
        /// walked into the fog is still alive, so it is not counted). The game has no per-unit death hook that works on an
        /// online client, so this diffs the mirrored state like the other events. enemy_army_destroyed fires when the visible
        /// enemy military count falls from &gt;0 to 0 in a poll where a military enemy died and a kill happened in the last 30 s.
        /// </summary>
        static void DiffEnemyKills(PlayerSlot slot, float now, bool baseline)
        {
            var vis = AiSnapshotBuilder.Vis();
            var seen = new Dictionary<Unit, UnitRec>(_enemyVisible.Count + 8);
            int militaryNow = 0;
            if (vis != null)
            {
                var units = AiSnapshotBuilder.AllUnits();
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    if (u == null || u.IsDead || u.Owner == slot || (u.Owner != PlayerSlot.P1 && u.Owner != PlayerSlot.P2)) continue;
                    if (string.IsNullOrEmpty(u.UnitId) || !vis.IsVisibleTo(slot, u.transform.position)) continue;
                    bool mil = IsMilitary(u.Role);
                    seen[u] = new UnitRec { Def = u.UnitId, Zone = ZoneMap.ZoneOf(u.transform.position), Military = mil };
                    if (mil) militaryNow++;
                }
            }

            if (!baseline)
            {
                int militaryKilled = 0;
                foreach (var kv in _enemyVisible)
                {
                    if (seen.ContainsKey(kv.Key)) continue;
                    if (kv.Key != null && !kv.Key.IsDead) continue;   // still alive, just left our sight
                    Record("enemy_unit_killed", kv.Value.Zone, kv.Value.Def, now);
                    if (kv.Value.Military) militaryKilled++;
                }
                if (_enemyMilitary > 0 && militaryNow == 0 && militaryKilled > 0 && KilledWithin(now, ArmyDestroyedWindow))
                {
                    string zone = null;
                    foreach (var kv in _enemyVisible) if (kv.Value.Military) { zone = kv.Value.Zone; break; }
                    Record("enemy_army_destroyed", zone, null, now);
                }
            }
            _enemyVisible = seen;
            _enemyMilitary = militaryNow;
        }

        static bool IsMilitary(UnitRole r) => r != UnitRole.Worker && r != UnitRole.Animal && r != UnitRole.Beast;

        static bool KilledWithin(float now, float window)
        {
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (now - _events[i].Time > window) break;
                if (_events[i].Type == "enemy_unit_killed") return true;
            }
            return false;
        }

        static void NoteAttack(string zone, float now)
        {
            if (_lastAttack.TryGetValue(zone ?? string.Empty, out float last) && now - last < UnderAttackCooldown) return;
            _lastAttack[zone ?? string.Empty] = now;
            Record("under_attack", zone, null, now);
        }

        // Polls while the game runs so events are not missed between snapshot requests
        sealed class Driver : MonoBehaviour
        {
            float _next;
            void Update()
            {
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + PollInterval;
                try { PollNow(); }
                catch (Exception ex) { Debug.LogWarning("[AI] event recorder: " + ex.Message); }
            }
        }
    }
}
