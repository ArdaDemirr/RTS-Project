using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Gameplay;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>
    /// E3: runs the real AiPlanValidator over every AI plan in evaluation/results/raw.jsonl, each against a small
    /// world rebuilt from the fixture snapshot the AI saw (or the prompt's "validate_against" fixture), plus the
    /// hand-made invalid_*.json plans in ai/fixtures/plans (must always be rejected). Writes evaluation/results/validation.jsonl for evaluation/metrics.py.
    /// Explicit: runs only when asked, e.g. run_tests --filter EvalBatchValidate --include_explicit true.
    /// </summary>
    [Explicit("evaluation harness, run on demand after evaluation/run_eval.py")]
    public class EvalBatchValidateTests
    {
        static string Repo(string rel) => Path.Combine(AiTestWorld.ProjectRoot, rel);

        [Test]
        public void EvalBatchValidate()
        {
            string rawPath = Repo("evaluation/results/raw.jsonl");
            if (!File.Exists(rawPath)) Assert.Ignore("no evaluation/results/raw.jsonl yet: run evaluation/run_eval.py first");

            var prompts = ReadJsonl(Repo("evaluation/prompts.jsonl")).ToDictionary(p => (string)p["id"]);
            var lines = new List<string>();

            foreach (var raw in ReadJsonl(rawPath))
            {
                var plan = raw["plan"] as JObject;
                if (plan == null || !(plan["actions"] is JArray acts) || acts.Count == 0) continue;
                string id = (string)raw["id"];
                string fixture = (string)prompts[id]["validate_against"] ?? (string)raw["fixture"];
                lines.Add(Validate(id, fixture, plan.ToString(Formatting.None)));
            }

            foreach (var file in Directory.GetFiles(Repo("ai/fixtures/plans"), "invalid_*.json").OrderBy(f => f))
                lines.Add(Validate("plan:" + Path.GetFileNameWithoutExtension(file), "cavalry_north", File.ReadAllText(file)));

            File.WriteAllLines(Repo("evaluation/results/validation.jsonl"), lines);
            Assert.That(lines.Count, Is.GreaterThan(0));
        }

        static string Validate(string id, string fixture, string planJson)
        {
            var world = new AiTestWorld();
            try
            {
                Build(world, JObject.Parse(File.ReadAllText(Repo($"ai/fixtures/{fixture}.json"))));
                var report = AiPlanValidator.ValidateJson(planJson, PlayerSlot.P1);
                var codes = report.Actions.Where(a => !a.Ok).Select(a => a.ErrorCode)
                    .Concat(report.PlanIssues.Select(i => i.Code)).ToList();
                return JsonConvert.SerializeObject(new
                {
                    id, fixture, schema_ok = report.SchemaOk, plan_valid = report.IsValid,
                    actions_total = report.Actions.Count, actions_ok = report.OkCount, codes,
                    details = report.Actions.Select(a => a.ToString()).Concat(report.PlanIssues.Select(i => i.Message)),
                });
            }
            finally { world.TearDown(); }
        }

        /// <summary>Snapshot → P1 world: resources, population, age, techs, buildings (finished/unfinished), units.</summary>
        static void Build(AiTestWorld world, JObject s)
        {
            var r = s["resources"];
            world.SetUp(new ResourceBag((int)r["wood"], (int)r["food"], (int)r["gold"]),
                (int)s["population"]["current"], (int)s["population"]["cap"]);
            world.Player.SetAge((int)s["tech"]["age"]);
            foreach (var t in s["tech"]["researched"]) world.Player.AddTech((string)t);
            foreach (var b in s["buildings"])
            {
                int count = (int)b["count"], unfinished = (int)b["under_construction"];
                for (int i = 0; i < count; i++) world.AddBuilding((string)b["def_id"], constructed: i >= unfinished);
            }
            foreach (var u in s["own_army"])
            {
                string unitId = (string)u["unit_id"];
                for (int i = 0; i < (int)u["count"]; i++)
                    world.AddUnit(unitId, unitId == "worker" ? UnitRole.Worker : UnitRole.Melee);
            }
        }

        static IEnumerable<JObject> ReadJsonl(string path) =>
            File.ReadAllLines(path).Where(l => !string.IsNullOrWhiteSpace(l)).Select(JObject.Parse);
    }
}
