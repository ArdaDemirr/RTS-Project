using System;
using System.Collections.Generic;
using Emberfront.AI.Validation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Emberfront.AI.Gateway
{
    /// <summary>One MCP tool call the agent made (ai/contracts/README.md, Envelope).</summary>
    [Serializable]
    public class ToolTraceEntry
    {
        public string tool;
        public JObject args;
        public double duration_ms;
        public string status;        // OK | ERROR
        public int result_count;
    }

    /// <summary>A RAG hit the agent used.</summary>
    [Serializable]
    public class EvidenceEntry
    {
        public string source_id;
        public double score;
    }

    /// <summary>Response of POST /v1/ask. Only <see cref="plan"/> can ever become commands; explanation is display text.</summary>
    [Serializable]
    public class AiEnvelope
    {
        public string plan_id;
        public string match_id;
        public string generated_at;
        public ActionPlan plan;
        public string explanation;
        public List<ToolTraceEntry> tool_trace = new List<ToolTraceEntry>();
        public List<EvidenceEntry> evidence = new List<EvidenceEntry>();
        public List<string> warnings = new List<string>();
        public string route;          // knowledge | live_state | blocked
        public string llm;            // provider:model
        public double latency_ms;

        /// <summary>The plan exactly as received, for the strict schema check (unknown fields etc.). Not serialized.</summary>
        [JsonIgnore] public string RawPlanJson;

        /// <summary>Parses an envelope. The plan is read through PlanSchemaCheck so a malformed plan never throws.</summary>
        public static AiEnvelope Parse(string json)
        {
            var root = JObject.Parse(json);
            var planToken = root["plan"];
            root.Remove("plan");   // typed separately below, leniently

            var serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Ignore,
                Error = (s, e) => e.ErrorContext.Handled = true   // a wrong-typed side field must not kill the whole answer
            });
            var env = root.ToObject<AiEnvelope>(serializer) ?? new AiEnvelope();
            env.tool_trace = env.tool_trace ?? new List<ToolTraceEntry>();
            env.evidence = env.evidence ?? new List<EvidenceEntry>();
            env.warnings = env.warnings ?? new List<string>();

            if (planToken != null && planToken.Type != JTokenType.Null)
            {
                env.RawPlanJson = planToken.ToString(Formatting.None);
                env.plan = PlanSchemaCheck.CheckToken(planToken).Plan;
            }
            return env;
        }
    }

    /// <summary>GET /v1/health.</summary>
    [Serializable]
    public class GatewayHealth
    {
        public string status;
        public string llm;
        public int mcp_tools;
    }
}
