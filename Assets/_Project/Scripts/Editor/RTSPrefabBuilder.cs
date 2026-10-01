// Owner: Can [B] / Tools
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using Emberfront.Core;
using Emberfront.Gameplay;

namespace Emberfront.Editor
{
    /// <summary>
    /// Editor automation tool to generate clean, modular, ready-to-use RTS prefabs
    /// for Buildings, Units, Resource nodes, Nature, and Props from raw ThirdParty models.
    /// Preserves original FBX URP Lit palette materials, applies proper orientation,
    /// centers the visual mesh at bottom-center (0, 0, 0), and scales accurately.
    /// Run via menu: Tools -> Emberfront -> Generate RTS Prefabs
    /// </summary>
    public static class RTSPrefabBuilder
    {
        private const string BuildingsFolder = "Assets/_Project/Prefabs/Buildings";
        private const string KayKitBuildingsFolder = "Assets/_Project/Prefabs/Buildings/KayKit";
        private const string MedievalVillageBuildingsFolder = "Assets/_Project/Prefabs/Buildings/MedievalVillage";
        private const string NodesFolder = "Assets/_Project/Prefabs/Nodes";
        private const string ResourceNodesFolder = "Assets/_Project/Prefabs/Nodes/Resources";
        private const string NatureNodesFolder = "Assets/_Project/Prefabs/Nodes/Nature";
        private const string PropsFolder = "Assets/_Project/Prefabs/Props";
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

            GenerateMainBuildings(buildingLayer);
            GenerateFantasyRTSBuildings(buildingLayer);
            GenerateKayKitBuildings(buildingLayer);
            GenerateMedievalVillageBuildings(buildingLayer);
            GenerateResourceNodes(resourceLayer);
            GenerateNatureNodes(resourceLayer);
            GenerateProps();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[RTSPrefabBuilder] Successfully regenerated all RTS prefabs (Buildings, Resources, Nature, Props) in Assets/_Project/Prefabs/!");
        }

        // ──────────────────────────────────────────────────────────────────────
        // 1. Core RTS Buildings (Catalog of 12 Main Buildings)
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateMainBuildings(int buildingLayer)
        {
            // 1. Town Center (6x6)
            CreateBuildingPrefab(
                "town_center",
                "Town Center",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/TownCenter_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_TownCenter.prefab",
                new Vector2Int(6, 6),
                1500,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 0f, 0f)
            );

            // 2. Barracks (5x5) - Crossed-axes entrance facing front-right (sağ 45°)
            CreateBuildingPrefab(
                "barracks",
                "Barracks",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Barracks_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Barracks.prefab",
                new Vector2Int(5, 5),
                700,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 3. Archery Range (5x5) - Archway and targets facing front-right (sağ 45°)
            CreateBuildingPrefab(
                "archery_range",
                "Archery Range",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Archery_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_ArcheryRange.prefab",
                new Vector2Int(5, 5),
                600,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 4. Stable (5x5) - From Medieval Village Pack
            CreateBuildingPrefab(
                "stable",
                "Stable",
                "Assets/ThirdParty/Medieval Village Pack/Buildings/FBX/Stable.fbx",
                $"{BuildingsFolder}/P_Building_Stable.prefab",
                new Vector2Int(5, 5),
                650,
                buildingLayer,
                100f,
                new Vector3(-90f, 180f, 0f)
            );

            // 5. House (3x3)
            CreateBuildingPrefab(
                "house",
                "House",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Houses_FirstAge_1_Level1.fbx",
                $"{BuildingsFolder}/P_Building_House.prefab",
                new Vector2Int(3, 3),
                250,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 0f, 0f)
            );

            // 6. Farm (3x3)
            CreateBuildingPrefab(
                "farm",
                "Farm",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Farm_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Farm.prefab",
                new Vector2Int(3, 3),
                150,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 0f, 0f)
            );

