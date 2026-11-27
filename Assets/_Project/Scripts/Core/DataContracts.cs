using System;
using System.Collections.Generic;

namespace Emberfront.Core
{
    [Serializable]
    public class CostDef
    {
        public int wood;
        public int food;
        public int gold;
        public int stone;

        public ResourceBag ToResourceBag() => new ResourceBag(wood, food, gold, stone);
    }

    [Serializable]
    public class UnitDef
    {
        public string id;
        public string name;
        public string armor_class;
        public string trained_at;
        public int age;
        public CostDef cost = new CostDef();
        public int hp;
        public int damage;
        public int armor;
        public int[] hp_by_age = Array.Empty<int>();
        public int[] damage_by_age = Array.Empty<int>();
        public int[] armor_by_age = Array.Empty<int>();
        public float speed;
        public float range;
        public float attack_interval;
        public float train_time;
        public int pop;
        public float vision;
        public bool can_build;
        public bool can_gather;
        public string[] strengths = Array.Empty<string>();
        public string[] weaknesses = Array.Empty<string>();
        public string description;

        public ResourceBag CostBag => cost?.ToResourceBag() ?? ResourceBag.Zero;

        public int GetHpForAge(int currentAge)
        {
            if (hp_by_age != null && hp_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, hp_by_age.Length) - 1;
                if (hp_by_age[idx] > 0) return hp_by_age[idx];
            }
            return hp;
        }

