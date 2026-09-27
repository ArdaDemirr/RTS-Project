// Owner: Can [B] / Tools
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using Emberfront.Gameplay;

namespace Emberfront.Editor
{
    /// <summary>
    /// Editor automation tool to generate clean, modular, ready-to-use RTS prefabs
    /// for Buildings, Units, and Resource nodes from raw ThirdParty models.
    /// Preserves original FBX URP Lit palette materials, applies upright rotation (-90 on X),
    /// centers the visual mesh at bottom-center (0, 0, 0), and scales by 500x.
    /// Run via menu: Tools -> Emberfront -> Generate RTS Prefabs
    /// </summary>
    public static class RTSPrefabBuilder
    {
        private const string BuildingsFolder = "Assets/_Project/Prefabs/Buildings";
        private const string NodesFolder = "Assets/_Project/Prefabs/Nodes";
        private const string UnitsFolder = "Assets/_Project/Prefabs/Units";

        // FBX models exported from Blender use 0.01 scale units. 500x scale converts 0.01 units to 5.0 meters (5x5 tiles).
        private const float ModelScaleFactor = 500f;

        [MenuItem("Tools/Emberfront/Generate RTS Prefabs", priority = 20)]
        public static void GenerateAllPrefabs()
        {
            EnsureLayersExist();
            EnsureFoldersExist();

            int buildingLayer = LayerMask.NameToLayer("Building");
            int resourceLayer = LayerMask.NameToLayer("ResourceNode");

            // 1. Town Center (6x6)
            CreateBuildingPrefab(
                "town_center",
                "Town Center",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/TownCenter_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_TownCenter.prefab",
                new Vector2Int(6, 6),
                1500,
                buildingLayer
            );

            // 2. Barracks (5x5)
            CreateBuildingPrefab(
                "barracks",
                "Barracks",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Barracks_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Barracks.prefab",
                new Vector2Int(5, 5),
                700,
                buildingLayer
            );

            // 3. Archery Range (5x5)
            CreateBuildingPrefab(
                "archery_range",
                "Archery Range",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Archery_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_ArcheryRange.prefab",
                new Vector2Int(5, 5),
                600,
                buildingLayer
            );

            // 4. House (3x3)
            CreateBuildingPrefab(
                "house",
                "House",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Houses_FirstAge_1_Level1.fbx",
                $"{BuildingsFolder}/P_Building_House.prefab",
                new Vector2Int(3, 3),
                250,
                buildingLayer
            );

            // 5. Farm (3x3)
            CreateBuildingPrefab(
                "farm",
                "Farm",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Farm_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Farm.prefab",
                new Vector2Int(3, 3),
                150,
                buildingLayer
            );

            // 6. Mining Camp (3x3)
            CreateBuildingPrefab(
                "mining_camp",
                "Mining Camp",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Storage_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_MiningCamp.prefab",
                new Vector2Int(3, 3),
                300,
                buildingLayer
            );

            // 7. Resource: Tree
            CreateResourceNodePrefab(
                "tree",
                "Tree",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Tree1.fbx",
                $"{NodesFolder}/P_Node_Tree.prefab",
                resourceLayer,
                400f
            );

            // 8. Resource: Gold Mine
            CreateResourceNodePrefab(
                "gold_mine",
                "Gold Mine",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Gold_1.fbx",
                $"{NodesFolder}/P_Node_GoldMine.prefab",
                resourceLayer,
                500f
            );

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[RTSPrefabBuilder] Successfully regenerated all centered RTS modular prefabs in Assets/_Project/Prefabs/!");
        }

