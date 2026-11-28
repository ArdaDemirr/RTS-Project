using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

namespace Emberfront.Gameplay.Map
{
    /// <summary>
    /// AoE4 Mountain Pass-inspired procedural terrain sculptor & selective PBR overlay painter.
    /// - Preserves the terrain's existing handcrafted base splatmap; paints ONLY mountains (rock + snow),
    ///   hill slopes, basins, natural dry/bald patches, and mine/forest footprints on top.
    /// - Builds an impassable snow-capped mountain ridge dividing P1 and P2 with a strategic central Mountain Pass.
    /// - Adds walkable rolling hills (tepeler) and walkable depressions/basins (çukurlar) below base elevation.
    /// - Never draws a road revealing the enemy Town Center location.
    /// - Clones TerrainData in Play Mode so the project's Terrain asset on disk is never modified.
    /// </summary>
    public static class NaturalTerrainGenerator
    {
        // TerrainLayer indices on map_childroom Terrain:
        // 0: clover_grass, 1: grass, 2: dry, 3: mud_cracked, 4: rocky grass, 5: rocky_2, 6: sandy grass, 7: sand, 8: snow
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
            public float Radius;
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

        /// <summary>
        /// Phase 1: Sculpts AoE4 Mountain Pass ridge (impassable rocky/snowy canyon wall with central pass),
        /// walkable hills, walkable basins/depressions, and flat P1/P2 base plateaus, then rebuilds NavMesh.
        /// </summary>
        public static SculptResult SculptMountainPass(
            Terrain terrain, TerrainData td, int seed, Vector3 p1Spawn, Vector3 p2Spawn,
            float baseFlatRadius = 38f, float baseBlendWidth = 18f)
        {
            var result = new SculptResult
            {
                Hills = new List<FeatureSpec>(),
                Basins = new List<FeatureSpec>(),
                PassHalfWidth = 24f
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
            Vector2 axisAcross = toP2.normalized;                      // P1 -> P2 normal to the mountain wall
            Vector2 axisRidge = new Vector2(-axisAcross.y, axisAcross.x); // along the mountain range

            // Slight organic offset of the central pass along the ridge (±22m)
            float passOffsetAlong = Mathf.Lerp(-20f, 20f, (float)rng.NextDouble());
            result.PassCenter = mid + axisRidge * passOffsetAlong;
            result.PassCenter.x = Mathf.Clamp(result.PassCenter.x, 75f, sizeX - 75f);
            result.PassCenter.y = Mathf.Clamp(result.PassCenter.y, 75f, sizeZ - 75f);
            result.PassHalfWidth = Mathf.Lerp(22f, 27f, (float)rng.NextDouble());

            float ridgeHalfThickness = 21f; // steep canyon wall (~42m wide base, 18-26m tall -> >48 deg impassable slope)
            float ridgeCurveAmp = Mathf.Lerp(10f, 18f, (float)rng.NextDouble()) * (rng.NextDouble() < 0.5 ? 1f : -1f);

            // Place 4 walkable hills (tepeler) and 4 walkable basins/depressions (çukurlar) away from bases & the ridge
            PlaceFeatures(result.Hills, 4, 2.8f, 4.4f, 20f, 30f, sizeX, sizeZ, p1, p2, mid, axisAcross, baseFlatRadius, ridgeHalfThickness, rng);
            PlaceFeatures(result.Basins, 4, -2.6f, -1.6f, 18f, 28f, sizeX, sizeZ, p1, p2, mid, axisAcross, baseFlatRadius, ridgeHalfThickness, rng);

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

                    // 1. Subtle natural ground undulation around BaseElevationMeters (so basins can go below it)
                    float nLow = Mathf.PerlinNoise(wx * 0.011f + offX1, wz * 0.011f + offZ1);
                    float nDetail = Mathf.PerlinNoise(wx * 0.032f + offX2, wz * 0.032f + offZ2);
                    float hMeters = BaseElevationMeters + (nLow - 0.5f) * 1.1f + (nDetail - 0.5f) * 0.25f;

                    // 2. Walkable hills (flat-topped gentle ramps, <= 14 deg)
                    for (int k = 0; k < result.Hills.Count; k++)
                    {
                        float d = Vector2.Distance(pos, result.Hills[k].Center);
                        if (d < result.Hills[k].Radius)
                        {
                            float t = Mathf.InverseLerp(result.Hills[k].Radius, result.Hills[k].Radius * 0.38f, d);
                            float smooth = t * t * (3f - 2f * t);
                            hMeters += result.Hills[k].DeltaMeters * smooth;
                        }
                    }

                    // 3. Walkable depressions / basins (çukurlar, dipping smoothly below base elevation)
                    for (int k = 0; k < result.Basins.Count; k++)
                    {
                        float d = Vector2.Distance(pos, result.Basins[k].Center);
                        if (d < result.Basins[k].Radius)
                        {
                            float t = Mathf.InverseLerp(result.Basins[k].Radius, result.Basins[k].Radius * 0.35f, d);
                            float smooth = t * t * (3f - 2f * t);
                            hMeters += result.Basins[k].DeltaMeters * smooth; // negative delta
                        }
                    }

                    // 4. AoE4 Mountain Pass dividing ridge (impassable steep rocky/snowy mountain range with central pass)
                    Vector2 relMid = pos - mid;
                    float along = Vector2.Dot(relMid, axisRidge);
                    float curve = Mathf.Sin(along * 0.018f) * ridgeCurveAmp
                                + (Mathf.PerlinNoise(along * 0.025f + offX1, offZ2) - 0.5f) * 14f;
                    float distFromRidge = Mathf.Abs(Vector2.Dot(relMid, axisAcross) - curve);

                    // Distance from the central pass opening along the ridge
                    float distFromPass = Vector2.Distance(pos, result.PassCenter);
                    float passCarve = 1f;
                    if (distFromPass < result.PassHalfWidth + 16f)
                    {
                        float pt = Mathf.Clamp01((distFromPass - result.PassHalfWidth) / 16f);
                        passCarve = pt * pt * (3f - 2f * pt);
                    }

                    if (distFromRidge < ridgeHalfThickness && passCarve > 0.001f)
                    {
                        // Steep profile so NavMesh marks the mountain walls impassable (> 45 deg)
                        float rt = 1f - (distFromRidge / ridgeHalfThickness);
                        float mountainProfile = Mathf.Pow(rt, 0.72f);
                        float peakNoise = Mathf.PerlinNoise(wx * 0.038f + offX2, wz * 0.038f + offZ1);
                        float cragNoise = Mathf.PerlinNoise(wx * 0.09f + offX1, wz * 0.09f + offZ2);
                        float ridgeHeight = (15.5f + peakNoise * 9.5f + cragNoise * 2.5f) * mountainProfile * passCarve;
                        hMeters += ridgeHeight;
                    }

                    // 5. Smoothly flatten the central pass floor so armies flow cleanly through the choke
                    if (distFromPass < result.PassHalfWidth)
                    {
                        float pt = Mathf.Clamp01(distFromPass / result.PassHalfWidth);
                        float flatW = 1f - pt * pt * (3f - 2f * pt);
                        hMeters = Mathf.Lerp(hMeters, BaseElevationMeters, flatW * 0.85f);
                    }

                    // 6. Flatten P1 and P2 base plateaus cleanly for building placement
                    float dBase = Mathf.Min(Vector2.Distance(pos, p1), Vector2.Distance(pos, p2));
                    if (dBase < baseFlatRadius + baseBlendWidth)
                    {
                        float bt = Mathf.Clamp01((dBase - baseFlatRadius) / baseBlendWidth);
                        float smooth = bt * bt * (3f - 2f * bt);
                        hMeters = Mathf.Lerp(BaseElevationMeters, hMeters, smooth);
                    }

                    heights[iz, ix] = Mathf.Clamp01(hMeters / sizeY);
                }
            }

