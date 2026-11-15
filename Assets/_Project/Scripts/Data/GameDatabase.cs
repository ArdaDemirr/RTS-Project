using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Data
{
    [Serializable]
    internal class UnitsWrapper
    {
        public int schema_version;
        public List<UnitDef> units;
    }

    [Serializable]
    internal class BuildingsWrapper
    {
        public int schema_version;
        public List<BuildingDef> buildings;
    }

    [Serializable]
    internal class TechsWrapper
    {
        public int schema_version;
        public List<TechDef> techs;
    }

    [Serializable]
    internal class ResourcesWrapper
    {
        public int schema_version;
        public List<string> resource_types;
        public List<ResourceNodeTypeDef> node_types;
    }

    public static class GameDatabase
    {
        private static bool _isLoaded;
        private static readonly Dictionary<string, UnitDef> _units = new Dictionary<string, UnitDef>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BuildingDef> _buildings = new Dictionary<string, BuildingDef>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, TechDef> _techs = new Dictionary<string, TechDef>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ResourceNodeTypeDef> _nodes = new Dictionary<string, ResourceNodeTypeDef>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Dictionary<ArmorClass, float>> _multipliers = new Dictionary<string, Dictionary<ArmorClass, float>>(StringComparer.OrdinalIgnoreCase);

        public static GameConfigDef Config { get; private set; } = new GameConfigDef();
        public static ZoneMapDef Zones { get; private set; } = new ZoneMapDef();

        public static IReadOnlyCollection<UnitDef> Units => _units.Values;
        public static IReadOnlyCollection<BuildingDef> Buildings => _buildings.Values;
        public static IReadOnlyCollection<TechDef> Techs => _techs.Values;
        public static IReadOnlyCollection<ResourceNodeTypeDef> Nodes => _nodes.Values;
        public static bool IsLoaded => _isLoaded;

        public static void LoadAll()
        {
            _units.Clear();
            _buildings.Clear();
            _techs.Clear();
            _nodes.Clear();
            _multipliers.Clear();

            LoadConfig();
            LoadResources();
            LoadUnits();
            LoadBuildings();
            LoadTechs();
            LoadCombat();
            LoadZones();

            ValidateData();
            _isLoaded = true;
            GameLog.Info("DATA", $"GameDatabase loaded successfully: {_units.Count} units, {_buildings.Count} buildings, {_techs.Count} techs.");
        }

        private static void LoadConfig()
        {
            var asset = Resources.Load<TextAsset>("GameData/config");
            if (asset != null)
            {
                Config = JsonUtility.FromJson<GameConfigDef>(asset.text) ?? new GameConfigDef();
            }
        }

        private static void LoadResources()
        {
            var asset = Resources.Load<TextAsset>("GameData/resources");
            if (asset != null)
            {
                var wrapper = JsonUtility.FromJson<ResourcesWrapper>(asset.text);
                if (wrapper?.node_types != null)
                {
                    foreach (var n in wrapper.node_types)
                    {
                        _nodes[n.id] = n;
                    }
                }
            }
        }

        private static void LoadUnits()
        {
            var asset = Resources.Load<TextAsset>("GameData/units");
            if (asset == null) throw new InvalidOperationException("GameData/units.json not found in Resources!");

            var wrapper = JsonUtility.FromJson<UnitsWrapper>(asset.text);
            if (wrapper?.units != null)
            {
                foreach (var u in wrapper.units)
                {
                    _units[u.id] = u;
                }
            }
        }

        private static void LoadBuildings()
        {
            var asset = Resources.Load<TextAsset>("GameData/buildings");
            if (asset == null) throw new InvalidOperationException("GameData/buildings.json not found in Resources!");

            var wrapper = JsonUtility.FromJson<BuildingsWrapper>(asset.text);
            if (wrapper?.buildings != null)
            {
                foreach (var b in wrapper.buildings)
                {
                    _buildings[b.id] = b;
                }
            }
        }

        private static void LoadTechs()
        {
            var asset = Resources.Load<TextAsset>("GameData/techs");
            if (asset == null) throw new InvalidOperationException("GameData/techs.json not found in Resources!");

            var wrapper = JsonUtility.FromJson<TechsWrapper>(asset.text);
            if (wrapper?.techs != null)
            {
                foreach (var t in wrapper.techs)
                {
                    _techs[t.id] = t;
                }
            }
        }

        private static void LoadCombat()
        {
            // Set up hardcoded counter multipliers based on combat.json specifications
            // This ensures reliable pure evaluation without complex nested JSON parsing in Unity
            _multipliers["worker"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.0f }, { ArmorClass.Infantry, 1.0f }, { ArmorClass.Ranged, 1.0f }, { ArmorClass.Cavalry, 1.0f }, { ArmorClass.Building, 0.5f }
            };
            _multipliers["spearman"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.0f }, { ArmorClass.Infantry, 1.0f }, { ArmorClass.Ranged, 1.0f }, { ArmorClass.Cavalry, 2.0f }, { ArmorClass.Building, 0.6f }
            };
            _multipliers["archer"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.0f }, { ArmorClass.Infantry, 1.5f }, { ArmorClass.Ranged, 1.0f }, { ArmorClass.Cavalry, 1.0f }, { ArmorClass.Building, 0.4f }
            };
            _multipliers["cavalry"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.2f }, { ArmorClass.Infantry, 1.0f }, { ArmorClass.Ranged, 1.5f }, { ArmorClass.Cavalry, 1.0f }, { ArmorClass.Building, 0.5f }
            };
            _multipliers["swordsman"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.0f }, { ArmorClass.Infantry, 1.0f }, { ArmorClass.Ranged, 1.0f }, { ArmorClass.Cavalry, 1.0f }, { ArmorClass.Building, 2.0f }
            };
            _multipliers["knight"] = new Dictionary<ArmorClass, float>
            {
                { ArmorClass.Worker, 1.2f }, { ArmorClass.Infantry, 1.0f }, { ArmorClass.Ranged, 1.5f }, { ArmorClass.Cavalry, 1.0f }, { ArmorClass.Building, 0.6f }
            };
        }

        private static void LoadZones()
        {
            var asset = Resources.Load<TextAsset>("GameData/zones");
            if (asset != null)
            {
                Zones = JsonUtility.FromJson<ZoneMapDef>(asset.text) ?? new ZoneMapDef();
            }
        }

        private static void ValidateData()
        {
            foreach (var u in _units.Values)
            {
                if (!string.IsNullOrEmpty(u.trained_at) && !_buildings.ContainsKey(u.trained_at))
                {
                    throw new InvalidOperationException($"Unit '{u.id}' requires trained_at building '{u.trained_at}' which does not exist!");
                }
            }

            foreach (var b in _buildings.Values)
            {
                if (b.requires != null)
                {
                    foreach (var req in b.requires)
                    {
                        if (!_buildings.ContainsKey(req))
                        {
                            throw new InvalidOperationException($"Building '{b.id}' requires building '{req}' which does not exist!");
                        }
                    }
                }
            }
        }

        public static UnitDef Unit(string id)
        {
            if (!_isLoaded) LoadAll();
            if (_units.TryGetValue(id, out var def)) return def;
            throw new KeyNotFoundException($"UnitDef with id '{id}' not found.");
        }

        public static bool TryGetUnit(string id, out UnitDef def)
        {
            if (!_isLoaded) LoadAll();
            return _units.TryGetValue(id, out def);
        }

        public static BuildingDef Building(string id)
        {
            if (!_isLoaded) LoadAll();
            if (TryGetBuilding(id, out var def)) return def;
            throw new KeyNotFoundException($"BuildingDef with id '{id}' not found.");
        }

        public static bool TryGetBuilding(string id, out BuildingDef def)
        {
            if (!_isLoaded) LoadAll();
            if (string.IsNullOrEmpty(id)) { def = null; return false; }
            if (_buildings.TryGetValue(id, out def)) return true;
            string norm = BuildingDef.NormalizeId(id);
            return _buildings.TryGetValue(norm, out def);
        }

        public static TechDef Tech(string id)
        {
            if (!_isLoaded) LoadAll();
            if (_techs.TryGetValue(id, out var def)) return def;
            throw new KeyNotFoundException($"TechDef with id '{id}' not found.");
        }

        public static bool TryGetTech(string id, out TechDef def)
        {
            if (!_isLoaded) LoadAll();
            return _techs.TryGetValue(id, out def);
        }

        public static ResourceNodeTypeDef Node(string id)
        {
            if (!_isLoaded) LoadAll();
            if (_nodes.TryGetValue(id, out var def)) return def;
            throw new KeyNotFoundException($"ResourceNodeTypeDef with id '{id}' not found.");
        }

        public static bool TryGetResourceNode(string id, out ResourceNodeTypeDef def)
        {
            if (!_isLoaded) LoadAll();
            return _nodes.TryGetValue(id, out def);
        }

        public static float Multiplier(string attackerUnitId, ArmorClass targetClass)
        {
            if (!_isLoaded) LoadAll();
            if (_multipliers.TryGetValue(attackerUnitId, out var classMap))
            {
                if (classMap.TryGetValue(targetClass, out float mult))
                {
                    return mult;
                }
            }
            return 1.0f;
        }
    }
}
