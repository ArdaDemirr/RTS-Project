using System;
using System.Collections.Generic;

namespace Emberfront.AI.Snapshot
{
    // DTOs for ai/contracts/snapshot.schema.json. Field names are the wire names (snake_case); do not rename.

    [Serializable]
    public class AiSafeSnapshot
    {
        public string match_id;
        public int slot;
        public double game_time;
        public ResourcesDto resources = new ResourcesDto();
        public PopulationDto population = new PopulationDto();
        public List<ArmyGroupDto> own_army = new List<ArmyGroupDto>();
        public List<VisibleEnemyDto> visible_enemies = new List<VisibleEnemyDto>();
        public TechDto tech = new TechDto();
        public List<BuildingGroupDto> buildings = new List<BuildingGroupDto>();
        public List<RecentEventDto> recent_events = new List<RecentEventDto>();
        /// <summary>Optional. Null (omitted) when no enemy town center is visible or remembered.</summary>
        public EnemyTownCenterDto enemy_town_center;
    }

    [Serializable]
    public class EnemyTownCenterDto
    {
        public int hp_pct;
        public string zone;
        /// <summary>False when this is the last-seen state of an explored (currently fogged) town center.</summary>
        public bool visible;
    }

    [Serializable]
    public class ResourcesDto
    {
        public int wood;
        public int food;
        public int gold;
        public int stone;
    }

    [Serializable]
    public class PopulationDto
    {
        public int current;
        public int cap;
    }

    [Serializable]
    public class ArmyGroupDto
    {
        public string unit_id;
        public int count;
        public int avg_hp_pct;
        public List<string> zones = new List<string>();
        /// <summary>Units per stance ("aggressive"|"defensive"|"stand_ground"|"passive"). Null when no unit has a combat component.</summary>
        public Dictionary<string, int> stances;
    }

    [Serializable]
    public class VisibleEnemyDto
    {
        public string kind;     // "unit" | "building"
        public string def_id;
        public int count;
        public string zone;
    }

    [Serializable]
    public class TechDto
    {
        public int age = 1;
        public List<string> researched = new List<string>();
        public List<ResearchingDto> researching = new List<ResearchingDto>();
    }

    [Serializable]
    public class ResearchingDto
    {
        public string tech_id;
        public double eta_s;
    }

    [Serializable]
    public class BuildingGroupDto
    {
        public string def_id;
        public int count;
        public int hp_pct;
        public int under_construction;
        public List<string> training = new List<string>();
    }

    [Serializable]
    public class RecentEventDto
    {
        public string type;
        public string zone;     // omitted from the JSON when null
        public string def_id;   // omitted from the JSON when null
        public double seconds_ago;
    }
}
