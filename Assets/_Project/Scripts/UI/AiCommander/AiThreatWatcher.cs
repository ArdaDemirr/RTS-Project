using System.Collections.Generic;
using System.Text;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.Menu;
using UnityEngine;

namespace Emberfront.UI.AiCommander
{
    public enum ThreatReason { None, UnderAttack, EnemyArmyNear }

    /// <summary>One poll of the trigger: everything it needs, already reduced to plain values.</summary>
    public struct ThreatInput
    {
        public float Now;
        public bool Enabled;           // player setting "AI tehdit önerileri"
        public bool IsLocalPlayer;     // the local slot is a real player (P1/P2)
        public bool MatchOver;
        public bool RequestInFlight;   // a Laya/LLM request or an unanswered plan card is on screen
        public bool Typing;            // the player is typing (or a menu is open)
        public bool UnderAttack;       // an own building lost HP since the last poll
        public int NearEnemyMilitary;  // fog-visible enemy military units near own buildings
    }

    /// <summary>
    /// Pure decision logic for the proactive threat suggestion (EditMode-tested, no Unity objects):
    /// fires on "under attack" or when the visible enemy army near the base rises to the threshold from below;
    /// once per threat episode: after a suggestion the "under attack" path re-arms only when nothing attacked and no
    /// enemy military was near for RearmQuiet seconds (the near-army path re-arms when the count drops below the
    /// threshold); at most one suggestion per cooldown; never while busy, typing, disabled, after the match or for a
    /// non-player. A fire only starts a request: the episode and cooldown are spent by <see cref="Shown"/> (a card
    /// reached the player); <see cref="Skipped"/> (Laya not confident, no actions, panel busy, error) keeps the episode
    /// open and allows a retry after a short delay.
    /// </summary>
    public sealed class ThreatTrigger
    {
        public const float DefaultCooldown = 45f;
        public const int DefaultThreshold = 4;
        public const float DefaultRearmQuiet = 30f;
        public const float DefaultRetryDelay = 10f;

        public float Cooldown = DefaultCooldown;
        public int Threshold = DefaultThreshold;
        public float RearmQuiet = DefaultRearmQuiet;
        public float RetryDelay = DefaultRetryDelay;

        float _lastFire = float.NegativeInfinity;
        float _retryAt = float.NegativeInfinity;      // earliest retry after a skipped (not shown) suggestion
        bool _pending;             // fired, waiting for Shown / Skipped
        float _lastThreat = float.NegativeInfinity;   // last poll with an attack or any enemy military near the base
        bool _armed;               // near-army path: armed once the near-army count was seen below the threshold
        bool _attackArmed = true;  // under-attack path: armed at start and after RearmQuiet seconds without threat

        public ThreatReason Tick(in ThreatInput i)
        {
            if (i.NearEnemyMilitary < Threshold) _armed = true;
            if (i.UnderAttack || i.NearEnemyMilitary > 0) _lastThreat = i.Now;
            else if (i.Now - _lastThreat >= RearmQuiet) _attackArmed = true;
            if (_pending || !i.Enabled || !i.IsLocalPlayer || i.MatchOver || i.RequestInFlight || i.Typing) return ThreatReason.None;
            if (i.Now - _lastFire < Cooldown || i.Now < _retryAt) return ThreatReason.None;

            ThreatReason r = ThreatReason.None;
            if (i.UnderAttack && _attackArmed) r = ThreatReason.UnderAttack;
            else if (_armed && i.NearEnemyMilitary >= Threshold) r = ThreatReason.EnemyArmyNear;
            if (r != ThreatReason.None) _pending = true;
            return r;
        }

        /// <summary>The fired suggestion reached the player as a card: start the cooldown and close the episode.</summary>
        public void Shown(float now)
        {
            _pending = false;
            _lastFire = now;
            _armed = false;
            _attackArmed = false;   // one card per episode: the attack that follows the sighting is the same episode
        }

        /// <summary>The fired suggestion was not shown: keep the episode open and retry after <paramref name="retryAfter"/> s
        /// (default <see cref="RetryDelay"/>).</summary>
        public void Skipped(float now, float retryAfter = -1f)
        {
            _pending = false;
            _retryAt = now + (retryAfter >= 0f ? retryAfter : RetryDelay);
        }
    }

    /// <summary>What the local player can see of a threat (fog-filtered; no positions leave this struct except zone).</summary>
    public struct ThreatScan
    {
        public bool UnderAttack;
        public int NearMilitary;
        public List<(string name, int count)> Groups;   // Turkish unit name + count, largest first
        public string Zone;                              // zone id where most of the visible near enemies stand
    }

    /// <summary>Scene reader for the trigger: own building HP drops + visible enemy military near own buildings.</summary>
    public sealed class ThreatSensor
    {
        /// <summary>Lower bound of the "near own building" radius; the building's own vision radius is used when larger.</summary>
        public const float MinNearRadius = 15f;

        readonly Dictionary<Building, int> _hp = new Dictionary<Building, int>();
        readonly HashSet<Building> _seen = new HashSet<Building>();

