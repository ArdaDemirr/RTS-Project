using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class AudioBalanceAndFireFxTests
    {
        [Test]
        public void MoodLevels_StayWithinNarrowBand()
        {
            float lo = MusicLevels.MoodLevel(MusicMood.Peace);
            float hi = MusicLevels.MoodLevel(MusicMood.Victory);
            Assert.Less(hi / lo, 1.5f, "mood loudness range must stay small");
            Assert.Greater(lo, 0.2f, "peace music must stay audible");
        }

        [Test]
        public void TrackGain_NormalisesQuietAndLoudTracks()
        {
            var quiet = new float[] { 0.03f, -0.03f, 0.03f, -0.03f };
            var loud = new float[] { 0.5f, -0.5f, 0.5f, -0.5f };
            Assert.AreEqual(MusicLevels.MaxTrackGain, MusicLevels.TrackGainFromSamples(quiet), 1e-4f);
            Assert.AreEqual(MusicLevels.MinTrackGain, MusicLevels.TrackGainFromSamples(loud), 1e-4f);
            var ok = new float[] { 0.11f, -0.11f };
            Assert.AreEqual(1f, MusicLevels.TrackGainFromSamples(ok), 1e-3f);
        }

        [Test]
        public void TrackGain_SilentOrEmptyIsNeutral()
        {
            Assert.AreEqual(1f, MusicLevels.TrackGainFromSamples(null));
            Assert.AreEqual(1f, MusicLevels.TrackGainFromSamples(new float[0]));
            Assert.AreEqual(1f, MusicLevels.TrackGainFromSamples(new float[8]));
        }

        [Test]
        public void FinalVolume_IsClampedAndScalesWithMaster()
        {
            Assert.LessOrEqual(MusicLevels.FinalVolume(MusicMood.Victory, 1f, 10f), MusicLevels.MaxVolume);
            Assert.AreEqual(0f, MusicLevels.FinalVolume(MusicMood.Peace, 0f, 1f));
        }

        [Test]
        public void DamageFireVolume_LoudEnoughAndOrdered()
        {
            Assert.AreEqual(0f, FireFxStyle.DamageFireVolume(0.9f));
            Assert.AreEqual(0f, FireFxStyle.DamageFireVolume(0f));
            float med = FireFxStyle.DamageFireVolume(0.6f);
            float big = FireFxStyle.DamageFireVolume(0.2f);
            Assert.GreaterOrEqual(med, 0.85f);
            Assert.Greater(big, med);
        }

        [Test]
        public void StepVolume_MovesGradually()
        {
            float v = FireFxStyle.StepVolume(1f, 0f, 0.1f);
            Assert.Less(v, 1f);
            Assert.Greater(v, 0.5f);
        }

        [Test]
        public void RuinFire_BurnsThenDiesDown()
        {
            // 3-stage burn-down: raging (1.0) -> steady (0.45) -> out by 16.5s
            Assert.AreEqual(1f, FireFxStyle.RuinFireFactor(0f), 1e-4f);
            Assert.AreEqual(1f, FireFxStyle.RuinFireFactor(5f), 1e-4f);
            Assert.AreEqual(0.45f, FireFxStyle.RuinFireFactor(12f), 1e-4f);
            float mid = FireFxStyle.RuinFireFactor(8.5f);
            Assert.Greater(mid, 0.45f); Assert.Less(mid, 1f);
            float late = FireFxStyle.RuinFireFactor(14f);
            Assert.Greater(late, 0f); Assert.Less(late, 0.45f);
            Assert.AreEqual(0f, FireFxStyle.RuinFireFactor(16.5f), 1e-4f);
            Assert.AreEqual(0f, FireFxStyle.RuinFireFactor(999f));
            Assert.AreEqual(0f, FireFxStyle.RuinFireVolume(1f, 0f));
            Assert.Greater(FireFxStyle.RuinFireVolume(1f, 1f), 0.8f);
        }

        [Test]
        public void RuinSmoke_OutlastsFlamesAndFadesByRuinsFireSeconds()
        {
            Assert.AreEqual(1f, FireFxStyle.RuinSmokeFactor(5f), 1e-4f);
            Assert.AreEqual(0.58f, FireFxStyle.RuinSmokeFactor(13f), 1e-4f);
            Assert.AreEqual(0f, FireFxStyle.RuinSmokeFactor(BuildingDamageFX.RuinsFireSeconds), 1e-4f);
            Assert.AreEqual(0f, FireFxStyle.RuinSmokeFactor(999f));
            // flames are out while smoke is still rising
            Assert.AreEqual(0f, FireFxStyle.RuinFireFactor(16.5f), 1e-4f);
            Assert.Greater(FireFxStyle.RuinSmokeFactor(16.5f), 0f);
        }

        [Test]
        public void DebrisLingersLongerThanFire()
        {
            // flames are fully out before the rubble starts sinking
            Assert.Greater(BuildingDamageFX.RuinsDebrisSeconds, 16.5f);
            Assert.AreEqual(0f, FireFxStyle.RuinFireFactor(BuildingDamageFX.RuinsDebrisSeconds), 1e-4f);
            Assert.GreaterOrEqual(BuildingDamageFX.RuinsDebrisSeconds, 15f);
            // smoke fades out as the rubble finishes sinking
            Assert.GreaterOrEqual(BuildingDamageFX.RuinsDebrisSeconds + BuildingDamageFX.RuinsDebrisSinkSeconds,
                BuildingDamageFX.RuinsFireSeconds);
        }

        [Test]
        public void Apply_RecolorsSmokeDarkFadingLighter()
        {
            var parent = new GameObject("fx");
            try
            {
                var fx = RTSVfxUtility.CreateFireSmokeEffect(parent.transform, Vector3.zero, 1f);
                FireFxStyle.Apply(fx);
                var smoke = fx.transform.Find(FireFxStyle.SmokeChildName).GetComponent<ParticleSystem>();
                var g = smoke.colorOverLifetime.color.gradient;
                Assert.Less(g.Evaluate(0f).grayscale, g.Evaluate(1f).grayscale, "smoke fades lighter");
                Assert.Less(g.Evaluate(0f).grayscale, 0.4f, "smoke starts dark");
                var flame = fx.GetComponent<ParticleSystem>().colorOverLifetime.color.gradient;
                Assert.Greater(flame.Evaluate(0.05f).r, flame.Evaluate(0.05f).b);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
