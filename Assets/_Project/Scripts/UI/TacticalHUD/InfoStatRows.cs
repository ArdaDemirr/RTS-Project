using System.Collections.Generic;
using System.Globalization;
using Emberfront.Gameplay;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Pure (scene-free) text builders for the info panel stat rows, so they can be unit tested.
    /// All labels are Turkish. Inputs are plain values read from replicated components / units.json.
    /// </summary>
    public static class InfoStatRows
    {
        public static string Num(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        public static string StanceLabel(UnitStance s) => s switch
        {
            UnitStance.Aggressive => "Saldırgan",
            UnitStance.Defensive => "Bölgeni Koru",
            UnitStance.StandGround => "Yerini Koru",
            UnitStance.Passive => "Pasif",
            _ => s.ToString()
        };

        /// <summary>Turkish name for a counter tag from units.json (armor classes or unit ids).</summary>
        public static string CounterName(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            switch (tag.Trim().ToLowerInvariant())
            {
                case "cavalry": return "Süvari";
                case "infantry": return "Piyade";
                case "ranged": return "Menzilli";
                case "archer": return "Okçu";
                case "worker": return "İşçi";
                case "siege": return "Kuşatma";
                case "building":
                case "buildings": return "Binalar";
                case "all combat units": return "Tüm Askerler";
                default: return UiNames.UnitName(tag, tag);
            }
        }

        public static string JoinCounters(IEnumerable<string> tags)
        {
            if (tags == null) return "";
            var parts = new List<string>();
            foreach (var t in tags)
            {
                string n = CounterName(t);
                if (!string.IsNullOrEmpty(n) && !parts.Contains(n)) parts.Add(n);
            }
            return string.Join(", ", parts);
        }

        /// <summary>"Güçlü: A, B  |  Zayıf: C" or empty when neither list has entries.</summary>
        public static string CounterLine(IEnumerable<string> strengths, IEnumerable<string> weaknesses)
        {
            string s = JoinCounters(strengths);
            string w = JoinCounters(weaknesses);
            if (s.Length == 0 && w.Length == 0) return "";
            if (s.Length == 0) return $"Zayıf: <color=#ff8888>{w}</color>";
            if (w.Length == 0) return $"Güçlü: <color=#88ff88>{s}</color>";
            return $"Güçlü: <color=#88ff88>{s}</color>  |  Zayıf: <color=#ff8888>{w}</color>";
        }

        public static string AttackRow(int damage, float range, float interval)
        {
            string t = $"Saldırı: {damage}   |   Menzil: {Num(range)}m";
            if (interval > 0f) t += $"   |   Aralık: {Num(interval)}s";
            return t;
        }

        public static string DefenceRow(int armor, float speed, float vision)
        {
            string t = $"Zırh: {armor}   |   Hız: {Num(speed)}";
            if (vision > 0f) t += $"   |   Görüş: {Num(vision)}m";
            return t;
        }

        public static string StateStanceRow(string stateMarkup, UnitStance stance)
            => $"{stateMarkup}   |   Duruş: <color=#ffdd44>{StanceLabel(stance)}</color>";

        public static string BuildingStatsRow(int armor, float vision)
            => vision > 0f ? $"Zırh: {armor}   |   Görüş: {Num(vision)}m" : $"Zırh: {armor}";

        public static string BuildingProducesRow(IEnumerable<string> trainIds)
        {
            var names = new List<string>();
            if (trainIds != null)
                foreach (var id in trainIds) if (!string.IsNullOrEmpty(id)) names.Add(UiNames.UnitName(id, id));
            return names.Count == 0 ? "" : "Üretir: " + string.Join(", ", names);
        }
    }
}
