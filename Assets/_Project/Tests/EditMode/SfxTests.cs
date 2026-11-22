using System;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class SfxTests
    {
        static SfxId[] AllIds => (SfxId[])Enum.GetValues(typeof(SfxId));

        [TearDown]
        public void TearDown() => SfxSynth.ClearCache();

        [Test]
        public void Render_AllSounds_AreNonEmptyWithExpectedLength()
        {
            foreach (var id in AllIds)
            {
                float[] data = SfxSynth.Render(id);
                Assert.IsNotNull(data, id.ToString());
                Assert.Greater(data.Length, 0, id.ToString());
                Assert.AreEqual(SfxSynth.SampleCount(id), data.Length, id.ToString());
                Assert.AreEqual(SfxSynth.Duration(id), data.Length / (float)SfxSynth.SampleRate, 0.001f, id.ToString());
                Assert.Less(data.Length / (float)SfxSynth.SampleRate, 1.5f, id + " should be short");
            }
        }

        [Test]
        public void Render_AllSounds_HaveNoNaNAndNoClipping()
        {
            foreach (var id in AllIds)
            {
                float peak = 0f;
                foreach (float s in SfxSynth.Render(id))
                {
                    Assert.IsFalse(float.IsNaN(s) || float.IsInfinity(s), id.ToString());
                    peak = Mathf.Max(peak, Mathf.Abs(s));
                }
                Assert.Greater(peak, 0.3f, id + " is nearly silent");
                Assert.LessOrEqual(peak, 0.9f, id + " clips");
            }
        }

        [Test]
        public void Render_IsDeterministic()
        {
            foreach (var id in AllIds)
                CollectionAssert.AreEqual(SfxSynth.Render(id), SfxSynth.Render(id), id.ToString());
        }

        [Test]
        public void Get_ReturnsCachedClipWithMatchingLength()
        {
            var clip = SfxSynth.Get(SfxId.Select);
            Assert.IsNotNull(clip);
            Assert.AreEqual(SfxSynth.SampleCount(SfxId.Select), clip.samples);
            Assert.AreEqual(SfxSynth.SampleRate, clip.frequency);
            Assert.AreSame(clip, SfxSynth.Get(SfxId.Select));
        }

        [Test]
        public void Cooldown_BlocksRapidRepeatsButAllowsAfterInterval()
        {
            var cd = new SfxCooldown();
            float gap = SfxCooldown.Interval(SfxId.Hit);
            Assert.IsTrue(cd.TryPass(SfxId.Hit, 10f));
            Assert.IsFalse(cd.TryPass(SfxId.Hit, 10f + gap * 0.5f));
            Assert.IsTrue(cd.TryPass(SfxId.Hit, 10f + gap * 1.01f));
        }

        [Test]
        public void Cooldown_IsIndependentPerSound()
        {
            var cd = new SfxCooldown();
            Assert.IsTrue(cd.TryPass(SfxId.Hit, 5f));
            Assert.IsTrue(cd.TryPass(SfxId.Death, 5f));
            Assert.IsFalse(cd.TryPass(SfxId.Hit, 5f));
        }

        [Test]
        public void Cooldown_ThirtySimultaneousHits_PlayOnce()
        {
            var cd = new SfxCooldown();
            int played = 0;
            for (int i = 0; i < 30; i++) if (cd.TryPass(SfxId.Hit, 3f)) played++;
            Assert.AreEqual(1, played);
        }

        [Test]
        public void Cooldown_Reset_AllowsImmediatePlay()
        {
            var cd = new SfxCooldown();
            cd.TryPass(SfxId.AgeUp, 1f);
            cd.Reset();
            Assert.IsTrue(cd.TryPass(SfxId.AgeUp, 1f));
        }

        [Test]
        public void Cooldown_EveryIntervalIsPositive()
        {
            foreach (var id in AllIds) Assert.Greater(SfxCooldown.Interval(id), 0f, id.ToString());
        }

        [Test]
        public void Synth_SilentWhereArdaSamplesPlay_KeptElsewhere()
        {
            foreach (var id in new[] { SfxId.Select, SfxId.MoveAck, SfxId.AttackAck, SfxId.Hit, SfxId.Death })
                Assert.IsFalse(SfxService.IsSynthEnabled(id), id.ToString());
            foreach (var id in new[] { SfxId.BuildPlaced, SfxId.BuildComplete, SfxId.UnitTrained, SfxId.NotEnoughResources, SfxId.AgeUp })
                Assert.IsTrue(SfxService.IsSynthEnabled(id), id.ToString());
        }

        [Test]
        public void Synth_BuildingHit_OnlyOnClients()
        {
            Assert.IsTrue(SfxService.NeedsBuildingHitSynth(false));
            Assert.IsFalse(SfxService.NeedsBuildingHitSynth(true));
        }

        [Test]
        public void Synth_Death_OnlyForUnitsNoServiceCovers()
        {
            Assert.IsTrue(SfxService.NeedsDeathSynth(false, false)); // hunt animal
            Assert.IsFalse(SfxService.NeedsDeathSynth(true, false)); // human
            Assert.IsFalse(SfxService.NeedsDeathSynth(true, true));  // cavalry (humanoid rider)
            Assert.IsFalse(SfxService.NeedsDeathSynth(false, true));
        }
    }
}
