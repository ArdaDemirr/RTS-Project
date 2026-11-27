using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class AudioCatalogAoE2Tests
    {
        [Test]
        public void SoundEffectCatalog_HasCoreAoE2EventClips()
        {
            var catalog = Resources.Load<SoundEffectCatalog>("SoundEffectCatalog");
            Assert.IsNotNull(catalog, "SoundEffectCatalog.asset should load from Resources");
            Assert.IsNotNull(catalog.unitCreatedMilitary, "unitCreatedMilitary clip should be assigned");
            Assert.IsNotNull(catalog.unitCreatedWorker, "unitCreatedWorker clip should be assigned");
            Assert.IsNotNull(catalog.ageAdvance, "ageAdvance clip should be assigned");
            Assert.IsNotNull(catalog.researchComplete, "researchComplete clip should be assigned");
            Assert.IsNotNull(catalog.underAttackAlert, "underAttackAlert clip should be assigned");
            Assert.IsNotNull(catalog.buildingSelectFallback, "buildingSelectFallback clip should be assigned");
        }

        [Test]
        public void SoundEffectCatalog_HasDedicatedSelectionClipForEveryBuilding()
        {
            GameDatabase.LoadAll();
            var catalog = Resources.Load<SoundEffectCatalog>("SoundEffectCatalog");
            Assert.IsNotNull(catalog, "SoundEffectCatalog.asset should load from Resources");
            Assert.IsNotNull(catalog.buildingSelectClips, "buildingSelectClips should be populated");

            foreach (var b in GameDatabase.Buildings)
            {
                bool foundDedicated = false;
                for (int i = 0; i < catalog.buildingSelectClips.Length; i++)
                {
                    if (string.Equals(catalog.buildingSelectClips[i].buildingId, b.id, System.StringComparison.OrdinalIgnoreCase)
                        && catalog.buildingSelectClips[i].clip != null)
                    {
                        foundDedicated = true;
                        break;
                    }
                }
                Assert.IsTrue(foundDedicated, $"Missing dedicated building selection SFX for '{b.id}'");
                Assert.IsNotNull(catalog.GetBuildingSelectClip(b.id), $"GetBuildingSelectClip('{b.id}') returned null");
            }
        }
    }
}
