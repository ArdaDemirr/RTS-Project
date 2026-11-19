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
        public void ComputeTargetVolumes_InOpenField_ZoomedIn_MaintainsSubtleCicadasAndContinuousAirBed()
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

            // Meadow insects / cicadas are subtle warm background texture, not deafening
            Assert.That(cicadas, Is.GreaterThan(0.08f));
            Assert.That(cicadas, Is.LessThan(0.20f));

            // Continuous outdoor air bed: never zero
            Assert.That(windCalm, Is.GreaterThan(0.15f));

            // No trees: zero forest birds and zero tree canopy wind
            Assert.That(forestBirds, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(windForest, Is.EqualTo(0.0f).Within(0.001f));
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
            Assert.That(windCalm, Is.GreaterThan(0.35f));
            // Cicadas attenuate when far above ground
            Assert.That(cicadas, Is.LessThan(0.05f));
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

            // Birds are clear near tree crowns
            Assert.That(forestBirds, Is.GreaterThan(0.25f));
            // Forest wind rustle is present
            Assert.That(windForest, Is.GreaterThan(0.10f));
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
            Assert.That(windForest, Is.GreaterThan(0.20f));
            // High altitude softens bird calls
            Assert.That(forestBirds, Is.LessThan(0.15f));
            // Cicadas remain 0 in forest
            Assert.That(cicadas, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void ComputeTargetVolumes_NeverDropsToZeroSilence_EvenAtMinimumBreeze()
        {
            // Minimum breeze (breezeSwell = 0.0), ground level, inside forest or meadow
            AmbienceService.ComputeTargetVolumes(
                zoom01: 0.0f,
                treeDensity: 0.5f,
                breezeSwell: 0.0f,
                baseFloor: 0.18f,
                swellAmount: 0.10f,
                out float windCalm,
                out float windForest,
                out float forestBirds,
                out float cicadas
            );

            // Even at minimum breeze lull, windCalm must NEVER drop to 0 (baseline air bed persists)
            Assert.That(windCalm, Is.GreaterThan(0.12f));
        }

        [Test]
        public void SampleTreeDensityAtPoint_SoftKneeCurve_SingleTreeHasNegligibleInfluence()
        {
            Vector3 center = new Vector3(50f, 0f, 50f);

            // 0 trees -> 0 density
            Assert.That(AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8), Is.EqualTo(0f));

            // 1 isolated tree -> soft knee gives ~0.026 influence (practically imperceptible)
            var tree1 = Track(new GameObject("SingleTree"));
            tree1.transform.position = center + new Vector3(2f, 0f, 2f);
            var node1 = tree1.AddComponent<ResourceNode>();
            node1.Initialize("tree_pine", ResourceType.Wood, 100, 1.0f);
            float singleTreeDensity = AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8);
            Assert.That(singleTreeDensity, Is.LessThan(0.05f));

            // 4 trees -> gentle grove (~0.297)
            for (int i = 2; i <= 4; i++)
            {
                var t = Track(new GameObject($"Tree_{i}"));
                t.transform.position = center + new Vector3(i * 2f, 0f, 0f);
                var n = t.AddComponent<ResourceNode>();
                n.Initialize($"tree_pine_{i}", ResourceType.Wood, 100, 1.0f);
            }
            float fourTreeDensity = AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8);
            Assert.That(fourTreeDensity, Is.GreaterThan(0.20f));
            Assert.That(fourTreeDensity, Is.LessThan(0.40f));

            // 8 trees (full cluster) -> 1.0 density
            for (int i = 5; i <= 8; i++)
            {
                var t = Track(new GameObject($"Tree_{i}"));
                t.transform.position = center + new Vector3(-i * 2f, 0f, 0f);
                var n = t.AddComponent<ResourceNode>();
                n.Initialize($"tree_pine_{i}", ResourceType.Wood, 100, 1.0f);
            }
            float eightTreeDensity = AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8);
            Assert.That(eightTreeDensity, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void BuildingDamageFX_ControlsFireAudioBasedOnDamageRatio()
        {
            var go = Track(new GameObject("Building_FireAudioTest"));
            var bldg = go.AddComponent<Building>();
            bldg.Initialize("barracks", "Barracks", 1000, new Vector2Int(3, 3));
            bldg.SetOwner(PlayerSlot.P1);

            var dmgFx = go.AddComponent<BuildingDamageFX>();
            // Awake does not run for non-ExecuteAlways components added in EditMode; it subscribes to OnHpChanged
            typeof(BuildingDamageFX).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(dmgFx, null);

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
