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

            // Meadow insects / cicadas should be prominent close to grass
            Assert.That(cicadas, Is.GreaterThan(0.30f));
            // No trees: zero forest birds and zero tree canopy wind
            Assert.That(forestBirds, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(windForest, Is.EqualTo(0.0f).Within(0.001f));
            // Calm wind is subtle at ground level
            Assert.That(windCalm, Is.LessThan(0.20f));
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
            Assert.That(cicadas, Is.LessThan(0.10f));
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

            // Birds are at peak loudness near tree crowns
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
            Assert.That(forestBirds, Is.LessThan(0.15f));
            // Cicadas remain 0 in forest
            Assert.That(cicadas, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void SampleTreeDensityAtPoint_CalculatesCorrectDensityFromResourceNodes()
        {
            Vector3 center = new Vector3(50f, 0f, 50f);

            // 0 trees -> density 0
            float densityZero = AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8);
            Assert.That(densityZero, Is.EqualTo(0f));

            // Create 4 wood tree nodes inside 20m of center
            for (int i = 0; i < 4; i++)
            {
                var go = Track(new GameObject($"Tree_{i}"));
                go.transform.position = center + new Vector3(i * 3f, 0f, i * 2f);
                var node = go.AddComponent<ResourceNode>();
                // By default node is ResourceType.Wood in ResourceNode
            }

            // Create 1 gold node inside radius (should NOT count towards tree density)
            var goldGo = Track(new GameObject("GoldMine"));
            goldGo.transform.position = center + new Vector3(5f, 0f, 0f);
            var goldNode = goldGo.AddComponent<ResourceNode>();
            var prop = typeof(ResourceNode).GetField("resourceType", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (prop != null) prop.SetValue(goldNode, ResourceType.Gold);

            // Create 1 wood tree node far outside radius (e.g. 100m away, should NOT count)
            var farTree = Track(new GameObject("FarTree"));
            farTree.transform.position = center + new Vector3(100f, 0f, 0f);
            farTree.AddComponent<ResourceNode>();

            // 4 trees out of max 8 = 0.50 density
            float densityHalf = AmbienceService.SampleTreeDensityAtPoint(center, 30f, 8);
            Assert.That(densityHalf, Is.EqualTo(0.5f).Within(0.01f));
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
