using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class AmbienceTests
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

        private GameObject Track(GameObject go)
        {
            _createdObjects.Add(go);
            return go;
        }

        [Test]
        public void ComputeTargetVolumes_InOpenField_ZoomedIn_MaximizesCicadasAndMinimizesWind()
        {
            // treeDensity = 0 (open meadow), zoom01 = 0 (zoomed in close to ground)
            AmbienceService.ComputeTargetVolumes(
                zoom01: 0.0f,
                treeDensity: 0.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            // Meadow insects / cicadas should be prominent during active burst
            Assert.That(cicadas, Is.GreaterThan(0.30f));
            // No trees: zero forest birds and zero tree canopy wind
            Assert.That(forestBirds, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(windForest, Is.EqualTo(0.0f).Within(0.001f));
            // Calm wind is subtle at ground level
            Assert.That(windCalm, Is.LessThan(0.25f));
        }

        [Test]
        public void ComputeTargetVolumes_InOpenField_ZoomedOut_IncreasesHighAltitudeWind()
        {
            // treeDensity = 0 (open meadow), zoom01 = 1 (zoomed out far into the sky)
            AmbienceService.ComputeTargetVolumes(
                zoom01: 1.0f,
                treeDensity: 0.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            // Wind increases in high tactical view
            Assert.That(windCalm, Is.GreaterThan(0.40f));
            // Cicadas attenuate when far above ground
            Assert.That(cicadas, Is.LessThan(0.12f));
            // Still zero forest sounds
            Assert.That(forestBirds, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(windForest, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void ComputeTargetVolumes_InDenseForest_ZoomedIn_MaximizesBirdsAndSilencesCicadas()
        {
            // treeDensity = 1 (dense forest), zoom01 = 0 (zoomed in near trees)
            AmbienceService.ComputeTargetVolumes(
                zoom01: 0.0f,
                treeDensity: 1.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            // Birds are at peak loudness near tree crowns during burst
            Assert.That(forestBirds, Is.GreaterThan(0.50f));
            // Forest wind rustle is present
            Assert.That(windForest, Is.GreaterThan(0.20f));
            // Cicadas are completely masked inside deep woodland
            Assert.That(cicadas, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void ComputeTargetVolumes_InDenseForest_ZoomedOut_SoftensBirdsAndAmplifiesCanopyWind()
        {
            // treeDensity = 1 (dense forest), zoom01 = 1 (zoomed out)
            AmbienceService.ComputeTargetVolumes(
                zoom01: 1.0f,
                treeDensity: 1.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            // Forest canopy rustle peaks at wide view
            Assert.That(windForest, Is.GreaterThan(0.40f));
            // High altitude softens bird calls
            Assert.That(forestBirds, Is.LessThan(0.20f));
            // Cicadas remain 0 in forest
            Assert.That(cicadas, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void ComputeTargetVolumes_WithWindLull_DropsWindToZero()
        {
            // In lull phase (windEnvelope = 0), wind should completely drop to 0
            AmbienceService.ComputeTargetVolumes(
                zoom01: 0.5f,
                treeDensity: 0.5f,
                windEnvelope: 0.0f,
                birdsEnvelope: 1.0f,
                cicadasEnvelope: 1.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            Assert.That(windCalm, Is.EqualTo(0.0f).Within(0.0001f));
            Assert.That(windForest, Is.EqualTo(0.0f).Within(0.0001f));
        }

        [Test]
        public void ComputeTargetVolumes_WithIntermittentPauses_SilencesCreatures()
        {
            // When cicada and bird envelopes are 0 (pause interval), they must be completely silent
            AmbienceService.ComputeTargetVolumes(
                zoom01: 0.0f,
                treeDensity: 0.0f,
                windEnvelope: 1.0f,
                birdsEnvelope: 0.0f,
                cicadasEnvelope: 0.0f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            Assert.That(cicadas, Is.EqualTo(0.0f).Within(0.0001f));
            Assert.That(forestBirds, Is.EqualTo(0.0f).Within(0.0001f));
        }

        [Test]
        public void SampleTreeDensityAtPoint_RequiresMinCluster_SingleTreeDoesNotTriggerForest()
        {
            Vector3 center = new Vector3(50f, 0f, 50f);

            // 0 trees -> 0 density
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 3, 8), Is.EqualTo(0f));

            // 1 isolated tree -> still 0 density! (Single tree will NOT trigger forest)
            var tree1 = Track(new GameObject("SingleTree"));
            tree1.transform.position = center + new Vector3(2f, 0f, 2f);
            tree1.AddComponent<ResourceNode>();
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 3, 8), Is.EqualTo(0f));

            // 2 trees -> still 0 density!
            var tree2 = Track(new GameObject("SecondTree"));
            tree2.transform.position = center + new Vector3(-2f, 0f, 2f);
            tree2.AddComponent<ResourceNode>();
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 3, 8), Is.EqualTo(0f));

            // 3 trees -> reaches min cluster threshold, density begins to register
            var tree3 = Track(new GameObject("ThirdTree"));
            tree3.transform.position = center + new Vector3(0f, 0f, -2f);
            tree3.AddComponent<ResourceNode>();
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 3, 8), Is.EqualTo(0f).Within(0.01f));

            // Add 5 more trees (total 8 trees) -> 1.0 full forest density
            for (int i = 4; i <= 8; i++)
            {
                var t = Track(new GameObject($"ForestTree_{i}"));
                t.transform.position = center + new Vector3(i, 0f, 0f);
                t.AddComponent<ResourceNode>();
            }
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 3, 8), Is.EqualTo(1.0f).Within(0.01f));
        }

        [Test]
        public void BuildingDamageFX_ControlsFireAudioBasedOnDamageRatio()
        {
            var go = Track(new GameObject("Building_FireAudioTest"));
            var bldg = go.AddComponent<Building>();
            bldg.Initialize("barracks", "Barracks", 1000, new Vector2Int(3, 3));
            bldg.SetOwner(PlayerSlot.P1);

            var dmgFx = go.AddComponent<BuildingDamageFX>();

            // Full health: no fire audio
            Assert.That(dmgFx.FireAudioActive, Is.False);

            // Reduce HP to 500 (50% ratio <= 75%): triggers medium fire
            bldg.TakeDamage(500);

            // Roof and body fire active
            Assert.That(dmgFx.RoofFireActive, Is.True);
            Assert.That(dmgFx.BodyFireActive, Is.True);

            // Extinguish/Repair stops all fires
            dmgFx.ExtinguishAllFires();
            Assert.That(dmgFx.RoofFireActive, Is.False);
            Assert.That(dmgFx.BodyFireActive, Is.False);
            Assert.That(dmgFx.BaseFireActive, Is.False);
        }
    }
}
