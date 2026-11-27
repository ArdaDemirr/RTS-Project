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
            { "swordsman", "Kılıçlı" }, { "knight", "Şövalye" }, { "rifleman", "Tüfekçi" },
            { "horse_archer", "Atlı Okçu" }, { "horse_rifleman", "Ejderha Süvarisi" }, { "dragoon", "Ejderha Süvarisi" },
            { "dire wolf", "Korkunç Kurt" }, { "wolf", "Kurt" }, { "deer", "Geyik" }, { "boar", "Yaban Domuzu" },
        };

        static readonly Dictionary<string, string> Buildings = new Dictionary<string, string>
        {
            { "town_center", "Şehir Merkezi" }, { "house", "Ev" }, { "barracks", "Kışla" },
            { "archery_range", "Okçuluk Alanı" }, { "stable", "Ahır" }, { "farm", "Çiftlik" },
            { "lumber_camp", "Kereste Kampı" }, { "mining_camp", "Maden Kampı" },
            { "blacksmith", "Demirci" }, { "market", "Pazar" }, { "windmill", "Değirmen" },
            { "church", "Cami" }, { "castle", "Kale" }, { "wonder", "Harika" },
            { "watchtower", "Gözetleme Kulesi" }, { "watch_tower", "Gözetleme Kulesi" }, { "wall_door", "Sur Kapısı" }, { "wall", "Sur" }, { "walldoor", "Sur Kapısı" },
        };

        static readonly Dictionary<string, string> Techs = new Dictionary<string, string>
        {
            { "age_1", "Çağ I" }, { "age_2", "Çağ II" }, { "age_3", "Çağ III" }, { "age_4", "Çağ IV" },
            { "iron_weapons", "Demir Silahlar" },
            { "loom", "Dokuma Tezgahı" }, { "wheelbarrow", "El Arabası" }, { "hand_cart", "Çekçek Arabası" },
            { "town_watch", "Şehir Nöbeti" }, { "town_patrol", "Şehir Devriyesi" },
            { "horse_collar", "At Boyunduruğu" }, { "heavy_plow", "Ağır Saban" }, { "crop_rotation", "Ekin Nöbeti" },
            { "gang_saw", "Çift Kollu Bıçkı" }, { "log_flume", "Tomruk Kanalı" }, { "two_man_saw", "İki Kişilik Testere" },
            { "placer_mines", "Altın Havzası" }, { "amalgamation", "Amalgamasyon" },
            { "stone_chisels", "Taş Keskisi" }, { "blast_mining", "Kaya Patlatma" },
            { "hunting_dogs", "Av Köpekleri" }, { "steel_traps", "Çelik Kapanlar" },
            { "great_coat", "Kalın Palto" }, { "blunderbuss", "Harlı Piştov" }, { "guilds", "Loncalar" },
            { "forging", "Dövme Demir" }, { "iron_casting", "Demir Döküm" }, { "blast_furnace", "Yüksek Fırın" },
            { "fletching", "Ok Tüyleme" }, { "bodkin_arrow", "Zırh Delen Ok" }, { "bracer", "Kolçak" },
            { "scale_mail", "Pullu Zırh" }, { "chain_mail", "Zincir Zırh" }, { "plate_mail", "Plaka Zırh" },
            { "scale_barding", "At Pullu Zırhı" }, { "chain_barding", "At Zincir Zırhı" }, { "plate_barding", "At Plaka Zırhı" },
            { "padded_archer_armor", "Dolgulu Okçu Zırhı" }, { "leather_archer_armor", "Deri Okçu Zırhı" }, { "ring_archer_armor", "Halkalı Okçu Zırhı" },
            { "supplies", "İkmal Hatları" }, { "arson", "Kundakçılık" }, { "squires", "Silahtarlar" }, { "infantry_breastplate", "Piyade Göğüs Zırhı" },
            { "thumb_ring", "Okçu Yüzüğü" }, { "counter_rifling", "Yivli Namlu" }, { "parthian_tactics", "Part Taktiği" },
            { "bloodlines", "Safkan Atlar" }, { "husbandry", "At Yetiştiriciliği" }, { "cavalry_cuirass", "Süvari Göğüs Zırhı" },
            { "herbal_medicine", "Şifalı Otlar" }, { "treadmill_crane", "İnşaat Vinci" }, { "masonry", "Taş İşçiliği" },
            { "standing_army", "Düzenli Ordu" }, { "architecture", "Mimarlık" },
            { "guard_tower", "Muhafız Kulesi" }, { "fortified_outpost", "Tahkimli Kule" },
            { "fortified_wall", "Tahkimli Sur" },
            { "star_fort", "Yıldız Tabya" }, { "conscription", "Seferberlik" }, { "sappers", "Lağımcılar" },
        };

        static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            // birimler
            { "worker", "Kaynak toplar, bina yapar ve onarır." },
            { "spearman", "Süvarilere karşı güçlü, ucuz ön saf askeri." },
            { "archer", "Uzaktan ok yağdırır; yakın dövüşte zayıftır." },
            { "cavalry", "Hızlı süvari; okçuları ve işçileri avlar." },
            { "swordsman", "Dayanıklı piyade; mızraklılara karşı iyidir." },
            { "knight", "Ağır zırhlı şövalye; sahanın en sağlam birimi." },
            { "rifleman", "Tüfekle zırhı deler, uzaktan ağır vurur." },
            { "horse_archer", "Atın üstünden ok atar; vur-kaç taktiğinin ustası." },
            { "horse_rifleman", "Hızlı ve ateş gücü yüksek atlı tüfekçi." },
            // binalar
            { "town_center", "Köyün kalbi: işçi üretir, kaynakları toplar, çağ atlatır." },
            { "house", "Nüfus sınırını artırır; daha çok birim için Ev kur." },
            { "barracks", "Mızraklı ve kılıçlı gibi piyadeleri eğitir." },
            { "archery_range", "Okçu ve tüfekçi eğitir." },
            { "stable", "Süvari, şövalye, atlı okçu ve ejderha süvarisi eğitir." },
            { "farm", "250 Gıda sağlayan tarla; tükendiğinde yok olur veya otomatik ekilir." },
            { "lumber_camp", "Odun teslim noktası; oduncular yakında çalışsın." },
            { "mining_camp", "Altın ve Taş teslim noktası; madenciler yakında çalışsın." },
            { "watch_tower", "Çevreyi gözetler ve yaklaşan düşmana ok atar." },
            { "blacksmith", "Askerlerin saldırı ve zırh gücünü geliştirir." },
            { "windmill", "Çiftliklerin Gıda üretimini hızlandırır ve otomatik ekim sağlar." },
            { "church", "Kutsal cami; alan şifası ve sivil/askeri araştırmalar sağlar." },
            { "market", "Kaynak takası ve ekonomik teknolojilerin araştırıldığı pazar yeri." },
            { "castle", "Güçlü savunma yapısı; özel araştırmalar ve yüksek koruma sunar." },
            { "wonder", "Zafer için dikilen büyük harika; korumayı unutma!" },
            { "wall", "Düşman akınını yavaşlatan sağlam sur." },
            { "wall_door", "Surda kendi birimlerinin geçtiği kapı." },
            // teknolojiler
            { "age_2", "Çağ II'ye (Feodal Çağ) geçer; Okçuluk Alanı, Ahır, Demirci ve Cami ile yeni birimleri açar." },
            { "age_3", "Çağ III'e (Kale Çağı) geçer; Kale, Şövalye, Tüfekçi, Atlı Okçu ve Ejderha Süvarisini açar." },
            { "age_4", "Çağ IV'e (İmparatorluk Çağı) geçer; Harika ve en üst kademe imparatorluk araştırmalarını açar." },
            { "iron_weapons", "Piyade ve süvarilerin saldırı gücünü artırır." },
            { "loom", "İşçilere +15 Can ve +1 Zırh kazandırır." },
            { "wheelbarrow", "İşçilerin taşıma kapasitesini +5 ve hızını %10 artırır." },
            { "hand_cart", "İşçilerin taşıma kapasitesini ek +7 ve hızını %10 artırır." },
            { "town_watch", "Tüm binaların görüş mesafesini +4m artırır." },
            { "town_patrol", "Tüm binaların görüş mesafesini ek +4m artırır." },
            { "horse_collar", "Çiftliklerin gıda verimini +100 artırır (toplam 350 Gıda)." },
            { "heavy_plow", "Çiftliklerin gıda verimini ek +125 artırır (toplam 475) ve işçilere +2 taşıma verir." },
            { "crop_rotation", "Çiftliklerin gıda verimini ek +175 artırır (toplam 650 Gıda)." },
            { "gang_saw", "İşçilerin odun kesme hızını %15 artırır." },
            { "log_flume", "İşçilerin odun toplama hızını ek %15 artırır." },
            { "two_man_saw", "İşçilerin odun kesme hızını ek %10 artırır." },
            { "placer_mines", "İşçilerin altın madenciliği hızını %15 artırır." },
            { "amalgamation", "İşçilerin altın madenciliği hızını ek %20 artırır." },
            { "stone_chisels", "İşçilerin taş madenciliği hızını %15 artırır." },
            { "blast_mining", "İşçilerin taş madenciliği hızını ek %20 artırır." },
            { "hunting_dogs", "İşçilerin gıda toplama hızını %10 artırır." },
            { "steel_traps", "İşçilerin gıda toplama hızını ek %20 artırır." },
            { "great_coat", "İşçilerin canını (+20 Can) artırarak baskınlara karşı daha dayanıklı kılar." },
            { "blunderbuss", "İşçilerin saldırı gücünü (+3 Hasar) artırarak kendilerini savunmalarını sağlar." },
            { "guilds", "Pazar alım-satım komisyon makasını yarıya indirir (-10 Altın alış, +10 Altın satış)." },
            { "forging", "Piyade ve süvarilerin yakın dövüş saldırısını +1 artırır." },
            { "iron_casting", "Piyade ve süvarilerin yakın dövüş saldırısını ek +1 artırır." },
            { "blast_furnace", "Piyade ve süvarilerin yakın dövüş saldırısını ek +2 artırır." },
            { "fletching", "Menzilli birimlerin ve kulelerin hasarını +1, menzilini +1m artırır." },
            { "bodkin_arrow", "Menzilli birimlerin ve kulelerin hasarını ek +1, menzilini +1m artırır." },
            { "bracer", "Menzilli birimlerin ve kulelerin hasarını ek +2, menzilini +1m artırır." },
            { "scale_mail", "Piyadelerin zırhını +1 artırır." },
            { "chain_mail", "Piyadelerin zırhını ek +1 artırır." },
            { "plate_mail", "Piyadelerin zırhını ek +2 artırır." },
            { "scale_barding", "Süvarilerin zırhını +1 artırır." },
            { "chain_barding", "Süvarilerin zırhını ek +1 artırır." },
            { "plate_barding", "Süvarilerin zırhını ek +2 artırır." },
            { "padded_archer_armor", "Yaya menzilli birimlerin zırhını +1 artırır." },
            { "leather_archer_armor", "Yaya menzilli birimlerin zırhını ek +1 artırır." },
            { "ring_archer_armor", "Yaya menzilli birimlerin zırhını ek +2 artırır." },
            { "supplies", "Kışla piyadelerinin Gıda maliyetini 15 azaltır." },
            { "arson", "Piyadelerin düşman binalarına verdiği hasarı +3 artırır." },
            { "squires", "Piyadelerin yürüyüş hızını %10 artırır." },
            { "infantry_breastplate", "Piyadelerin maksimum canını %15 artırır." },
            { "thumb_ring", "Okçu ve Atlı Okçuların atış hızını %15 artırır." },
            { "counter_rifling", "Tüfekçi ve Ejderha Süvarilerinin saldırı gücünü +3 artırır." },
            { "parthian_tactics", "Atlı Okçu ve Ejderha Süvarilerine +2 Zırh ve Mızraklılara karşı +2 hasar verir." },
            { "bloodlines", "Tüm atlı birimlere +20 Can kazandırır." },
            { "husbandry", "Tüm atlı birimlerin hareket hızını %10 artırır." },
            { "cavalry_cuirass", "Tüm atlı birimlere ek +25 Can kazandırır." },
            { "herbal_medicine", "Binalarda garnizondaki birimlerin iyileşme hızını 4 katına çıkarır." },
            { "treadmill_crane", "İşçilerin bina inşa hızını %20 artırır." },
            { "masonry", "Tüm binalara +%10 Can ve +1 Zırh kazandırır." },
            { "standing_army", "Askeri binalarda birim eğitim hızını %20 artırır." },
            { "architecture", "Tüm binalara ek +%10 Can ve +1 Zırh kazandırır." },
            { "guard_tower", "Gözetleme Kulelerine +400 Can ve +3 Saldırı Gücü kazandırır." },
            { "fortified_outpost", "Gözetleme Kulelerine ek +500 Can, +3 Saldırı Gücü ve +1m Menzil kazandırır." },
            { "fortified_wall", "Tüm ahşap surları ve kapıları taş sura dönüştürür; Surlara +1000 Can, Kapılara +1250 Can ve +2 Zırh verir." },
            { "star_fort", "Kalelere +1500 Can ve +4 Saldırı Gücü kazandırır." },
            { "conscription", "Tüm askeri binalarda birim üretim hızını %25 artırır." },
            { "sappers", "İşçilerin düşman bina ve surlarına verdiği yıkım hasarını +15 artırır." },
        };

        /// <summary>Turkish one-line description for a unit/building/tech id; the JSON text only when the id is unknown.</summary>
        public static string Description(string id, string fallback)
        {
            if (!string.IsNullOrEmpty(id) && Descriptions.TryGetValue(Normalize(id), out var tr)) return tr;
            return fallback;
        }

        static string Normalize(string id) => id.Trim().ToLowerInvariant().Replace(' ', '_');

        static string Lookup(Dictionary<string, string> map, string key, string fallback)
        {
            if (!string.IsNullOrEmpty(key) && map.TryGetValue(key.Trim().ToLowerInvariant().Replace(' ', '_'), out var tr)) return tr;
            if (!string.IsNullOrEmpty(key) && map.TryGetValue(key.Trim().ToLowerInvariant(), out tr)) return tr;
            return fallback;
        }

        public static string BuildingName(string id, string fallback = null) => Lookup(Buildings, Building.NormalizeBuildingId(id), fallback ?? id);

        /// <summary>Turkish name of a building id (normalized) or a unit id; false when the id is unknown.</summary>
        public static bool TryName(string id, out string name)
        {
            name = null;
            if (string.IsNullOrEmpty(id)) return false;
            name = Lookup(Buildings, Building.NormalizeBuildingId(id), null) ?? Lookup(Buildings, id, null) ?? Lookup(Units, id, null) ?? Lookup(Techs, id, null);
            return name != null;
        }

        // Gameplay cannot reference UI: hand it this table so its texts (e.g. "Önce Kışla inşa edilmeli") use the same names
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterWithGameplay()
        {
            BuildingPlacementManager.DisplayNameProvider = id => TryName(id, out var n) ? n : null;
            BuildingPlacementManager.AgeNameProvider = id => TechName(id, null);
        }

        /// <summary>Name of a prerequisite id (building first, then tech).</summary>
        public static string RequirementName(string id)
        {
            string b = Lookup(Buildings, Building.NormalizeBuildingId(id), null);
            return b ?? Lookup(Techs, id, id);
        }

        public static string UnitName(string idOrName, string fallback = null) => Lookup(Units, idOrName, fallback ?? idOrName);
        /// <summary>The one age name used everywhere: "Çağ I", "Çağ II", ...</summary>
        public static string AgeName(int age) => Lookup(Techs, "age_" + age, "Çağ " + age);
        public static string TechName(string id, string fallback = null) => Lookup(Techs, id, fallback ?? id);

        public static string UnitTitle(Unit u)
        {
            string raw = !string.IsNullOrEmpty(u.UnitName) ? u.UnitName : u.gameObject.name;
            string tr = Lookup(Units, u.UnitId, null);
            return tr ?? Lookup(Units, raw, raw);
        }

        /// <summary>TASKS 5.2: wall action panel button that turns the selected wall segment into a gate.</summary>
        public const string ConvertToGateTitle = "Kapıya Çevir";
        public const string ConvertToGateDescription = "Seçili sur parçasını yerinde bir sur kapısına dönüştürür. Dost birimler geçer; düşman kapıyı yıkmadan geçemez.";
        public const string ConvertToGateUnfinished = "• Sur parçası önce tamamlanmalı";

        public static string BuildingTitle(Building b)
        {
            string id = Building.NormalizeBuildingId(!string.IsNullOrEmpty(b.BuildingId) ? b.BuildingId : b.BuildingName);
            return Lookup(Buildings, id, b.BuildingName);
        }
    }
}