            // 7. Lumber Camp (3x3) - Storage shed with wood logs and barrels
            CreateBuildingPrefab(
                "lumber_camp",
                "Lumber Camp",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Storage_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_LumberCamp.prefab",
                new Vector2Int(3, 3),
                300,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 8. Mining Camp (3x3) - Mine with rails, cart, and entrance facing right
            CreateBuildingPrefab(
                "mining_camp",
                "Mining Camp",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Mine.fbx",
                $"{BuildingsFolder}/P_Building_MiningCamp.prefab",
                new Vector2Int(3, 3),
                300,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 9. Watch Tower (2x2)
            CreateBuildingPrefab(
                "watch_tower",
                "Watch Tower",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/WatchTower_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_WatchTower.prefab",
                new Vector2Int(2, 2),
                450,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 10. Market (4x4)
            CreateBuildingPrefab(
                "market",
                "Market",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Market_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Market.prefab",
                new Vector2Int(4, 4),
                600,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            // 11. Blacksmith (4x4) - From Medieval Village Pack
            CreateBuildingPrefab(
                "blacksmith",
                "Blacksmith",
                "Assets/ThirdParty/Medieval Village Pack/Buildings/FBX/Blacksmith.fbx",
                $"{BuildingsFolder}/P_Building_Blacksmith.prefab",
                new Vector2Int(4, 4),
                500,
                buildingLayer,
                100f,
                new Vector3(-90f, 90f, 0f)
            );

            // 12. Windmill (3x3) - Sails and balcony facing front-right (sağ 45°)
            CreateBuildingPrefab(
                "windmill",
                "Windmill",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Windmill_FirstAge.fbx",
                $"{BuildingsFolder}/P_Building_Windmill.prefab",
                new Vector2Int(3, 3),
                400,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );
        }

        // ──────────────────────────────────────────────────────────────────────
        // 2. Extra Ultimate Fantasy RTS Buildings
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateFantasyRTSBuildings(int buildingLayer)
        {
            CreateBuildingPrefab(
                "temple",
                "Temple",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Temple_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Temple.prefab",
                new Vector2Int(4, 4),
                800,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            CreateBuildingPrefab(
                "dock",
                "Dock",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Dock_FirstAge.fbx",
                $"{BuildingsFolder}/P_Building_Dock.prefab",
                new Vector2Int(4, 4),
                500,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            CreateBuildingPrefab(
                "wonder",
                "Wonder",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Wonder_FirstAge_Level1.fbx",
                $"{BuildingsFolder}/P_Building_Wonder.prefab",
                new Vector2Int(6, 6),
                2500,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 180f, 0f)
            );

            CreateBuildingPrefab(
                "house_2",
                "House Variant 2",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Houses_FirstAge_2_Level1.fbx",
                $"{BuildingsFolder}/P_Building_House_2.prefab",
                new Vector2Int(3, 3),
                250,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 0f, 0f)
            );

            CreateBuildingPrefab(
                "house_3",
                "House Variant 3",
                "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Houses_FirstAge_3_Level1.fbx",
                $"{BuildingsFolder}/P_Building_House_3.prefab",
                new Vector2Int(3, 3),
                250,
                buildingLayer,
                ModelScaleFactor,
                new Vector3(-90f, 0f, 0f)
            );
        }

        // ──────────────────────────────────────────────────────────────────────
        // 3. KayKit Medieval Hexagon Buildings
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateKayKitBuildings(int buildingLayer)
        {
            const float scale = 2.5f;
            Vector3 rot = Vector3.zero;
            string baseFbx = "Assets/ThirdParty/KayKit_Medieval_Hexagon_Pack_1.0_FREE/Assets/fbx(unity)/buildings/red";

            CreateBuildingPrefab("kaykit_castle", "KayKit Castle", $"{baseFbx}/building_castle_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Castle.prefab", new Vector2Int(6, 6), 2000, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_church", "KayKit Church", $"{baseFbx}/building_church_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Church.prefab", new Vector2Int(4, 4), 700, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_tavern", "KayKit Tavern", $"{baseFbx}/building_tavern_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Tavern.prefab", new Vector2Int(4, 4), 600, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_watermill", "KayKit Watermill", $"{baseFbx}/building_watermill_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Watermill.prefab", new Vector2Int(4, 4), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_well", "KayKit Well", $"{baseFbx}/building_well_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Well.prefab", new Vector2Int(2, 2), 250, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_tower_a", "KayKit Guard Tower", $"{baseFbx}/building_tower_A_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Tower_A.prefab", new Vector2Int(2, 2), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_tower_b", "KayKit Round Tower", $"{baseFbx}/building_tower_B_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Tower_B.prefab", new Vector2Int(2, 2), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_tower_catapult", "KayKit Catapult Tower", $"{baseFbx}/building_tower_catapult_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Tower_Catapult.prefab", new Vector2Int(2, 2), 600, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_lumbermill", "KayKit Lumbermill", $"{baseFbx}/building_lumbermill_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Lumbermill.prefab", new Vector2Int(4, 4), 400, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_mine", "KayKit Mine", $"{baseFbx}/building_mine_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Mine.prefab", new Vector2Int(4, 4), 400, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_archery", "KayKit Archery Range", $"{baseFbx}/building_archeryrange_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_ArcheryRange.prefab", new Vector2Int(5, 5), 600, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_barracks", "KayKit Barracks", $"{baseFbx}/building_barracks_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Barracks.prefab", new Vector2Int(5, 5), 700, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_blacksmith", "KayKit Blacksmith", $"{baseFbx}/building_blacksmith_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Blacksmith.prefab", new Vector2Int(4, 4), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_house_a", "KayKit House A", $"{baseFbx}/building_home_A_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_House_A.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_house_b", "KayKit House B", $"{baseFbx}/building_home_B_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_House_B.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_windmill", "KayKit Windmill", $"{baseFbx}/building_windmill_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Windmill.prefab", new Vector2Int(4, 4), 400, buildingLayer, scale, rot);
            CreateBuildingPrefab("kaykit_market", "KayKit Market", $"{baseFbx}/building_market_red.fbx", $"{KayKitBuildingsFolder}/P_KayKit_Market.prefab", new Vector2Int(4, 4), 600, buildingLayer, scale, rot);
        }

        // ──────────────────────────────────────────────────────────────────────
        // 4. Medieval Village Pack Buildings
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateMedievalVillageBuildings(int buildingLayer)
        {
            const float scale = 100f;
            Vector3 rot = new Vector3(-90f, 180f, 0f);
            string baseFbx = "Assets/ThirdParty/Medieval Village Pack/Buildings/FBX";

            CreateBuildingPrefab("mv_inn", "Village Inn", $"{baseFbx}/Inn.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_Inn.prefab", new Vector2Int(5, 5), 800, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_mill", "Village Mill", $"{baseFbx}/Mill.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_Mill.prefab", new Vector2Int(4, 4), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_sawmill", "Village Sawmill", $"{baseFbx}/Sawmill.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_Sawmill.prefab", new Vector2Int(4, 4), 500, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_bell_tower", "Village Bell Tower", $"{baseFbx}/Bell_Tower.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_BellTower.prefab", new Vector2Int(3, 3), 550, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_house_1", "Village House 1", $"{baseFbx}/House_1.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_House_1.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_house_2", "Village House 2", $"{baseFbx}/House_2.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_House_2.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_house_3", "Village House 3", $"{baseFbx}/House_3.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_House_3.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
            CreateBuildingPrefab("mv_house_4", "Village House 4", $"{baseFbx}/House_4.fbx", $"{MedievalVillageBuildingsFolder}/P_MV_House_4.prefab", new Vector2Int(3, 3), 300, buildingLayer, scale, rot);
        }

        // ──────────────────────────────────────────────────────────────────────
        // 5. Resource Nodes & ResourceBits Items
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateResourceNodes(int resourceLayer)
        {
            // Core RTS Nodes
            CreateResourceNodePrefab("tree", "Tree", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Tree1.fbx", $"{NodesFolder}/P_Node_Tree.prefab", resourceLayer, 400f);
            CreateResourceNodePrefab("gold_mine", "Gold Mine", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Gold_1.fbx", $"{NodesFolder}/P_Node_GoldMine.prefab", resourceLayer, 500f);
            CreateResourceNodePrefab("gold_mine_2", "Gold Mine Deposit", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Gold_2.fbx", $"{ResourceNodesFolder}/P_Node_GoldMine_2.prefab", resourceLayer, 500f);
            CreateResourceNodePrefab("rock_quarry_1", "Stone Quarry", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Rock_1.fbx", $"{ResourceNodesFolder}/P_Node_RockQuarry_1.prefab", resourceLayer, 500f);
            CreateResourceNodePrefab("rock_quarry_2", "Stone Quarry Large", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Rock_2.fbx", $"{ResourceNodesFolder}/P_Node_RockQuarry_2.prefab", resourceLayer, 500f);

            // KayKit ResourceBits (Items, stacks, nuggets)
            const float resScale = 1.5f;
            Vector3 resRot = Vector3.zero;
            string resFbx = "Assets/ThirdParty/KayKit_ResourceBits_1.0_FREE/Assets/fbx(unity)";

            CreateResourceNodePrefab("res_gold_nuggets", "Gold Nuggets", $"{resFbx}/Gold_Nuggets.fbx", $"{ResourceNodesFolder}/P_Res_GoldNuggets.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_gold_stack", "Gold Bars Stack", $"{resFbx}/Gold_Bars_Stack_Medium.fbx", $"{ResourceNodesFolder}/P_Res_GoldBarsStack.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_iron_nuggets", "Iron Nuggets", $"{resFbx}/Iron_Nuggets.fbx", $"{ResourceNodesFolder}/P_Res_IronNuggets.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_iron_stack", "Iron Bars Stack", $"{resFbx}/Iron_Bars_Stack_Medium.fbx", $"{ResourceNodesFolder}/P_Res_IronBarsStack.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_wood_logs", "Wood Logs Stack", $"{resFbx}/Wood_Log_Stack.fbx", $"{ResourceNodesFolder}/P_Res_WoodLogs.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_wood_planks", "Wood Planks Stack", $"{resFbx}/Wood_Planks_Stack_Medium.fbx", $"{ResourceNodesFolder}/P_Res_WoodPlanks.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_stone_chunks", "Stone Chunks", $"{resFbx}/Stone_Chunks_Large.fbx", $"{ResourceNodesFolder}/P_Res_StoneChunks.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_stone_bricks", "Stone Bricks Stack", $"{resFbx}/Stone_Bricks_Stack_Medium.fbx", $"{ResourceNodesFolder}/P_Res_StoneBricks.prefab", resourceLayer, resScale, resRot);
            CreateResourceNodePrefab("res_fuel_barrels", "Fuel Barrels", $"{resFbx}/Fuel_A_Barrels.fbx", $"{ResourceNodesFolder}/P_Res_FuelBarrels.prefab", resourceLayer, resScale, resRot);
        }

        // ──────────────────────────────────────────────────────────────────────
        // 6. Nature Nodes & Environment (Trees, Rocks, Vegetation)
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateNatureNodes(int resourceLayer)
        {
            string natureFbx = "Assets/ThirdParty/Stylized Nature MegaKit[Standard]/FBX (Unity)";

            CreateResourceNodePrefab("nature_common_tree_1", "Common Tree 1", $"{natureFbx}/CommonTree_1.fbx", $"{NatureNodesFolder}/P_Nature_CommonTree_1.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_common_tree_2", "Common Tree 2", $"{natureFbx}/CommonTree_2.fbx", $"{NatureNodesFolder}/P_Nature_CommonTree_2.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_common_tree_3", "Common Tree 3", $"{natureFbx}/CommonTree_3.fbx", $"{NatureNodesFolder}/P_Nature_CommonTree_3.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_dead_tree_1", "Dead Tree", $"{natureFbx}/DeadTree_1.fbx", $"{NatureNodesFolder}/P_Nature_DeadTree_1.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_pine_1", "Pine Tree 1", $"{natureFbx}/Pine_1.fbx", $"{NatureNodesFolder}/P_Nature_Pine_1.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_pine_2", "Pine Tree 2", $"{natureFbx}/Pine_2.fbx", $"{NatureNodesFolder}/P_Nature_Pine_2.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_twisted_tree_1", "Twisted Tree", $"{natureFbx}/TwistedTree_1.fbx", $"{NatureNodesFolder}/P_Nature_TwistedTree_1.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_rock_1", "Mossy Boulder 1", $"{natureFbx}/Rock_Medium_1.fbx", $"{NatureNodesFolder}/P_Nature_Rock_1.prefab", resourceLayer, 1.5f, Vector3.zero);
            CreateResourceNodePrefab("nature_rock_2", "Mossy Boulder 2", $"{natureFbx}/Rock_Medium_2.fbx", $"{NatureNodesFolder}/P_Nature_Rock_2.prefab", resourceLayer, 1.5f, Vector3.zero);
            CreateResourceNodePrefab("nature_bush", "Common Bush", $"{natureFbx}/Bush_Common.fbx", $"{NatureNodesFolder}/P_Nature_Bush.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_flowers", "Flower Patch", $"{natureFbx}/Flower_3_Group.fbx", $"{NatureNodesFolder}/P_Nature_FlowerGroup.prefab", resourceLayer, 1.0f, Vector3.zero);
            CreateResourceNodePrefab("nature_mushroom", "Mushroom Cluster", $"{natureFbx}/Mushroom_Common.fbx", $"{NatureNodesFolder}/P_Nature_Mushroom.prefab", resourceLayer, 1.0f, Vector3.zero);

            // Additional Fantasy RTS Trees
            CreateResourceNodePrefab("node_pine_tree", "Pine Tree", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_PineTree.fbx", $"{NatureNodesFolder}/P_Node_PineTree.prefab", resourceLayer, 400f, new Vector3(-90f, 0f, 0f));
            CreateResourceNodePrefab("node_tree_2", "Oak Tree", "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Resource_Tree2.fbx", $"{NatureNodesFolder}/P_Node_Tree_2.prefab", resourceLayer, 400f, new Vector3(-90f, 0f, 0f));
        }

        // ──────────────────────────────────────────────────────────────────────
        // 7. Medieval Village Props
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateProps()
        {
            string propsFbx = "Assets/ThirdParty/Medieval Village Pack/Props/FBX";
            const float scale = 100f;
            Vector3 rot = new Vector3(-90f, 180f, 0f);

            CreatePropPrefab("prop_well", "Village Well", $"{propsFbx}/Well.fbx", $"{PropsFolder}/P_Prop_Well.prefab", scale, rot);
            CreatePropPrefab("prop_bonfire", "Campfire", $"{propsFbx}/Bonfire_Lit.fbx", $"{PropsFolder}/P_Prop_Bonfire.prefab", scale, rot);
            CreatePropPrefab("prop_cart", "Wooden Cart", $"{propsFbx}/Cart.fbx", $"{PropsFolder}/P_Prop_Cart.prefab", scale, rot);
            CreatePropPrefab("prop_gazebo", "Gazebo", $"{propsFbx}/Gazebo.fbx", $"{PropsFolder}/P_Prop_Gazebo.prefab", scale, rot);
            CreatePropPrefab("prop_market_stand_1", "Market Stand 1", $"{propsFbx}/MarketStand_1.fbx", $"{PropsFolder}/P_Prop_MarketStand_1.prefab", scale, rot);
            CreatePropPrefab("prop_market_stand_2", "Market Stand 2", $"{propsFbx}/MarketStand_2.fbx", $"{PropsFolder}/P_Prop_MarketStand_2.prefab", scale, rot);
            CreatePropPrefab("prop_barrel", "Wood Barrel", $"{propsFbx}/Barrel.fbx", $"{PropsFolder}/P_Prop_Barrel.prefab", scale, rot);
            CreatePropPrefab("prop_crate", "Wood Crate", $"{propsFbx}/Crate.fbx", $"{PropsFolder}/P_Prop_Crate.prefab", scale, rot);
            CreatePropPrefab("prop_hay", "Hay Bale", $"{propsFbx}/Hay.fbx", $"{PropsFolder}/P_Prop_Hay.prefab", scale, rot);
            CreatePropPrefab("prop_bench", "Wood Bench", $"{propsFbx}/Bench_1.fbx", $"{PropsFolder}/P_Prop_Bench.prefab", scale, rot);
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

            // 1. Main (AoE) Buildings (12)
            LinkBuilding(manager, "town_center", "Town Center", $"{BuildingsFolder}/P_Building_TownCenter.prefab", Key.T, 350, new Vector2Int(6, 6), "Main");
            LinkBuilding(manager, "barracks", "Barracks", $"{BuildingsFolder}/P_Building_Barracks.prefab", Key.B, 150, new Vector2Int(5, 5), "Main");
            LinkBuilding(manager, "archery_range", "Archery Range", $"{BuildingsFolder}/P_Building_ArcheryRange.prefab", Key.R, 175, new Vector2Int(5, 5), "Main");
            LinkBuilding(manager, "stable", "Stable", $"{BuildingsFolder}/P_Building_Stable.prefab", Key.V, 175, new Vector2Int(5, 5), "Main");
            LinkBuilding(manager, "house", "House", $"{BuildingsFolder}/P_Building_House.prefab", Key.H, 50, new Vector2Int(3, 3), "Main");
            LinkBuilding(manager, "farm", "Farm", $"{BuildingsFolder}/P_Building_Farm.prefab", Key.F, 60, new Vector2Int(3, 3), "Main");
            LinkBuilding(manager, "lumber_camp", "Lumber Camp", $"{BuildingsFolder}/P_Building_LumberCamp.prefab", Key.L, 60, new Vector2Int(3, 3), "Main");
            LinkBuilding(manager, "mining_camp", "Mining Camp", $"{BuildingsFolder}/P_Building_MiningCamp.prefab", Key.M, 60, new Vector2Int(3, 3), "Main");
            LinkBuilding(manager, "watch_tower", "Watch Tower", $"{BuildingsFolder}/P_Building_WatchTower.prefab", Key.P, 100, new Vector2Int(2, 2), "Main");
            LinkBuilding(manager, "market", "Market", $"{BuildingsFolder}/P_Building_Market.prefab", Key.K, 150, new Vector2Int(4, 4), "Main");
            LinkBuilding(manager, "blacksmith", "Blacksmith", $"{BuildingsFolder}/P_Building_Blacksmith.prefab", Key.N, 150, new Vector2Int(4, 4), "Main");
            LinkBuilding(manager, "windmill", "Windmill", $"{BuildingsFolder}/P_Building_Windmill.prefab", Key.I, 100, new Vector2Int(3, 3), "Main");

            // 2. KayKit Medieval Hexagon Buildings (17)
            LinkBuilding(manager, "kaykit_castle", "KayKit Castle", $"{KayKitBuildingsFolder}/P_KayKit_Castle.prefab", Key.None, 400, new Vector2Int(6, 6), "KayKit");
            LinkBuilding(manager, "kaykit_church", "KayKit Church", $"{KayKitBuildingsFolder}/P_KayKit_Church.prefab", Key.None, 200, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_tavern", "KayKit Tavern", $"{KayKitBuildingsFolder}/P_KayKit_Tavern.prefab", Key.None, 150, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_watermill", "KayKit Watermill", $"{KayKitBuildingsFolder}/P_KayKit_Watermill.prefab", Key.None, 120, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_well", "KayKit Well", $"{KayKitBuildingsFolder}/P_KayKit_Well.prefab", Key.None, 50, new Vector2Int(2, 2), "KayKit");
            LinkBuilding(manager, "kaykit_tower_a", "KayKit Guard Tower", $"{KayKitBuildingsFolder}/P_KayKit_Tower_A.prefab", Key.None, 100, new Vector2Int(2, 2), "KayKit");
            LinkBuilding(manager, "kaykit_tower_b", "KayKit Round Tower", $"{KayKitBuildingsFolder}/P_KayKit_Tower_B.prefab", Key.None, 100, new Vector2Int(2, 2), "KayKit");
            LinkBuilding(manager, "kaykit_tower_catapult", "KayKit Catapult Tower", $"{KayKitBuildingsFolder}/P_KayKit_Tower_Catapult.prefab", Key.None, 150, new Vector2Int(2, 2), "KayKit");
            LinkBuilding(manager, "kaykit_lumbermill", "KayKit Lumbermill", $"{KayKitBuildingsFolder}/P_KayKit_Lumbermill.prefab", Key.None, 100, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_mine", "KayKit Mine", $"{KayKitBuildingsFolder}/P_KayKit_Mine.prefab", Key.None, 100, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_archery", "KayKit Archery", $"{KayKitBuildingsFolder}/P_KayKit_ArcheryRange.prefab", Key.None, 150, new Vector2Int(5, 5), "KayKit");
            LinkBuilding(manager, "kaykit_barracks", "KayKit Barracks", $"{KayKitBuildingsFolder}/P_KayKit_Barracks.prefab", Key.None, 150, new Vector2Int(5, 5), "KayKit");
            LinkBuilding(manager, "kaykit_blacksmith", "KayKit Blacksmith", $"{KayKitBuildingsFolder}/P_KayKit_Blacksmith.prefab", Key.None, 150, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_house_a", "KayKit House A", $"{KayKitBuildingsFolder}/P_KayKit_House_A.prefab", Key.None, 50, new Vector2Int(3, 3), "KayKit");
            LinkBuilding(manager, "kaykit_house_b", "KayKit House B", $"{KayKitBuildingsFolder}/P_KayKit_House_B.prefab", Key.None, 50, new Vector2Int(3, 3), "KayKit");
            LinkBuilding(manager, "kaykit_windmill", "KayKit Windmill", $"{KayKitBuildingsFolder}/P_KayKit_Windmill.prefab", Key.None, 100, new Vector2Int(4, 4), "KayKit");
            LinkBuilding(manager, "kaykit_market", "KayKit Market", $"{KayKitBuildingsFolder}/P_KayKit_Market.prefab", Key.None, 150, new Vector2Int(4, 4), "KayKit");

            // 3. Medieval Village Pack Buildings (8)
            LinkBuilding(manager, "mv_inn", "Village Inn", $"{MedievalVillageBuildingsFolder}/P_MV_Inn.prefab", Key.None, 250, new Vector2Int(5, 5), "Village");
            LinkBuilding(manager, "mv_mill", "Village Mill", $"{MedievalVillageBuildingsFolder}/P_MV_Mill.prefab", Key.None, 120, new Vector2Int(4, 4), "Village");
            LinkBuilding(manager, "mv_sawmill", "Village Sawmill", $"{MedievalVillageBuildingsFolder}/P_MV_Sawmill.prefab", Key.None, 120, new Vector2Int(4, 4), "Village");
            LinkBuilding(manager, "mv_bell_tower", "Village Bell Tower", $"{MedievalVillageBuildingsFolder}/P_MV_BellTower.prefab", Key.None, 150, new Vector2Int(3, 3), "Village");
            LinkBuilding(manager, "mv_house_1", "Village House 1", $"{MedievalVillageBuildingsFolder}/P_MV_House_1.prefab", Key.None, 60, new Vector2Int(3, 3), "Village");
            LinkBuilding(manager, "mv_house_2", "Village House 2", $"{MedievalVillageBuildingsFolder}/P_MV_House_2.prefab", Key.None, 60, new Vector2Int(3, 3), "Village");
            LinkBuilding(manager, "mv_house_3", "Village House 3", $"{MedievalVillageBuildingsFolder}/P_MV_House_3.prefab", Key.None, 60, new Vector2Int(3, 3), "Village");
            LinkBuilding(manager, "mv_house_4", "Village House 4", $"{MedievalVillageBuildingsFolder}/P_MV_House_4.prefab", Key.None, 60, new Vector2Int(3, 3), "Village");

            // 4. Ultimate Fantasy RTS Extra Buildings (5)
            LinkBuilding(manager, "temple", "Temple", $"{BuildingsFolder}/P_Building_Temple.prefab", Key.None, 200, new Vector2Int(4, 4), "Fantasy");
            LinkBuilding(manager, "dock", "Dock", $"{BuildingsFolder}/P_Building_Dock.prefab", Key.None, 150, new Vector2Int(4, 4), "Fantasy");
            LinkBuilding(manager, "wonder", "Wonder", $"{BuildingsFolder}/P_Building_Wonder.prefab", Key.None, 500, new Vector2Int(6, 6), "Fantasy");
            LinkBuilding(manager, "house_2", "House Var 2", $"{BuildingsFolder}/P_Building_House_2.prefab", Key.None, 50, new Vector2Int(3, 3), "Fantasy");
            LinkBuilding(manager, "house_3", "House Var 3", $"{BuildingsFolder}/P_Building_House_3.prefab", Key.None, 50, new Vector2Int(3, 3), "Fantasy");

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

            var angleProp = so.FindProperty("fixedPlacementYAngle");
            if (angleProp != null)
            {
                angleProp.floatValue = -45.0f;
            }

            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(managerGo);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(managerGo.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

            Debug.Log("[RTSPrefabBuilder] BuildingPlacementManager configured with full catalog in current scene!");
        }

        private static void LinkBuilding(BuildingPlacementManager manager, string id, string name, string prefabPath, Key hotkey, int woodCost, Vector2Int size, string category = "Main")
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[RTSPrefabBuilder] Cannot link building '{id}': Prefab not found at {prefabPath}");
                return;
            }

            var entry = new BuildingPlacementEntry
            {
                buildingId = id,
                displayName = name,
                prefab = prefab,
                hotkey = hotkey,
                woodCost = woodCost,
                size = size,
                category = category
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
            int layer,
            float scaleFactor = ModelScaleFactor,
            Vector3? visualRot = null)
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
            visualGo.transform.localRotation = Quaternion.Euler(visualRot ?? new Vector3(-90f, 0f, 0f));
            visualGo.transform.localScale = Vector3.one * scaleFactor;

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

            // Selectable & Indicator child
            var sel = rootGo.AddComponent<Selectable>();
            var indGo = new GameObject("SelectionIndicator");
            indGo.transform.SetParent(rootGo.transform, false);
            var ind = indGo.AddComponent<SelectionIndicator>();

            // Building gameplay component
            var buildingComp = rootGo.AddComponent<Building>();
            buildingComp.Initialize(buildingId, buildingName, hp, size);

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSPrefabBuilder] Created Centered Building Prefab: {targetPrefabPath} (Bounds: {finalBounds.size})");
        }

        private static void CreateResourceNodePrefab(
            string nodeId,
            string nodeName,
            string fbxPath,
            string targetPrefabPath,
            int layer,
            float scaleFactor,
            Vector3? visualRot = null)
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
            visualGo.transform.localRotation = Quaternion.Euler(visualRot ?? new Vector3(-90f, 0f, 0f));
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
            var resourceComp = rootGo.AddComponent<ResourceNode>();
            ResourceType rType = ResourceType.Wood;
            string lowerId = nodeId.ToLowerInvariant();
            if (lowerId.Contains("gold") || lowerId.Contains("mine") || lowerId.Contains("coin") || lowerId.Contains("iron"))
            {
                rType = ResourceType.Gold;
            }
            else if (lowerId.Contains("bush") || lowerId.Contains("berry") || lowerId.Contains("food") || lowerId.Contains("mushroom") || lowerId.Contains("crop"))
            {
                rType = ResourceType.Food;
            }

            int defaultAmount = rType == ResourceType.Wood ? 100 : rType == ResourceType.Food ? 200 : 800;
            float defaultRate = rType == ResourceType.Wood ? 1.0f : rType == ResourceType.Food ? 1.1f : 0.7f;
            resourceComp.Initialize(nodeId, rType, defaultAmount, defaultRate, false);

            rootGo.AddComponent<Selectable>();

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSPrefabBuilder] Created Centered Resource Prefab: {targetPrefabPath} (Bounds: {finalBounds.size})");
        }

        private static void CreatePropPrefab(
            string propId,
            string propName,
            string fbxPath,
            string targetPrefabPath,
            float scaleFactor,
            Vector3? visualRot = null)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null)
            {
                Debug.LogWarning($"[RTSPrefabBuilder] Model not found at: {fbxPath}");
                return;
            }

            string prefabName = Path.GetFileNameWithoutExtension(targetPrefabPath);
            var rootGo = new GameObject(prefabName);

            var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
            visualGo.name = "Visual";
            visualGo.transform.localRotation = Quaternion.Euler(visualRot ?? new Vector3(-90f, 0f, 0f));
            visualGo.transform.localScale = Vector3.one * scaleFactor;

            CenterVisualAtOrigin(visualGo, rootGo.transform);

            Bounds finalBounds = CalculateCombinedBounds(visualGo, rootGo.transform.position);

            var boxCol = rootGo.AddComponent<BoxCollider>();
            boxCol.center = finalBounds.center;
            boxCol.size = finalBounds.size;

            rootGo.AddComponent<Selectable>();

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSPrefabBuilder] Created Centered Prop Prefab: {targetPrefabPath}");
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
            EnsureFolder(BuildingsFolder);
            EnsureFolder(KayKitBuildingsFolder);
            EnsureFolder(MedievalVillageBuildingsFolder);
            EnsureFolder(NodesFolder);
            EnsureFolder(ResourceNodesFolder);
            EnsureFolder(NatureNodesFolder);
            EnsureFolder(PropsFolder);
            EnsureFolder(UnitsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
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
