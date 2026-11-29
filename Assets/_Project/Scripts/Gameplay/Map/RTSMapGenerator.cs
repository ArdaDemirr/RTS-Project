using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Emberfront.Gameplay.Map
{
    public enum MapSpawnLayout
    {
        RandomMode,         // Randomly picks between Diagonal, Cardinal, or FlankWar
        DiagonalOpposite,   // Top-Left vs Bottom-Right (or Top-Right vs Bottom-Left)
        CardinalOpposite,   // West vs East (Left vs Right) or North vs South (Top vs Bottom)
        FlankWar            // Same-side neighbors: Top vs Bottom on same side, leaving opposite open
    }

    /// <summary>
    /// Parametric Procedural Map Spawner for Emberfront RTS.
    /// Handles quadrant/halves spawn point calculation, Town Center & starting workers,
    /// symmetrical base resources (2 Gold, 1 Stone, Wildlife Herd, Starting Forest),
    /// and parametric neutral world resources distributed across the 384x384 map.
    /// </summary>
    [SelectionBase]
    [DisallowMultipleComponent]
    public class RTSMapGenerator : MonoBehaviour
    {
        [Header("Seed & Execution")]
        [Tooltip("0 = Randomized seed every run, or specify integer for reproducible map generation.")]
        [SerializeField] private int seed = 0;
        [SerializeField] private bool generateOnStart = false;
        [Tooltip("Sculpt AoE4 Mountain Pass ridge (impassable rock/snow mountains with central pass), walkable hills, basins, and overlay textures without wiping base terrain")]
        [SerializeField] private bool generateMountainPass = true;
        [SerializeField] private Terrain targetTerrain;

        [Header("Spawn Layout Strategy")]
        [SerializeField] private MapSpawnLayout layoutMode = MapSpawnLayout.RandomMode;
        [Tooltip("Distance from map border where player bases cannot spawn")]
        [SerializeField] private float mapMargin = 40f;
        [Tooltip("Radius around each Town Center reserved exclusively for base and starting resources")]
        [SerializeField] private float spawnProtectionRadius = 45f;
        [SerializeField] private float minSpawnDistance = 80f;

        [Header("Base Setup (P1 & P2)")]
        [SerializeField] private GameObject townCenterPrefab;
        [SerializeField] private GameObject workerPrefab;
        [SerializeField] private GameObject scoutPrefab;
        [SerializeField] private int startingWorkerCount = 4;
        [SerializeField] private bool spawnStartingScout = true;
        [SerializeField] private float workerSpawnRadius = 6f;

        [Header("Starting Local Resources (Per Base)")]
        [SerializeField] private int localGoldMinesCount = 1;
        [SerializeField] private int goldRocksPerLocalMine = 3;
        [SerializeField] private float localGoldMinDist = 24f;
        [SerializeField] private float localGoldMaxDist = 30f;

        [SerializeField] private int localStoneMinesCount = 1;
        [SerializeField] private int stoneRocksPerLocalMine = 3;
        [SerializeField] private float localStoneMinDist = 26f;
        [SerializeField] private float localStoneMaxDist = 32f;

        [SerializeField] private int localWildlifeHerdsCount = 1;
        [SerializeField] private int animalsPerLocalHerd = 6;
        [SerializeField] private float localWildlifeMinDist = 26f;
        [SerializeField] private float localWildlifeMaxDist = 33f;

        [SerializeField] private int localStartingForestCount = 3;
        [SerializeField] private int treesPerStartingForest = 52;
        [SerializeField] private float localForestMinDist = 25f;
        [SerializeField] private float localForestMaxDist = 36f;

        [Header("Starting Straggler Trees (AoE2/AoE3 TC Surround)")]
        [SerializeField] private int stragglerTreesPerBase = 5;
        [SerializeField] private float stragglerMinDist = 11f;
        [SerializeField] private float stragglerMaxDist = 17f;

        [Header("Neutral World Resources (Outside Protection Radii)")]
        [SerializeField] private int worldGoldMinesCount = 7;
        [SerializeField] private int goldRocksPerWorldMine = 3;

        [SerializeField] private int worldStoneMinesCount = 5;
        [SerializeField] private int stoneRocksPerWorldMine = 3;

        [SerializeField] private int worldWildlifeHerdsCount = 7;
        [SerializeField] private int animalsPerWorldHerd = 5;

        [SerializeField] private int worldForestsCount = 22;
        [SerializeField] private int treesPerWorldForest = 85;

        [SerializeField] private float minDistanceBetweenMines = 28f;

        [Header("Tree Scaling & Spacing")]
        [SerializeField] private float treeScaleMin = 0.56f;
        [SerializeField] private float treeScaleMax = 0.76f;
        [SerializeField] private float treeMinDistance = 1.15f;
        [SerializeField] private float worldForestRadius = 19.5f;
        [SerializeField] private float startingForestRadius = 12.5f;
        [SerializeField] private bool filterGreenForestTreesOnly = true;

        [Header("Prefab Collections")]
        [SerializeField] private List<GameObject> goldPrefabs = new List<GameObject>();
        [SerializeField] private List<GameObject> stonePrefabs = new List<GameObject>();
        [SerializeField] private List<GameObject> treePrefabs = new List<GameObject>();
        [SerializeField] private List<GameObject> animalPrefabs = new List<GameObject>();

        // Generated State
        [HideInInspector] public Vector3 p1SpawnPoint;
        [HideInInspector] public Vector3 p2SpawnPoint;
        public int LastGeneratedSeed { get; private set; }

        /// <summary>
        /// Optional one-shot seed override set by MatchLaunch before loading the match scene
        /// (0 = fresh random seed for SinglePlayer; room-derived hash for Multiplayer Host & Client).
        /// </summary>
        public static int NextMatchSeedOverride;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            NextMatchSeedOverride = 0;
        }

        /// <summary>Deterministic positive map seed derived from a multiplayer room name (case-insensitive).</summary>
        public static int ComputeRoomSeed(string room)
        {
            string key = string.IsNullOrWhiteSpace(room) ? "ODA" : room.Trim().ToUpperInvariant();
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < key.Length; i++)
                {
                    hash ^= key[i];
                    hash *= 16777619u;
                }
                return (int)(hash % 9000000u) + 100000;
            }
        }

        private struct OccupiedZone
        {
            public Vector3 center;
            public float radius;

            public OccupiedZone(Vector3 c, float r)
            {
                center = c;
                radius = r;
            }
        }

        private List<OccupiedZone> _occupiedZones = new List<OccupiedZone>();
        private readonly List<NaturalTerrainGenerator.FootprintSpec> _terrainFootprints = new List<NaturalTerrainGenerator.FootprintSpec>();
        private TerrainData _runtimeTerrainData;

        private void Awake()
        {
            if (generateOnStart && Application.isPlaying)
            {
                GenerateMap();
            }
        }

        private void OnDestroy()
        {
            if (_runtimeTerrainData != null)
            {
                Destroy(_runtimeTerrainData);
                _runtimeTerrainData = null;
            }
        }

        public void ValidateAndLoadPrefabs()
        {
            if (targetTerrain == null)
            {
                targetTerrain = Terrain.activeTerrain;
            }

#if UNITY_EDITOR
            if (townCenterPrefab == null)
            {
                townCenterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/home tower.prefab");
            }

            if (workerPrefab == null)
            {
                workerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Worker.prefab");
            }

            if (scoutPrefab == null)
            {
                scoutPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_HorseSpearman.prefab");
            }

            if (goldPrefabs == null || goldPrefabs.Count == 0)
            {
                goldPrefabs = LoadPrefabsFromFolder("Assets/_Project/Prefabs/Final Prefabs/Nature/gold");
            }

            if (stonePrefabs == null || stonePrefabs.Count == 0)
            {
                stonePrefabs = LoadPrefabsFromFolder("Assets/_Project/Prefabs/Final Prefabs/Nature/stone");
            }

            if (treePrefabs == null || treePrefabs.Count == 0)
            {
                treePrefabs = LoadPrefabsFromFolder("Assets/_Project/Prefabs/Final Prefabs/Nature/trees");
            }
            if (filterGreenForestTreesOnly && treePrefabs != null)
            {
                treePrefabs.RemoveAll(p => p == null || p.name.Contains("Palm") || p.name.Contains("Dead") || p.name.Contains("Bare"));
            }

            // Wildlife: strictly filter for huntable meat-yielding animals (Cows, Bulls, Deer, Stags, Alpacas)
            if (animalPrefabs == null || animalPrefabs.Count == 0)
            {
                var allAnimals = LoadPrefabsFromFolder("Assets/_Project/Prefabs/Units/Animals");
                animalPrefabs = FilterHuntableAnimals(allAnimals);
            }
            else
            {
                animalPrefabs = FilterHuntableAnimals(animalPrefabs);
            }
#endif
        }

        private List<GameObject> FilterHuntableAnimals(List<GameObject> list)
        {
            var result = new List<GameObject>();
            if (list == null) return result;
            foreach (var prefab in list)
            {
                if (prefab == null) continue;
                var ai = prefab.GetComponent<AnimalAI>();
                if (ai != null && ai.IsHuntable && ai.MeatAmount > 0)
                {
                    result.Add(prefab);
                }
            }
            return result;
        }

