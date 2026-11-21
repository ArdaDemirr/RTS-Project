using System.Collections.Generic;
using System.Globalization;
using Emberfront.Core;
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

        /// <summary>"Savunma: 9 hasar, 11 m menzil" for buildings with an attack block in buildings.json, else empty.</summary>
        public static string DefenseRow(BuildingDef d)
        {
            if (d == null || !d.HasAttack) return "";
            return $"Savunma: {d.attack.damage} hasar, {Num(d.attack.range)} m menzil";
        }

        /// <summary>"Savunma: 9 hasar, 11 m" for the main building stats row, else empty.</summary>
        public static string DefenseShort(BuildingDef d)
            => d == null || !d.HasAttack ? "" : $"Savunma: {d.attack.damage} hasar, {Num(d.attack.range)} m";

        /// <summary>Joins non-empty row parts with the card's "   |   " separator.</summary>
        public static string JoinRow(params string[] parts)
        {
            var kept = new List<string>();
            if (parts != null) foreach (var p in parts) if (!string.IsNullOrEmpty(p)) kept.Add(p);
            return string.Join("   |   ", kept);
        }

        public static string BuildingProducesRow(IEnumerable<string> trainIds)
        {
            var names = new List<string>();
            if (trainIds != null)
                foreach (var id in trainIds) if (!string.IsNullOrEmpty(id)) names.Add(UiNames.UnitName(id, id));
            return names.Count == 0 ? "" : "Üretir: " + string.Join(", ", names);
        }

        /// <summary>"50 Gıda, 20 Altın" in HUD order (Gıda, Odun, Altın, Taş); "Ücretsiz" when all zero.</summary>
        public static string CostText(CostDef c)
        {
            if (c == null) return "Ücretsiz";
            var parts = new List<string>();
            if (c.food > 0) parts.Add($"{c.food} Gıda");
            if (c.wood > 0) parts.Add($"{c.wood} Odun");
            if (c.gold > 0) parts.Add($"{c.gold} Altın");
            if (c.stone > 0) parts.Add($"{c.stone} Taş");
            return parts.Count == 0 ? "Ücretsiz" : string.Join(", ", parts);
        }

        /// <summary>Extra lines for the [+] details box of a unit (data from units.json).</summary>
        public static List<string> UnitDetailLines(UnitDef d)
        {
            var lines = new List<string>();
            if (d == null) return lines;
            string cls = string.IsNullOrEmpty(d.armor_class) ? "-" : CounterName(d.armor_class);
            lines.Add($"Zırh Sınıfı: {cls}   |   Nüfus: {d.pop}   |   Çağ: {Mathf0(d.age)}");
            string t = $"Maliyet: {CostText(d.cost)}";
            if (d.train_time > 0f) t += $"   |   Eğitim: {Num(d.train_time)}s";
            lines.Add(t);
            if (d.damage > 0 && d.attack_interval > 0f)
                lines.Add($"Saniyede Hasar: {Num(d.damage / d.attack_interval)}   |   Can: {d.hp}");
            var jobs = new List<string>();
            if (d.can_build) jobs.Add("İnşa");
            if (d.can_gather) jobs.Add("Toplama");
            if (jobs.Count > 0) lines.Add("Yetenek: " + string.Join(", ", jobs));
            return lines;
        }

        /// <summary>Extra lines for the [+] details box of a building (data from buildings.json).</summary>
        public static List<string> BuildingDetailLines(BuildingDef d)
        {
            var lines = new List<string>();
            if (d == null) return lines;
            string t = $"Maliyet: {CostText(d.cost)}";
            if (d.build_time > 0f) t += $"   |   İnşa: {Num(d.build_time)}s";
            lines.Add(t);
            string second = $"Çağ: {Mathf0(d.age)}";
            if (d.pop_bonus > 0) second += $"   |   Nüfus: +{d.pop_bonus}";
            if (d.size != null && d.size.Length >= 2 && d.size[0] > 0) second += $"   |   Boyut: {d.size[0]}x{d.size[1]}";
            lines.Add(second);
            if (d.dropoff != null && d.dropoff.Length > 0)
            {
                var res = new List<string>();
                foreach (var r in d.dropoff) res.Add(ResourceName(r));
                lines.Add("Kaynak Teslimi: " + string.Join(", ", res));
            }
            string defense = DefenseRow(d);
            if (defense.Length > 0) lines.Add(defense + $"   |   Atış Aralığı: {Num(d.attack.interval)}s");
            if (d.researches != null && d.researches.Length > 0) lines.Add($"Araştırma: {d.researches.Length} teknoloji");
            return lines;
        }

        public static string ResourceName(string id)
        {
            switch ((id ?? "").Trim().ToLowerInvariant())
            {
                case "food": return "Gıda";
                case "wood": return "Odun";
                case "gold": return "Altın";
                case "stone": return "Taş";
                default: return id;
            }
        }

        private static string Mathf0(int age) => age <= 0 ? "1" : age.ToString(CultureInfo.InvariantCulture);
    }
}
