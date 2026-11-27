using System;
using System.Collections.Generic;
using System.IO;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Central icon loader and cache for Building, Resource, Unit (weapon-based), Tech, Command, Stance, and Stat icons.
    /// Reads directly from Assets/_Project/Art/UI/{building icons, resource icons, unit icons, features icons}.
    /// </summary>
    public static class UiIconCatalog
    {
        public const string BuildingFolder = "Assets/_Project/Art/UI/building icons";
        public const string ResourceFolder = "Assets/_Project/Art/UI/resource icons";
        public const string UnitFolder = "Assets/_Project/Art/UI/unit icons";
        public const string FeatureFolder = "Assets/_Project/Art/UI/features icons";
        public const string TechFolder = "Assets/_Project/Art/UI/tech icons";

        private static readonly string[] TechBuildingSubfolders = new[]
        {
            "town_center", "windmill", "lumber_camp", "mining_camp", "market",
            "blacksmith", "barracks", "archery_range", "stable", "church",
            "watch_tower", "wall", "castle"
        };

        private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        public static void ClearCache() => _cache.Clear();

        public static Sprite GetBuilding(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId)) return null;
            string id = NormalizeBuildingId(buildingId);
            return LoadFromFolder(BuildingFolder, id);
        }

        public static Sprite GetUnit(string unitId)
        {
            if (string.IsNullOrEmpty(unitId)) return null;
            string id = unitId.Trim().ToLowerInvariant();
            if (id.Contains("deer") || id.Contains("boar") || id.Contains("sheep") || id.Contains("animal"))
                id = "animal";
            return LoadFromFolder(UnitFolder, id);
        }

        public static Sprite GetResource(ResourceType type)
        {
            string name = type switch
            {
                ResourceType.Food => "food",
                ResourceType.Wood => "wood",
                ResourceType.Gold => "gold",
                ResourceType.Stone => "stone",
                _ => "wood"
            };
            return LoadFromFolder(ResourceFolder, name);
        }

        public static Sprite GetResourceByName(string resourceKey)
        {
            if (string.IsNullOrEmpty(resourceKey)) return null;
            return LoadFromFolder(ResourceFolder, resourceKey.Trim().ToLowerInvariant());
        }

        public static Sprite GetPopulation() => LoadFromFolder(ResourceFolder, "population");

        public static Sprite GetAge(int age)
        {
            int clamped = Mathf.Clamp(age, 1, 4);
            var s = LoadFromFolder(ResourceFolder, $"age_{clamped}");
            if (s != null) return s;
            return LoadFromFolder(BuildingFolder, $"age_{clamped}");
        }

        public static Sprite GetFeature(string featureKey)
        {
            if (string.IsNullOrEmpty(featureKey)) return null;
            string k = featureKey.Trim().ToLowerInvariant();
            var s = LoadFromFolder(FeatureFolder, k);
            if (s != null) return s;
            for (int i = 0; i < TechBuildingSubfolders.Length; i++)
            {
                s = LoadFromFolder($"{TechFolder}/{TechBuildingSubfolders[i]}", k);
                if (s != null) return s;
            }
            s = LoadFromFolder(UnitFolder, k);
            if (s != null) return s;
            return LoadFromFolder(BuildingFolder, k);
        }

        public static Sprite GetTech(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return null;
            string lower = techId.Trim().ToLowerInvariant();

            // 1. Primary: building-scoped tech folder (Assets/_Project/Art/UI/tech icons/<building_id>/<tech_id>.png)
            if (GameDatabase.IsLoaded && GameDatabase.TryGetTech(lower, out var tDef) && !string.IsNullOrEmpty(tDef.researched_at))
            {
                var scoped = LoadFromFolder($"{TechFolder}/{NormalizeBuildingId(tDef.researched_at)}", lower);
                if (scoped != null) return scoped;
            }

            // 2. Scan all building tech subfolders + features icons
            var s = GetFeature(lower);
            if (s != null) return s;

            // 3. Intelligent fallbacks for market & economy upgrades
            return lower switch
            {
                "hunting_dogs" or "steel_traps" => GetResource(ResourceType.Food),
                "gang_saw" or "log_flume" or "two_man_saw" => GetResource(ResourceType.Wood),
                "placer_mines" or "amalgamation" => GetResource(ResourceType.Gold),
                "stone_chisels" or "blast_mining" => GetResource(ResourceType.Stone),
                "great_coat" or "loom" => GetFeature("stat_hp") ?? GetFeature("stat_armor"),
                "blunderbuss" => GetFeature("stat_ranged"),
                _ => null
            };
        }

        public static string NormalizeBuildingId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string id = BuildingDef.NormalizeId(raw);
            return id switch
            {
                "archery" => "archery_range",
                "archeryrange" => "archery_range",
                "lumbermill" => "lumber_camp",
                "minecamp" => "mining_camp",
                "watchtower" => "watch_tower",
                "watchtower_a" => "watch_tower",
                "watchtower_b" => "watch_tower",
                "house_a" => "house",
                "house_b" => "house",
                "home_a" => "house",
                "home_b" => "house",
                "towncenter" => "town_center",
                "home_tower" => "town_center",
                "walldoor" => "wall_door",
                "gate" => "wall_door",
                _ => id
            };
        }

        private static Sprite LoadFromFolder(string folder, string fileBaseName)
        {
            if (string.IsNullOrEmpty(fileBaseName)) return null;
            string assetPath = $"{folder}/{fileBaseName}.png";
            if (_cache.TryGetValue(assetPath, out var cached) && cached != null)
                return cached;

            Sprite sprite = null;

#if UNITY_EDITOR
            sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                var tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                if (tex != null)
                {
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = fileBaseName;
                }
            }
#endif

            if (sprite == null)
                sprite = UiSpriteCatalog.Get(assetPath.Substring("Assets/_Project/Art/UI/".Length));

            if (sprite == null)
            {
                string fullPath = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
                if (File.Exists(fullPath))
                {
                    byte[] bytes = File.ReadAllBytes(fullPath);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (tex.LoadImage(bytes))
                    {
                        tex.name = fileBaseName;
                        sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        sprite.name = fileBaseName;
                    }
                }
            }

            if (sprite != null)
            {
                _cache[assetPath] = sprite;
            }
            return sprite;
        }
    }
}
