using System.IO;
using Emberfront.AI.Gateway;
using Emberfront.AI.Validation;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>The Unity envelope DTOs read the contract example (ai/contracts/envelope.example.json).</summary>
    public class AiEnvelopeParseTests
    {
        [Test]
        public void ContractExample_ParsesIntoEnvelope()
        {
            var env = AiEnvelope.Parse(AiTestWorld.ReadRepoFile("ai/contracts/envelope.example.json"));

            Assert.AreEqual("4f1c2a9e-8b7d-4c3a-9e21-0d5b6a7c8e90", env.plan_id);
            Assert.AreEqual("RoomA-P1", env.match_id);
            Assert.AreEqual("live_state", env.route);
            Assert.AreEqual("ollama:llama3.1:8b", env.llm);
            Assert.AreEqual(2840, env.latency_ms, 0.001);
            Assert.IsFalse(string.IsNullOrEmpty(env.explanation));

            Assert.IsNotNull(env.plan);
            Assert.AreEqual(0.78, env.plan.confidence.Value, 1e-9);
            Assert.AreEqual(3, env.plan.actions.Count);
            Assert.AreEqual(AiActionTypes.TrainUnit, env.plan.actions[0].action_type);
            Assert.AreEqual("spearman", env.plan.actions[0].unit_type);
            Assert.AreEqual(4, env.plan.actions[0].count);
            Assert.AreEqual("north", env.plan.actions[1].target_zone);
            Assert.AreEqual("age_2", env.plan.actions[2].tech_id);

            Assert.AreEqual(4, env.tool_trace.Count);
            Assert.AreEqual("estimate_plan_cost", env.tool_trace[2].tool);
            Assert.AreEqual("spearman", (string)env.tool_trace[2].args["items"][0]["id"]);
            Assert.AreEqual("OK", env.tool_trace[0].status);
            Assert.AreEqual(1, env.evidence.Count);
            Assert.AreEqual("unit_spearman", env.evidence[0].source_id);
            Assert.AreEqual(0, env.warnings.Count);

            Assert.IsTrue(PlanSchemaCheck.CheckJson(env.RawPlanJson).Ok, "raw plan kept for the strict schema check");
        }

        [Test]
        public void MalformedPlan_DoesNotThrow_AndFailsSchema()
        {
            const string json = "{\"plan_id\":\"p\",\"match_id\":\"m\",\"plan\":{\"summary\":\"s\",\"confidence\":\"high\",\"actions\":[{\"action_type\":\"TRAIN_UNIT\",\"count\":\"many\",\"reason\":\"r\"}]},\"warnings\":[]}";
            var env = AiEnvelope.Parse(json);
            Assert.IsNotNull(env.plan);
            var r = PlanSchemaCheck.CheckJson(env.RawPlanJson);
            Assert.IsFalse(r.Ok);
        }

        [Test]
        public void DotEnvReader_FindsGatewayToken_WithoutLoggingIt()
        {
            string path = Path.Combine(Path.GetTempPath(), "emberfront_test_" + System.Guid.NewGuid().ToString("N") + ".env");
            File.WriteAllText(path, "# comment\nLLM_PROVIDER=fake\nGATEWAY_TOKEN=\"abc 123\"\n");
            try
            {
                Assert.AreEqual("abc 123", GatewaySettings.ReadDotEnvValue(path, "GATEWAY_TOKEN"));
                Assert.IsNull(GatewaySettings.ReadDotEnvValue(path, "GROQ_API_KEY"));
            }
            finally { File.Delete(path); }
        }
    }
}
