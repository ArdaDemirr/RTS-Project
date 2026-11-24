using System;
using System.Collections.Generic;
using Emberfront.Core;

namespace Emberfront.AI.Validation
{
    /// <summary>Action types allowed by ai/contracts/action_plan.schema.json. Anything else is UNKNOWN_ACTION.</summary>
    public static class AiActionTypes
    {
        public const string TrainUnit = "TRAIN_UNIT";
        public const string Build = "BUILD";
        public const string MoveGroup = "MOVE_GROUP";
        public const string Research = "RESEARCH";
        public const string Garrison = "GARRISON";       // TASKS 3.6: own units shelter inside Town Center / Watch Tower / Castle
        public const string Ungarrison = "UNGARRISON";   // TASKS 3.6: eject them (optionally back to work)

        // Goal-oriented actions: the LLM only picks the action, the game resolves targets/positions deterministically.
        public const string RaidEnemyVillagers = "RAID_ENEMY_VILLAGERS";
        public const string AttackTownCenter = "ATTACK_TOWN_CENTER";
        public const string ExpandTerritory = "EXPAND_TERRITORY";
        public const string ShiftToEconomy = "SHIFT_TO_ECONOMY";

        // Laya (fast layer) head actions: workers / army heads.
        public const string GatherResource = "GATHER_RESOURCE";
        public const string AssistBuild = "ASSIST_BUILD";
        public const string DefendBase = "DEFEND_BASE";
        public const string Scout = "SCOUT";

        public static readonly IReadOnlyList<string> All = new[]
        {
            TrainUnit, Build, MoveGroup, Research, Garrison, Ungarrison,
            RaidEnemyVillagers, AttackTownCenter, ExpandTerritory, ShiftToEconomy,
            GatherResource, AssistBuild, DefendBase, Scout
        };

        public static bool IsKnown(string type)
        {
            for (int i = 0; i < All.Count; i++) if (All[i] == type) return true;
            return false;
        }
    }

    /// <summary>Allowed values of resource_type (GATHER_RESOURCE).</summary>
    public static class AiResourceTypes
    {
        public static readonly IReadOnlyList<string> All = new[] { "food", "wood", "gold", "stone" };

        public static bool TryParse(string value, out ResourceType type)
        {
            switch (value)
            {
                case "food": type = ResourceType.Food; return true;
                case "wood": type = ResourceType.Wood; return true;
                case "gold": type = ResourceType.Gold; return true;
                case "stone": type = ResourceType.Stone; return true;
                default: type = default; return false;
            }
        }
    }

    /// <summary>Limits from the schema (kept in one place so the structural check and tests agree).</summary>
    public static class AiPlanLimits
    {
        public const int MaxActions = 8;
        public const int MinCount = 1;
        public const int MaxCount = 20;
        public const int DefaultShiftVillagers = 5;
        public const string DefaultExpandBuilding = "watch_tower";
        public const int MaxSummaryLength = 400;
        public const int MaxReasonLength = 250;
    }

    /// <summary>One action of an ActionPlan. Field names are the wire names (snake_case).</summary>
    [Serializable]
    public class AiAction
    {
        public string action_type;
        public string unit_type;
        public string building_type;
        public string tech_id;
        public int? count;
        public string target_zone;
        /// <summary>GATHER_RESOURCE only: food | wood | gold | stone.</summary>
        public string resource_type;
        /// <summary>UNGARRISON only: workers resume the job they had before sheltering. Omitted = false.</summary>
        public bool? back_to_work;
        public string reason;

        /// <summary>Internal, never serialized: target_zone is a real map zone, not "the own base". Set on BUILDs resolved from EXPAND_TERRITORY.</summary>
        [System.NonSerialized] public bool zone_literal;

        /// <summary>Count to use when the action allows it to be omitted (TRAIN_UNIT / BUILD default to 1).</summary>
        public int CountOrOne => count ?? 1;

        public override string ToString()
        {
            switch (action_type)
            {
                case AiActionTypes.TrainUnit: return $"TRAIN_UNIT {unit_type} x{CountOrOne}";
                case AiActionTypes.Build: return $"BUILD {building_type}" + (string.IsNullOrEmpty(target_zone) ? "" : $" in {target_zone}");
                case AiActionTypes.MoveGroup: return $"MOVE_GROUP {(string.IsNullOrEmpty(unit_type) ? "army" : unit_type)} -> {target_zone}";
                case AiActionTypes.Research: return $"RESEARCH {tech_id}";
                case AiActionTypes.Garrison: return $"GARRISON {(string.IsNullOrEmpty(unit_type) ? "worker" : unit_type)} -> {building_type}";
                case AiActionTypes.Ungarrison: return $"UNGARRISON {building_type}" + (back_to_work == true ? " (back to work)" : "");
                case AiActionTypes.RaidEnemyVillagers: return "RAID_ENEMY_VILLAGERS" + (string.IsNullOrEmpty(target_zone) ? "" : $" via {target_zone}");
                case AiActionTypes.AttackTownCenter: return "ATTACK_TOWN_CENTER";
                case AiActionTypes.ExpandTerritory: return $"EXPAND_TERRITORY {(string.IsNullOrEmpty(building_type) ? "watch_tower" : building_type)}" + (string.IsNullOrEmpty(target_zone) ? "" : $" in {target_zone}");
                case AiActionTypes.ShiftToEconomy: return $"SHIFT_TO_ECONOMY x{count ?? AiPlanLimits.DefaultShiftVillagers}";
                case AiActionTypes.GatherResource: return $"GATHER_RESOURCE {resource_type}" + (count.HasValue ? $" x{count.Value}" : " (all idle)");
                case AiActionTypes.AssistBuild: return "ASSIST_BUILD" + (count.HasValue ? $" x{count.Value}" : "");
                case AiActionTypes.DefendBase: return "DEFEND_BASE";
                case AiActionTypes.Scout: return "SCOUT";
                default: return $"{action_type ?? "<none>"}";
            }
        }
    }

    /// <summary>The structured plan the agent returns. Only this, never the free-text explanation, can become commands.</summary>
    [Serializable]
    public class ActionPlan
    {
        public string summary;
        public double? confidence;
        public List<AiAction> actions = new List<AiAction>();
    }
}