        public ThreatScan Scan(PlayerSlot slot)
        {
            var scan = new ThreatScan { Groups = new List<(string, int)>() };
            var buildings = Building.Active;
            var units = Unit.Active;
            if (buildings == null || units == null) return scan;

            _seen.Clear();
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner != slot) continue;
                _seen.Add(b);
                if (_hp.TryGetValue(b, out int old) && b.CurrentHp < old) scan.UnderAttack = true;
                _hp[b] = b.CurrentHp;
            }
            if (_hp.Count != _seen.Count)
            {
                var gone = new List<Building>();
                foreach (var k in _hp.Keys) if (!_seen.Contains(k)) gone.Add(k);
                foreach (var k in gone) _hp.Remove(k);
            }

            IVisibilityService vis = GameServices.Visibility;
            if (vis == null) vis = VisibilityService.Instance;
            if (vis == null) return scan;   // no fog service: reveal nothing

            var byName = new Dictionary<string, int>();
            var byZone = new Dictionary<string, int>();
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || u.Owner == slot || (u.Owner != PlayerSlot.P1 && u.Owner != PlayerSlot.P2)) continue;
                if (!IsMilitary(u.Role)) continue;
                Vector3 p = u.transform.position;
                if (!vis.IsVisibleTo(slot, p)) continue;
                if (!NearOwnBuilding(buildings, slot, p)) continue;
                scan.NearMilitary++;
                string n = SelectionManager.ResolveUnitDisplayName(u);
                byName[n] = byName.TryGetValue(n, out int c) ? c + 1 : 1;
                string z = ZoneMap.ZoneOf(p);
                byZone[z] = byZone.TryGetValue(z, out int zc) ? zc + 1 : 1;
            }
            foreach (var kv in byName) scan.Groups.Add((kv.Key, kv.Value));
            scan.Groups.Sort((a, b) => b.count != a.count ? b.count.CompareTo(a.count) : string.CompareOrdinal(a.name, b.name));
            int best = 0;
            foreach (var kv in byZone) if (kv.Value > best) { best = kv.Value; scan.Zone = kv.Key; }
            return scan;
        }

        static bool NearOwnBuilding(IReadOnlyList<Building> buildings, PlayerSlot slot, Vector3 p)
        {
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || b.Owner != slot) continue;
                float r = Mathf.Max(MinNearRadius, b.EffectiveVisionRadius);
                Vector3 d = b.transform.position - p;
                d.y = 0f;
                if (d.sqrMagnitude <= r * r) return true;
            }
            return false;
        }

        public static bool IsMilitary(UnitRole r) => r != UnitRole.Worker && r != UnitRole.Animal && r != UnitRole.Beast;
    }

    /// <summary>Turkish texts of the threat card and the generated Laya question (pure, tested).</summary>
    public static class ThreatText
    {
        public static string ZoneLocative(string zone)
        {
            switch (zone)
            {
                case "north": return "kuzeyde";
                case "south": return "güneyde";
                case "east": return "doğuda";
                case "west": return "batıda";
                case "north_east": return "kuzeydoğuda";
                case "north_west": return "kuzeybatıda";
                case "south_east": return "güneydoğuda";
                case "south_west": return "güneybatıda";
                case "center": return "merkezde";
                default: return "üssün yakınında";
            }
        }

        static string Groups(List<(string name, int count)> groups)
        {
            var sb = new StringBuilder();
            if (groups == null) return "";
            for (int i = 0; i < groups.Count && i < 3; i++)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(groups[i].count).Append(' ').Append(groups[i].name);
            }
            return sb.ToString();
        }

        /// <summary>Card header, e.g. "6 Okçu kuzeyde görüldü — üssün saldırı altında".</summary>
        public static string Header(ThreatReason reason, ThreatScan scan)
        {
            string seen = scan.NearMilitary > 0 ? $"{Groups(scan.Groups)} {ZoneLocative(scan.Zone)} görüldü" : null;
            if (reason == ThreatReason.UnderAttack)
                return seen != null ? $"{seen} — üssün saldırı altında" : "Üssün saldırı altında";
            return seen ?? "Düşman ordusu üssün yakınında";
        }

        /// <summary>Question sent to Laya, e.g. "Üssüm saldırı altında, kuzeyde 6 Okçu görünüyor, ne yapmalıyım?".</summary>
        public static string Question(ThreatReason reason, ThreatScan scan)
        {
            var sb = new StringBuilder();
            if (reason == ThreatReason.UnderAttack) sb.Append("Üssüm saldırı altında, ");
            if (scan.NearMilitary > 0) sb.Append(ZoneLocative(scan.Zone)).Append(' ').Append(Groups(scan.Groups)).Append(" görünüyor, ");
            else if (reason != ThreatReason.UnderAttack) sb.Append("üssümün yakınında düşman ordusu var, ");
            sb.Append("ne yapmalıyım?");
            string q = sb.ToString();
            return char.ToUpper(q[0], System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) + q.Substring(1);
        }
    }

    /// <summary>"AI tehdit önerileri" setting (Esc menu > Ayarlar), persisted in PlayerPrefs, default on.</summary>
    public static class AiThreatSettings
    {
        public const string Key = "ai_threat_suggestions";

        public static bool Load(ISettingsStore store) => store == null || store.GetString(Key, "1") != "0";

        public static void Save(ISettingsStore store, bool on)
        {
            if (store == null) return;
            store.SetString(Key, on ? "1" : "0");
            store.Save();
        }

        static bool? s_current;

        public static bool Enabled
        {
            get { if (!s_current.HasValue) s_current = Load(PlayerPrefsStore.Instance); return s_current.Value; }
            set { s_current = value; Save(PlayerPrefsStore.Instance, value); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_current = null;
    }
}
