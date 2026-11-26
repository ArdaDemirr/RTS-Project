using System;
using System.Collections.Generic;
using System.Globalization;
using Emberfront.AI.Validation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Emberfront.AI.Gateway
{
    /// <summary>The three Laya decision heads, their legal values and the Turkish labels shown to the player.</summary>
    public static class LayaHeads
    {
        public const string Production = "production";
        public const string Workers = "workers";
        public const string Army = "army";

        public static readonly string[] ProductionOptions = { "TRAIN_VILLAGER", "TRAIN_ARCHER", "TRAIN_SOLDIER", "BUILD_HOUSE", "BUILD_TOWER", "NONE" };
        public static readonly string[] WorkersOptions = { "GATHER_FOOD", "GATHER_WOOD", "GATHER_GOLD", "GATHER_STONE", "BUILD", "FLEE_TO_BASE" };
        public static readonly string[] ArmyOptions = { "ATTACK", "DEFEND_BASE", "RETREAT", "SCOUT", "HOLD" };

        public const string DefaultProduction = "NONE";
        public const string DefaultWorkers = "GATHER_FOOD";
        public const string DefaultArmy = "HOLD";

        public static string[] Options(string head)
        {
            switch (head)
            {
                case Production: return ProductionOptions;
                case Workers: return WorkersOptions;
                case Army: return ArmyOptions;
                default: return Array.Empty<string>();
            }
        }

        /// <summary>Turkish label of a head value; an unknown value is returned as it came.</summary>
        public static string Label(string value)
        {
            switch ((value ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "TRAIN_VILLAGER": return "Köylü üret";
                case "TRAIN_ARCHER": return "Okçu üret";
                case "TRAIN_SOLDIER": return "Asker üret";
                case "BUILD_HOUSE": return "Ev inşa et";
                case "BUILD_TOWER": return "Kule inşa et";
                case "NONE": return "Üretim yok";
                case "GATHER_FOOD": return "Yemek topla";
                case "GATHER_WOOD": return "Odun topla";
                case "GATHER_GOLD": return "Altın topla";
                case "GATHER_STONE": return "Taş topla";
                case "BUILD": return "İnşaata yardım";
                case "FLEE_TO_BASE": return "Üsse kaç";
                case "ATTACK": return "Saldır";
                case "DEFEND_BASE": return "Üssü savun";
                case "RETREAT": return "Geri çekil";
                case "SCOUT": return "Keşfe çık";
                case "HOLD": return "Pozisyonu koru";
                default: return value ?? string.Empty;
            }
        }

        /// <summary>Turkish name of the head itself (line prefix).</summary>
        public static string HeadTitle(string head)
        {
            switch (head)
            {
                case Production: return "Üretim";
                case Workers: return "İşçiler";
                case Army: return "Ordu";
                default: return head;
            }
        }
    }

    /// <summary>Response of POST /v1/laya. Parsed defensively: every field may be missing.</summary>
    public class LayaResponse
    {
        public const double DefaultConfidenceThreshold = 0.6;

        public string Production = LayaHeads.DefaultProduction;
        public string Workers = LayaHeads.DefaultWorkers;
        public string Army = LayaHeads.DefaultArmy;
        public bool HasHeads;
        public readonly Dictionary<string, string> Reasons = new Dictionary<string, string>();
        public double Confidence;
        public double Novelty;
        public bool Confident;
        public double Ms;
        public readonly List<string> Neighbors = new List<string>();
        public ActionPlan Plan;
        public string RawPlanJson;
        /// <summary>Optional gateway routing verdict: "game", "blocked" or "off_topic". Null = old gateway (treated as game).</summary>
        public string Route;

        /// <summary>The Laya card is for game questions only: route "game" or missing.</summary>
        public bool IsGameRoute => string.IsNullOrEmpty(Route) || Route == "game";

        public bool HasActions => Plan != null && Plan.actions != null && Plan.actions.Count > 0;

        public string Head(string head)
        {
            switch (head)
            {
                case LayaHeads.Production: return Production;
                case LayaHeads.Workers: return Workers;
                default: return Army;
            }
        }

        public string Reason(string head) => Reasons.TryGetValue(head, out var r) ? r : string.Empty;

        /// <summary>Throws JsonException when the text is not a JSON object; everything else is tolerated.</summary>
        public static LayaResponse Parse(string json)
        {
            var root = JObject.Parse(json);
            var r = new LayaResponse();

            var routeToken = root["route"];
            if (routeToken != null && routeToken.Type == JTokenType.String)
            {
                string route = routeToken.Value<string>();
                r.Route = string.IsNullOrWhiteSpace(route) ? null : route.Trim().ToLowerInvariant();
            }

            if (root["heads"] is JObject heads)
            {
                bool found = false;
                r.Production = Pick(heads, LayaHeads.Production, LayaHeads.DefaultProduction, ref found);
                r.Workers = Pick(heads, LayaHeads.Workers, LayaHeads.DefaultWorkers, ref found);
                r.Army = Pick(heads, LayaHeads.Army, LayaHeads.DefaultArmy, ref found);
                r.HasHeads = found;
            }
            if (root["reasons"] is JObject reasons)
                foreach (var p in reasons)
                    if (p.Value != null && p.Value.Type == JTokenType.String) r.Reasons[p.Key] = p.Value.Value<string>();

            r.Confidence = Num(root["confidence"]);
            r.Novelty = Num(root["novelty"]);
            r.Ms = Num(root["ms"]);
            var c = root["confident"];
            r.Confident = c != null && c.Type == JTokenType.Boolean ? c.Value<bool>() : r.Confidence >= DefaultConfidenceThreshold;

            if (root["neighbors"] is JArray nb)
                foreach (var n in nb)
                {
                    if (n == null || n.Type == JTokenType.Null) continue;
                    r.Neighbors.Add(n.Type == JTokenType.String ? n.Value<string>() : n.ToString(Formatting.None));
                }

            var planToken = root["plan"];
            if (planToken != null && planToken.Type != JTokenType.Null)
            {
                r.RawPlanJson = planToken.ToString(Formatting.None);
                try { r.Plan = PlanSchemaCheck.CheckToken(planToken).Plan; }
                catch (Exception e) when (e is JsonException || e is InvalidCastException || e is ArgumentException) { r.Plan = null; }
            }
            return r;
        }

        static string Pick(JObject heads, string key, string fallback, ref bool found)
        {
            var t = heads[key];
            if (t != null && t.Type == JTokenType.String && !string.IsNullOrWhiteSpace(t.Value<string>()))
            {
                found = true;
                return t.Value<string>().Trim().ToUpperInvariant();
            }
            return fallback;
        }

        static double Num(JToken t)
        {
            if (t == null) return 0;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return t.Value<double>();
            if (t.Type == JTokenType.String && double.TryParse(t.Value<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
            return 0;
        }
    }

    public class LayaResult
    {
        public bool Ok;
        public LayaResponse Response;
        public string ErrorCode;
        public string Message;
        public bool Cancelled => ErrorCode == GatewayErrors.Cancelled;

        public static LayaResult From(AskResult fail) => new LayaResult { Ok = false, ErrorCode = fail.ErrorCode, Message = fail.Message };
    }
}
