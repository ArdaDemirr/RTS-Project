using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

namespace Emberfront.Gameplay.Map
{
    /// <summary>
    /// AoE4 Mountain Pass procedural terrain sculptor & organic domain-warped PBR painter.
    /// - Builds a realistic multi-peak alpine mountain range with gradual foothills -> steep impassable rocky cliffs -> snow caps,
    ///   carved by a wide central Mountain Pass between P1 and P2.
    /// - Creates non-circular (rotated, domain-warped) walkable hills (tepeler) and basins (çukurlar).
    /// - Cleans old circular test brush artifacts and preserves the lush clover/grass base while painting organic
    ///   brushed dry/sandy/rocky/muddy clearings, cliff rock, snow peaks, and domain-warped mine/forest footprints.
    /// </summary>
    public static class NaturalTerrainGenerator
    {
        // TerrainLayer indices on map_childroom Terrain:
        // 0: clover_grass, 1: grass, 2: dry, 3: mud_cracked, 4: rocky grass, 5: rocky_2, 6: sandy grass, 7: sand, 8: snow
        private const int LayerClover = 0;
        private const int LayerGrass = 1;
        private const int LayerDry = 2;
        private const int LayerMud = 3;
        private const int LayerRockyGrass = 4;
        private const int LayerRocky = 5;
        private const int LayerSandyGrass = 6;
        private const int LayerSand = 7;
        private const int LayerSnow = 8;

        public const float BaseElevationMeters = 4.5f;
        public const float MountainImpassableThresholdMeters = 10.5f;

        public struct FeatureSpec
        {
            public Vector2 Center;
            public float RadiusX;
            public float RadiusZ;
            public float AngleRad;
            public float DeltaMeters; // >0 = walkable hill, <0 = walkable basin/pit
        }

        public struct FootprintSpec
        {
            public Vector2 Center;
            public float Radius;
            public bool IsMine;
        }

        public struct SculptResult
        {
            public Vector2 PassCenter;
            public float PassHalfWidth;
            public List<FeatureSpec> Hills;
            public List<FeatureSpec> Basins;
        }

        public static TerrainData EnsureWritableTerrainData(Terrain terrain, ref TerrainData runtimeClone)
        {
            if (terrain == null || terrain.terrainData == null) return null;

            if (Application.isPlaying)
            {
                if (runtimeClone == null)
                {
                    runtimeClone = Object.Instantiate(terrain.terrainData);
                    runtimeClone.name = terrain.terrainData.name + "_RuntimeClone";
                    terrain.terrainData = runtimeClone;
                    var col = terrain.GetComponent<TerrainCollider>();
                    if (col != null) col.terrainData = runtimeClone;
                }
                return runtimeClone;
            }

            return terrain.terrainData;
        }

        private static float Smoothstep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float RidgedNoise(float x, float z)
        {
            float n = Mathf.PerlinNoise(x, z);
            float r = 1f - Mathf.Abs(n * 2f - 1f);
            return r * r;
        }

        /// <summary>Evaluates an organic, rotated, domain-warped non-circular falloff in [0..1].</summary>
        private static float EvalOrganicFeature(Vector2 pos, FeatureSpec f, float wxOff, float wzOff)
        {
            // Domain-warp coordinates so shapes are never geometric circles or ellipses
            float warpX = (Mathf.PerlinNoise(pos.x * 0.032f + wxOff, pos.y * 0.032f + wzOff) - 0.5f) * 14f;
            float warpZ = (Mathf.PerlinNoise(pos.x * 0.032f + wzOff, pos.y * 0.032f + wxOff) - 0.5f) * 14f;
            Vector2 rel = (pos + new Vector2(warpX, warpZ)) - f.Center;

            float c = Mathf.Cos(f.AngleRad);
            float s = Mathf.Sin(f.AngleRad);
            float lx = (rel.x * c + rel.y * s) / Mathf.Max(1f, f.RadiusX);
            float lz = (-rel.x * s + rel.y * c) / Mathf.Max(1f, f.RadiusZ);
            float d = Mathf.Sqrt(lx * lx + lz * lz);
            if (d >= 1f) return 0f;

            // Gentle plateau top inside 30%, smooth ramp 30%..100%
            return Smoothstep(Mathf.InverseLerp(1f, 0.30f, d));
        }