        [MenuItem("Tools/Emberfront/Setup Building Placement in Current Scene", priority = 21)]
        public static void SetupBuildingPlacementInScene()
        {
            var existingManager = Object.FindAnyObjectByType<BuildingPlacementManager>();
            GameObject managerGo;

            if (existingManager != null)
            {
                managerGo = existingManager.gameObject;
            }
            else
            {
                managerGo = new GameObject("BuildingPlacementManager");
                Undo.RegisterCreatedObjectUndo(managerGo, "Create BuildingPlacementManager");
            }

            var manager = managerGo.GetComponent<BuildingPlacementManager>() ?? managerGo.AddComponent<BuildingPlacementManager>();

            LinkBuilding(manager, "barracks", "Barracks", $"{BuildingsFolder}/P_Building_Barracks.prefab", Key.B, 150, new Vector2Int(5, 5));
            LinkBuilding(manager, "house", "House", $"{BuildingsFolder}/P_Building_House.prefab", Key.H, 50, new Vector2Int(3, 3));
            LinkBuilding(manager, "farm", "Farm", $"{BuildingsFolder}/P_Building_Farm.prefab", Key.F, 60, new Vector2Int(3, 3));
            LinkBuilding(manager, "archery_range", "Archery Range", $"{BuildingsFolder}/P_Building_ArcheryRange.prefab", Key.R, 175, new Vector2Int(5, 5));
            LinkBuilding(manager, "town_center", "Town Center", $"{BuildingsFolder}/P_Building_TownCenter.prefab", Key.T, 350, new Vector2Int(6, 6));
            LinkBuilding(manager, "mining_camp", "Mining Camp", $"{BuildingsFolder}/P_Building_MiningCamp.prefab", Key.M, 60, new Vector2Int(3, 3));

            var so = new SerializedObject(manager);
            var groundProp = so.FindProperty("groundLayerMask");
            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundProp != null && groundLayer != -1)
            {
                groundProp.intValue = 1 << groundLayer;
            }

            var obsProp = so.FindProperty("obstacleLayerMask");
            if (obsProp != null)
            {
                int bLayer = LayerMask.NameToLayer("Building");
                int uLayer = LayerMask.NameToLayer("Unit");
                int rLayer = LayerMask.NameToLayer("ResourceNode");
                int obsMask = 0;
                if (bLayer != -1) obsMask |= (1 << bLayer);
                if (uLayer != -1) obsMask |= (1 << uLayer);
                if (rLayer != -1) obsMask |= (1 << rLayer);
                obsProp.intValue = obsMask;
            }
            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(managerGo);
            Debug.Log("[RTSPrefabBuilder] BuildingPlacementManager configured in current scene!");
        }

        private static void LinkBuilding(BuildingPlacementManager manager, string id, string name, string prefabPath, Key hotkey, int woodCost, Vector2Int size)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;

            var entry = new BuildingPlacementEntry
            {
                buildingId = id,
                displayName = name,
                prefab = prefab,
                hotkey = hotkey,
                woodCost = woodCost,
                size = size
            };

