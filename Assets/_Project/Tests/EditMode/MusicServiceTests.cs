using System.Collections.Generic;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class MusicServiceTests
    {
        private List<GameObject> _createdObjects;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        [Test]
        public void ComputeDynamicMood_WhenPeacefulEconomy_ReturnsPeace()
        {
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 0,
                damagedRecently: 0,
                burningBuildings: 0,
                townCenterInDanger: false,
                militaryMarching: false,
                currentTime: 100f,
                lastCombatTime: 0f,
                lastTensionTime: 0f
            );

            Assert.That(mood, Is.EqualTo(MusicMood.Peace));
        }

        [Test]
        public void ComputeDynamicMood_WhenMilitaryMarching_ReturnsTension()
        {
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 0,
                damagedRecently: 0,
                burningBuildings: 0,
                townCenterInDanger: false,
                militaryMarching: true,
                currentTime: 100f,
                lastCombatTime: 0f,
                lastTensionTime: 100f
            );

            Assert.That(mood, Is.EqualTo(MusicMood.Tension));
        }

        [Test]
        public void ComputeDynamicMood_WhenAttackingOrTakingDamage_ReturnsCombat()
        {
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 4,
                damagedRecently: 2,
                burningBuildings: 0,
                townCenterInDanger: false,
                militaryMarching: false,
                currentTime: 100f,
                lastCombatTime: 100f,
                lastTensionTime: 0f
            );

            Assert.That(mood, Is.EqualTo(MusicMood.Combat));
        }

        [Test]
        public void ComputeDynamicMood_CombatHysteresis_HoldsCombatDuringSkirmishLull()
        {
            // Combat stopped 3 seconds ago (combatHoldDuration is 6.0s)
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 0,
                damagedRecently: 0,
                burningBuildings: 0,
                townCenterInDanger: false,
                militaryMarching: false,
                currentTime: 103f,
                lastCombatTime: 100f,
                lastTensionTime: 0f,
                combatHoldDuration: 6.0f
            );

            // Should still hold Combat to prevent jarring audio flapping!
            Assert.That(mood, Is.EqualTo(MusicMood.Combat));
        }

        [Test]
        public void ComputeDynamicMood_WhenTownCenterInDanger_ReturnsCrisis()
        {
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 2,
                damagedRecently: 1,
                burningBuildings: 1,
                townCenterInDanger: true,
                militaryMarching: false,
                currentTime: 100f,
                lastCombatTime: 100f,
                lastTensionTime: 0f
            );

            Assert.That(mood, Is.EqualTo(MusicMood.Crisis));
        }

        [Test]
        public void ComputeDynamicMood_WhenMultipleBuildingsBurning_ReturnsCrisis()
        {
            MusicMood mood = MusicService.ComputeDynamicMood(
                attackingUnits: 1,
                damagedRecently: 0,
                burningBuildings: 3,
                townCenterInDanger: false,
                militaryMarching: false,
                currentTime: 100f,
                lastCombatTime: 100f,
                lastTensionTime: 0f
            );

            Assert.That(mood, Is.EqualTo(MusicMood.Crisis));
        }

        [Test]
        public void CalculateCrossfadeVolumes_PreservesEqualPowerAcrossTransition()
        {
            float targetVol = 0.5f;

            // Start of fade
            MusicService.CalculateCrossfadeVolumes(0f, targetVol, out float actStart, out float fadeStart);
            Assert.That(actStart, Is.EqualTo(0f).Within(0.001f));
            Assert.That(fadeStart, Is.EqualTo(targetVol).Within(0.001f));

            // Midpoint of fade
            MusicService.CalculateCrossfadeVolumes(0.5f, targetVol, out float actMid, out float fadeMid);
            // Equal acoustic power: actMid^2 + fadeMid^2 == targetVol^2
            float powerMid = (actMid * actMid) + (fadeMid * fadeMid);
            float expectedPower = targetVol * targetVol;
            Assert.That(powerMid, Is.EqualTo(expectedPower).Within(0.002f));

            // End of fade
            MusicService.CalculateCrossfadeVolumes(1f, targetVol, out float actEnd, out float fadeEnd);
            Assert.That(actEnd, Is.EqualTo(targetVol).Within(0.001f));
            Assert.That(fadeEnd, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void IsSeamlessLoopTrack_IdentifiesLoopTracksCorrectly()
        {
            var loopClip = AudioClip.Create("Blood and Steel Loop", 100, 1, 44100, false);
            var nonLoopClip = AudioClip.Create("At the Gates", 100, 1, 44100, false);

            Assert.That(MusicService.IsSeamlessLoopTrack(loopClip), Is.True);
            Assert.That(MusicService.IsSeamlessLoopTrack(nonLoopClip), Is.False);

            Object.DestroyImmediate(loopClip);
            Object.DestroyImmediate(nonLoopClip);
        }

        [Test]
        public void MusicCatalog_LoadsAllMoodClipsSuccessfully()
        {
            var catalog = MusicCatalog.Instance;
            Assert.That(catalog, Is.Not.Null);

            var peaceClips = catalog.GetClipsForMood(MusicMood.Peace);
            var tensionClips = catalog.GetClipsForMood(MusicMood.Tension);
            var combatClips = catalog.GetClipsForMood(MusicMood.Combat);
            var crisisClips = catalog.GetClipsForMood(MusicMood.Crisis);
            var victoryClips = catalog.GetClipsForMood(MusicMood.Victory);

            Assert.That(peaceClips.Length, Is.GreaterThanOrEqualTo(3));
            Assert.That(tensionClips.Length, Is.GreaterThanOrEqualTo(3));
            Assert.That(combatClips.Length, Is.GreaterThanOrEqualTo(5));
            Assert.That(crisisClips.Length, Is.GreaterThanOrEqualTo(1));
            Assert.That(victoryClips.Length, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void MusicCatalog_AcousticTransitionMatrix_ResolvesCompatibleSiblingsAcrossStates()
        {
            var catalog = MusicCatalog.Instance;
            Assert.That(catalog, Is.Not.Null);

            // Orchestral March: At the Gates -> Forward! in Tension, The Battle Begins in Combat
            var toTension = catalog.GetAcousticTransitionClip(catalog.atTheGates, MusicMood.Tension);
            Assert.That(toTension, Is.EqualTo(catalog.forward));

            var toCombat = catalog.GetAcousticTransitionClip(catalog.forward, MusicMood.Combat);
            Assert.That(toCombat, Is.EqualTo(catalog.theBattleBegins));

            // Climax: The Battle Begins -> Boss Battle
            var toBoss = catalog.GetAcousticTransitionClip(catalog.theBattleBegins, MusicMood.Combat);
            Assert.That(toBoss, Is.EqualTo(catalog.bossBattle));

            // Tribal: Primal -> Loop 2 Primal Combat
            var tribalCombat = catalog.GetAcousticTransitionClip(catalog.primal, MusicMood.Combat);
            Assert.That(tribalCombat, Is.EqualTo(catalog.primalCombat));

            // Identical 38.4s Tempo Match: Loop 1 Tension -> First Blood Loop
            var tensionToFirstBlood = catalog.GetAcousticTransitionClip(catalog.loopTension, MusicMood.Combat);
            Assert.That(tensionToFirstBlood, Is.EqualTo(catalog.firstBlood));

            // Crisis: Town Center burning -> Evil Alchemy
            var toCrisis = catalog.GetAcousticTransitionClip(catalog.theBattleBegins, MusicMood.Crisis);
            Assert.That(toCrisis, Is.EqualTo(catalog.evilAlchemy));
        }
    }
}