#if UNITY_EDITOR
        private List<GameObject> LoadPrefabsFromFolder(string folderPath)
        {
            var list = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(folderPath)) return list;

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folderPath });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) list.Add(prefab);
            }
            return list;
        }
#endif

        public void ClearGenerated()
        {
            string[] containerNames = { "--- MAP_BASES ---", "--- LOCAL_RESOURCES ---", "--- WORLD_RESOURCES ---" };
            foreach (var name in containerNames)
            {
                GameObject obj = GameObject.Find(name);
                while (obj != null)
                {
#if UNITY_EDITOR
                    if (!Application.isPlaying)
                        Undo.DestroyObjectImmediate(obj);
                    else
                        DestroyImmediate(obj);
#else
                    DestroyImmediate(obj);
#endif
                    obj = GameObject.Find(name);
                }
            }
            _occupiedZones.Clear();
        }

        public void GenerateMap()
        {
            ValidateAndLoadPrefabs();

            if (targetTerrain == null)
            {
                Debug.LogError("[RTSMapGenerator] No active Terrain found to generate on!");
                return;
            }

            ClearGenerated();

            int activeSeed;
            if (NextMatchSeedOverride > 0)
            {
                activeSeed = NextMatchSeedOverride;
                NextMatchSeedOverride = 0;
            }
            else if (seed != 0)
            {
                activeSeed = seed;
            }
            else
            {
                activeSeed = (Guid.NewGuid().GetHashCode() & 0x7FFFFFFF) % 9000000 + 100000;
            }
            LastGeneratedSeed = activeSeed;
            UnityEngine.Random.InitState(activeSeed);
            Debug.Log($"[RTSMapGenerator] Generating map with Seed: {activeSeed}, Layout: {layoutMode}");

            _occupiedZones.Clear();
            _terrainFootprints.Clear();

            // 1. Calculate Player Spawn Points
            CalculateSpawnPoints(out p1SpawnPoint, out p2SpawnPoint);
            _occupiedZones.Add(new OccupiedZone(p1SpawnPoint, spawnProtectionRadius));
            _occupiedZones.Add(new OccupiedZone(p2SpawnPoint, spawnProtectionRadius));

            // 1b. Sculpt AoE4 Mountain Pass ridge + walkable hills + basins (clones TerrainData at runtime, preserves base terrain layers)
            TerrainData activeTd = null;
            if (generateMountainPass)
            {
                activeTd = NaturalTerrainGenerator.EnsureWritableTerrainData(targetTerrain, ref _runtimeTerrainData);
                NaturalTerrainGenerator.SculptMountainPass(targetTerrain, activeTd, activeSeed, p1SpawnPoint, p2SpawnPoint);
                p1SpawnPoint.y = targetTerrain.SampleHeight(p1SpawnPoint) + targetTerrain.transform.position.y;
                p2SpawnPoint.y = targetTerrain.SampleHeight(p2SpawnPoint) + targetTerrain.transform.position.y;
                if (VisibilityService.Instance != null)
                {
                    VisibilityService.Instance.RebuildOverlayForTerrain();
                }
            }

            // 2. Create Containers
            GameObject basesRoot = CreateContainer("--- MAP_BASES ---");
            GameObject localResRoot = CreateContainer("--- LOCAL_RESOURCES ---");
            GameObject worldResRoot = CreateContainer("--- WORLD_RESOURCES ---");

            // 3. Spawn Bases (P1 & P2)
            SpawnPlayerBase(p1SpawnPoint, PlayerSlot.P1, "Player1_Base", basesRoot.transform);
            SpawnPlayerBase(p2SpawnPoint, PlayerSlot.P2, "Player2_Base", basesRoot.transform);

            // 4. Spawn Local Resources around each Base
            SpawnStartingResources(p1SpawnPoint, "P1_StartingResources", localResRoot.transform);
            SpawnStartingResources(p2SpawnPoint, "P2_StartingResources", localResRoot.transform);

            // 5. Spawn Global World Resources
            SpawnWorldResources(worldResRoot.transform);

            // 6. Paint selective overlay textures (rock/snow mountains, hill slopes, basins, bald patches, mine/forest ground)
            // while preserving the terrain's existing base grass splatmap
            if (generateMountainPass && activeTd != null)
            {
                NaturalTerrainGenerator.PaintOverlayTextures(activeTd, activeSeed, _terrainFootprints);
            }

            Debug.Log("[RTSMapGenerator] Map Generation Completed Successfully!");
        }

        private GameObject CreateContainer(string name)
        {
            GameObject container = new GameObject(name);
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(container, $"Create {name}");
#endif
            return container;
        }

        #region Spawn Point Calculation
        /// <summary>
        /// Computes P1 and P2 TC spawn zones across all 6 balanced 2-player layouts:
        /// 0: Diagonal TL <-> BR, 1: Diagonal BL <-> TR,
        /// 2: Same-Side Left (pulled inward toward center X), 3: Same-Side Right (pulled inward),
        /// 4: Same-Side Bottom (pulled inward toward center Z), 5: Same-Side Top (pulled inward).
        /// </summary>
        public static void ComputeSpawnZones(
            float mapSizeX, float mapSizeZ, float margin, MapSpawnLayout mode,
            int variantRoll, bool swapPlayers, out Rect zoneP1, out Rect zoneP2)
        {
            // Exact 40% (outer corner) / 60% (center line) quadrant placement with small organic jitter (±3.5% of map):
            // Quadrant spans 0..50% (or 50%..100%), so 40% from outer border = 0.40 * 0.50 = 20% (and 80% on opposite side).
            float jitterX = mapSizeX * 0.035f;
            float jitterZ = mapSizeZ * 0.035f;

            float diagLowX  = Mathf.Max(margin, mapSizeX * 0.20f - jitterX);
            float diagHighX = Mathf.Min(mapSizeX - margin, mapSizeX * 0.80f + jitterX) - (jitterX * 2f);
            float diagLowZ  = Mathf.Max(margin, mapSizeZ * 0.20f - jitterZ);
            float diagHighZ = Mathf.Min(mapSizeZ - margin, mapSizeZ * 0.80f + jitterZ) - (jitterZ * 2f);

            Rect qTopLeft     = new Rect(diagLowX,  diagHighZ, jitterX * 2f, jitterZ * 2f);
            Rect qTopRight    = new Rect(diagHighX, diagHighZ, jitterX * 2f, jitterZ * 2f);
            Rect qBottomLeft  = new Rect(diagLowX,  diagLowZ,  jitterX * 2f, jitterZ * 2f);
            Rect qBottomRight = new Rect(diagHighX, diagLowZ,  jitterX * 2f, jitterZ * 2f);

            // Same-side neighbor boxes:
            // - Split axis (facing the other TC): 40% from outer border / 60% toward the other TC (20% ± 3% vs 80% ± 3%)
            // - Shared axis: quadrant midpoint shifted slightly inward (26% ± 3% vs 74% ± 3%) so the opposite half stays balanced
            float sJitterX = mapSizeX * 0.03f;
            float sJitterZ = mapSizeZ * 0.03f;

            float leftInMinX  = mapSizeX * 0.26f - sJitterX, leftInW  = sJitterX * 2f; // 23%..29% X
            float rightInMinX = mapSizeX * 0.74f - sJitterX, rightInW = sJitterX * 2f; // 71%..77% X
            float botInMinZ   = mapSizeZ * 0.26f - sJitterZ, botInH   = sJitterZ * 2f; // 23%..29% Z
            float topInMinZ   = mapSizeZ * 0.74f - sJitterZ, topInH   = sJitterZ * 2f; // 71%..77% Z

            float cornerLowX  = Mathf.Max(margin, mapSizeX * 0.20f - sJitterX), cornerSpanX = sJitterX * 2f; // 17%..23% X
            float cornerHighX = Mathf.Min(mapSizeX - margin, mapSizeX * 0.80f + sJitterX) - cornerSpanX;     // 77%..83% X
            float cornerLowZ  = Mathf.Max(margin, mapSizeZ * 0.20f - sJitterZ), cornerSpanZ = sJitterZ * 2f; // 17%..23% Z
            float cornerHighZ = Mathf.Min(mapSizeZ - margin, mapSizeZ * 0.80f + sJitterZ) - cornerSpanZ;     // 77%..83% Z

            int resolvedVariant;
            switch (mode)
            {
                case MapSpawnLayout.DiagonalOpposite:
                    resolvedVariant = Mathf.Abs(variantRoll) % 2; // 0 or 1
                    break;
                case MapSpawnLayout.FlankWar:
                case MapSpawnLayout.CardinalOpposite:
                    resolvedVariant = 2 + (Mathf.Abs(variantRoll) % 4); // 2, 3, 4, or 5
                    break;
                default: // RandomMode: uniform across all 6 layouts
                    resolvedVariant = Mathf.Abs(variantRoll) % 6;
                    break;
            }

            switch (resolvedVariant)
            {
                case 0: // Diagonal Top-Left <-> Bottom-Right
                    zoneP1 = qTopLeft;
                    zoneP2 = qBottomRight;
                    break;
                case 1: // Diagonal Bottom-Left <-> Top-Right
                    zoneP1 = qBottomLeft;
                    zoneP2 = qTopRight;
                    break;
                case 2: // Same-Side Left (TL & BL, pulled toward center X)
                    zoneP1 = new Rect(leftInMinX, cornerHighZ, leftInW, cornerSpanZ);
                    zoneP2 = new Rect(leftInMinX, cornerLowZ, leftInW, cornerSpanZ);
                    break;
                case 3: // Same-Side Right (TR & BR, pulled toward center X)
                    zoneP1 = new Rect(rightInMinX, cornerHighZ, rightInW, cornerSpanZ);
                    zoneP2 = new Rect(rightInMinX, cornerLowZ, rightInW, cornerSpanZ);
                    break;
                case 4: // Same-Side Bottom (BL & BR, pulled toward center Z)
                    zoneP1 = new Rect(cornerLowX, botInMinZ, cornerSpanX, botInH);
                    zoneP2 = new Rect(cornerHighX, botInMinZ, cornerSpanX, botInH);
                    break;
                default: // 5: Same-Side Top (TL & TR, pulled toward center Z)
                    zoneP1 = new Rect(cornerLowX, topInMinZ, cornerSpanX, topInH);
                    zoneP2 = new Rect(cornerHighX, topInMinZ, cornerSpanX, topInH);
                    break;
            }

            if (swapPlayers)
            {
                (zoneP1, zoneP2) = (zoneP2, zoneP1);
            }
        }

        private void CalculateSpawnPoints(out Vector3 p1, out Vector3 p2)
        {
            float mapSizeX = targetTerrain.terrainData.size.x;
            float mapSizeZ = targetTerrain.terrainData.size.z;

            int variantRoll = UnityEngine.Random.Range(0, 6);
            bool swapPlayers = UnityEngine.Random.value < 0.5f;
            ComputeSpawnZones(mapSizeX, mapSizeZ, mapMargin, layoutMode, variantRoll, swapPlayers, out Rect zoneP1, out Rect zoneP2);

            p1 = SampleValidPointInZone(zoneP1);
            p2 = SampleValidPointInZone(zoneP2);

            // Guarantee separation distance
            int retries = 0;
            while (Vector3.Distance(new Vector3(p1.x, 0, p1.z), new Vector3(p2.x, 0, p2.z)) < minSpawnDistance && retries < 20)
            {
                p2 = SampleValidPointInZone(zoneP2);
                retries++;
            }
        }

        private Vector3 SampleValidPointInZone(Rect zone)
        {
            Vector3 point = Vector3.zero;
            for (int i = 0; i < 30; i++)
            {
                float rx = UnityEngine.Random.Range(zone.xMin, zone.xMax);
                float rz = UnityEngine.Random.Range(zone.yMin, zone.yMax);
                float y = targetTerrain.SampleHeight(new Vector3(rx, 0, rz)) + targetTerrain.transform.position.y;

                float normX = rx / targetTerrain.terrainData.size.x;
                float normZ = rz / targetTerrain.terrainData.size.z;
                float steepness = targetTerrain.terrainData.GetSteepness(normX, normZ);

                if (steepness < 22f)
                {
                    return new Vector3(rx, y, rz);
                }
                point = new Vector3(rx, y, rz);
            }
            return point;
        }
        #endregion

        #region Base Spawning
        private void SpawnPlayerBase(Vector3 center, PlayerSlot slot, string baseName, Transform parent)
        {
            GameObject baseRoot = new GameObject(baseName);
            baseRoot.transform.SetParent(parent);
            baseRoot.transform.position = center;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(baseRoot, $"Create {baseName}");
#endif

            // Town Center — match BuildingPlacementManager's isometric -45 deg front-right angle
            Vector3 mapCenter = targetTerrain.transform.position + new Vector3(targetTerrain.terrainData.size.x * 0.5f, 0, targetTerrain.terrainData.size.z * 0.5f);
            Vector3 lookDir = (mapCenter - center).normalized;
            lookDir.y = 0;
            if (lookDir == Vector3.zero) lookDir = Vector3.forward;
            Quaternion tcRot = Quaternion.Euler(0f, -45f, 0f);

            GameObject tcInstance = InstantiateEntity(townCenterPrefab, center, tcRot, baseRoot.transform);
            if (tcInstance != null)
            {
                var building = tcInstance.GetComponent<Building>();
                if (building != null)
                {
                    building.SetOwner(slot);
                    building.SetConstructionProgress(1f);
                }
            }

            // 5 Starting Workers
            if (workerPrefab != null)
            {
                GameObject workersGroup = new GameObject("Workers");
                workersGroup.transform.SetParent(baseRoot.transform);
#if UNITY_EDITOR
                if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(workersGroup, "Create Workers Group");
#endif

                float baseAngle = Mathf.Atan2(lookDir.x, lookDir.z) * Mathf.Rad2Deg;
                float angleStep = 30f;
                float startAngle = baseAngle - (startingWorkerCount - 1) * 0.5f * angleStep;

                for (int i = 0; i < startingWorkerCount; i++)
                {
                    float angle = (startAngle + i * angleStep) * Mathf.Deg2Rad;
                    Vector3 workerPos = center + new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * workerSpawnRadius;
                    workerPos.y = targetTerrain.SampleHeight(workerPos) + targetTerrain.transform.position.y;

                    Quaternion wRot = Quaternion.LookRotation(lookDir);
                    GameObject workerInstance = InstantiateEntity(workerPrefab, workerPos, wRot, workersGroup.transform);
                    if (workerInstance != null)
                    {
                        var unit = workerInstance.GetComponent<Unit>();
                        if (unit != null)
                        {
                            unit.SetOwner(slot);
                        }
                    }
                }
            }

            // 1 Starting Scout Cavalry (AoE2/AoE3 standard: Light Cavalry / Süvari for early map exploration)
            if (spawnStartingScout && scoutPrefab != null)
            {
                Vector3 scoutPos = center + lookDir * (workerSpawnRadius + 3.2f);
                scoutPos.y = targetTerrain.SampleHeight(scoutPos) + targetTerrain.transform.position.y;
                Quaternion sRot = Quaternion.LookRotation(lookDir);
                GameObject scoutInstance = InstantiateEntity(scoutPrefab, scoutPos, sRot, baseRoot.transform);
                if (scoutInstance != null)
                {
                    var scoutUnit = scoutInstance.GetComponent<Unit>();
                    if (scoutUnit != null)
                    {
                        scoutUnit.SetOwner(slot);
                    }
                }
            }
        }
        #endregion

        #region Starting Local Resources
        private void SpawnStartingResources(Vector3 baseCenter, string groupName, Transform parent)
        {
            GameObject root = new GameObject(groupName);
            root.transform.SetParent(parent);
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(root, $"Create {groupName}");
#endif

            // Distribute resource angles evenly around the base to prevent clustering in one spot
            List<float> angles = new List<float>();
            int totalSectors = localGoldMinesCount + localStoneMinesCount + localWildlifeHerdsCount + localStartingForestCount;
            float step = 360f / Mathf.Max(totalSectors, 1);
            float baseOffset = UnityEngine.Random.Range(0f, 360f);
            for (int i = 0; i < totalSectors; i++)
            {
                angles.Add((baseOffset + i * step + UnityEngine.Random.Range(-15f, 15f)) % 360f);
            }
            ShuffleList(angles);

            int angleIdx = 0;

            // 1. Two Local Gold Mines
            for (int i = 0; i < localGoldMinesCount; i++)
            {
                float a = angles[angleIdx++] * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(localGoldMinDist, localGoldMaxDist);
                Vector3 minePos = baseCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * dist;
                minePos.y = targetTerrain.SampleHeight(minePos) + targetTerrain.transform.position.y;

                SpawnRockCluster(minePos, goldPrefabs, goldRocksPerLocalMine, 2.6f, $"Local_Gold_{i + 1}", root.transform);
            }

            // 2. One Local Stone Mine
            for (int i = 0; i < localStoneMinesCount; i++)
            {
                float a = angles[angleIdx++] * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(localStoneMinDist, localStoneMaxDist);
                Vector3 minePos = baseCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * dist;
                minePos.y = targetTerrain.SampleHeight(minePos) + targetTerrain.transform.position.y;

                SpawnRockCluster(minePos, stonePrefabs, stoneRocksPerLocalMine, 2.6f, $"Local_Stone_{i + 1}", root.transform);
            }

            // 3. Local Wildlife Herd (Food)
            for (int i = 0; i < localWildlifeHerdsCount; i++)
            {
                float a = angles[angleIdx++] * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(localWildlifeMinDist, localWildlifeMaxDist);
                Vector3 herdPos = baseCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * dist;
                herdPos.y = targetTerrain.SampleHeight(herdPos) + targetTerrain.transform.position.y;

                SpawnAnimalHerd(herdPos, animalsPerLocalHerd, 4f, $"Local_Herd_{i + 1}", root.transform);
            }

            // 4. Starting Woodlines (AoE2 Arabia: 3 dense organic woodlines framing the base)
            for (int i = 0; i < localStartingForestCount; i++)
            {
                float a = angles[angleIdx++] * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(localForestMinDist, localForestMaxDist);
                Vector3 forestPos = baseCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * dist;
                forestPos.y = targetTerrain.SampleHeight(forestPos) + targetTerrain.transform.position.y;

                SpawnForestGrove(forestPos, treesPerStartingForest, startingForestRadius, $"Local_Forest_{i + 1}", root.transform, lobes: 2);
            }

            // 5. Straggler Trees (AoE2/AoE3: 4-6 single trees right near the Town Center for immediate wood)
            SpawnStragglerTrees(baseCenter, stragglerTreesPerBase, stragglerMinDist, stragglerMaxDist, "Local_Stragglers", root.transform);
        }

        private void SpawnStragglerTrees(Vector3 baseCenter, int count, float minDist, float maxDist, string groupName, Transform parent)
        {
            if (treePrefabs == null || treePrefabs.Count == 0 || count <= 0) return;

            GameObject stragglerRoot = new GameObject(groupName);
            stragglerRoot.transform.SetParent(parent);
            stragglerRoot.transform.position = baseCenter;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(stragglerRoot, $"Create {groupName}");
#endif

            float step = 360f / count;
            float offset = UnityEngine.Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                float ang = (offset + i * step + UnityEngine.Random.Range(-22f, 22f)) * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(minDist, maxDist);
                Vector3 pos = baseCenter + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * dist;
                pos.y = targetTerrain.SampleHeight(pos) + targetTerrain.transform.position.y;

                GameObject treePrefab = treePrefabs[UnityEngine.Random.Range(0, treePrefabs.Count)];
                Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                GameObject inst = InstantiateEntity(treePrefab, pos, rot, stragglerRoot.transform);
                if (inst != null)
                {
                    float scale = UnityEngine.Random.Range(treeScaleMin, treeScaleMax);
                    inst.transform.localScale = treePrefab.transform.localScale * scale;
                }
            }
        }
        #endregion

        #region Neutral World Resources
        private void SpawnWorldResources(Transform parent)
        {
            GameObject goldContainer = new GameObject("World_Gold_Mines");
            goldContainer.transform.SetParent(parent);

            GameObject stoneContainer = new GameObject("World_Stone_Mines");
            stoneContainer.transform.SetParent(parent);

            GameObject herdContainer = new GameObject("World_Wildlife");
            herdContainer.transform.SetParent(parent);

            GameObject forestContainer = new GameObject("World_Forests");
            forestContainer.transform.SetParent(parent);

#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(goldContainer, "Create World Gold");
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(stoneContainer, "Create World Stone");
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(herdContainer, "Create World Wildlife");
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(forestContainer, "Create World Forests");
#endif

            // 1. World Gold Mines
            for (int i = 0; i < worldGoldMinesCount; i++)
            {
                if (TryFindNeutralWorldPosition(minDistanceBetweenMines, out Vector3 pos))
                {
                    _occupiedZones.Add(new OccupiedZone(pos, minDistanceBetweenMines * 0.7f));
                    SpawnRockCluster(pos, goldPrefabs, goldRocksPerWorldMine, 3.2f, $"World_Gold_{i + 1}", goldContainer.transform);
                }
            }

            // 2. World Stone Mines
            for (int i = 0; i < worldStoneMinesCount; i++)
            {
                if (TryFindNeutralWorldPosition(minDistanceBetweenMines, out Vector3 pos))
                {
                    _occupiedZones.Add(new OccupiedZone(pos, minDistanceBetweenMines * 0.7f));
                    SpawnRockCluster(pos, stonePrefabs, stoneRocksPerWorldMine, 3.2f, $"World_Stone_{i + 1}", stoneContainer.transform);
                }
            }

            // 3. World Wildlife Herds
            for (int i = 0; i < worldWildlifeHerdsCount; i++)
            {
                if (TryFindNeutralWorldPosition(20f, out Vector3 pos))
                {
                    _occupiedZones.Add(new OccupiedZone(pos, 15f));
                    SpawnAnimalHerd(pos, animalsPerWorldHerd, 5f, $"Wild_Herd_{i + 1}", herdContainer.transform);
                }
            }

            // 4. World Forests (AoE2/AoE3 organic hex-lattice woodlines: edge-framing belts + mid-map strategic groves)
            float mapSizeX = targetTerrain.terrainData.size.x;
            float mapSizeZ = targetTerrain.terrainData.size.z;
            Vector3[] borderSeeds =
            {
                new Vector3(26f, 0f, mapSizeZ * 0.25f),
                new Vector3(26f, 0f, mapSizeZ * 0.75f),
                new Vector3(mapSizeX - 26f, 0f, mapSizeZ * 0.25f),
                new Vector3(mapSizeX - 26f, 0f, mapSizeZ * 0.75f),
                new Vector3(mapSizeX * 0.30f, 0f, mapSizeZ - 26f),
                new Vector3(mapSizeX * 0.70f, 0f, 26f),
            };
            int borderIdx = 0;
            for (int b = 0; b < borderSeeds.Length; b++)
            {
                Vector3 candidate = borderSeeds[b] + new Vector3(UnityEngine.Random.Range(-10f, 10f), 0f, UnityEngine.Random.Range(-14f, 14f));
                candidate.x = Mathf.Clamp(candidate.x, 20f, mapSizeX - 20f);
                candidate.z = Mathf.Clamp(candidate.z, 20f, mapSizeZ - 20f);
                bool blocked = false;
                for (int o = 0; o < _occupiedZones.Count; o++)
                {
                    if (Vector3.Distance(candidate, new Vector3(_occupiedZones[o].center.x, 0f, _occupiedZones[o].center.z)) < _occupiedZones[o].radius + 15f)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked)
                {
                    candidate.y = targetTerrain.SampleHeight(candidate) + targetTerrain.transform.position.y;
                    _occupiedZones.Add(new OccupiedZone(candidate, worldForestRadius * 0.80f));
                    SpawnForestGrove(candidate, treesPerWorldForest, worldForestRadius * 1.05f, $"Border_Forest_{++borderIdx}", forestContainer.transform, lobes: 3);
                }
            }

            int remainingForests = Mathf.Max(8, worldForestsCount - borderIdx);
            for (int i = 0; i < remainingForests; i++)
            {
                float clearance = worldForestRadius * 0.72f;
                if (TryFindNeutralWorldPosition(clearance, out Vector3 pos, edgeMarginOverride: 20f))
                {
                    _occupiedZones.Add(new OccupiedZone(pos, worldForestRadius * 0.78f));
                    int lobes = UnityEngine.Random.value < 0.65f ? 3 : 2;
                    SpawnForestGrove(pos, treesPerWorldForest, worldForestRadius, $"Forest_Grove_{i + 1}", forestContainer.transform, lobes);
                }
            }
        }

        private bool TryFindNeutralWorldPosition(float minClearance, out Vector3 result, float edgeMarginOverride = 25f)
        {
            result = Vector3.zero;
            float mapSizeX = targetTerrain.terrainData.size.x;
            float mapSizeZ = targetTerrain.terrainData.size.z;
            float edgeMargin = edgeMarginOverride;

            for (int attempt = 0; attempt < 55; attempt++)
            {
                float rx = UnityEngine.Random.Range(edgeMargin, mapSizeX - edgeMargin);
                float rz = UnityEngine.Random.Range(edgeMargin, mapSizeZ - edgeMargin);
                Vector3 candidate = new Vector3(rx, 0, rz);

                bool inForbiddenZone = false;
                foreach (var occ in _occupiedZones)
                {
                    float dist = Vector3.Distance(candidate, new Vector3(occ.center.x, 0, occ.center.z));
                    if (dist < (occ.radius + minClearance))
                    {
                        inForbiddenZone = true;
                        break;
                    }
                }

                if (!inForbiddenZone)
                {
                    float y = targetTerrain.SampleHeight(candidate) + targetTerrain.transform.position.y;
                    candidate.y = y;

                    float normX = rx / mapSizeX;
                    float normZ = rz / mapSizeZ;
                    float localH = targetTerrain.SampleHeight(candidate);
                    if (targetTerrain.terrainData.GetSteepness(normX, normZ) < 20f &&
                        localH < NaturalTerrainGenerator.MountainImpassableThresholdMeters)
                    {
                        result = candidate;
                        return true;
                    }
                }
            }

            return false;
        }
        #endregion

        #region Entity Cluster Builders
        private void SpawnRockCluster(Vector3 center, List<GameObject> pool, int rockCount, float clusterRadius, string clusterName, Transform parent)
        {
            if (pool == null || pool.Count == 0) return;
            _terrainFootprints.Add(new NaturalTerrainGenerator.FootprintSpec
            {
                Center = new Vector2(center.x, center.z),
                Radius = clusterRadius + 4.5f,
                IsMine = true
            });

            GameObject clusterRoot = new GameObject(clusterName);
            clusterRoot.transform.SetParent(parent);
            clusterRoot.transform.position = center;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(clusterRoot, $"Create {clusterName}");
#endif

            for (int i = 0; i < rockCount; i++)
            {
                Vector2 circle = i == 0 ? Vector2.zero : UnityEngine.Random.insideUnitCircle * clusterRadius;
                Vector3 rockPos = center + new Vector3(circle.x, 0, circle.y);
                rockPos.y = targetTerrain.SampleHeight(rockPos) + targetTerrain.transform.position.y;

                Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                GameObject prefab = pool[UnityEngine.Random.Range(0, pool.Count)];

                GameObject inst = InstantiateEntity(prefab, rockPos, rot, clusterRoot.transform);
                if (inst != null)
                {
                    float scale = UnityEngine.Random.Range(0.92f, 1.15f);
                    inst.transform.localScale = prefab.transform.localScale * scale;
                }
            }
        }

        private void SpawnAnimalHerd(Vector3 center, int count, float radius, string herdName, Transform parent)
        {
            var validAnimals = FilterHuntableAnimals(animalPrefabs);
            if (validAnimals.Count == 0)
            {
                Debug.LogWarning("[RTSMapGenerator] No huntable animal prefabs available to spawn herd!");
                return;
            }

            GameObject herdRoot = new GameObject(herdName);
            herdRoot.transform.SetParent(parent);
            herdRoot.transform.position = center;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(herdRoot, $"Create {herdName}");
#endif

            // Pick one species per herd so herds look natural (e.g. all deer, or all cattle)
            GameObject speciesPrefab = validAnimals[UnityEngine.Random.Range(0, validAnimals.Count)];

            for (int i = 0; i < count; i++)
            {
                Vector2 circle = UnityEngine.Random.insideUnitCircle * radius;
                Vector3 pos = center + new Vector3(circle.x, 0, circle.y);
                pos.y = targetTerrain.SampleHeight(pos) + targetTerrain.transform.position.y;

                Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                InstantiateEntity(speciesPrefab, pos, rot, herdRoot.transform);
            }
        }

        /// <summary>
        /// Spawns a solid, natural AoE2/AoE3-style woodline using a jittered hexagonal lattice carved by
        /// multi-lobe metaballs + Perlin noise:
        /// - Zero Swiss-cheese holes inside the forest interior
        /// - Organic winding coastlines & curved ridges (never geometric circles)
        /// - Natural canopy dome (taller/fuller interior trees, younger/shorter edge trees) + subtle organic lean
        /// - Biome species harmony (primary grove species + subtle accent mix)
        /// </summary>
        private void SpawnForestGrove(Vector3 center, int treeCount, float groveRadius, string groveName, Transform parent, int lobes = 2)
        {
            if (treePrefabs == null || treePrefabs.Count == 0) return;
            _terrainFootprints.Add(new NaturalTerrainGenerator.FootprintSpec
            {
                Center = new Vector2(center.x, center.z),
                Radius = groveRadius * 0.90f,
                IsMine = false
            });

            GameObject groveRoot = new GameObject(groveName);
            groveRoot.transform.SetParent(parent);
            groveRoot.transform.position = center;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(groveRoot, $"Create {groveName}");
#endif

            // 1. Build 2-3 overlapping organic lobes along a curved heading (natural woodline belt)
            int lobeCount = Mathf.Clamp(lobes, 1, 3);
            Vector3[] lobeCenters = new Vector3[lobeCount];
            float[] lobeRadii = new float[lobeCount];
            float heading = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            Vector3 axis = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading));
            Vector3 perp = new Vector3(-axis.z, 0f, axis.x);

            lobeCenters[0] = center;
            lobeRadii[0] = groveRadius * (lobeCount == 1 ? 0.85f : 0.62f);
            for (int l = 1; l < lobeCount; l++)
            {
                float sign = (l % 2 == 1) ? 1f : -1f;
                float along = sign * groveRadius * UnityEngine.Random.Range(0.45f, 0.72f);
                float bend = UnityEngine.Random.Range(-0.32f, 0.32f) * groveRadius;
                lobeCenters[l] = center + axis * along + perp * bend;
                lobeRadii[l] = groveRadius * UnityEngine.Random.Range(0.48f, 0.64f);
            }

            // Compute tight world AABB around all lobes
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int l = 0; l < lobeCount; l++)
            {
                float r = lobeRadii[l] * 1.18f;
                if (lobeCenters[l].x - r < minX) minX = lobeCenters[l].x - r;
                if (lobeCenters[l].x + r > maxX) maxX = lobeCenters[l].x + r;
                if (lobeCenters[l].z - r < minZ) minZ = lobeCenters[l].z - r;
                if (lobeCenters[l].z + r > maxZ) maxZ = lobeCenters[l].z + r;
            }

            float mapSizeX = targetTerrain.terrainData.size.x;
            float mapSizeZ = targetTerrain.terrainData.size.z;
            minX = Mathf.Max(6f, minX);
            maxX = Mathf.Min(mapSizeX - 6f, maxX);
            minZ = Mathf.Max(6f, minZ);
            maxZ = Mathf.Min(mapSizeZ - 6f, maxZ);

            // Pick 2 primary species for this grove so each forest has natural biome cohesion
            GameObject primaryA = treePrefabs[UnityEngine.Random.Range(0, treePrefabs.Count)];
            GameObject primaryB = treePrefabs[UnityEngine.Random.Range(0, treePrefabs.Count)];

            // 2. Hexagonal lattice with organic jitter & Perlin coastline carving (zero interior holes!)
            float spacing = Mathf.Clamp(treeMinDistance * 2.15f, 2.25f, 2.85f);
            float rowStep = spacing * 0.8660254f; // sqrt(3)/2
            float jitterMax = spacing * 0.24f;
            float noiseOffsetX = UnityEngine.Random.Range(0f, 1000f);
            float noiseOffsetZ = UnityEngine.Random.Range(0f, 1000f);
            const float noiseFreq = 0.085f;
            const float threshold = 0.44f;

            // Collect valid lattice cells with their interior depth field
            List<(Vector3 pos, float depth)> cells = new List<(Vector3, float)>(treeCount + 32);
            int row = 0;
            for (float z = minZ; z <= maxZ; z += rowStep, row++)
            {
                float xOffset = (row % 2 == 1) ? spacing * 0.5f : 0f;
                for (float x = minX + xOffset; x <= maxX; x += spacing)
                {
                    float jx = x + UnityEngine.Random.Range(-jitterMax, jitterMax);
                    float jz = z + UnityEngine.Random.Range(-jitterMax, jitterMax);
                    if (jx < 6f || jx > mapSizeX - 6f || jz < 6f || jz > mapSizeZ - 6f) continue;
                    if (targetTerrain.terrainData.GetSteepness(jx / mapSizeX, jz / mapSizeZ) > 24f) continue;
                    if (targetTerrain.SampleHeight(new Vector3(jx, 0f, jz)) >= NaturalTerrainGenerator.MountainImpassableThresholdMeters) continue;

                    // Smooth metaball union across all lobes
                    float field = 0f;
                    for (int l = 0; l < lobeCount; l++)
                    {
                        float dx = jx - lobeCenters[l].x;
                        float dz = jz - lobeCenters[l].z;
                        float dNorm = Mathf.Sqrt(dx * dx + dz * dz) / Mathf.Max(0.1f, lobeRadii[l]);
                        if (dNorm < 1.25f)
                        {
                            float contrib = Mathf.Clamp01(1f - dNorm * dNorm * 0.78f);
                            field = Mathf.Max(field, contrib) + Mathf.Min(field, contrib) * 0.35f;
                        }
                    }

                    // Perlin noise carves organic coastline bays & peninsulas without punching holes in the core
                    float n = Mathf.PerlinNoise(jx * noiseFreq + noiseOffsetX, jz * noiseFreq + noiseOffsetZ);
                    float warped = field + (n - 0.5f) * 0.34f;
                    if (warped < threshold) continue;

                    float y = targetTerrain.SampleHeight(new Vector3(jx, 0f, jz)) + targetTerrain.transform.position.y;
                    cells.Add((new Vector3(jx, y, jz), Mathf.Clamp01((warped - threshold) / (1f - threshold))));
                }
            }

            // Cap at treeCount while prioritizing solid interior core first so we never create holes
            if (cells.Count > treeCount)
            {
                cells.Sort((a, b) => b.depth.CompareTo(a.depth));
                cells.RemoveRange(treeCount, cells.Count - treeCount);
            }

            for (int i = 0; i < cells.Count; i++)
            {
                var (pos, depth) = cells[i];

                // 75% grove primary species, 25% random accent species
                float pick = UnityEngine.Random.value;
                GameObject treePrefab = pick < 0.45f ? primaryA : (pick < 0.78f ? primaryB : treePrefabs[UnityEngine.Random.Range(0, treePrefabs.Count)]);

                // Subtle organic lean (±3.5 deg) + full yaw variation
                Quaternion rot = Quaternion.Euler(
                    UnityEngine.Random.Range(-3.5f, 3.5f),
                    UnityEngine.Random.Range(0f, 360f),
                    UnityEngine.Random.Range(-3.5f, 3.5f));

                GameObject inst = InstantiateEntity(treePrefab, pos, rot, groveRoot.transform);
                if (inst != null)
                {
                    // Natural canopy dome: taller & fuller in the interior, slightly shorter along the outer edge
                    float domeFactor = Mathf.Lerp(0.84f, 1.16f, depth);
                    float scale = UnityEngine.Random.Range(treeScaleMin, treeScaleMax) * domeFactor;
                    inst.transform.localScale = treePrefab.transform.localScale * scale;
                }
            }
        }

        private GameObject InstantiateEntity(GameObject prefab, Vector3 pos, Quaternion rot, Transform parent)
        {
            if (prefab == null) return null;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                if (inst != null)
                {
                    inst.transform.position = pos;
                    inst.transform.rotation = rot;
                    if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(inst, $"Spawn {prefab.name}");
                }
                return inst;
            }
