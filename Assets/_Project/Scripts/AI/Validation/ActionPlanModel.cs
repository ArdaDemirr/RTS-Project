using System;
using System.Collections.Generic;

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

        public static readonly IReadOnlyList<string> All = new[] { TrainUnit, Build, MoveGroup, Research, Garrison, Ungarrison };

        public static bool IsKnown(string type) =>
            type == TrainUnit || type == Build || type == MoveGroup || type == Research || type == Garrison || type == Ungarrison;
    }

    /// <summary>Limits from the schema (kept in one place so the structural check and tests agree).</summary>
    public static class AiPlanLimits
    {
        public const int MaxActions = 8;
        public const int MinCount = 1;
        public const int MaxCount = 20;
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
        /// <summary>UNGARRISON only: workers resume the job they had before sheltering. Omitted = false.</summary>
        public bool? back_to_work;
        public string reason;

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
