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
        public void SameSideLayouts_PullInwardTowardCenterSoOppositeHalfIsNotEmpty()
        {
            // Variant 2: Left same-side -> X pulled inward (24%..44%), Z split top vs bottom
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 2, false, out Rect l1, out Rect l2);
            Assert.GreaterOrEqual(l1.xMin, MapSize * 0.23f);
            Assert.LessOrEqual(l1.xMax, MapSize * 0.45f);
            Assert.Greater(Mathf.Abs(l1.center.y - l2.center.y), 140f);

            // Variant 3: Right same-side -> X pulled inward (56%..76%), Z split top vs bottom
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 3, false, out Rect r1, out Rect r2);
            Assert.GreaterOrEqual(r1.xMin, MapSize * 0.55f);
            Assert.LessOrEqual(r1.xMax, MapSize * 0.77f);
            Assert.Greater(Mathf.Abs(r1.center.y - r2.center.y), 140f);

            // Variant 4: Bottom same-side -> Z pulled inward (24%..44%), X split left vs right
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 4, false, out Rect b1, out Rect b2);
            Assert.GreaterOrEqual(b1.yMin, MapSize * 0.23f);
            Assert.LessOrEqual(b1.yMax, MapSize * 0.45f);
            Assert.Greater(Mathf.Abs(b1.center.x - b2.center.x), 140f);

            // Variant 5: Top same-side -> Z pulled inward (56%..76%), X split left vs right
            RTSMapGenerator.ComputeSpawnZones(MapSize, MapSize, Margin, MapSpawnLayout.RandomMode, 5, false, out Rect t1, out Rect t2);
            Assert.GreaterOrEqual(t1.yMin, MapSize * 0.55f);
            Assert.LessOrEqual(t1.yMax, MapSize * 0.77f);
            Assert.Greater(Mathf.Abs(t1.center.x - t2.center.x), 140f);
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
