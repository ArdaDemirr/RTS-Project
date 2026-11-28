using Emberfront.Gameplay.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class RandomSeedSpawnLayoutTests
    {
        private const float MapSize = 384f;
        private const float Margin = 40f;

        [Test]
        public void AllSixLayouts_KeepBothZonesInsideMarginsWithStrongSeparation()
        {
            for (int variant = 0; variant < 6; variant++)
            {
                RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, variant, false, out Rect z1, out Rect z2);

                Assert.GreaterOrEqual(z1.xMin, Margin, $"Variant {variant} z1 xMin");
                Assert.LessOrEqual(z1.xMax, MapSize - Margin, $"Variant {variant} z1 xMax");
                Assert.GreaterOrEqual(z1.yMin, Margin, $"Variant {variant} z1 yMin");
                Assert.LessOrEqual(z1.yMax, MapSize - Margin, $"Variant {variant} z1 yMax");

                Assert.GreaterOrEqual(z2.xMin, Margin, $"Variant {variant} z2 xMin");
                Assert.LessOrEqual(z2.xMax, MapSize - Margin, $"Variant {variant} z2 xMax");
                Assert.GreaterOrEqual(z2.yMin, Margin, $"Variant {variant} z2 yMin");
                Assert.LessOrEqual(z2.yMax, MapSize - Margin, $"Variant {variant} z2 yMax");

                float centerDist = Vector2.Distance(z1.center, z2.center);
                Assert.GreaterOrEqual(centerDist, 150f, $"Variant {variant} bases too close ({centerDist:F1}m)");
            }
        }

        [Test]
        public void SameSideLayouts_StayAwayFromCenterWhileKeepingStrongSeparation()
        {
            // Diagonals: 40% from outer corner / 60% from center (centered at 20% and 80%)
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 0, false, out Rect d1, out Rect d2);
            Assert.AreEqual(MapSize * 0.20f, d1.center.x, 1f);
            Assert.AreEqual(MapSize * 0.80f, d1.center.y, 1f);
            Assert.AreEqual(MapSize * 0.80f, d2.center.x, 1f);
            Assert.AreEqual(MapSize * 0.20f, d2.center.y, 1f);

            // Variant 2: Left same-side -> X at 26% (23%..29%), Z split 20% vs 80% (~230m apart)
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 2, false, out Rect l1, out Rect l2);
            Assert.AreEqual(MapSize * 0.26f, l1.center.x, 1f);
            Assert.Greater(Mathf.Abs(l1.center.y - l2.center.y), 220f);

            // Variant 3: Right same-side -> X at 74% (71%..77%), Z split 20% vs 80%
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 3, false, out Rect r1, out Rect r2);
            Assert.AreEqual(MapSize * 0.74f, r1.center.x, 1f);
            Assert.Greater(Mathf.Abs(r1.center.y - r2.center.y), 220f);

            // Variant 4: Bottom same-side -> Z at 26% (23%..29%), X split 20% vs 80%
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 4, false, out Rect b1, out Rect b2);
            Assert.AreEqual(MapSize * 0.26f, b1.center.y, 1f);
            Assert.Greater(Mathf.Abs(b1.center.x - b2.center.x), 220f);

            // Variant 5: Top same-side -> Z at 74% (71%..77%), X split 20% vs 80%
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 5, false, out Rect t1, out Rect t2);
            Assert.AreEqual(MapSize * 0.74f, t1.center.y, 1f);
            Assert.Greater(Mathf.Abs(t1.center.x - t2.center.x), 220f);
        }

        [Test]
        public void ComputeRoomSeed_IsDeterministicCaseInsensitiveAndVariesByRoom()
        {
            int s1 = RTSMapGenerator.ComputeRoomSeed("Oda1");
            int s2 = RTSMapGenerator.ComputeRoomSeed("  oda1 ");
            int s3 = RTSMapGenerator.ComputeRoomSeed("Oda2");

            Assert.Greater(s1, 0);
            Assert.AreEqual(s1, s2, "Host and Joiner must compute identical room seed");
            Assert.AreNotEqual(s1, s3, "Different room names should produce different seeds");
        }

        [Test]
        public void BuildSettings_StartsFromMainMenuScene()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.GreaterOrEqual(scenes.Length, 2);
            Assert.IsTrue(scenes[0].enabled, "MainMenu must be enabled in Build Settings");
            Assert.IsTrue(scenes[0].path.EndsWith("MainMenu.unity"), $"Expected MainMenu.unity at index 0, got {scenes[0].path}");
        }
    }
}