        public int GetDamageForAge(int currentAge)
        {
            if (damage_by_age != null && damage_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, damage_by_age.Length) - 1;
                if (damage_by_age[idx] > 0) return damage_by_age[idx];
            }
            return damage;
        }

        public int GetArmorForAge(int currentAge)
        {
            if (armor_by_age != null && armor_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, armor_by_age.Length) - 1;
                return armor_by_age[idx];
            }
            return armor;
        }
    }
    [Serializable]
    public class BuildingDef
    {
        public string id;
        public string name;
        public CostDef cost = new CostDef();
        public int hp;
        public int armor;
        public int[] hp_by_age = Array.Empty<int>();
        public int[] armor_by_age = Array.Empty<int>();
        public int[] attack_by_age = Array.Empty<int>();
        public float build_time;
        public int[] size = new int[2];
        public int pop_bonus;
        public string[] requires = Array.Empty<string>();
        public int age;
        public string[] trains = Array.Empty<string>();
        public string[] researches = Array.Empty<string>();
        public string[] dropoff = Array.Empty<string>();
        public float vision;
        public bool starter;
        public bool optional;
        public int build_limit;
        public string description;
        // Optional: buildings with an "attack" object shoot arrows at nearby enemy units (BuildingDefense).
        // JsonUtility always creates this object, so a missing block reads as all zeros = no attack.
        public BuildingAttackDef attack = new BuildingAttackDef();

        public ResourceBag CostBag => cost?.ToResourceBag() ?? ResourceBag.Zero;

        /// <summary>True when the building has usable attack data (damage, range and interval all above zero).</summary>
        public bool HasAttack => attack != null && attack.damage > 0 && attack.range > 0f && attack.interval > 0f;

        public int GetHpForAge(int currentAge)
        {
            if (hp_by_age != null && hp_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, hp_by_age.Length) - 1;
                if (hp_by_age[idx] > 0) return hp_by_age[idx];
            }
            return hp;
        }

        public int GetArmorForAge(int currentAge)
        {
            if (armor_by_age != null && armor_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, armor_by_age.Length) - 1;
                return armor_by_age[idx];
            }
            return armor;
        }

        public int GetAttackDamageForAge(int currentAge)
        {
            if (attack_by_age != null && attack_by_age.Length > 0)
            {
                int idx = Math.Clamp(currentAge, 1, attack_by_age.Length) - 1;
                if (attack_by_age[idx] > 0) return attack_by_age[idx];
            }
            return attack != null ? attack.damage : 0;
        }

        public static string NormalizeId(string rawId)
        {
            if (string.IsNullOrEmpty(rawId)) return string.Empty;
            string lower = rawId.ToLowerInvariant();
            if (lower.Contains("town_center") || lower.Contains("towncenter") || lower == "uf_tc_age2" || lower.Contains("_tc") || lower.Contains("home tower") || lower.Contains("home_tower") || lower.Contains("bell_tower")) return "town_center";
            if (lower.Contains("barrack")) return "barracks";
            if (lower.Contains("archery")) return "archery_range";
            if (lower.Contains("stable")) return "stable";
            if (lower.Contains("house") || lower.Contains("home")) return "house";
            if (lower.Contains("farm")) return "farm";
            if (lower.Contains("lumber")) return "lumber_camp";
            if (lower.Contains("mining") || lower.Contains("mine")) return "mining_camp";
            // wall pieces before the tower rule: "WallTowers_Door_FirstAge" is the gate, "WallTowers_FirstAge" a wall piece
            if (lower.Contains("wall") && (lower.Contains("door") || lower.Contains("gate"))) return "wall_door";
            if (lower.Contains("walltower") || lower.Contains("wall_tower")) return "wall";
            if (lower.Contains("watch_tower") || lower.Contains("watchtower") || lower.Contains("tower")) return "watch_tower";
            if (lower.Contains("market")) return "market";
            if (lower.Contains("blacksmith")) return "blacksmith";
            if (lower.Contains("windmill") || lower.Contains("mill") || lower.Contains("degirmen")) return "windmill";
            if (lower.Contains("church")) return "church";
            if (lower.Contains("castle")) return "castle";
            if (lower.Contains("wonder")) return "wonder";
            if (lower.Contains("walldoor") || lower.Contains("wall_door") || lower.Contains("door") || lower.Contains("gate")) return "wall_door";
            if (lower.Contains("wall")) return "wall";
            return lower;
        }
    }
    [Serializable]
    public class BuildingAttackDef
    {
        public int damage;          // per arrow, before target armor
        public float range;         // metres from the building's edge (footprint radius is added)
        public float interval;      // seconds between shots
        public bool vs_building;    // reserved: shoot enemy buildings too (not used yet, units only)
    }

    [Serializable]
    public class TechEffectDef
    {
        public string type;
        public float value;
        public string building;
        public string resource;
        public string[] units;
        public string[] classes;
        public bool melee_only;
    }

    [Serializable]
    public class TechDef
    {
        public string id;
        public string name;
        public string researched_at;
        public CostDef cost = new CostDef();
        public float time;
        public string[] requires = Array.Empty<string>();
        public int requires_age;
        public TechEffectDef[] effects = Array.Empty<TechEffectDef>();
        public string description;

        public ResourceBag CostBag => cost?.ToResourceBag() ?? ResourceBag.Zero;
    }
    [Serializable]
    public class ResourceNodeTypeDef
    {
        public string id;
        public string resource;
        public int amount;
        public float gather_rate;
        public bool infinite;
        public string description;
    }

    [Serializable]
    public class ZoneDef
    {
        public string id;
        public float[] center = new float[3];
        public string label;
    }

    [Serializable]
    public class ZoneMapDef
    {
        public int schema_version;
        public int[] grid = new int[2];
        public ZoneDef[] zones = Array.Empty<ZoneDef>();
    }

    [Serializable]
    public class StartEntityDef
    {
        public string def;
        public int count;
    }

    [Serializable]
    public class MatchConfigDef
    {
        public int max_population = 200;
        public int queue_max_items = 5;
        public CostDef start_resources = new CostDef { food = 200, wood = 200, gold = 100, stone = 100 };
        public StartEntityDef[] start_units = Array.Empty<StartEntityDef>();
        public StartEntityDef[] start_buildings = Array.Empty<StartEntityDef>();
        public bool surrender_enabled = true;
        public int disconnect_grace_seconds = 20;
        public float wonder_victory_seconds = 60f;   // Wonder victory: seconds a finished Wonder must survive
    }

    [Serializable]
    public class EconomyConfigDef
    {
        public int base_carry_capacity = 15;
        public float construction_worker_exponent = 0.7f;
        public float cancel_refund_ratio = 1.0f;
    }

    [Serializable]
    public class CommandsConfigDef
    {
        public int max_entities_per_command = 32;
        public int max_commands_per_second_per_player = 20;
    }

    [Serializable]
    public class AiConfigDef
    {
        public int snapshot_max_age_seconds = 10;
        public int max_plan_actions = 8;
        public int max_agent_steps = 6;
    }

    [Serializable]
    public class FogConfigDef
    {
        public float cell_size = 2.0f;
        public float update_interval_seconds = 0.25f;
    }

    [Serializable]
    public class GameConfigDef
    {
        public int schema_version;
        public MatchConfigDef match = new MatchConfigDef();
        public EconomyConfigDef economy = new EconomyConfigDef();
        public CommandsConfigDef commands = new CommandsConfigDef();
        public AiConfigDef ai = new AiConfigDef();
        public FogConfigDef fog = new FogConfigDef();
    }
}
