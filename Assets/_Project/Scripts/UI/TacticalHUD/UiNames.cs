using System.Collections.Generic;
using Emberfront.Gameplay;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>Turkish display names for UI only. GameData ids/names (read by the AI layer) stay English.</summary>
    public static class UiNames
    {
        static readonly Dictionary<string, string> Units = new Dictionary<string, string>
        {
            { "worker", "İşçi" }, { "spearman", "Mızraklı" }, { "archer", "Okçu" }, { "cavalry", "Süvari" },
            { "swordsman", "Kılıççı" }, { "knight", "Şövalye" }, { "rifleman", "Tüfekçi" },
            { "horse_archer", "Atlı Okçu" }, { "horse_rifleman", "Ejderha Süvarisi" }, { "dragoon", "Ejderha Süvarisi" },
            { "dire wolf", "Korkunç Kurt" }, { "wolf", "Kurt" }, { "deer", "Geyik" }, { "boar", "Yaban Domuzu" },
        };

        static readonly Dictionary<string, string> Buildings = new Dictionary<string, string>
        {
            { "town_center", "Şehir Merkezi" }, { "house", "Ev" }, { "barracks", "Kışla" },
            { "archery_range", "Okçuluk Alanı" }, { "stable", "Ahır" }, { "farm", "Çiftlik" },
            { "lumber_camp", "Kereste Kampı" }, { "mining_camp", "Maden Kampı" },
            { "blacksmith", "Demirci" }, { "market", "Pazar" }, { "windmill", "Değirmen" },
            { "church", "Kilise" }, { "castle", "Kale" }, { "wonder", "Harika" },
            { "watchtower", "Gözetleme Kulesi" }, { "wall", "Sur" }, { "walldoor", "Sur Kapısı" },
        };

        static readonly Dictionary<string, string> Techs = new Dictionary<string, string>
        {
            { "age_2", "Çağ II" }, { "iron_weapons", "Demir Silahlar" },
            { "fletching", "Ok Yapımı" }, { "wheelbarrow", "El Arabası" },
        };

        static string Lookup(Dictionary<string, string> map, string key, string fallback)
        {
            if (!string.IsNullOrEmpty(key) && map.TryGetValue(key.Trim().ToLowerInvariant().Replace(' ', '_'), out var tr)) return tr;
            if (!string.IsNullOrEmpty(key) && map.TryGetValue(key.Trim().ToLowerInvariant(), out tr)) return tr;
            return fallback;
        }

        public static string UnitName(string idOrName, string fallback = null) => Lookup(Units, idOrName, fallback ?? idOrName);
        public static string TechName(string id, string fallback = null) => Lookup(Techs, id, fallback ?? id);

        public static string UnitTitle(Unit u)
        {
            string raw = !string.IsNullOrEmpty(u.UnitName) ? u.UnitName : u.gameObject.name;
            string tr = Lookup(Units, u.UnitId, null);
            return tr ?? Lookup(Units, raw, raw);
        }

        public static string BuildingTitle(Building b)
        {
            string id = Building.NormalizeBuildingId(!string.IsNullOrEmpty(b.BuildingId) ? b.BuildingId : b.BuildingName);
            return Lookup(Buildings, id, b.BuildingName);
        }
    }
}
