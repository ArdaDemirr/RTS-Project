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
            Assert.IsNotNull(catalog.forestNight, "forestNight should be assigned.");
        }

        [Test]
        public void AmbienceCatalog_ContainsEnhancedClips()
        {
            var catalog = AmbienceCatalog.Instance;
            Assert.IsNotNull(catalog, "AmbienceCatalog.Instance should be loaded from Resources.");

            Assert.IsNotNull(catalog.forestAmbient, "AmbienceCatalog.forestAmbient should be assigned.");
            Assert.IsNotNull(catalog.forestNight, "AmbienceCatalog.forestNight should be assigned.");
            Assert.IsNotNull(catalog.battleLoop, "AmbienceCatalog.battleLoop should be assigned.");
            Assert.IsNotNull(catalog.battleCrowd, "AmbienceCatalog.battleCrowd should be assigned.");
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