#endif
            return Instantiate(prefab, pos, rot, parent);
        }

        private void ShuffleList<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int rnd = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[rnd]) = (list[rnd], list[i]);
            }
        }
        #endregion

#if UNITY_EDITOR
        [MenuItem("Emberfront/Map/Apply AoE Forest Density and Regenerate Map")]
        public static void ApplyAoEForestPresetAndRegenerate()
        {
            var gen = FindAnyObjectByType<RTSMapGenerator>();
            if (gen == null)
            {
                Debug.LogError("[RTSMapGenerator] No RTSMapGenerator found in active scene.");
                return;
            }

            Undo.RecordObject(gen, "Apply AoE Forest Density Preset");
            gen.localStartingForestCount = 3;
            gen.treesPerStartingForest = 52;
            gen.localForestMinDist = 25f;
            gen.localForestMaxDist = 36f;
            gen.stragglerTreesPerBase = 5;
            gen.stragglerMinDist = 11f;
            gen.stragglerMaxDist = 17f;
            gen.worldForestsCount = 22;
            gen.treesPerWorldForest = 85;
            gen.treeScaleMin = 0.56f;
            gen.treeScaleMax = 0.76f;
            gen.treeMinDistance = 1.15f;
            gen.worldForestRadius = 19.5f;
            gen.startingForestRadius = 12.5f;
            EditorUtility.SetDirty(gen);

            gen.GenerateMap();

            var localForests = GameObject.Find("--- LOCAL_RESOURCES ---");
            var worldForests = GameObject.Find("--- WORLD_RESOURCES ---");
            int treeCount = 0;
            if (localForests != null)
            {
                foreach (var r in localForests.GetComponentsInChildren<ResourceNode>(true))
                    if (r.ResourceType == ResourceType.Wood) treeCount++;
            }
            if (worldForests != null)
            {
                foreach (var r in worldForests.GetComponentsInChildren<ResourceNode>(true))
                    if (r.ResourceType == ResourceType.Wood) treeCount++;
            }

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gen.gameObject.scene);
            Debug.Log($"[RTSMapGenerator] Regenerated map with AoE2/AoE3 forest density: {treeCount} total trees.");
        }

        private void OnDrawGizmosSelected()
        {
            if (p1SpawnPoint != Vector3.zero)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(p1SpawnPoint, spawnProtectionRadius);
            }
            if (p2SpawnPoint != Vector3.zero)
            {
                Gizmos.color = Color.blue;
                Gizmos.DrawWireSphere(p2SpawnPoint, spawnProtectionRadius);
            }
        }
#endif
    }
}
