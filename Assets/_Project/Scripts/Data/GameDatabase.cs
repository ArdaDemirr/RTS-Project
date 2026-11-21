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

        private static bool _loading;
        private static GameConfigDef _config = new GameConfigDef();
        private static ZoneMapDef _zones = new ZoneMapDef();

        // Every accessor loads on first use, so nothing can read empty data before LoadAll ran.
        private static void EnsureLoaded()
        {
            if (!_isLoaded && !_loading) LoadAll();
        }

        public static GameConfigDef Config { get { EnsureLoaded(); return _config; } private set { _config = value; } }
        public static ZoneMapDef Zones { get { EnsureLoaded(); return _zones; } private set { _zones = value; } }

        public static IReadOnlyCollection<UnitDef> Units { get { EnsureLoaded(); return _units.Values; } }
        public static IReadOnlyCollection<BuildingDef> Buildings { get { EnsureLoaded(); return _buildings.Values; } }
        public static IReadOnlyCollection<TechDef> Techs { get { EnsureLoaded(); return _techs.Values; } }
        public static IReadOnlyCollection<ResourceNodeTypeDef> Nodes { get { EnsureLoaded(); return _nodes.Values; } }
        public static bool IsLoaded => _isLoaded;

        public static void LoadAll()
        {
            _loading = true;
            try { LoadAllInternal(); }
            finally { _loading = false; }
        }

        private static void LoadAllInternal()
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
                _config = JsonUtility.FromJson<GameConfigDef>(asset.text) ?? new GameConfigDef();
            }
            else
            {
                Debug.LogError("[DATA] GameData/config.json not found in Resources: start resources, population cap and start units are unavailable.");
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

        [Serializable]
        private class CombatRow
        {
            public float worker = 1f, infantry = 1f, ranged = 1f, cavalry = 1f, building = 1f;
        }

        private static void LoadCombat()
        {
            var asset = Resources.Load<TextAsset>("GameData/combat");
            if (asset == null)
            {
                Debug.LogError("[DATA] GameData/combat.json not found in Resources: all damage multipliers fall back to 1.0.");
                return;
            }

            // JsonUtility cannot read dictionaries keyed by unit id, so slice each attacker's object out of
            // "multipliers" and let JsonUtility fill a fixed row (one field per ArmorClass).
            string json = asset.text;
            int key = json.IndexOf("\"multipliers\"", StringComparison.Ordinal);
            int pos = key < 0 ? -1 : json.IndexOf('{', key);
            if (pos < 0)
            {
                Debug.LogError("[DATA] combat.json has no 'multipliers' object: all damage multipliers fall back to 1.0.");
                return;
            }

            int i = pos + 1;
            while (i < json.Length)
            {
                int q1 = json.IndexOf('"', i);
                int open = q1 < 0 ? -1 : json.IndexOf('{', q1);
                int close = json.IndexOf('}', i);
                if (q1 < 0 || open < 0 || (close >= 0 && close < q1)) break; // end of "multipliers"
                int q2 = json.IndexOf('"', q1 + 1);
                string attacker = json.Substring(q1 + 1, q2 - q1 - 1);
                int end = json.IndexOf('}', open);
                var row = JsonUtility.FromJson<CombatRow>(json.Substring(open, end - open + 1));
                _multipliers[attacker] = new Dictionary<ArmorClass, float>
                {
                    { ArmorClass.Worker, row.worker }, { ArmorClass.Infantry, row.infantry }, { ArmorClass.Ranged, row.ranged },
                    { ArmorClass.Cavalry, row.cavalry }, { ArmorClass.Building, row.building }
                };
                i = end + 1;
            }

            if (_multipliers.Count == 0)
                Debug.LogError("[DATA] combat.json 'multipliers' parsed to nothing: all damage multipliers fall back to 1.0.");
        }

        private static void LoadZones()
        {
            var asset = Resources.Load<TextAsset>("GameData/zones");
            if (asset != null)
            {
                _zones = JsonUtility.FromJson<ZoneMapDef>(asset.text) ?? new ZoneMapDef();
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
                // optional "attack" block (BuildingDefense): JsonUtility fills it with zeros when absent;
                // a half-filled block is a data mistake, so say so instead of silently never shooting
                if (b.attack == null) b.attack = new BuildingAttackDef();
                var a = b.attack;
                bool anySet = a.damage != 0 || a.range != 0f || a.interval != 0f;
                if (anySet && !b.HasAttack)
                {
                    Debug.LogWarning($"[DATA] Building '{b.id}' has an incomplete attack block (damage {a.damage}, range {a.range}, interval {a.interval}): it will not shoot.");
                }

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
