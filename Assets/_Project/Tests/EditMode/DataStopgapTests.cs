using System.Reflection;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class DataStopgapTests
    {
        [SetUp]
        public void SetUp() => GameDatabase.LoadAll();

        [Test]
        public void CombatMultipliers_ComeFromCombatJson()
        {
            var json = Resources.Load<TextAsset>("GameData/combat");
            Assert.IsNotNull(json);
            // Same table as combat.json: attacker -> worker, infantry, ranged, cavalry, building.
            var expected = new (string id, float[] m)[]
            {
                ("worker",    new[] { 1f, 1f, 1f, 1f, 0.5f }),
                ("spearman",  new[] { 1f, 1f, 1f, 2f, 0.6f }),
                ("archer",    new[] { 1f, 1.5f, 1f, 1f, 0.4f }),
                ("cavalry",   new[] { 1.2f, 1f, 1.5f, 1f, 0.5f }),
                ("swordsman", new[] { 1f, 1f, 1f, 1f, 2f }),
                ("knight",    new[] { 1.2f, 1f, 1.5f, 1f, 0.6f }),
            };
            foreach (var (id, m) in expected)
                for (int c = 0; c < 5; c++)
                    Assert.AreEqual(m[c], GameDatabase.Multiplier(id, (ArmorClass)c), 0.0001f, $"{id} vs {(ArmorClass)c}");
            StringAssert.Contains("\"swordsman\"", json.text);
        }

        [Test]
        public void PlayerState_InitializeDefaults_ReadsConfig()
        {
            var go = new GameObject("PS");
            try
            {
                var ps = go.AddComponent<PlayerState>();
                ps.InitializeDefaults();
                var cfg = GameDatabase.Config.match;
                Assert.AreEqual(cfg.start_resources.wood, ps.Resources.Wood);
                Assert.AreEqual(cfg.start_resources.stone, ps.Resources.Stone);
                Assert.AreEqual(cfg.max_population, ps.MaxPopulation);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MatchStats_Gathered_CountsDepositsNotRefunds()
        {
            var go = new GameObject("MC");
            var psGo = new GameObject("PS");
            try
            {
                var mc = go.AddComponent<MatchController>();
                typeof(MatchController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mc, null);
                var ps = psGo.AddComponent<PlayerState>();
                ps.InitializeDefaults();

                ps.AddResources(new ResourceBag(50, 50, 50, 50));            // refund / reward: must not count
                Assert.AreEqual(0, mc.Stats.ResourcesGathered[(int)PlayerSlot.P1]);

                Gatherer.RaiseResourceDepositedForTest(PlayerSlot.P1, ResourceType.Wood, 15);
                Gatherer.RaiseResourceDepositedForTest(PlayerSlot.P1, ResourceType.Food, 10);
                Assert.AreEqual(25, mc.Stats.ResourcesGathered[(int)PlayerSlot.P1]);
                Assert.AreEqual(0, mc.Stats.ResourcesGathered[(int)PlayerSlot.P2]);
            }
            finally
            {
                Object.DestroyImmediate(go);   // OnDestroy unsubscribes
                Object.DestroyImmediate(psGo);
            }
        }
    }
}
