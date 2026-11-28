using System.Collections.Generic;
using Emberfront.AI.Gateway;
using Emberfront.AI.Validation;
using Emberfront.UI.AiCommander;
using Emberfront.UI.Menu;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    public class AiThreatSuggestionTests
    {
        static ThreatInput Calm(float now, int near = 0) => new ThreatInput
        {
            Now = now, Enabled = true, IsLocalPlayer = true, NearEnemyMilitary = near,
        };

        /// <summary>One poll where every fired suggestion reaches the player as a card (the common path).</summary>
        static ThreatReason Poll(ThreatTrigger t, ThreatInput i)
        {
            var r = t.Tick(i);
            if (r != ThreatReason.None) t.Shown(i.Now);
            return r;
        }

        [Test]
        public void ArmyNear_FiresOnlyWhenCrossingThresholdFromBelow()
        {
            var t = new ThreatTrigger();
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(0f, 6)), "no earlier reading below the threshold: not a rise");
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(1f, 3)));
            Assert.AreEqual(ThreatReason.EnemyArmyNear, Poll(t, Calm(2f, 4)));
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(100f, 5)), "still above: no repeat without dropping below first");
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(101f, 2)));
            Assert.AreEqual(ThreatReason.EnemyArmyNear, Poll(t, Calm(102f, 4)));
        }

        [Test]
        public void Cooldown_BlocksSecondSuggestionFor45Seconds()
        {
            var t = new ThreatTrigger();
            var a = Calm(10f); a.UnderAttack = true;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, a));
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(40f)), "30 s quiet: re-armed");
            a.Now = 54.9f;
            Assert.AreEqual(ThreatReason.None, Poll(t, a), "re-armed but still in the 45 s cooldown");
            a.Now = 55f;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, a));
            Assert.AreEqual(45f, ThreatTrigger.DefaultCooldown);
        }

        [Test]
        public void LongAttack_FiresOncePerEpisode_RearmsAfter30QuietSeconds()
        {
            var t = new ThreatTrigger();
            var a = Calm(0f, 5); a.UnderAttack = true;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, a));
            for (float now = 1f; now <= 200f; now += 0.5f)   // a 200 s attack: never a second card
            {
                a.Now = now;
                a.UnderAttack = ((int)now % 3) != 0;          // hits come and go, enemies stay near
                Assert.AreEqual(ThreatReason.None, Poll(t, a), "repeat at " + now);
            }
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(229.9f)), "quiet only 29.9 s");
            var b = Calm(229.95f); b.UnderAttack = true;
            Assert.AreEqual(ThreatReason.None, Poll(t, b), "an attack before 30 quiet seconds continues the episode");
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(259.9f)));
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(260f)), "30 s quiet: re-armed");
            b.Now = 261f;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, b), "a new attack is a new episode");
            Assert.AreEqual(30f, ThreatTrigger.DefaultRearmQuiet);
        }

        [Test]
        public void SightingThenAttack_IsOneEpisode()
        {
            var t = new ThreatTrigger();
            Poll(t, Calm(0f, 0));
            Assert.AreEqual(ThreatReason.EnemyArmyNear, Poll(t, Calm(1f, 4)));
            var a = Calm(60f, 4); a.UnderAttack = true;   // the same army starts hitting the base after the cooldown
            Assert.AreEqual(ThreatReason.None, Poll(t, a));
        }

        [Test]
        public void EnemyNearButNotAttacking_KeepsTheEpisodeOpen()
        {
            var t = new ThreatTrigger();
            var a = Calm(0f, 2); a.UnderAttack = true;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, a));
            Assert.AreEqual(ThreatReason.None, Poll(t, Calm(50f, 2)), "enemies still near: no re-arm");
            a.Now = 70f;
            Assert.AreEqual(ThreatReason.None, Poll(t, a));
        }

        [Test]
        public void InFlightOrTyping_Suppresses_ThenFiresWhenFree()
        {
            var t = new ThreatTrigger();
            Poll(t, Calm(0f, 0));
            var i = Calm(1f, 5); i.RequestInFlight = true;
            Assert.AreEqual(ThreatReason.None, Poll(t, i));
            i.RequestInFlight = false; i.Typing = true; i.Now = 2f;
            Assert.AreEqual(ThreatReason.None, Poll(t, i));
            i.Typing = false; i.Now = 3f;
            Assert.AreEqual(ThreatReason.EnemyArmyNear, Poll(t, i), "a rise seen while busy stays armed");
        }

        [Test]
        public void NonPlayer_MatchOver_Disabled_NeverFire()
        {
            var t = new ThreatTrigger();
            var i = Calm(0f); i.UnderAttack = true;
            i.IsLocalPlayer = false;
            Assert.AreEqual(ThreatReason.None, Poll(t, i));
            i.IsLocalPlayer = true; i.MatchOver = true;
            Assert.AreEqual(ThreatReason.None, Poll(t, i));
            i.MatchOver = false; i.Enabled = false;
            Assert.AreEqual(ThreatReason.None, Poll(t, i));
            i.Enabled = true;
            Assert.AreEqual(ThreatReason.UnderAttack, Poll(t, i), "suppressed polls do not start the cooldown");
        }

        [Test]
        public void NotConfident_DoesNotSpendTheEpisode_RetriesAfter10Seconds()
        {
            var t = new ThreatTrigger();
            t.Tick(Calm(0f, 0));
            Assert.AreEqual(ThreatReason.EnemyArmyNear, t.Tick(Calm(1f, 4)));
            Assert.AreEqual(ThreatReason.None, t.Tick(Calm(1.5f, 4)), "pending until Shown / Skipped");
            t.Skipped(2f);                                  // Laya not confident: no card
            Assert.AreEqual(ThreatReason.None, t.Tick(Calm(11.9f, 5)), "retry delay");
            Assert.AreEqual(ThreatReason.EnemyArmyNear, t.Tick(Calm(12f, 5)), "same episode, retried");
            t.Shown(12f);
            Assert.AreEqual(ThreatReason.None, t.Tick(Calm(100f, 5)), "card shown: episode spent");
            Assert.AreEqual(10f, ThreatTrigger.DefaultRetryDelay);
        }

        [Test]
        public void NotConfidentAttack_RetriesWhileTheAttackGoesOn()
        {
            var t = new ThreatTrigger();
            var a = Calm(0f, 2); a.UnderAttack = true;
            Assert.AreEqual(ThreatReason.UnderAttack, t.Tick(a));
            t.Skipped(1f);
            a.Now = 5f;
            Assert.AreEqual(ThreatReason.None, t.Tick(a));
            a.Now = 11f;
            Assert.AreEqual(ThreatReason.UnderAttack, t.Tick(a), "no card yet in this episode: try again");
            t.Shown(11f);
            a.Now = 70f;
            Assert.AreEqual(ThreatReason.None, t.Tick(a), "card shown: one card per episode");
        }

        [Test]
        public void Skipped_WithLongerDelay_WaitsThatLong()
        {
            var t = new ThreatTrigger();
            var a = Calm(0f); a.UnderAttack = true;
            Assert.AreEqual(ThreatReason.UnderAttack, t.Tick(a));
            t.Skipped(0f, ThreatTrigger.DefaultCooldown);   // gateway error
            a.Now = 44.9f;
            Assert.AreEqual(ThreatReason.None, t.Tick(a));
            a.Now = 45f;
            Assert.AreEqual(ThreatReason.UnderAttack, t.Tick(a));
        }

        static AiAction Act(string type, string building = null) => new AiAction { action_type = type, building_type = building };

        [Test]
        public void HeadKeyForAction_MapsLayaActionsToTheirHead()
        {
            Assert.AreEqual(LayaHeads.Production, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.TrainUnit)));
            Assert.AreEqual(LayaHeads.Production, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.Build, "house")));
            Assert.AreEqual(LayaHeads.Production, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.Build, "watch_tower")));
            Assert.AreEqual(LayaHeads.Workers, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.Build, "farm")), "GATHER_FOOD -> farm");
            Assert.AreEqual(LayaHeads.Workers, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.GatherResource)));
            Assert.AreEqual(LayaHeads.Workers, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.AssistBuild)));
            Assert.AreEqual(LayaHeads.Workers, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.Garrison)));
            Assert.AreEqual(LayaHeads.Army, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.DefendBase)));
            Assert.AreEqual(LayaHeads.Army, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.Scout)));
            Assert.AreEqual(LayaHeads.Army, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.MoveGroup)));
            Assert.AreEqual(LayaHeads.Army, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.RaidEnemyVillagers)));
            Assert.AreEqual(LayaHeads.Army, AiCommanderPanel.HeadKeyForAction(Act(AiActionTypes.AttackTownCenter)));
            Assert.IsNull(AiCommanderPanel.HeadKeyForAction(Act("BUILD_STRUCTURE")), "unknown type belongs to no head");
            Assert.IsNull(AiCommanderPanel.HeadKeyForAction(null));
        }

        [Test]
        public void Texts_AreTurkish_AndUseOnlyZoneAndCounts()
        {
            var scan = new ThreatScan { NearMilitary = 6, Zone = "north", Groups = new List<(string, int)> { ("Okçu", 6) } };
            Assert.AreEqual("Üssüm saldırı altında, kuzeyde 6 Okçu görünüyor, ne yapmalıyım?", ThreatText.Question(ThreatReason.UnderAttack, scan));
            Assert.AreEqual("Kuzeyde 6 Okçu görünüyor, ne yapmalıyım?", ThreatText.Question(ThreatReason.EnemyArmyNear, scan));
            Assert.AreEqual("6 Okçu kuzeyde görüldü", ThreatText.Header(ThreatReason.EnemyArmyNear, scan));
            var none = new ThreatScan { Groups = new List<(string, int)>() };
            Assert.AreEqual("Üssün saldırı altında", ThreatText.Header(ThreatReason.UnderAttack, none));
            Assert.AreEqual("Üssüm saldırı altında, ne yapmalıyım?", ThreatText.Question(ThreatReason.UnderAttack, none));
        }

        class MemoryStore : ISettingsStore
        {
            readonly Dictionary<string, string> _s = new Dictionary<string, string>();
            public bool HasKey(string key) => _s.ContainsKey(key);
            public float GetFloat(string key, float fallback) => fallback;
            public void SetFloat(string key, float value) { }
            public string GetString(string key, string fallback) => _s.TryGetValue(key, out var v) ? v : fallback;
            public void SetString(string key, string value) => _s[key] = value;
            public void Save() { }
        }

        [Test]
        public void Setting_DefaultsOn_AndPersistsOff()
        {
            var store = new MemoryStore();
            Assert.IsTrue(AiThreatSettings.Load(store));
            AiThreatSettings.Save(store, false);
            Assert.IsFalse(AiThreatSettings.Load(store));
            AiThreatSettings.Save(store, true);
            Assert.IsTrue(AiThreatSettings.Load(store));
        }
    }
}
