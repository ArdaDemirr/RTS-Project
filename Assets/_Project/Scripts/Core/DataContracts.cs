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

        public ResourceBag ToResourceBag() => new ResourceBag(wood, food, gold);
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
    }

    [Serializable]
    public class BuildingDef
    {
        public string id;
        public string name;
        public CostDef cost = new CostDef();
        public int hp;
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
        public string description;

        public ResourceBag CostBag => cost?.ToResourceBag() ?? ResourceBag.Zero;
    }

    [Serializable]
    public class TechEffectDef
    {
        public string type;
        public float value;
        public string building;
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
        public int max_population = 50;
        public int queue_max_items = 5;
        public CostDef start_resources = new CostDef { food = 200, wood = 200, gold = 100 };
        public StartEntityDef[] start_units = Array.Empty<StartEntityDef>();
        public StartEntityDef[] start_buildings = Array.Empty<StartEntityDef>();
        public bool surrender_enabled = true;
        public int disconnect_grace_seconds = 20;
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
