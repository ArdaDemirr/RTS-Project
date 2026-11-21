using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class AudioExpansionTests
    {
        [Test]
        public void SoundEffectCatalog_LoadsAndHasAllRequiredClips()
        {
            var catalog = SoundEffectCatalog.Instance;
            Assert.IsNotNull(catalog, "SoundEffectCatalog.Instance should be loaded from Resources.");

            // Male Voices
            Assert.IsTrue(catalog.maleSelectVoices != null && catalog.maleSelectVoices.Length > 0, "maleSelectVoices should be populated.");
            Assert.IsTrue(catalog.maleMoveVoices != null && catalog.maleMoveVoices.Length > 0, "maleMoveVoices should be populated.");
            Assert.IsTrue(catalog.maleAttackVoices != null && catalog.maleAttackVoices.Length > 0, "maleAttackVoices should be populated.");
            Assert.IsTrue(catalog.maleHitVoices != null && catalog.maleHitVoices.Length > 0, "maleHitVoices should be populated.");
            Assert.IsTrue(catalog.malePainVoices != null && catalog.malePainVoices.Length > 0, "malePainVoices should be populated.");
            Assert.IsTrue(catalog.maleEffortVoices != null && catalog.maleEffortVoices.Length > 0, "maleEffortVoices should be populated.");

            // Weapons
            Assert.IsNotNull(catalog.bowShoot, "bowShoot should be assigned.");
            Assert.IsTrue(catalog.arrowHits != null && catalog.arrowHits.Length >= 8, "arrowHits should have at least 8 arrow clips.");
            Assert.IsTrue(catalog.gunFires != null && catalog.gunFires.Length >= 5, "gunFires should have 5 gunshot clips.");
            Assert.IsTrue(catalog.bulletRicochets != null && catalog.bulletRicochets.Length >= 2, "bulletRicochets should have 2 ricochet clips.");
            Assert.IsTrue(catalog.swordSwings != null && catalog.swordSwings.Length >= 2, "swordSwings should have sword swish clips.");
            Assert.IsTrue(catalog.swordHits != null && catalog.swordHits.Length >= 7, "swordHits should have at least 7 sword clash clips.");

            // Cavalry & Horses
            Assert.IsNotNull(catalog.horseGallopSingle, "horseGallopSingle should be assigned.");
            Assert.IsNotNull(catalog.horseGallopGroup, "horseGallopGroup should be assigned.");
            Assert.IsNotNull(catalog.horseTrottingSingle, "horseTrottingSingle should be assigned.");
            Assert.IsNotNull(catalog.horseTrottingGroup, "horseTrottingGroup should be assigned.");
            Assert.IsTrue(catalog.horseNeighing != null && catalog.horseNeighing.Length >= 3, "horseNeighing should have 3 neigh clips.");

            // Battle & Nature Ambience
            Assert.IsNotNull(catalog.battleLoop, "battleLoop should be assigned.");
            Assert.IsNotNull(catalog.battleCrowd, "battleCrowd should be assigned.");
            Assert.IsNotNull(catalog.forestAmbient, "forestAmbient should be assigned.");
        }

        [Test]
        public void SoundEffectCatalog_TomMusic_ClipsAreLoadedAndAccessible()
        {
            var catalog = SoundEffectCatalog.Instance;
            Assert.IsNotNull(catalog, "SoundEffectCatalog should be available.");

            // Worker Resources & Mining
            Assert.IsTrue(catalog.woodChopClips != null && catalog.woodChopClips.Length >= 4, "woodChopClips should have 4 clips.");
            Assert.IsTrue(catalog.miningClips != null && catalog.miningClips.Length >= 5, "miningClips should have 5 clips.");
            Assert.IsNotNull(catalog.GetRandomWoodChop(), "GetRandomWoodChop should return an AudioClip.");
            Assert.IsNotNull(catalog.GetRandomMine(), "GetRandomMine should return an AudioClip.");
            Assert.IsNotNull(catalog.GetRandomBuildingHammer(), "GetRandomBuildingHammer should return an AudioClip.");

            // Footsteps by surface
            Assert.IsTrue(catalog.footstepDirtWalk != null && catalog.footstepDirtWalk.Length > 0, "footstepDirtWalk should be loaded.");
            Assert.IsTrue(catalog.footstepStoneWalk != null && catalog.footstepStoneWalk.Length > 0, "footstepStoneWalk should be loaded.");
            Assert.IsTrue(catalog.footstepWoodWalk != null && catalog.footstepWoodWalk.Length > 0, "footstepWoodWalk should be loaded.");
            Assert.IsTrue(catalog.footstepWaterWalk != null && catalog.footstepWaterWalk.Length > 0, "footstepWaterWalk should be loaded.");

            Assert.IsNotNull(catalog.GetFootstep(SurfaceType.Dirt, false, false), "Dirt walk footstep should be returned.");
            Assert.IsNotNull(catalog.GetFootstep(SurfaceType.Stone, true, true), "Stone chain run footstep should be returned.");
            Assert.IsNotNull(catalog.GetFootstep(SurfaceType.Wood, false, true), "Wood run footstep should be returned.");
            Assert.IsNotNull(catalog.GetFootstep(SurfaceType.Water, false, false), "Water walk footstep should be returned.");

            // Attacks & Weapons
            Assert.IsTrue(catalog.bowAttacks != null && catalog.bowAttacks.Length >= 2, "bowAttacks should have 2 clips.");
            Assert.IsTrue(catalog.swordAttacks != null && catalog.swordAttacks.Length >= 3, "swordAttacks should have 3 clips.");
            Assert.IsTrue(catalog.swordImpactHits != null && catalog.swordImpactHits.Length >= 3, "swordImpactHits should have 3 clips.");
            Assert.IsNotNull(catalog.GetRandomBowShoot(), "GetRandomBowShoot should return a clip.");
        }

        [Test]
        public void FootstepSurfaceDetector_ReturnsValidSurfaceType()
        {
            var surface = FootstepSurfaceDetector.Detect(Vector3.zero);
            Assert.IsTrue(System.Enum.IsDefined(typeof(SurfaceType), surface), "Detected surface should be a valid SurfaceType enum.");
        }

        [Test]
        public void Unit_AutomaticallyAttaches_FootstepAudio()
        {
            var go = new GameObject("TestInfantry");
            var unit = go.AddComponent<Unit>();
            unit.Initialize("swordsman", "Swordsman", UnitRole.Melee, 120, 14, 5.0f, PlayerSlot.P1, 1.5f, 1.2f, 2, ArmorClass.Infantry);

            var footstep = go.GetComponent<UnitFootstepAudio>();
            Assert.IsNotNull(footstep, "Pedestrian units should automatically receive UnitFootstepAudio.");

            Object.DestroyImmediate(go);
        }

        [Test]
        public void AmbienceCatalog_ContainsEnhancedClips()
        {
            var catalog = AmbienceCatalog.Instance;
            Assert.IsNotNull(catalog, "AmbienceCatalog.Instance should be loaded from Resources.");

            Assert.IsNotNull(catalog.forestAmbient, "AmbienceCatalog.forestAmbient should be assigned.");
            Assert.IsNotNull(catalog.forestDay, "AmbienceCatalog.forestDay should be assigned.");
            Assert.IsNotNull(catalog.battleLoop, "AmbienceCatalog.battleLoop should be assigned.");
            Assert.IsNotNull(catalog.battleCrowd, "AmbienceCatalog.battleCrowd should be assigned.");
            Assert.IsNull(catalog.cicadas, "Cicadas (crickets) should be removed from AmbienceCatalog.");
        }

        [Test]
        public void SoundEffectCatalog_IsWithinEarshot_FollowsCameraDistance()
        {
            var cam = Camera.main;
            GameObject tempCam = null;
            if (cam == null && RTSCameraController.Instance == null)
            {
                tempCam = new GameObject("TestMainCam");
                cam = tempCam.AddComponent<Camera>();
                cam.tag = "MainCamera";
                cam.transform.position = new Vector3(100f, 25f, 100f);
            }

            Vector3 focal = SoundEffectCatalog.GetGroundFocalPoint();
            Vector3 nearPosition = focal + Vector3.forward * 5f;
            Vector3 farPosition = focal + Vector3.right * 150f;

            Assert.IsTrue(SoundEffectCatalog.IsWithinEarshot(nearPosition, 42f), "Position near camera focal point should be within earshot.");
            Assert.IsFalse(SoundEffectCatalog.IsWithinEarshot(farPosition, 42f), "Position 150m away should NOT be within earshot.");

            if (tempCam != null) Object.DestroyImmediate(tempCam);
        }

        [Test]
        public void CavalryAudioService_IdentifiesCavalryUnitsCorrectly()
        {
            var goCavalry = new GameObject("CavalryUnit");
            var uCavalry = goCavalry.AddComponent<Unit>();
            uCavalry.Initialize("knight", "Knight", UnitRole.Cavalry, 100, 10, 8f, PlayerSlot.P1, 1.5f, 1f, 0, ArmorClass.Cavalry);

            var goWorker = new GameObject("WorkerUnit");
            var uWorker = goWorker.AddComponent<Unit>();
            uWorker.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 4.5f, PlayerSlot.P1, 1.5f, 1f, 0, ArmorClass.Worker);

            Assert.IsTrue(CavalryAudioService.IsCavalry(uCavalry), "Cavalry unit should be recognized as cavalry.");
            Assert.IsFalse(CavalryAudioService.IsCavalry(uWorker), "Worker should not be recognized as cavalry.");

            Object.DestroyImmediate(goCavalry);
            Object.DestroyImmediate(goWorker);
        }

        [Test]
        public void UnitVoiceService_IdentifiesHumanUnitsCorrectly()
        {
            var goWorker = new GameObject("HumanWorker");
            var uWorker = goWorker.AddComponent<Unit>();
            uWorker.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 4.5f, PlayerSlot.P1, 1.5f, 1f, 0, ArmorClass.Worker);

            var goAnimal = new GameObject("DeerAnimal");
            var uAnimal = goAnimal.AddComponent<Unit>();
            uAnimal.Initialize("deer", "Deer", UnitRole.Animal, 30, 0, 6f, PlayerSlot.None, 0f, 1f, 0, ArmorClass.Worker);

            Assert.IsTrue(UnitVoiceService.IsHumanUnit(uWorker), "Worker should be human unit.");
            Assert.IsFalse(UnitVoiceService.IsHumanUnit(uAnimal), "Animal deer should not be human unit.");

            Object.DestroyImmediate(goWorker);
            Object.DestroyImmediate(goAnimal);
        }

        [Test]
        public void SoundEffectCatalog_RandomPickers_ReturnNonNull()
        {
            var catalog = SoundEffectCatalog.Instance;
            Assert.IsNotNull(catalog.GetRandomMaleSelect());
            Assert.IsNotNull(catalog.GetRandomMaleMove());
            Assert.IsNotNull(catalog.GetRandomMaleAttack());
            Assert.IsNotNull(catalog.GetRandomMaleHit());
            Assert.IsNotNull(catalog.GetRandomMalePain());
            Assert.IsNotNull(catalog.GetRandomMaleEffort());
            Assert.IsNotNull(catalog.GetRandomSwordSwing());
            Assert.IsNotNull(catalog.GetRandomSwordHit());
            Assert.IsNotNull(catalog.GetRandomArrowHit());
            Assert.IsNotNull(catalog.GetRandomGunFire());
            Assert.IsNotNull(catalog.GetRandomBulletRicochet());
            Assert.IsNotNull(catalog.GetRandomHorseNeigh());
        }
    }
}
