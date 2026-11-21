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
    /// Also validates every evaluation/results/&lt;label&gt;/run*/raw.jsonl into a validation.jsonl beside it (no plan:* rows),
    /// skipping folders whose validation.jsonl is newer than raw.jsonl, so comparing many LLMs/runs needs one test run.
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
            if (!File.Exists(rawPath))
                rawPath = Repo("Assets/_Project/Tests/EditMode/AI/Fixtures/eval_raw_sample.jsonl");

            var prompts = ReadJsonl(Repo("evaluation/prompts.jsonl")).ToDictionary(p => (string)p["id"]);

            // latest run (+ hand-made invalid plans), always re-validated
            int total = ValidateFile(rawPath, Repo("evaluation/results/validation.jsonl"), prompts, withInvalidPlans: true);

            // every results/<label>/run*/raw.jsonl, skipped when validation.jsonl is already newer
            int validated = 0, skipped = 0;
            string resultsDir = Repo("evaluation/results");
            if (Directory.Exists(resultsDir))
            {
                foreach (var runDir in Directory.GetDirectories(resultsDir).OrderBy(d => d)
                             .SelectMany(label => Directory.GetDirectories(label, "run*").OrderBy(d => d)))
                {
                    string raw = Path.Combine(runDir, "raw.jsonl"), val = Path.Combine(runDir, "validation.jsonl");
                    if (!File.Exists(raw)) continue;
                    if (File.Exists(val) && File.GetLastWriteTimeUtc(val) > File.GetLastWriteTimeUtc(raw)) { skipped++; continue; }
                    ValidateFile(raw, val, prompts, withInvalidPlans: false);
                    validated++;
                }
            }

            TestContext.WriteLine($"EvalBatchValidate: {validated} run folder(s) validated, {skipped} skipped (up to date)");
            Assert.That(total, Is.GreaterThan(0));
        }

        /// <summary>Validates every non-empty plan in rawPath, writes outPath, returns the row count.</summary>
        static int ValidateFile(string rawPath, string outPath, Dictionary<string, JObject> prompts, bool withInvalidPlans)
        {
            var lines = new List<string>();
            foreach (var raw in ReadJsonl(rawPath))
            {
                var plan = raw["plan"] as JObject;
                if (plan == null || !(plan["actions"] is JArray acts) || acts.Count == 0) continue;
                string id = (string)raw["id"];
                string fixture = (string)prompts[id]["validate_against"] ?? (string)raw["fixture"];
                lines.Add(Validate(id, fixture, plan.ToString(Formatting.None)));
            }

            if (withInvalidPlans)
                foreach (var file in Directory.GetFiles(Repo("ai/fixtures/plans"), "invalid_*.json").OrderBy(f => f))
                    lines.Add(Validate("plan:" + Path.GetFileNameWithoutExtension(file), "cavalry_north", File.ReadAllText(file)));

            var outDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            File.WriteAllLines(outPath, lines);
            return lines.Count;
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
            world.SetUp(new ResourceBag((int)r["wood"], (int)r["food"], (int)r["gold"], (int?)r["stone"] ?? 0),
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