            td.SetHeights(0, 0, heights);

            // Rebuild NavMeshSurface: steep mountains (> 45 deg) become unwalkable walls; pass, hills & basins stay walkable
            var navSurface = terrain.GetComponent<NavMeshSurface>();
            if (navSurface == null) navSurface = Object.FindAnyObjectByType<NavMeshSurface>();
            if (navSurface != null)
            {
                navSurface.BuildNavMesh();
            }

            return result;
        }

        private static void PlaceFeatures(
            List<FeatureSpec> target, int count, float minDelta, float maxDelta, float minRad, float maxRad,
            float sizeX, float sizeZ, Vector2 p1, Vector2 p2, Vector2 mid, Vector2 axisAcross,
            float baseFlatRadius, float ridgeHalfThickness, System.Random rng)
        {
            for (int attempt = 0; attempt < 90 && target.Count < count; attempt++)
            {
                float x = Mathf.Lerp(40f, sizeX - 40f, (float)rng.NextDouble());
                float z = Mathf.Lerp(40f, sizeZ - 40f, (float)rng.NextDouble());
                Vector2 c = new Vector2(x, z);

                if (Vector2.Distance(c, p1) < baseFlatRadius + 28f) continue;
                if (Vector2.Distance(c, p2) < baseFlatRadius + 28f) continue;

                // Stay clear of the impassable dividing mountain ridge
                float distRidge = Mathf.Abs(Vector2.Dot(c - mid, axisAcross));
                if (distRidge < ridgeHalfThickness + 28f) continue;

                bool overlaps = false;
                for (int i = 0; i < target.Count; i++)
                {
                    if (Vector2.Distance(c, target[i].Center) < target[i].Radius + 26f)
                    {
                        overlaps = true;
                        break;
                    }
                }
                if (overlaps) continue;

                target.Add(new FeatureSpec
                {
                    Center = c,
                    Radius = Mathf.Lerp(minRad, maxRad, (float)rng.NextDouble()),
                    DeltaMeters = Mathf.Lerp(minDelta, maxDelta, (float)rng.NextDouble())
                });
            }
        }

