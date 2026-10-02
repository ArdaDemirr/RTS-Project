using System;
using System.Collections.Generic;
using System.IO;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Emberfront.Editor
{
    /// <summary>
    /// Comprehensive batch integrator for all ThirdParty RTS assets:
    /// 1. Textured Stylized Trees (45 trees as gatherable resource nodes).
    /// 2. Ultimate Fantasy RTS Buildings (Ages 1 & 2, Construction Levels 1, 2, 3).
    /// 3. Stylized Nature MegaKit & Ultimate Stylized Nature (trees, rocks, berry bushes).
    /// 4. Modular Character Outfits (Playable Peasants & Rangers).
    /// 5. Ensures core building prefabs use completed Level 3 models.
    /// </summary>
    public static class RTSComprehensiveAssetIntegrator
    {
        private const string BaseBuildingsFolder = "Assets/_Project/Prefabs/Buildings";
        private const string UFFolder = "Assets/_Project/Prefabs/Buildings/UltimateFantasy";
        private const string TreesFolder = "Assets/_Project/Prefabs/Nodes/Trees/Textured";
        private const string MegaKitFolder = "Assets/_Project/Prefabs/Nodes/Nature/MegaKit";
        private const string UltNatureFolder = "Assets/_Project/Prefabs/Nodes/Nature/Ultimate";
        private const string OutfitsUnitsFolder = "Assets/_Project/Prefabs/Units/Outfits";

        private const float ModelScaleFactor = 500f; // Scale factor for Ultimate Fantasy RTS models (0.01 base units)
        private const float TreeScaleFactor = 100f;  // Scale factor for Textured Stylized Trees

        [MenuItem("Tools/Emberfront/Integrate All ThirdParty Assets", priority = 25)]
        public static void RunIntegration()
        {
            EnsureFolders();

            int buildingLayer = LayerMask.NameToLayer("Building");
            int resourceLayer = LayerMask.NameToLayer("ResourceNode");
            if (resourceLayer == -1) resourceLayer = LayerMask.NameToLayer("Resource");
            int unitLayer = LayerMask.NameToLayer("Unit");

            Debug.Log("[AssetIntegrator] Starting comprehensive ThirdParty asset integration...");

            int treesCount = IntegrateTexturedTrees(resourceLayer);
            int ufBuildingsCount = IntegrateUltimateFantasyBuildings(buildingLayer);
            int natureCount = IntegrateNaturePackages(resourceLayer);
            int outfitsCount = IntegrateOutfitUnits(unitLayer);
            UpgradeCoreBuildingsToCompletedStage(buildingLayer);
            ConfigurePlacementManagerInScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[AssetIntegrator] Complete! Integrated: {treesCount} trees, {ufBuildingsCount} UF buildings, {natureCount} nature nodes, {outfitsCount} outfit units.");
        }

        private static void EnsureFolders()
        {
            EnsureFolder(BaseBuildingsFolder);
            EnsureFolder(UFFolder);
            EnsureFolder("Assets/_Project/Prefabs/Nodes/Trees");
            EnsureFolder(TreesFolder);
            EnsureFolder("Assets/_Project/Prefabs/Nodes/Nature");
            EnsureFolder(MegaKitFolder);
            EnsureFolder(UltNatureFolder);
            EnsureFolder(OutfitsUnitsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string folderName = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, folderName);
        }

        // ──────────────────────────────────────────────────────────────────────
        // 1. Textured Stylized Trees (45 Trees)
        // ──────────────────────────────────────────────────────────────────────
        public static int IntegrateTexturedTrees(int layer)
        {
            string sourceDir = "Assets/ThirdParty/Textured Stylized Trees/FBX";
            if (!Directory.Exists(sourceDir))
            {
                Debug.LogWarning($"[AssetIntegrator] Trees folder missing: {sourceDir}");
                return 0;
            }

            var fbxFiles = Directory.GetFiles(sourceDir, "*.fbx", SearchOption.TopDirectoryOnly);
            int count = 0;

            foreach (var file in fbxFiles)
            {
                string assetPath = file.Replace('\\', '/');
                string baseName = Path.GetFileNameWithoutExtension(assetPath);
                string targetPath = $"{TreesFolder}/P_Tree_{baseName}.prefab";

                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (modelAsset == null) continue;

                var rootGo = new GameObject($"P_Tree_{baseName}");
                if (layer != -1) rootGo.layer = layer;

                var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
                visualGo.name = "Visual";
                visualGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                visualGo.transform.localScale = Vector3.one * TreeScaleFactor;
                if (layer != -1) SetLayerRecursively(visualGo, layer);

                CenterVisualAtOrigin(visualGo, rootGo.transform);
                Bounds bounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

                // CapsuleCollider for tree trunk
                var col = rootGo.AddComponent<CapsuleCollider>();
                col.radius = Mathf.Max(0.35f, bounds.size.x * 0.12f);
                col.height = bounds.size.y;
                col.center = new Vector3(0, bounds.size.y * 0.5f, 0);

                // NavMeshObstacle
                var obstacle = rootGo.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Capsule;
                obstacle.radius = col.radius;
                obstacle.height = col.height;
                obstacle.center = col.center;
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;

                // Selectable
                rootGo.AddComponent<Selectable>();

                // ResourceNode (Wood, 100)
                var node = rootGo.AddComponent<ResourceNode>();
                node.Initialize("tree", ResourceType.Wood, 100, 1.0f, false);

                PrefabUtility.SaveAsPrefabAsset(rootGo, targetPath);
                Object.DestroyImmediate(rootGo);
                count++;
            }

            return count;
        }

        // ──────────────────────────────────────────────────────────────────────
        // 2. Ultimate Fantasy RTS Buildings (All Ages, Levels, Variations)
        // ──────────────────────────────────────────────────────────────────────
        public static int IntegrateUltimateFantasyBuildings(int layer)
        {
            string sourceDir = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX";
            if (!Directory.Exists(sourceDir)) return 0;

            var fbxFiles = Directory.GetFiles(sourceDir, "*.fbx", SearchOption.TopDirectoryOnly);
            int count = 0;

            foreach (var file in fbxFiles)
            {
                string assetPath = file.Replace('\\', '/');
                string baseName = Path.GetFileNameWithoutExtension(assetPath);

                // Only process buildings and structures, skip rocks/mountains/props
                if (baseName.StartsWith("Resource_") || baseName.StartsWith("Mountain") ||
                    baseName.StartsWith("Rock") || baseName.StartsWith("Barrel") ||
                    baseName.StartsWith("Crate") || baseName.StartsWith("Logs"))
                {
                    continue;
                }

                string targetPath = $"{UFFolder}/P_UF_{baseName}.prefab";
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (modelAsset == null) continue;

                var rootGo = new GameObject($"P_UF_{baseName}");
                if (layer != -1) rootGo.layer = layer;

                var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
                visualGo.name = "Visual";

                // Standard orientation for UF models
                Vector3 rot = baseName.Contains("TownCenter") || baseName.Contains("Houses") || baseName.Contains("Farm")
                    ? new Vector3(-90f, 0f, 0f)
                    : new Vector3(-90f, 180f, 0f);

                visualGo.transform.localRotation = Quaternion.Euler(rot);
                visualGo.transform.localScale = Vector3.one * ModelScaleFactor;
                if (layer != -1) SetLayerRecursively(visualGo, layer);

                CenterVisualAtOrigin(visualGo, rootGo.transform);
                Bounds bounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

                // BoxCollider
                var boxCol = rootGo.AddComponent<BoxCollider>();
                boxCol.center = bounds.center;
                boxCol.size = bounds.size;

                // NavMeshObstacle
                var obstacle = rootGo.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = bounds.center;
                obstacle.size = bounds.size;
                obstacle.carving = true;

                // Selectable & Indicator
                rootGo.AddComponent<Selectable>();
                var indGo = new GameObject("SelectionIndicator");
                indGo.transform.SetParent(rootGo.transform, false);
                indGo.AddComponent<SelectionIndicator>();

                // Building component
                Vector2Int tileDims = EstimateTileDimensions(bounds.size);
                int hp = EstimateBuildingHp(baseName);
                var building = rootGo.AddComponent<Building>();
                string bId = baseName.ToLowerInvariant();
                string pretty = baseName.Replace('_', ' ');
                building.Initialize(bId, pretty, hp, tileDims);

                // ProductionQueue / RallyPoint for military/training structures
                if (baseName.Contains("TownCenter") || baseName.Contains("Barracks") || baseName.Contains("Archery"))
                {
                    rootGo.AddComponent<RallyPoint>();
                    var queue = rootGo.AddComponent<ProductionQueue>();
                    queue.ConfigureTrainableUnits();
                }

                // DropoffPoint for Town Centers and Storages
                if (baseName.Contains("TownCenter"))
                {
                    var dropoff = rootGo.AddComponent<DropoffPoint>();
                    dropoff.Configure(PlayerSlot.P1, true, true, true, 4.0f);
                }
                else if (baseName.Contains("Storage"))
                {
                    var dropoff = rootGo.AddComponent<DropoffPoint>();
                    dropoff.Configure(PlayerSlot.P1, true, false, true, 2.5f);
                }

                PrefabUtility.SaveAsPrefabAsset(rootGo, targetPath);
                Object.DestroyImmediate(rootGo);
                count++;
            }

            return count;
        }

        // ──────────────────────────────────────────────────────────────────────
        // 3. Nature Packages (MegaKit & Ultimate Nature)
        // ──────────────────────────────────────────────────────────────────────
        public static int IntegrateNaturePackages(int layer)
        {
            int count = 0;

            // MegaKit trees, rocks, bushes
            string megaDir = "Assets/ThirdParty/Stylized Nature MegaKit[Standard]/FBX";
            if (Directory.Exists(megaDir))
            {
                var files = Directory.GetFiles(megaDir, "*.fbx", SearchOption.TopDirectoryOnly);
                foreach (var file in files)
                {
                    string assetPath = file.Replace('\\', '/');
                    string baseName = Path.GetFileNameWithoutExtension(assetPath);

                    bool isTree = baseName.Contains("Tree") || baseName.Contains("Pine");
                    bool isRock = baseName.Contains("Rock_Medium");
                    bool isBush = baseName.Contains("Bush");

                    if (!isTree && !isRock && !isBush) continue;

                    string targetPath = $"{MegaKitFolder}/P_Mega_{baseName}.prefab";
                    var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    if (modelAsset == null) continue;

                    var rootGo = new GameObject($"P_Mega_{baseName}");
                    if (layer != -1) rootGo.layer = layer;

                    var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
                    visualGo.name = "Visual";
                    visualGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    visualGo.transform.localScale = Vector3.one * 100f;
                    if (layer != -1) SetLayerRecursively(visualGo, layer);

                    CenterVisualAtOrigin(visualGo, rootGo.transform);
                    Bounds bounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

                    var col = rootGo.AddComponent<BoxCollider>();
                    col.center = bounds.center;
                    col.size = bounds.size;

                    var obstacle = rootGo.AddComponent<NavMeshObstacle>();
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.center = bounds.center;
                    obstacle.size = bounds.size;
                    obstacle.carving = true;

                    rootGo.AddComponent<Selectable>();
                    var node = rootGo.AddComponent<ResourceNode>();

                    if (isTree) node.Initialize("tree", ResourceType.Wood, 100, 1.0f);
                    else if (isRock) node.Initialize("rock", ResourceType.Gold, 250, 0.8f);
                    else if (isBush) node.Initialize("berry_bush", ResourceType.Food, 150, 1.1f);

                    PrefabUtility.SaveAsPrefabAsset(rootGo, targetPath);
                    Object.DestroyImmediate(rootGo);
                    count++;
                }
            }

            // Ultimate Stylized Nature
            string ultDir = "Assets/ThirdParty/Ultimate Stylized Nature/FBX";
            if (Directory.Exists(ultDir))
            {
                var files = Directory.GetFiles(ultDir, "*.fbx", SearchOption.TopDirectoryOnly);
                foreach (var file in files)
                {
                    string assetPath = file.Replace('\\', '/');
                    string baseName = Path.GetFileNameWithoutExtension(assetPath);

                    bool isTree = baseName.Contains("Tree") && !baseName.Contains("DeadTree");
                    bool isRock = baseName.StartsWith("Rock_");
                    bool isBush = baseName.StartsWith("Bush_Large");

                    if (!isTree && !isRock && !isBush) continue;

                    string targetPath = $"{UltNatureFolder}/P_UltNature_{baseName}.prefab";
                    var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    if (modelAsset == null) continue;

                    var rootGo = new GameObject($"P_UltNature_{baseName}");
                    if (layer != -1) rootGo.layer = layer;

                    var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
                    visualGo.name = "Visual";
                    visualGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    visualGo.transform.localScale = Vector3.one * 100f;
                    if (layer != -1) SetLayerRecursively(visualGo, layer);

                    CenterVisualAtOrigin(visualGo, rootGo.transform);
                    Bounds bounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

                    var col = rootGo.AddComponent<BoxCollider>();
                    col.center = bounds.center;
                    col.size = bounds.size;

                    var obstacle = rootGo.AddComponent<NavMeshObstacle>();
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.center = bounds.center;
                    obstacle.size = bounds.size;
                    obstacle.carving = true;

                    rootGo.AddComponent<Selectable>();
                    var node = rootGo.AddComponent<ResourceNode>();

                    if (isTree) node.Initialize("tree", ResourceType.Wood, 100, 1.0f);
                    else if (isRock) node.Initialize("rock", ResourceType.Gold, 250, 0.8f);
                    else if (isBush) node.Initialize("berry_bush", ResourceType.Food, 150, 1.1f);

                    PrefabUtility.SaveAsPrefabAsset(rootGo, targetPath);
                    Object.DestroyImmediate(rootGo);
                    count++;
                }
            }

            return count;
        }

        // ──────────────────────────────────────────────────────────────────────
        // 4. Modular Character Outfits Units (Playable Worker & Ranger variants)
        // ──────────────────────────────────────────────────────────────────────
        public static int IntegrateOutfitUnits(int layer)
        {
            string outfitsFbxDir = "Assets/ThirdParty/Modular Character Outfits - Fantasy[Standard]/Exports/FBX (Unity)/Outfits";
            if (!Directory.Exists(outfitsFbxDir)) return 0;

            var workerCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/Controllers/AC_Peasant_Worker.controller");
            var rangerCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/Controllers/AC_Peasant_Ranger.controller");

            var unitSpecs = new (string id, string name, string file, UnitRole role, int hp, int dmg, float spd, RuntimeAnimatorController ctrl)[]
            {
                ("peasant_male", "Peasant Male", "Male_Peasant.fbx", UnitRole.Worker, 80, 6, 4.2f, workerCtrl),
                ("peasant_female", "Peasant Female", "Female_Peasant.fbx", UnitRole.Worker, 80, 6, 4.2f, workerCtrl),
                ("ranger_male", "Ranger Male", "Male_Ranger.fbx", UnitRole.Ranged, 120, 12, 4.6f, rangerCtrl),
                ("ranger_female", "Ranger Female", "Female_Ranger.fbx", UnitRole.Ranged, 120, 12, 4.6f, rangerCtrl)
            };

            int count = 0;
            foreach (var spec in unitSpecs)
            {
                string fbxPath = $"{outfitsFbxDir}/{spec.file}";
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (modelAsset == null) continue;

                string targetPath = $"{OutfitsUnitsFolder}/P_Unit_Outfits_{spec.file.Replace(".fbx", "")}.prefab";

                var rootGo = new GameObject($"P_Unit_Outfits_{spec.file.Replace(".fbx", "")}");
                if (layer != -1) rootGo.layer = layer;

                var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
                visualGo.name = "Visual";
                visualGo.transform.localRotation = Quaternion.identity;
                visualGo.transform.localScale = Vector3.one;
                if (layer != -1) SetLayerRecursively(visualGo, layer);

                // Animator
                var animator = visualGo.GetComponent<Animator>() ?? visualGo.AddComponent<Animator>();
                if (spec.ctrl != null) animator.runtimeAnimatorController = spec.ctrl;

                // CapsuleCollider
                var col = rootGo.AddComponent<CapsuleCollider>();
                col.radius = 0.35f;
                col.height = 1.8f;
                col.center = new Vector3(0, 0.9f, 0);

                // NavMeshAgent
                var agent = rootGo.AddComponent<NavMeshAgent>();
                agent.radius = 0.35f;
                agent.height = 1.8f;
                agent.speed = spec.spd;
                agent.acceleration = 14f;
                agent.angularSpeed = 480f;
                agent.stoppingDistance = 0.25f;

                // Movement & Animator
                rootGo.AddComponent<UnitMovement>();
                var unitAnim = rootGo.AddComponent<UnitAnimator>();
                var soAnim = new SerializedObject(unitAnim);
                var animProp = soAnim.FindProperty("animator");
                if (animProp != null)
                {
                    animProp.objectReferenceValue = animator;
                    soAnim.ApplyModifiedPropertiesWithoutUndo();
                }

                // Selectable & Unit
                rootGo.AddComponent<Selectable>();
                var unit = rootGo.AddComponent<Unit>();
                unit.Initialize(spec.id, spec.name, spec.role, spec.hp, spec.dmg, spec.spd, PlayerSlot.P1);

                // Worker Components (if not already attached by Unit.Initialize)
                if (spec.role == UnitRole.Worker)
                {
                    if (rootGo.GetComponent<WorkerBuilder>() == null) rootGo.AddComponent<WorkerBuilder>();
                    if (rootGo.GetComponent<Gatherer>() == null) rootGo.AddComponent<Gatherer>();
                }

                // Combat
                if (spec.role != UnitRole.Animal && rootGo.GetComponent<UnitCombat>() == null)
                {
                    rootGo.AddComponent<UnitCombat>();
                }

                PrefabUtility.SaveAsPrefabAsset(rootGo, targetPath);
                Object.DestroyImmediate(rootGo);
                count++;
            }

            return count;
        }

        // ──────────────────────────────────────────────────────────────────────
        // 5. Upgrade Core Prefabs to Completed Level 3 Stage Models
        // ──────────────────────────────────────────────────────────────────────
        private static void UpgradeCoreBuildingsToCompletedStage(int layer)
        {
            // Update Town Center to Level 3 completed castle
            UpgradePrefabVisual(
                $"{BaseBuildingsFolder}/P_Building_TownCenter.prefab",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/TownCenter_FirstAge_Level3.fbx",
                new Vector3(-90f, 0f, 0f),
                ModelScaleFactor,
                layer
            );

            // Update Barracks to Level 3 completed barracks
            UpgradePrefabVisual(
                $"{BaseBuildingsFolder}/P_Building_Barracks.prefab",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Barracks_FirstAge_Level3.fbx",
                new Vector3(-90f, 180f, 0f),
                ModelScaleFactor,
                layer
            );

            // Update Archery to Level 3 completed range
            UpgradePrefabVisual(
                $"{BaseBuildingsFolder}/P_Building_ArcheryRange.prefab",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Archery_FirstAge_Level3.fbx",
                new Vector3(-90f, 180f, 0f),
                ModelScaleFactor,
                layer
            );

            // Update Watch Tower to Level 3
            UpgradePrefabVisual(
                $"{BaseBuildingsFolder}/P_Building_WatchTower.prefab",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/WatchTower_FirstAge_Level3.fbx",
                new Vector3(-90f, 180f, 0f),
                ModelScaleFactor,
                layer
            );

            // Update Market to Level 3
            UpgradePrefabVisual(
                $"{BaseBuildingsFolder}/P_Building_Market.prefab",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Market_FirstAge_Level3.fbx",
                new Vector3(-90f, 180f, 0f),
                ModelScaleFactor,
                layer
            );
        }

        private static void UpgradePrefabVisual(string prefabPath, string newFbxPath, Vector3 rotation, float scale, int layer)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var newFbx = AssetDatabase.LoadAssetAtPath<GameObject>(newFbxPath);
            if (prefab == null || newFbx == null) return;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var oldVisual = instance.transform.Find("Visual");
            if (oldVisual != null)
            {
                Object.DestroyImmediate(oldVisual.gameObject);
            }

            var newVisual = Object.Instantiate(newFbx, instance.transform);
            newVisual.name = "Visual";
            newVisual.transform.localRotation = Quaternion.Euler(rotation);
            newVisual.transform.localScale = Vector3.one * scale;
            if (layer != -1) SetLayerRecursively(newVisual, layer);

            CenterVisualAtOrigin(newVisual, instance.transform);
            Bounds bounds = CalculateCombinedBounds(newVisual, instance.transform.position);

            var boxCol = instance.GetComponent<BoxCollider>();
            if (boxCol != null)
            {
                boxCol.center = bounds.center;
                boxCol.size = bounds.size;
            }

            var obstacle = instance.GetComponent<NavMeshObstacle>();
            if (obstacle != null)
            {
                obstacle.center = bounds.center;
                obstacle.size = bounds.size;
            }

            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
        }

        private static void CenterVisualAtOrigin(GameObject visualGo, Transform rootTransform)
        {
            Bounds b = CalculateCombinedBounds(visualGo, rootTransform.position);
            Vector3 centerOffset = visualGo.transform.position - b.center;
            centerOffset.y = visualGo.transform.position.y - b.min.y;
            visualGo.transform.position = rootTransform.position + centerOffset;
        }

        private static Bounds CalculateCombinedBounds(GameObject root, Vector3 defaultCenter)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers == null || renderers.Length == 0)
            {
                return new Bounds(defaultCenter, Vector3.one * 2f);
            }

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                b.Encapsulate(renderers[i].bounds);
            }
            return b;
        }

        private static Vector2Int EstimateTileDimensions(Vector3 size)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(size.x), 2, 8);
            int z = Mathf.Clamp(Mathf.RoundToInt(size.z), 2, 8);
            return new Vector2Int(x, z);
        }

        private static int EstimateBuildingHp(string name)
        {
            if (name.Contains("TownCenter")) return 1500;
            if (name.Contains("Castle") || name.Contains("Wonder")) return 2500;
            if (name.Contains("Barracks") || name.Contains("Archery") || name.Contains("Stable")) return 700;
            if (name.Contains("WatchTower") || name.Contains("Temple")) return 600;
            if (name.Contains("Market") || name.Contains("Storage")) return 500;
            if (name.Contains("Houses")) return 250;
            if (name.Contains("Farm")) return 150;
            return 400;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        [MenuItem("Tools/Emberfront/Register All Buildings to Placement Menu", priority = 26)]
        public static void ConfigurePlacementManagerInScene()
        {
            var bpm = Object.FindAnyObjectByType<BuildingPlacementManager>();
            if (bpm == null)
            {
                Debug.LogWarning("[AssetIntegrator] BuildingPlacementManager not found in active scene.");
                return;
            }

            var so = new SerializedObject(bpm);
            var listProp = so.FindProperty("availableBuildings");
            if (listProp == null) return;

            var toRegister = new List<(string id, string name, string prefabPath, string category, int w, int h)>
            {
                // Age 2 Fantasy Buildings
                ("uf_tc_age2", "TC Age 2", $"{UFFolder}/P_UF_TownCenter_SecondAge_Level3.prefab", "Fantasy", 6, 6),
                ("uf_barracks_age2", "Barracks Age 2", $"{UFFolder}/P_UF_Barracks_SecondAge_Level3.prefab", "Fantasy", 5, 5),
                ("uf_archery_age2", "Archery Age 2", $"{UFFolder}/P_UF_Archery_SecondAge_Level3.prefab", "Fantasy", 5, 5),
                ("uf_stable_age2", "Stable Age 2", $"{UFFolder}/P_UF_Stable_SecondAge_Level3.prefab", "Fantasy", 5, 5),
                ("uf_castle_age2", "Castle Age 2", $"{UFFolder}/P_UF_Castle_SecondAge_Level3.prefab", "Fantasy", 7, 7),
                ("uf_market_age2", "Market Age 2", $"{UFFolder}/P_UF_Market_SecondAge_Level3.prefab", "Fantasy", 4, 4),
                ("uf_blacksmith_age2", "Blacksmith Age 2", $"{UFFolder}/P_UF_Blacksmith_SecondAge_Level3.prefab", "Fantasy", 4, 4),
                ("uf_tower_age2", "Tower Age 2", $"{UFFolder}/P_UF_WatchTower_SecondAge_Level3.prefab", "Fantasy", 3, 3),
                ("uf_storage_age2", "Storage Age 2", $"{UFFolder}/P_UF_Storage_SecondAge_Level3.prefab", "Fantasy", 4, 4),
                ("uf_mill_age2", "Mill Age 2", $"{UFFolder}/P_UF_Mill_SecondAge_Level3.prefab", "Fantasy", 4, 4),
                ("uf_tavern_age2", "Tavern Age 2", $"{UFFolder}/P_UF_Tavern_SecondAge_Level3.prefab", "Fantasy", 4, 4),
                ("uf_wall_age2", "Wall Age 2", $"{UFFolder}/P_UF_Walls_SecondAge_Level3.prefab", "Fantasy", 2, 2),
                ("uf_gate_age2", "Gate Age 2", $"{UFFolder}/P_UF_Gate_SecondAge_Level2.prefab", "Fantasy", 4, 2),

                // Nature Category (Trees & Resources)
                ("nat_tree_birch1", "Birch 1", $"{TreesFolder}/P_Tree_Birch_1.prefab", "Nature", 2, 2),
                ("nat_tree_birch2", "Birch 2", $"{TreesFolder}/P_Tree_Birch_2.prefab", "Nature", 2, 2),
                ("nat_tree_dead", "Dead Tree", $"{TreesFolder}/P_Tree_DeadBirch_1.prefab", "Nature", 2, 2),
                ("nat_common_tree", "Common Tree", "Assets/_Project/Prefabs/Nodes/Nature/MegaKit/P_Nature_CommonTree_1.prefab", "Nature", 2, 2),
                ("nat_pine_tree", "Pine Tree", "Assets/_Project/Prefabs/Nodes/Nature/MegaKit/P_Nature_Pine_1.prefab", "Nature", 2, 2),
                ("nat_rock_1", "Nature Rock", "Assets/_Project/Prefabs/Nodes/Nature/MegaKit/P_Nature_Rock_1.prefab", "Nature", 3, 3),
                ("nat_bush", "Nature Bush", "Assets/_Project/Prefabs/Nodes/Nature/MegaKit/P_Nature_Bush.prefab", "Nature", 2, 2),
                ("nat_flower_bush", "Flower Bush", "Assets/_Project/Prefabs/Nodes/Nature/MegaKit/P_Mega_Bush_Common_Flowers.prefab", "Nature", 2, 2)
            };

            var existingIds = new HashSet<string>();
            for (int i = 0; i < listProp.arraySize; i++)
            {
                var elem = listProp.GetArrayElementAtIndex(i);
                var idProp = elem.FindPropertyRelative("buildingId");
                if (idProp != null) existingIds.Add(idProp.stringValue);
            }

            int addedCount = 0;
            foreach (var item in toRegister)
            {
                if (existingIds.Contains(item.id)) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.prefabPath);
                if (prefab == null) continue;

                int newIndex = listProp.arraySize;
                listProp.InsertArrayElementAtIndex(newIndex);
                var newElem = listProp.GetArrayElementAtIndex(newIndex);

                newElem.FindPropertyRelative("buildingId").stringValue = item.id;
                newElem.FindPropertyRelative("displayName").stringValue = item.name;
                newElem.FindPropertyRelative("prefab").objectReferenceValue = prefab;
                newElem.FindPropertyRelative("category").stringValue = item.category;
                newElem.FindPropertyRelative("size").vector2IntValue = new Vector2Int(item.w, item.h);
                newElem.FindPropertyRelative("woodCost").intValue = 50;

                existingIds.Add(item.id);
                addedCount++;
            }

            so.ApplyModifiedProperties();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bpm.gameObject.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(bpm.gameObject.scene);
            Debug.Log($"[AssetIntegrator] Registered {addedCount} new buildings/nature items to BuildingPlacementManager.");
        }
    }
}