        /// <summary>
        /// Computes the Mountain Pass center along the dividing ridge segment clipped to the map bounds:
        /// - Diagonal TC layout: middle 40% of the ridge (30%..70%, leaving 30% from each corner).
        /// - Same-side TC layout: 14%..60% measured from the TC-side map edge (extends slightly past map center, never in far 40%).
        /// </summary>
        public static Vector2 ComputePassCenter(Vector2 p1, Vector2 p2, float sizeX, float sizeZ, float random01)
        {
            Vector2 mid = (p1 + p2) * 0.5f;
            Vector2 toP2 = p2 - p1;
            if (toP2.sqrMagnitude < 1f) toP2 = Vector2.right;
            Vector2 axisAcross = toP2.normalized;
            Vector2 axisRidge = new Vector2(-axisAcross.y, axisAcross.x);

            // Clip line mid + t * axisRidge against [0..sizeX] x [0..sizeZ]
            float tMin = -1e6f, tMax = 1e6f;
            ClipAxis(mid.x, axisRidge.x, 0f, sizeX, ref tMin, ref tMax);
            ClipAxis(mid.y, axisRidge.y, 0f, sizeZ, ref tMin, ref tMax);
            if (tMin > tMax) return mid;

            Vector2 endA = mid + axisRidge * tMin;
            Vector2 endB = mid + axisRidge * tMax;

            // Orient A -> B so endA is the map edge closer to the TCs' midpoint
            if (Vector2.SqrMagnitude(endB - mid) < Vector2.SqrMagnitude(endA - mid))
            {
                (endA, endB) = (endB, endA);
            }

            Vector2 mapCenter = new Vector2(sizeX * 0.5f, sizeZ * 0.5f);
            bool isDiagonal = Vector2.Distance(mid, mapCenter) < Mathf.Min(sizeX, sizeZ) * 0.14f;

            float uMin = isDiagonal ? 0.30f : 0.14f;
            float uMax = isDiagonal ? 0.70f : 0.60f;
            float u = Mathf.Lerp(uMin, uMax, Mathf.Clamp01(random01));

            Vector2 pass = Vector2.Lerp(endA, endB, u);
            pass.x = Mathf.Clamp(pass.x, 54f, sizeX - 54f);
            pass.y = Mathf.Clamp(pass.y, 54f, sizeZ - 54f);
            return pass;
        }

        private static void ClipAxis(float origin, float dir, float minVal, float maxVal, ref float tMin, ref float tMax)
        {
            if (Mathf.Abs(dir) < 1e-5f) return;
            float t1 = (minVal - origin) / dir;
            float t2 = (maxVal - origin) / dir;
            if (t1 > t2) (t1, t2) = (t2, t1);
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
        }

