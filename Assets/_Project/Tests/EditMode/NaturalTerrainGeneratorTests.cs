using System.Collections.Generic;
using Emberfront.Gameplay.Map;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class NaturalTerrainGeneratorTests
    {
        [Test]
        public void ComputePassCenter_DiagonalUsesMiddle40Percent_SameSideUsesTC60PercentZone()
        {
            const float size = 384f;

            // Diagonal (TL <-> BR): pass at random=0..1 spans exact middle 40% (30%..70%) along diagonal ridge
            var diagA = NaturalTerrainGenerator.ComputePassCenter(new Vector2(77f, 307f), new Vector2(307f, 77f), size, size, 0f);
            var diagB = NaturalTerrainGenerator.ComputePassCenter(new Vector2(77f, 307f), new Vector2(307f, 77f), size, size, 1f);
            Assert.AreEqual(size * 0.30f, Mathf.Min(diagA.x, diagB.x), 2f);
            Assert.AreEqual(size * 0.70f, Mathf.Max(diagA.x, diagB.x), 2f);

            // Same-side Left (TL & BL at x=100): pass spans from left side (14%) up to 60% of map width (never in far right 40%)
            var leftNear = NaturalTerrainGenerator.ComputePassCenter(new Vector2(100f, 307f), new Vector2(100f, 77f), size, size, 0f);
            var leftFar  = NaturalTerrainGenerator.ComputePassCenter(new Vector2(100f, 307f), new Vector2(100f, 77f), size, size, 1f);
            Assert.Less(leftNear.x, size * 0.20f);
            Assert.AreEqual(size * 0.60f, leftFar.x, 2f);

            // Same-side Right (TR & BR at x=284): pass spans from right side (86%) down to 40% (i.e. 60% from right edge)
            var rightFar = NaturalTerrainGenerator.ComputePassCenter(new Vector2(284f, 307f), new Vector2(284f, 77f), size, size, 1f);
            Assert.AreEqual(size * 0.40f, rightFar.x, 2f);
        }

        [Test]
        public void MountainPass_BuildsImpassableRidgeWithWalkablePassHillsBasinsAndPreservesBaseSplatmap()
        {
            var td = new TerrainData
            {
                heightmapResolution = 129,
                alphamapResolution = 128,
                size = new Vector3(384f, 50f, 384f)
            };

            var layers = new TerrainLayer[9];
            for (int i = 0; i < layers.Length; i++)
                layers[i] = new TerrainLayer { name = "Layer_" + i };
            td.terrainLayers = layers;

            // Seed a known base splatmap (100% Layer 0 clover_grass) to verify it is preserved on flat ground
            var baseAlpha = new float[128, 128, 9];
            for (int z = 0; z < 128; z++)
                for (int x = 0; x < 128; x++)
                    baseAlpha[z, x, 0] = 1f;
            td.SetAlphamaps(0, 0, baseAlpha);

            var go = Terrain.CreateTerrainGameObject(td);
            var terrain = go.GetComponent<Terrain>();

            try
            {
                Vector3 p1 = new Vector3(77f, 0f, 77f);
                Vector3 p2 = new Vector3(307f, 0f, 307f);

                var res = NaturalTerrainGenerator.SculptMountainPass(terrain, td, 777123, p1, p2);
                Assert.GreaterOrEqual(res.Hills.Count, 2, "Should create walkable hills");
                Assert.GreaterOrEqual(res.Basins.Count, 2, "Should create walkable basins/depressions");

                // 1. P1 base plateau must be flat around BaseElevationMeters
                float hP1 = td.GetInterpolatedHeight(p1.x / 384f, p1.z / 384f);
                Assert.AreEqual(NaturalTerrainGenerator.BaseElevationMeters, hP1, 0.2f);

                // 2. Central Mountain Pass must be walkable (near BaseElevationMeters, low slope)
                float hPass = td.GetInterpolatedHeight(res.PassCenter.x / 384f, res.PassCenter.y / 384f);
                float sPass = td.GetSteepness(res.PassCenter.x / 384f, res.PassCenter.y / 384f);
                Assert.Less(Mathf.Abs(hPass - NaturalTerrainGenerator.BaseElevationMeters), 2.0f, "Pass floor should be near base elevation");
                Assert.Less(sPass, 18f, "Pass must be cleanly walkable");

                // 3. Mountain ridge must reach impassable height (> 15m) and steepness (> 38 deg) AND basins must dip below base
                float maxH = 0f, minH = 999f, maxSlope = 0f;
                for (int z = 4; z < 124; z += 2)
                {
                    for (int x = 4; x < 124; x += 2)
                    {
                        float nx = x / 128f, nz = z / 128f;
                        float h = td.GetInterpolatedHeight(nx, nz);
                        float s = td.GetSteepness(nx, nz);
                        if (h > maxH) maxH = h;
                        if (h < minH) minH = h;
                        if (s > maxSlope) maxSlope = s;
                    }
                }
                Assert.Greater(maxH, 16f, "Mountain ridge should have tall peaks (> 16m)");
                Assert.Greater(maxSlope, 38f, "Mountain ridge slopes should be steep/impassable (> 38 deg)");
                Assert.Less(minH, NaturalTerrainGenerator.BaseElevationMeters - 1.2f, "Basins must dip below base elevation");

                // 4. Overlay texture painting preserves base Layer 0 at P1 base while adding rock (5) & snow (8) on peaks
                NaturalTerrainGenerator.PaintOverlayTextures(td, 777123, new List<NaturalTerrainGenerator.FootprintSpec>());
                var alpha = td.GetAlphamaps(0, 0, 128, 128);
                int p1Ax = Mathf.RoundToInt((p1.x / 384f) * 127f);
                int p1Az = Mathf.RoundToInt((p1.z / 384f) * 127f);
                Assert.Greater(alpha[p1Az, p1Ax, 0] + alpha[p1Az, p1Ax, 6], 0.75f, "Default 25% clover_grass + 75% sandy_grass base must be preserved");

                float maxRock = 0f, maxSnow = 0f;
                for (int z = 0; z < 128; z += 2)
                    for (int x = 0; x < 128; x += 2)
                    {
                        if (alpha[z, x, 5] > maxRock) maxRock = alpha[z, x, 5];
                        if (alpha[z, x, 8] > maxSnow) maxSnow = alpha[z, x, 8];
                    }
                Assert.Greater(maxRock, 0.4f, "Mountains should be painted with rocky_2");
                Assert.Greater(maxSnow, 0.25f, "High mountain peaks should have snow");
            }
            finally
            {
                Object.DestroyImmediate(go);
                for (int i = 0; i < layers.Length; i++) Object.DestroyImmediate(layers[i]);
                Object.DestroyImmediate(td);
            }
        }
    }
}