        /// <summary>
        /// Phase 2: PRESERVES the existing Terrain splatmap (never wipes Arda's base grass blend!) and selectively
        /// blends rocky cliffs + snow-capped mountain peaks, hill slopes, basin floors, natural bald/dry clearings,
        /// and mine/forest footprints on top. Never draws a road revealing the enemy base.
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

            // Start from the EXISTING handcrafted Terrain splatmap!
            float[,,] alpha = td.GetAlphamaps(0, 0, aRes, aRes);

            var rng = new System.Random(seed ^ 0x3B81C5);
            float ox1 = (float)(rng.NextDouble() * 400.0 + 17.0);
            float oz1 = (float)(rng.NextDouble() * 400.0 + 41.0);
            float ox2 = (float)(rng.NextDouble() * 400.0 + 89.0);
            float oz2 = (float)(rng.NextDouble() * 400.0 + 137.0);

            float[] w = new float[numLayers];

            for (int az = 0; az < aRes; az++)
            {
                float nz = az / (float)(aRes - 1);
                float wz = nz * sizeZ;

                for (int ax = 0; ax < aRes; ax++)
                {
                    float nx = ax / (float)(aRes - 1);
                    float wx = nx * sizeX;

                    for (int l = 0; l < numLayers; l++) w[l] = alpha[az, ax, l];

                    float slope = td.GetSteepness(nx, nz);
                    float h = td.GetInterpolatedHeight(nx, nz);
                    float baldNoise = Mathf.PerlinNoise(wx * 0.016f + ox1, wz * 0.016f + oz1);
                    float detail = Mathf.PerlinNoise(wx * 0.052f + ox2, wz * 0.052f + oz2);

                    bool modified = false;

                    // 1. Natural bald/dry steppe patches ("kelli alanlar") — organic scattered dry/sandy clearings
                    if (baldNoise > 0.65f && h < MountainImpassableThresholdMeters)
                    {
                        float bt = Mathf.Clamp01((baldNoise - 0.65f) / 0.22f);
                        float strength = bt * bt * (0.65f + detail * 0.35f);
                        if (numLayers > LayerDry) { w[LayerDry] += strength * 0.85f; modified = true; }
                        if (numLayers > LayerSandyGrass && baldNoise > 0.72f)
                            w[LayerSandyGrass] += (baldNoise - 0.72f) * 3.2f;
                        if (numLayers > LayerSand && baldNoise > 0.79f)
                            w[LayerSand] += (baldNoise - 0.79f) * 3.5f;
                    }

                    // 2. Walkable basins / depressions (çukurlar below BaseElevationMeters - 0.7m): darker damp soil & grass
                    if (h < BaseElevationMeters - 0.7f)
                    {
                        float dep = Mathf.Clamp01(((BaseElevationMeters - 0.7f) - h) / 2.0f);
                        if (numLayers > LayerMud) { w[LayerMud] += dep * 0.65f; modified = true; }
                        if (numLayers > LayerGrass) { w[LayerGrass] += dep * 0.55f; modified = true; }
                    }

                    // 3. Walkable hills & moderate slopes (5..18 deg): rocky grass + dry earth
                    if (slope > 5.0f)
                    {
                        float st = Mathf.Clamp01((slope - 5.0f) / 10.0f);
                        if (numLayers > LayerRockyGrass) { w[LayerRockyGrass] += st * 1.4f; modified = true; }
                    }

                    // 4. Steep impassable mountains (> 16 deg or height > 9.5m): strong rock cliff + snow on peaks!
                    if (slope > 16.0f || h > 9.5f)
                    {
                        float rockT = Mathf.Clamp01(Mathf.Max((slope - 16.0f) / 14.0f, (h - 9.5f) / 6.0f));
                        if (numLayers > LayerRocky)
                        {
                            // Fade out base grass heavily on sheer rock cliffs
                            float damp = 1f - rockT * 0.85f;
                            for (int l = 0; l < numLayers; l++) w[l] *= damp;
                            w[LayerRocky] += rockT * 2.8f;
                            if (numLayers > LayerRockyGrass) w[LayerRockyGrass] += rockT * 0.6f;
                            modified = true;
                        }
                    }

                    // 5. Snow-capped high mountain peaks (height > 15.5m, modulated by noise & flatter ridges)
                    if (numLayers > LayerSnow && h > 15.0f)
                    {
                        float snowHeightT = Mathf.Clamp01((h - (15.0f + (detail - 0.5f) * 2.5f)) / 5.5f);
                        float slopeAllowance = Mathf.Clamp01(1f - (slope - 38f) / 28f); // snow sticks to peaks & ledges
                        float snowW = snowHeightT * (0.45f + 0.55f * slopeAllowance);
                        if (snowW > 0.02f)
                        {
                            w[LayerSnow] += snowW * 3.2f;
                            modified = true;
                        }
                    }

                    // 6. Resource footprints (quarry rock under mines, subtle woodland soil under forests)
                    if (footprints != null)
                    {
                        for (int f = 0; f < footprints.Count; f++)
                        {
                            float dx = wx - footprints[f].Center.x;
                            float dz = wz - footprints[f].Center.y;
                            float r = footprints[f].Radius;
                            float dSqr = dx * dx + dz * dz;
                            if (dSqr < r * r)
                            {
                                float ft = 1f - Mathf.Sqrt(dSqr) / r;
                                ft = ft * ft;
                                if (footprints[f].IsMine)
                                {
                                    if (numLayers > LayerRocky) w[LayerRocky] += ft * 1.1f;
                                    if (numLayers > LayerDry) w[LayerDry] += ft * 0.55f;
                                    modified = true;
                                }
                                else if (numLayers > LayerMud)
                                {
                                    w[LayerMud] += ft * 0.35f;
                                    w[LayerGrass] += ft * 0.40f;
                                    modified = true;
                                }
                            }
                        }
                    }

                    if (!modified) continue;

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