        public static SculptResult SculptMountainPass(
            Terrain terrain, TerrainData td, int seed, Vector3 p1Spawn, Vector3 p2Spawn,
            float baseFlatRadius = 38f, float baseBlendWidth = 20f)
        {
            var result = new SculptResult
            {
                Hills = new List<FeatureSpec>(),
                Basins = new List<FeatureSpec>(),
                PassHalfWidth = 25f
            };
            if (terrain == null || td == null) return result;

            int hRes = td.heightmapResolution;
            float sizeX = td.size.x;
            float sizeY = Mathf.Max(1f, td.size.y);
            float sizeZ = td.size.z;

            var rng = new System.Random(seed ^ 0x6A29D1);
            float offX1 = (float)(rng.NextDouble() * 500.0 + 19.0);
            float offZ1 = (float)(rng.NextDouble() * 500.0 + 37.0);
            float offX2 = (float)(rng.NextDouble() * 500.0 + 131.0);
            float offZ2 = (float)(rng.NextDouble() * 500.0 + 229.0);

            Vector2 p1 = new Vector2(p1Spawn.x, p1Spawn.z);
            Vector2 p2 = new Vector2(p2Spawn.x, p2Spawn.z);
            Vector2 mid = (p1 + p2) * 0.5f;
            Vector2 toP2 = (p2 - p1);
            if (toP2.sqrMagnitude < 1f) toP2 = Vector2.right;
            Vector2 axisAcross = toP2.normalized;
            Vector2 axisRidge = new Vector2(-axisAcross.y, axisAcross.x);

            result.PassCenter = ComputePassCenter(p1, p2, sizeX, sizeZ, (float)rng.NextDouble());
            result.PassHalfWidth = Mathf.Lerp(23f, 28f, (float)rng.NextDouble());

            float ridgeCurveAmp = Mathf.Lerp(12f, 20f, (float)rng.NextDouble()) * (rng.NextDouble() < 0.5 ? 1f : -1f);

            // 5 organic non-circular walkable hills + 5 organic basins/valleys
            PlaceFeatures(result.Hills, 5, 2.8f, 4.6f, 20f, 36f, sizeX, sizeZ, p1, p2, mid, axisAcross, baseFlatRadius, 30f, rng);
            PlaceFeatures(result.Basins, 5, -2.7f, -1.6f, 18f, 34f, sizeX, sizeZ, p1, p2, mid, axisAcross, baseFlatRadius, 30f, rng);

            float[,] heights = new float[hRes, hRes];

            for (int iz = 0; iz < hRes; iz++)
            {
                float nz = iz / (float)(hRes - 1);
                float wz = nz * sizeZ;

                for (int ix = 0; ix < hRes; ix++)
                {
                    float nx = ix / (float)(hRes - 1);
                    float wx = nx * sizeX;
                    Vector2 pos = new Vector2(wx, wz);

                    // 1. Gentle rolling countryside
                    float nLow = Mathf.PerlinNoise(wx * 0.011f + offX1, wz * 0.011f + offZ1);
                    float nDetail = Mathf.PerlinNoise(wx * 0.032f + offX2, wz * 0.032f + offZ2);
                    float hMeters = BaseElevationMeters + (nLow - 0.5f) * 1.15f + (nDetail - 0.5f) * 0.28f;

                    // 2. Non-circular organic walkable hills (tepeler)
                    for (int k = 0; k < result.Hills.Count; k++)
                    {
                        float f = EvalOrganicFeature(pos, result.Hills[k], offX1, offZ2);
                        if (f > 0f) hMeters += result.Hills[k].DeltaMeters * f;
                    }

                    // 3. Non-circular organic walkable basins (çukurlar)
                    for (int k = 0; k < result.Basins.Count; k++)
                    {
                        float f = EvalOrganicFeature(pos, result.Basins[k], offX2, offZ1);
                        if (f > 0f) hMeters += result.Basins[k].DeltaMeters * f;
                    }

                    // 4. Realistic Alpine Mountain Pass Ridge:
                    //    Gradual noisy foothills (outer 32m) -> steep impassable rocky massif (inner 18m) -> jagged snow peaks
                    Vector2 relMid = pos - mid;
                    float along = Vector2.Dot(relMid, axisRidge);
                    float curve = Mathf.Sin(along * 0.017f) * ridgeCurveAmp
                                + (Mathf.PerlinNoise(along * 0.022f + offX1, offZ2) - 0.5f) * 16f;
                    // Domain-warped ridge edge so the mountain footprint is jagged and natural, never a straight bar
                    float edgeWarp = (Mathf.PerlinNoise(wx * 0.028f + offX2, wz * 0.028f + offZ1) - 0.5f) * 13f;
                    float distFromRidge = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(relMid, axisAcross) - curve) + edgeWarp);

                    // Carve smooth natural canyon gateway at the central Mountain Pass
                    float passWarp = (Mathf.PerlinNoise(wx * 0.04f + offX1, wz * 0.04f + offZ1) - 0.5f) * 7f;
                    float distFromPass = Vector2.Distance(pos, result.PassCenter) + passWarp;
                    float passCarve = Smoothstep((distFromPass - result.PassHalfWidth) / 22f);

                    const float foothillWidth = 31f;
                    const float coreWidth = 17.5f;

                    if (distFromRidge < foothillWidth && passCarve > 0.001f)
                    {
                        // Stage A: Gradual foothills (zero sharp spike at ground transition!)
                        float footT = Smoothstep(1f - distFromRidge / foothillWidth);
                        float foothillH = 4.2f * footT;

                        // Stage B: Steep alpine massif + ridged multifractal peaks (smooth S-curve -> >42 deg impassable flanks)
                        float coreT = Smoothstep(1f - distFromRidge / coreWidth);
                        float peakChain = 0.55f + 0.45f * Mathf.PerlinNoise(along * 0.032f + offX2, offZ1);
                        float ridge1 = RidgedNoise(wx * 0.036f + offX1, wz * 0.036f + offZ2);
                        float ridge2 = RidgedNoise(wx * 0.082f + offX2, wz * 0.082f + offZ1);
                        float alpinePeak = (12.0f + peakChain * 9.5f + ridge1 * 5.2f + ridge2 * 1.8f) * (coreT * coreT);

                        hMeters += (foothillH + alpinePeak) * passCarve;
                    }

                    // 5. Smooth pass valley floor
                    if (distFromPass < result.PassHalfWidth)
                    {
                        float flatW = 1f - Smoothstep(distFromPass / result.PassHalfWidth);
                        hMeters = Mathf.Lerp(hMeters, BaseElevationMeters, flatW * 0.85f);
                    }

                    // 6. Smooth flat base plateaus around P1 & P2 TCs
                    float dBase = Mathf.Min(Vector2.Distance(pos, p1), Vector2.Distance(pos, p2));
                    if (dBase < baseFlatRadius + baseBlendWidth)
                    {
                        float smooth = Smoothstep((dBase - baseFlatRadius) / baseBlendWidth);
                        hMeters = Mathf.Lerp(BaseElevationMeters, hMeters, smooth);
                    }

                    heights[iz, ix] = Mathf.Clamp01(hMeters / sizeY);
                }
            }