            manager.RegisterBuilding(entry);
        }

        private static void CreateBuildingPrefab(
            string buildingId,
            string buildingName,
            string fbxPath,
            string targetPrefabPath,
            Vector2Int size,
            int hp,
            int layer)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null)
            {
                Debug.LogWarning($"[RTSPrefabBuilder] Model not found at: {fbxPath}");
                return;
            }

            string prefabName = Path.GetFileNameWithoutExtension(targetPrefabPath);
            var rootGo = new GameObject(prefabName);
            if (layer != -1) rootGo.layer = layer;

            var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
            visualGo.name = "Visual";
            visualGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            visualGo.transform.localScale = Vector3.one * ModelScaleFactor;

            if (layer != -1) SetLayerRecursively(visualGo, layer);

            // Center the visual model so bottom-center is exactly at root (0, 0, 0)
            CenterVisualAtOrigin(visualGo, rootGo.transform);

            Bounds finalBounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

            // BoxCollider
            var boxCol = rootGo.AddComponent<BoxCollider>();
            boxCol.center = finalBounds.center;
            boxCol.size = finalBounds.size;

            // NavMeshObstacle
            var obstacle = rootGo.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = boxCol.center;
            obstacle.size = boxCol.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            // Selectable
            rootGo.AddComponent<Selectable>();

            // Building gameplay component
            var buildingComp = rootGo.AddComponent<Building>();
            buildingComp.Initialize(buildingId, buildingName, hp, size);

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSPrefabBuilder] Created Centered Building Prefab: {targetPrefabPath} (Bounds: {finalBounds.size}, Center: {finalBounds.center})");
        }

        private static void CreateResourceNodePrefab(
            string nodeId,
            string nodeName,
            string fbxPath,
            string targetPrefabPath,
            int layer,
            float scaleFactor)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null)
            {
                Debug.LogWarning($"[RTSPrefabBuilder] Model not found at: {fbxPath}");
                return;
            }

            string prefabName = Path.GetFileNameWithoutExtension(targetPrefabPath);
            var rootGo = new GameObject(prefabName);
            if (layer != -1) rootGo.layer = layer;

            var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
            visualGo.name = "Visual";
            visualGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            visualGo.transform.localScale = Vector3.one * scaleFactor;

            if (layer != -1) SetLayerRecursively(visualGo, layer);

            CenterVisualAtOrigin(visualGo, rootGo.transform);

            Bounds finalBounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

            var boxCol = rootGo.AddComponent<BoxCollider>();
            boxCol.center = finalBounds.center;
            boxCol.size = finalBounds.size;

            var obstacle = rootGo.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = boxCol.center;
            obstacle.size = boxCol.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            rootGo.AddComponent<Selectable>();

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSPrefabBuilder] Created Centered Resource Prefab: {targetPrefabPath} (Bounds: {finalBounds.size})");
        }

        private static void CenterVisualAtOrigin(GameObject visualGo, Transform rootTransform)
        {
            var renderers = visualGo.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds rawBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                rawBounds.Encapsulate(renderers[i].bounds);
            }

            // Offset visual so:
            // 1. Center X is at 0
            // 2. Center Z is at 0
            // 3. Bottom Y (min.y) is at 0 (resting on the ground)
            Vector3 offset = new Vector3(
                -(rawBounds.center.x - rootTransform.position.x),
                -(rawBounds.min.y - rootTransform.position.y),
                -(rawBounds.center.z - rootTransform.position.z)
            );

            visualGo.transform.localPosition = offset;
        }

        private static Bounds CalculateCombinedBounds(GameObject go, Vector3 rootPos)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return new Bounds(Vector3.up * 1.5f, new Vector3(3f, 3f, 3f));
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 center = bounds.center - rootPos;
            return new Bounds(center, bounds.size);
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private static void EnsureFoldersExist()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs"))
                AssetDatabase.CreateFolder("Assets/_Project", "Prefabs");

            if (!AssetDatabase.IsValidFolder(BuildingsFolder))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Buildings");

            if (!AssetDatabase.IsValidFolder(NodesFolder))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Nodes");

            if (!AssetDatabase.IsValidFolder(UnitsFolder))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Units");
        }

        private static void EnsureLayersExist()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layersProp = tagManager.FindProperty("layers");

            SetLayerIfEmpty(layersProp, 8, "Building");
            SetLayerIfEmpty(layersProp, 9, "ResourceNode");
            SetLayerIfEmpty(layersProp, 10, "Projectile");
            SetLayerIfEmpty(layersProp, 11, "FogHidden");
            SetLayerIfEmpty(layersProp, 12, "MinimapOnly");
            SetLayerIfEmpty(layersProp, 13, "PlacementGhost");

            tagManager.ApplyModifiedProperties();
        }

        private static void SetLayerIfEmpty(SerializedProperty layersProp, int index, string layerName)
        {
            if (index < layersProp.arraySize)
            {
                var element = layersProp.GetArrayElementAtIndex(index);
                if (string.IsNullOrEmpty(element.stringValue))
                {
                    element.stringValue = layerName;
                }
            }
        }
    }
}
