using System;
using System.Collections.Generic;
using Emberfront.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Emberfront.AI.Validation
{
    /// <summary>One problem found in a plan. ActionIndex -1 = plan level.</summary>
    [Serializable]
    public struct PlanIssue
    {
        public int ActionIndex;
        public string Code;
        public string Message;

        public PlanIssue(int actionIndex, string code, string message)
        {
            ActionIndex = actionIndex;
            Code = code;
            Message = message;
        }

        public override string ToString() => ActionIndex < 0 ? $"plan: {Code} {Message}" : $"action {ActionIndex}: {Code} {Message}";
    }

    public class SchemaCheckResult
    {
        public readonly List<PlanIssue> Issues = new List<PlanIssue>();
        /// <summary>The typed plan (best effort even when invalid, so the UI can show what was rejected). Null if not parseable.</summary>
        public ActionPlan Plan;

        public bool Ok => Issues.Count == 0;

        public PlanIssue? FirstFor(int actionIndex)
        {
            foreach (var i in Issues) if (i.ActionIndex == actionIndex) return i;
            return null;
        }

        internal void Add(int index, string code, string message) => Issues.Add(new PlanIssue(index, code, message));
    }

    /// <summary>
    /// Structural check equivalent to ai/contracts/action_plan.schema.json (required fields, enum, count 1..20,
    /// max 8 actions, string lengths, additionalProperties:false). No game state is read here.
    /// Error codes: unknown action_type → UNKNOWN_ACTION, bad count → INVALID_COUNT, anything else → SCHEMA_INVALID.
    /// </summary>
    public static class PlanSchemaCheck
    {
        static readonly HashSet<string> PlanKeys = new HashSet<string> { "summary", "confidence", "actions" };
        static readonly HashSet<string> ActionKeys = new HashSet<string>
            { "action_type", "unit_type", "building_type", "tech_id", "count", "target_zone", "resource_type", "back_to_work", "reason" };
        static readonly string[] OptionalStringKeys = { "unit_type", "building_type", "tech_id", "target_zone", "resource_type" };

        /// <summary>Checks raw JSON (also catches unknown fields and wrong JSON types), then the typed rules.</summary>
        public static SchemaCheckResult CheckJson(string json)
        {
            var result = new SchemaCheckResult();
            JToken root;
            try { root = string.IsNullOrWhiteSpace(json) ? null : JToken.Parse(json); }
            catch (JsonException e) { result.Add(-1, ErrorCodes.SchemaInvalid, "not valid JSON: " + e.Message); return result; }
            return CheckToken(root, result);
        }

        public static SchemaCheckResult CheckToken(JToken root)
        {
            return CheckToken(root, new SchemaCheckResult());
        }

        static SchemaCheckResult CheckToken(JToken root, SchemaCheckResult result)
        {
            if (!(root is JObject obj)) { result.Add(-1, ErrorCodes.SchemaInvalid, "plan must be a JSON object"); return result; }

            foreach (var p in obj.Properties())
                if (!PlanKeys.Contains(p.Name)) result.Add(-1, ErrorCodes.SchemaInvalid, $"unknown field '{p.Name}'");

            if (obj.TryGetValue("summary", out var summary) && summary.Type != JTokenType.String)
                result.Add(-1, ErrorCodes.SchemaInvalid, "summary must be a string");
            if (obj.TryGetValue("confidence", out var conf) && conf.Type != JTokenType.Float && conf.Type != JTokenType.Integer)
                result.Add(-1, ErrorCodes.SchemaInvalid, "confidence must be a number");

            if (obj.TryGetValue("actions", out var actions))
            {
                if (actions is JArray arr)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (!(arr[i] is JObject a)) continue;   // reported by the typed check as "must be an object"
                        foreach (var p in a.Properties())
                            if (!ActionKeys.Contains(p.Name)) result.Add(i, ErrorCodes.SchemaInvalid, $"unknown field '{p.Name}'");
                        if (a.TryGetValue("action_type", out var at) && at.Type != JTokenType.String)
                            result.Add(i, ErrorCodes.UnknownAction, "action_type must be one of " + string.Join(", ", AiActionTypes.All));
                        if (a.TryGetValue("reason", out var reason) && reason.Type != JTokenType.String)
                            result.Add(i, ErrorCodes.SchemaInvalid, "reason must be a string");
                        foreach (var key in OptionalStringKeys)
                            if (a.TryGetValue(key, out var s) && s.Type != JTokenType.String)
                                result.Add(i, ErrorCodes.SchemaInvalid, $"{key} must be a string");
                        if (a.TryGetValue("back_to_work", out var btw) && btw.Type != JTokenType.Boolean)
                            result.Add(i, ErrorCodes.SchemaInvalid, "back_to_work must be a boolean");
                        if (a.TryGetValue("count", out var c) && !IsInteger(c))
                            result.Add(i, ErrorCodes.InvalidCount, "count must be an integer");
                    }
                }
                else result.Add(-1, ErrorCodes.SchemaInvalid, "actions must be an array");
            }

            result.Plan = ToPlanLenient(obj);
            if (result.Plan != null) CheckTyped(result.Plan, result, skipTypeErrorsFrom: result);
            else result.Add(-1, ErrorCodes.SchemaInvalid, "plan could not be read");
            return result;
        }

        /// <summary>Checks an already typed plan (e.g. built in code or by a replay tool).</summary>
        public static SchemaCheckResult Check(ActionPlan plan)
        {
            var result = new SchemaCheckResult { Plan = plan };
            if (plan == null) { result.Add(-1, ErrorCodes.SchemaInvalid, "plan is missing"); return result; }
            CheckTyped(plan, result, skipTypeErrorsFrom: null);
            return result;
        }

        static void CheckTyped(ActionPlan plan, SchemaCheckResult result, SchemaCheckResult skipTypeErrorsFrom)
        {
            if (plan.summary == null) result.Add(-1, ErrorCodes.SchemaInvalid, "summary is required");
            else if (plan.summary.Length > AiPlanLimits.MaxSummaryLength) result.Add(-1, ErrorCodes.SchemaInvalid, $"summary longer than {AiPlanLimits.MaxSummaryLength}");

            if (plan.confidence == null) result.Add(-1, ErrorCodes.SchemaInvalid, "confidence is required");
            else if (double.IsNaN(plan.confidence.Value) || plan.confidence < 0 || plan.confidence > 1)
                result.Add(-1, ErrorCodes.SchemaInvalid, "confidence must be between 0 and 1");

            if (plan.actions == null) { result.Add(-1, ErrorCodes.SchemaInvalid, "actions is required"); return; }
            if (plan.actions.Count > AiPlanLimits.MaxActions)
                result.Add(-1, ErrorCodes.SchemaInvalid, $"{plan.actions.Count} actions, at most {AiPlanLimits.MaxActions} allowed");

            for (int i = 0; i < plan.actions.Count; i++)
            {
                var a = plan.actions[i];
                if (a == null) { result.Add(i, ErrorCodes.SchemaInvalid, "action must be an object"); continue; }

                bool typeErrorAlready = skipTypeErrorsFrom != null && HasCode(skipTypeErrorsFrom, i, ErrorCodes.UnknownAction);
                if (a.action_type == null) { if (!typeErrorAlready) result.Add(i, ErrorCodes.SchemaInvalid, "action_type is required"); }
                else if (!AiActionTypes.IsKnown(a.action_type))
                    result.Add(i, ErrorCodes.UnknownAction, $"unknown action_type '{Trim(a.action_type)}'");

                bool reasonTypeError = skipTypeErrorsFrom != null && HasMessage(skipTypeErrorsFrom, i, "reason must be a string");
                if (a.reason == null) { if (!reasonTypeError) result.Add(i, ErrorCodes.SchemaInvalid, "reason is required"); }
                else if (a.reason.Length > AiPlanLimits.MaxReasonLength) result.Add(i, ErrorCodes.SchemaInvalid, $"reason longer than {AiPlanLimits.MaxReasonLength}");

                if (a.resource_type != null && !AiResourceTypes.TryParse(a.resource_type, out _))
                    result.Add(i, ErrorCodes.SchemaInvalid, $"resource_type must be one of {string.Join(", ", AiResourceTypes.All)}");

                if (a.count.HasValue && (a.count.Value < AiPlanLimits.MinCount || a.count.Value > AiPlanLimits.MaxCount))
                    result.Add(i, ErrorCodes.InvalidCount, $"count {a.count.Value} outside {AiPlanLimits.MinCount}..{AiPlanLimits.MaxCount}");
            }
        }

        static bool HasCode(SchemaCheckResult r, int index, string code)
        {
            foreach (var i in r.Issues) if (i.ActionIndex == index && i.Code == code) return true;
            return false;
        }

        static bool HasMessage(SchemaCheckResult r, int index, string message)
        {
            foreach (var i in r.Issues) if (i.ActionIndex == index && i.Message == message) return true;
            return false;
        }

        static bool IsInteger(JToken t)
        {
            if (t.Type == JTokenType.Integer) return true;
            if (t.Type == JTokenType.Float) { double d = t.Value<double>(); return Math.Abs(d - Math.Round(d)) < 1e-9; }
            return false;
        }

        static string Trim(string s) => s.Length > 40 ? s.Substring(0, 40) + "…" : s;

        /// <summary>Reads the plan without throwing: fields of the wrong type become null (and are reported above).</summary>
        static ActionPlan ToPlanLenient(JObject obj)
        {
            var plan = new ActionPlan
            {
                summary = StringOrNull(obj["summary"]),
                confidence = NumberOrNull(obj["confidence"]),
                actions = null
            };
            if (obj["actions"] is JArray arr)
            {
                plan.actions = new List<AiAction>(arr.Count);
                foreach (var t in arr)
                {
                    if (!(t is JObject a)) { plan.actions.Add(null); continue; }
                    plan.actions.Add(new AiAction
                    {
                        action_type = StringOrNull(a["action_type"]),
                        unit_type = StringOrNull(a["unit_type"]),
                        building_type = StringOrNull(a["building_type"]),
                        tech_id = StringOrNull(a["tech_id"]),
                        count = IntOrNull(a["count"]),
                        target_zone = StringOrNull(a["target_zone"]),
                        resource_type = StringOrNull(a["resource_type"]),
                        back_to_work = a["back_to_work"] != null && a["back_to_work"].Type == JTokenType.Boolean ? a["back_to_work"].Value<bool>() : (bool?)null,
                        reason = StringOrNull(a["reason"])
                    });
                }
            }
            return plan;
        }

        static string StringOrNull(JToken t) => t != null && t.Type == JTokenType.String ? t.Value<string>() : null;

        static double? NumberOrNull(JToken t) =>
            t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? t.Value<double>() : (double?)null;

        static int? IntOrNull(JToken t)
        {
            if (t == null || !IsInteger(t)) return null;
            double d = t.Value<double>();
            if (d > int.MaxValue) return int.MaxValue;
            if (d < int.MinValue) return int.MinValue;
            return (int)Math.Round(d);
        }
    }
}