            td.SetHeights(0, 0, heights);

            var navSurface = terrain.GetComponent<NavMeshSurface>();
            if (navSurface == null) navSurface = Object.FindAnyObjectByType<NavMeshSurface>();
            if (navSurface != null)
            {
                // Only bake the Terrain itself (never room furniture or the y=0 table underneath!)
                // Eliminates both underground unit spawning and RuntimeNavMeshBuilder Read/Write errors.
                navSurface.collectObjects = CollectObjects.Children;
                int groundMask = LayerMask.GetMask("Ground");
                if (groundMask != 0 && ((1 << terrain.gameObject.layer) & groundMask) != 0)
                    navSurface.layerMask = groundMask;
                navSurface.BuildNavMesh();
            }

            return result;
        }

        private static void PlaceFeatures(
            List<FeatureSpec> target, int count, float minDelta, float maxDelta, float minRad, float maxRad,
            float sizeX, float sizeZ, Vector2 p1, Vector2 p2, Vector2 mid, Vector2 axisAcross,
            float baseFlatRadius, float ridgeClearance, System.Random rng)
        {
            for (int attempt = 0; attempt < 100 && target.Count < count; attempt++)
            {
                float x = Mathf.Lerp(42f, sizeX - 42f, (float)rng.NextDouble());
                float z = Mathf.Lerp(42f, sizeZ - 42f, (float)rng.NextDouble());
                Vector2 c = new Vector2(x, z);

                if (Vector2.Distance(c, p1) < baseFlatRadius + 30f) continue;
                if (Vector2.Distance(c, p2) < baseFlatRadius + 30f) continue;

                float distRidge = Mathf.Abs(Vector2.Dot(c - mid, axisAcross));
                if (distRidge < ridgeClearance + 22f) continue;

                bool overlaps = false;
                for (int i = 0; i < target.Count; i++)
                {
                    float maxR = Mathf.Max(target[i].RadiusX, target[i].RadiusZ);
                    if (Vector2.Distance(c, target[i].Center) < maxR + 24f)
                    {
                        overlaps = true;
                        break;
                    }
                }
                if (overlaps) continue;

                // Anisotropic elongated ratios (1.3x..2.0x) so hills & basins look like real ridges/valleys, not circles
                float rLong = Mathf.Lerp(minRad, maxRad, (float)rng.NextDouble());
                float rShort = rLong * Mathf.Lerp(0.48f, 0.78f, (float)rng.NextDouble());
                target.Add(new FeatureSpec
                {
                    Center = c,
                    RadiusX = rLong,
                    RadiusZ = rShort,
                    AngleRad = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    DeltaMeters = Mathf.Lerp(minDelta, maxDelta, (float)rng.NextDouble())
                });
            }
        }

        /// <summary>
        /// Phase 2: Cleans old circular test brush marks back to the lush clover+grass base, then paints rich
        /// domain-warped brushed clearings (dry/sandy/mud/rocky-grass), alpine rock cliffs + snow caps,
        /// basin floors, and non-circular mine/forest footprints. Zero roads revealing the enemy TC.
        /// </summary>
        public static void PaintOverlayTextures(
            TerrainData td, int seed, List<FootprintSpec> footprints)
        {
            if (td == null) return;
            int numLayers = td.alphamapLayers;
            if (numLayers < 2) return;

            int aRes = td.alphamapResolution;
            float sizeX = td.size.x;
            float sizeZ = td.size.z;

            // Read existing splatmap to preserve base clover_grass/grass ratio while cleaning old test-brush circles
            float[,,] alpha = td.GetAlphamaps(0, 0, aRes, aRes);

            var rng = new System.Random(seed ^ 0x3B81C5);
            float ox1 = (float)(rng.NextDouble() * 400.0 + 17.0);
            float oz1 = (float)(rng.NextDouble() * 400.0 + 41.0);
            float ox2 = (float)(rng.NextDouble() * 400.0 + 89.0);
            float oz2 = (float)(rng.NextDouble() * 400.0 + 137.0);
            float ox3 = (float)(rng.NextDouble() * 400.0 + 211.0);
            float oz3 = (float)(rng.NextDouble() * 400.0 + 277.0);

            float[] w = new float[numLayers];

            for (int az = 0; az < aRes; az++)
            {
                float nz = az / (float)(aRes - 1);
                float wz = nz * sizeZ;

                for (int ax = 0; ax < aRes; ax++)
                {
                    float nx = ax / (float)(aRes - 1);
                    float wx = nx * sizeX;

                    // Start with Arda's exact default terrain blend (25% clover_grass [0] + 75% sandy grass [6])
                    // This preserves his exact default grass look 100% while cleanly erasing the old circular test-brush marks.
                    for (int l = 0; l < numLayers; l++) w[l] = 0f;
                    w[LayerClover] = 0.25f;
                    if (numLayers > LayerSandyGrass) w[LayerSandyGrass] = 0.75f;
                    else w[LayerClover] = 1f;

                    float slope = td.GetSteepness(nx, nz);
                    float h = td.GetInterpolatedHeight(nx, nz);
                    float meadowNoise = Mathf.PerlinNoise(wx * 0.022f + ox1, wz * 0.022f + oz1);

                    // Domain-warped coordinates for painterly brushed terrain patches (never round circles!)
                    float dwX = wx + (Mathf.PerlinNoise(wx * 0.018f + ox2, wz * 0.018f + oz2) - 0.5f) * 34f;
                    float dwZ = wz + (Mathf.PerlinNoise(wx * 0.018f + oz3, wz * 0.018f + ox3) - 0.5f) * 34f;

                    float dryBrush   = Mathf.PerlinNoise(dwX * 0.013f + ox1, dwZ * 0.013f + oz3);
                    float sandBrush  = Mathf.PerlinNoise(dwX * 0.015f + ox3, dwZ * 0.015f + oz1);
                    float mudBrush   = Mathf.PerlinNoise(dwX * 0.020f + ox2, dwZ * 0.020f + oz1);
                    float detail     = Mathf.PerlinNoise(wx * 0.055f + ox3, wz * 0.055f + oz2);

                    // 1. Selective organic brushed bald/dry/sand/mud clearings on top of the exact default base
                    if (h < MountainImpassableThresholdMeters)
                    {
                        if (numLayers > LayerDry && dryBrush > 0.62f)
                        {
                            float dt = Smoothstep((dryBrush - 0.62f) / 0.22f);
                            w[LayerDry] += dt * (0.75f + detail * 0.35f);
                        }
                        if (numLayers > LayerSand && sandBrush > 0.70f)
                        {
                            float sd = Smoothstep((sandBrush - 0.70f) / 0.18f);
                            w[LayerSand] += sd * (0.85f + detail * 0.25f);
                        }
                        if (numLayers > LayerMud && mudBrush > 0.72f && dryBrush > 0.54f)
                        {
                            float mt = Smoothstep((mudBrush - 0.72f) / 0.16f);
                            w[LayerMud] += mt * 0.50f;
                        }
                    }

                    // 2. Basins / depressions (çukurlar): damp rich soil + darker grass
                    if (h < BaseElevationMeters - 0.65f)
                    {
                        float dep = Smoothstep(((BaseElevationMeters - 0.65f) - h) / 1.9f);
                        if (numLayers > LayerMud) w[LayerMud] += dep * (0.70f + detail * 0.25f);
                        w[LayerGrass] += dep * 0.65f;
                    }

                    // 3. Foothills & walkable hills: rocky grass + warm dry ridges
                    if (slope > 4.5f)
                    {
                        float st = Smoothstep((slope - 4.5f) / 11f);
                        if (numLayers > LayerRockyGrass) w[LayerRockyGrass] += st * 1.55f;
                        if (numLayers > LayerDry) w[LayerDry] += st * 0.45f;
                    }

                    // 4. Steep impassable mountain cliffs: weathered rock face
                    if (slope > 15.0f || h > 9.2f)
                    {
                        float rockT = Smoothstep(Mathf.Max((slope - 15.0f) / 15.0f, (h - 9.2f) / 6.5f));
                        if (numLayers > LayerRocky)
                        {
                            float damp = 1f - rockT * 0.85f;
                            for (int l = 0; l < numLayers; l++) w[l] *= damp;
                            w[LayerRocky] += rockT * 3.0f;
                            if (numLayers > LayerRockyGrass) w[LayerRockyGrass] += rockT * 0.55f;
                        }
                    }

                    // 5. Snow-capped alpine peaks (high ridges & summits > 15.5m)
                    if (numLayers > LayerSnow && h > 15.0f)
                    {
                        float snowLine = 15.2f + (detail - 0.5f) * 3.0f;
                        float snowHeightT = Smoothstep((h - snowLine) / 5.5f);
                        float slopeStick = Mathf.Clamp01(1f - (slope - 36f) / 30f);
                        float snowW = snowHeightT * (0.45f + 0.55f * slopeStick);
                        if (snowW > 0.02f) w[LayerSnow] += snowW * 3.6f;
                    }

                    // 6. Domain-warped organic resource footprints (no round circles under mines or forests!)
                    if (footprints != null)
                    {
                        float fpWarpX = (detail - 0.5f) * 7.5f;
                        float fpWarpZ = (meadowNoise - 0.5f) * 7.5f;
                        for (int f = 0; f < footprints.Count; f++)
                        {
                            float dx = (wx + fpWarpX) - footprints[f].Center.x;
                            float dz = (wz + fpWarpZ) - footprints[f].Center.y;
                            float r = footprints[f].Radius;
                            float dSqr = dx * dx + dz * dz;
                            if (dSqr < r * r)
                            {
                                float ft = Smoothstep(1f - Mathf.Sqrt(dSqr) / r);
                                if (footprints[f].IsMine)
                                {
                                    if (numLayers > LayerRocky) w[LayerRocky] += ft * 1.15f;
                                    if (numLayers > LayerDry) w[LayerDry] += ft * 0.65f;
                                }
                                else if (numLayers > LayerMud)
                                {
                                    w[LayerMud] += ft * 0.40f;
                                    w[LayerGrass] += ft * 0.50f;
                                }
                            }
                        }
                    }

                    float sum = 0f;
                    for (int l = 0; l < numLayers; l++) sum += w[l];
                    if (sum > 0.0001f)
                    {
                        float inv = 1f / sum;
                        for (int l = 0; l < numLayers; l++) alpha[az, ax, l] = w[l] * inv;
                    }
                }
            }

            td.SetAlphamaps(0, 0, alpha);
        }
    }
}
