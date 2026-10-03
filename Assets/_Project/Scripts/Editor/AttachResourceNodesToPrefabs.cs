using System.IO;
using System.Linq;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Editor
{
    [InitializeOnLoad]
    public static class AttachResourceNodesToPrefabs
    {
        static AttachResourceNodesToPrefabs()
        {
            EditorApplication.delayCall += EnsureAllNodePrefabsHaveResourceNode;
            EditorApplication.delayCall += EnsureAllBuildingPrefabsConfigured;
        }

        [MenuItem("Tools/Emberfront/Ensure Resource Node Components on Prefabs", priority = 22)]
        public static void EnsureAllNodePrefabsHaveResourceNode()
        {
            string nodesPath = "Assets/_Project/Prefabs/Nodes";
            if (!Directory.Exists(nodesPath)) return;

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { nodesPath });
            int modifiedCount = 0;

            foreach (var guid in prefabGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();

                GameObject contents = PrefabUtility.LoadPrefabContents(assetPath);
                if (contents == null) continue;

                bool modified = false;

                // Ensure Selectable
                if (contents.GetComponent<Selectable>() == null)
                {
                    contents.AddComponent<Selectable>();
                    modified = true;
                }

                // Check or add ResourceNode
                var resourceNode = contents.GetComponent<ResourceNode>();
                if (resourceNode == null)
                {
                    resourceNode = contents.AddComponent<ResourceNode>();
                    modified = true;
                }

                // Determine resource type and parameters from filename
                ResourceType rType = ResourceType.Wood;
                string defId = "tree";
                int amount = 100;
                float rate = 1.0f;

                if (fileName.Contains("gold") || fileName.Contains("mine") || fileName.Contains("iron"))
                {
                    rType = ResourceType.Gold;
                    defId = "gold_mine";
                    amount = 800;
                    rate = 0.7f;
                }
                else if (fileName.Contains("bush") || fileName.Contains("berry") || fileName.Contains("food") || fileName.Contains("mushroom"))
                {
                    rType = ResourceType.Food;
                    defId = "berry_bush";
                    amount = 200;
                    rate = 1.1f;
                }
                else
                {
                    rType = ResourceType.Wood;
                    defId = "tree";
                    amount = 100;
                    rate = 1.0f;
                }

                resourceNode.Initialize(defId, rType, amount, rate, false);

                // Ensure Collider
                var col = contents.GetComponent<Collider>();
                if (col == null)
                {
                    var sphere = contents.AddComponent<SphereCollider>();
                    sphere.radius = 1.0f;
                    sphere.center = Vector3.up * 1.0f;
                    modified = true;
                }

                // Ensure NavMeshObstacle
                var obstacle = contents.GetComponent<NavMeshObstacle>();
                if (obstacle == null)
                {
                    obstacle = contents.AddComponent<NavMeshObstacle>();
                    obstacle.carving = true;
                    obstacle.carveOnlyStationary = false;
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.center = Vector3.up * 1.0f;
                    obstacle.size = new Vector3(2.0f, 2.0f, 2.0f);
                    modified = true;
                }

                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(contents, assetPath);
                    modifiedCount++;
                }

                PrefabUtility.UnloadPrefabContents(contents);
            }

            if (modifiedCount > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log($"[AttachResourceNodesToPrefabs] Successfully configured ResourceNode on {modifiedCount} prefabs in {nodesPath}");
            }
        }

        [MenuItem("Tools/Emberfront/Ensure Building Components on Prefabs", priority = 23)]
        public static void EnsureAllBuildingPrefabsConfigured()
        {
            // Town Center
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/P_Building_TownCenter.prefab", 
                "town_center", "Town Center", 1500, new Vector2Int(6, 6), new[] { "worker" }, isTownCenter: true);

            // Barracks
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/P_Building_Barracks.prefab", 
                "barracks", "Barracks", 700, new Vector2Int(5, 5), new[] { "spearman", "swordsman" });

            // Archery Range
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/P_Building_ArcheryRange.prefab", 
                "archery_range", "Archery Range", 600, new Vector2Int(5, 5), new[] { "archer" });

            // Stable
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/P_Building_Stable.prefab", 
                "stable", "Stable", 650, new Vector2Int(5, 5), new[] { "cavalry", "knight" });

            // KayKit Barracks
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/KayKit/P_KayKit_Barracks.prefab", 
                "kaykit_barracks", "KayKit Barracks", 700, new Vector2Int(5, 5), new[] { "spearman", "swordsman" });

            // KayKit Archery Range
            ConfigureProductionBuilding("Assets/_Project/Prefabs/Buildings/KayKit/P_KayKit_ArcheryRange.prefab", 
                "kaykit_archery", "KayKit Archery Range", 600, new Vector2Int(5, 5), new[] { "archer" });
        }

        private static void ConfigureProductionBuilding(string prefabPath, string buildingId, string buildingName, int hp, Vector2Int size, string[] trainable, bool isTownCenter = false)
        {
            if (!File.Exists(prefabPath)) return;
            var contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (contents == null) return;

            bool modified = false;

            if (contents.GetComponent<Selectable>() == null)
            {
                contents.AddComponent<Selectable>();
                modified = true;
            }

            var building = contents.GetComponent<Building>();
            if (building == null)
            {
                building = contents.AddComponent<Building>();
                modified = true;
            }
            building.Initialize(buildingId, buildingName, hp, size);
            building.SetOwner(PlayerSlot.P1);

            if (isTownCenter)
            {
                var dropoff = contents.GetComponent<DropoffPoint>();
                if (dropoff == null)
                {
                    dropoff = contents.AddComponent<DropoffPoint>();
                    modified = true;
                }
                dropoff.Configure(PlayerSlot.P1, wood: true, food: true, gold: true, distance: 4.5f);
            }

            var queue = contents.GetComponent<ProductionQueue>();
            if (queue == null)
            {
                queue = contents.AddComponent<ProductionQueue>();
                modified = true;
            }
            queue.SetOwner(PlayerSlot.P1);

            var soQueue = new SerializedObject(queue);
            var propTrainable = soQueue.FindProperty("trainableUnits");
            if (propTrainable != null)
            {
                propTrainable.ClearArray();
                for (int i = 0; i < trainable.Length; i++)
                {
                    propTrainable.InsertArrayElementAtIndex(i);
                    propTrainable.GetArrayElementAtIndex(i).stringValue = trainable[i];
                }
                soQueue.ApplyModifiedPropertiesWithoutUndo();
                modified = true;
            }

            var rally = contents.GetComponent<RallyPoint>();
            if (rally == null)
            {
                contents.AddComponent<RallyPoint>();
                modified = true;
            }

            if (modified)
            {
                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                Debug.Log($"[AttachResourceNodesToPrefabs] Successfully updated {Path.GetFileName(prefabPath)} with ProductionQueue and RallyPoint");
            }

            PrefabUtility.UnloadPrefabContents(contents);
        }

        [MenuItem("Tools/Emberfront/Spawn Economy Test Setup in Current Scene", priority = 24)]
        public static void SpawnEconomyTestSetup()
        {
            EnsureAllNodePrefabsHaveResourceNode();
            EnsureAllBuildingPrefabsConfigured();

            var existing = GameObject.Find("Economy_Test_Setup");
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
            }

            var root = new GameObject("Economy_Test_Setup");
            Undo.RegisterCreatedObjectUndo(root, "Spawn Economy Test Setup");

            Vector3 baseCenter = new Vector3(50f, 0f, 30f);
            if (Terrain.activeTerrain != null)
            {
                baseCenter.y = Terrain.activeTerrain.SampleHeight(baseCenter);
            }

            // 1. Town Center
            var tcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Buildings/P_Building_TownCenter.prefab");
            if (tcPrefab != null)
            {
                var tc = (GameObject)PrefabUtility.InstantiatePrefab(tcPrefab, root.transform);
                tc.transform.position = baseCenter;
                tc.transform.rotation = Quaternion.identity;

                var dropoff = tc.GetComponent<DropoffPoint>() ?? tc.AddComponent<DropoffPoint>();
                dropoff.Configure(PlayerSlot.P1, wood: true, food: true, gold: true, distance: 4.5f);

                var queue = tc.GetComponent<ProductionQueue>() ?? tc.AddComponent<ProductionQueue>();
                queue.SetOwner(PlayerSlot.P1);

                if (tc.GetComponent<RallyPoint>() == null) tc.AddComponent<RallyPoint>();
            }

            // 2. 4 Worker Peasants
            var workerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Units/P_Unit_Worker.prefab");
            if (workerPrefab == null)
            {
                workerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantMale.prefab");
            }
            if (workerPrefab != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    var worker = (GameObject)PrefabUtility.InstantiatePrefab(workerPrefab, root.transform);
                    Vector3 workerPos = baseCenter + new Vector3((i - 1.5f) * 2.0f, 0f, -6.5f);
                    if (NavMesh.SamplePosition(workerPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
                    {
                        workerPos = hit.position;
                    }
                    worker.transform.position = workerPos;
                    worker.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

                    var unit = worker.GetComponent<Unit>();
                    if (unit != null)
                    {
                        unit.Initialize("worker", "Worker", UnitRole.Worker, hp: 40, damage: 3, speed: 3.0f, PlayerSlot.P1);
                        if (worker.GetComponent<WorkerBuilder>() == null) worker.AddComponent<WorkerBuilder>();
                        if (worker.GetComponent<Gatherer>() == null) worker.AddComponent<Gatherer>();
                    }
                }
            }

            // 3. Cluster of Trees (West)
            var treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Nodes/P_Node_Tree.prefab");
            if (treePrefab != null)
            {
                Vector3[] treeOffsets = new[]
                {
                    new Vector3(-14f, 0f, 0f),
                    new Vector3(-17f, 0f, 3f),
                    new Vector3(-18f, 0f, -3f),
                    new Vector3(-13f, 0f, 5f)
                };

                for (int i = 0; i < treeOffsets.Length; i++)
                {
                    var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, root.transform);
                    Vector3 pos = baseCenter + treeOffsets[i];
                    if (Terrain.activeTerrain != null) pos.y = Terrain.activeTerrain.SampleHeight(pos);
                    tree.transform.position = pos;
                }
            }

            // 4. Berry Bush (North)
            var bushPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Nodes/Nature/P_Nature_Bush.prefab");
            if (bushPrefab != null)
            {
                var bush = (GameObject)PrefabUtility.InstantiatePrefab(bushPrefab, root.transform);
                Vector3 bushPos = baseCenter + new Vector3(0f, 0f, 15f);
                if (Terrain.activeTerrain != null) bushPos.y = Terrain.activeTerrain.SampleHeight(bushPos);
                bush.transform.position = bushPos;
            }

            // 5. Gold Mine (East)
            var goldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Nodes/P_Node_GoldMine.prefab");
            if (goldPrefab != null)
            {
                var gold = (GameObject)PrefabUtility.InstantiatePrefab(goldPrefab, root.transform);
                Vector3 goldPos = baseCenter + new Vector3(16f, 0f, 2f);
                if (Terrain.activeTerrain != null) goldPos.y = Terrain.activeTerrain.SampleHeight(goldPos);
                gold.transform.position = goldPos;
            }

            // 6. Ensure ResourceHUD and ProductionUI exist in scene
            var existingHud = Object.FindAnyObjectByType<ResourceHUD>();
            if (existingHud == null)
            {
                var hudGo = new GameObject("ResourceHUD");
                hudGo.transform.SetParent(root.transform);
                hudGo.AddComponent<ResourceHUD>();
                hudGo.AddComponent<ProductionUI>();
            }
            else
            {
                if (existingHud.GetComponent<ProductionUI>() == null)
                {
                    existingHud.gameObject.AddComponent<ProductionUI>();
                }
            }
            ProductionUI.EnsureExists();

            // Refresh PlayerState population count
            if (PlayerState.Local != null)
            {
                PlayerState.Local.RecalculatePopulation();
            }

            Debug.Log("[AttachResourceNodesToPrefabs] Successfully spawned Economy Test Setup (Town Center, 4 Workers, Trees, Bush, Gold Mine, Resource HUD, and Production UI)!");
        }

        [MenuItem("Tools/Emberfront/Spawn Combat Battle Arena in Current Scene", priority = 25)]
        public static void SpawnCombatBattleArena()
        {
            var existing = GameObject.Find("Combat_Battle_Arena");
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
            }

            var root = new GameObject("Combat_Battle_Arena");
            Undo.RegisterCreatedObjectUndo(root, "Spawn Combat Battle Arena");

            Vector3 center = new Vector3(45f, 0f, 40f);
            if (Terrain.activeTerrain != null)
            {
                center.y = Terrain.activeTerrain.SampleHeight(center);
            }

            // 1. Player Army (P1) - West side
            string advPath = "Assets/_Project/Prefabs/Units/Adventurers";
            var knightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{advPath}/P_Unit_Knight.prefab");
            var barbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{advPath}/P_Unit_Barbarian.prefab");
            var rangerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{advPath}/P_Unit_Ranger.prefab");
            var magePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{advPath}/P_Unit_Mage.prefab");

            SpawnUnitAt(knightPrefab, root.transform, center + new Vector3(-8f, 0f, 2f), PlayerSlot.P1, "knight", "Knight", UnitRole.Melee, 180, 15, 4.0f, 1.8f);
            SpawnUnitAt(barbPrefab, root.transform, center + new Vector3(-8f, 0f, -2f), PlayerSlot.P1, "barbarian", "Barbarian", UnitRole.Melee, 160, 18, 4.5f, 1.8f);
            SpawnUnitAt(rangerPrefab, root.transform, center + new Vector3(-12f, 0f, 3f), PlayerSlot.P1, "archer", "Ranger (Archer)", UnitRole.Ranged, 80, 14, 4.8f, 9.0f);
            SpawnUnitAt(rangerPrefab, root.transform, center + new Vector3(-12f, 0f, -3f), PlayerSlot.P1, "archer", "Ranger (Archer)", UnitRole.Ranged, 80, 14, 4.8f, 9.0f);
            SpawnUnitAt(magePrefab, root.transform, center + new Vector3(-15f, 0f, 0f), PlayerSlot.P1, "mage", "Mage (Fireball)", UnitRole.Mage, 75, 24, 4.2f, 8.5f);

            // 2. Enemy Army (P2) - East side
            string skelPath = "Assets/_Project/Prefabs/Units/Skeletons";
            var skelWarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{skelPath}/P_Unit_SkeletonWarrior.prefab");
            var skelMagePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{skelPath}/P_Unit_SkeletonMage.prefab");
            var skelRogPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{skelPath}/P_Unit_SkeletonRogue.prefab");
            var wolfPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Units/Animals/P_Unit_Animal_wolf.prefab");

            SpawnUnitAt(skelWarPrefab, root.transform, center + new Vector3(8f, 0f, 3f), PlayerSlot.P2, "skeleton_warrior", "Skeleton Warrior", UnitRole.Melee, 120, 12, 3.8f, 1.8f);
            SpawnUnitAt(skelWarPrefab, root.transform, center + new Vector3(8f, 0f, -3f), PlayerSlot.P2, "skeleton_warrior", "Skeleton Warrior", UnitRole.Melee, 120, 12, 3.8f, 1.8f);
            SpawnUnitAt(skelRogPrefab, root.transform, center + new Vector3(9f, 0f, 0f), PlayerSlot.P2, "skeleton_rogue", "Skeleton Rogue", UnitRole.Melee, 90, 16, 5.0f, 1.6f);
            SpawnUnitAt(skelMagePrefab, root.transform, center + new Vector3(13f, 0f, 1.5f), PlayerSlot.P2, "skeleton_mage", "Skeleton Mage", UnitRole.Mage, 70, 22, 4.0f, 8.0f);
            SpawnUnitAt(wolfPrefab, root.transform, center + new Vector3(6f, 0f, -6f), PlayerSlot.None, "wolf", "Dire Wolf", UnitRole.Beast, 85, 14, 5.2f, 1.5f);

            // 3. Enemy Outpost / Barracks (Targetable Building)
            var barracksPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Buildings/P_Building_Barracks.prefab");
            if (barracksPrefab != null)
            {
                var enemyBldg = (GameObject)PrefabUtility.InstantiatePrefab(barracksPrefab, root.transform);
                Vector3 bldgPos = center + new Vector3(18f, 0f, -2f);
                if (Terrain.activeTerrain != null) bldgPos.y = Terrain.activeTerrain.SampleHeight(bldgPos);
                enemyBldg.transform.position = bldgPos;
                enemyBldg.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

                var building = enemyBldg.GetComponent<Building>() ?? enemyBldg.AddComponent<Building>();
                building.Initialize("barracks", "Enemy Barracks", 800, new Vector2Int(5, 5));
                building.SetOwner(PlayerSlot.P2);
            }

            Debug.Log("[AttachResourceNodesToPrefabs] Successfully spawned Combat Battle Arena with Player Squad (Knights, Archers, Mage) vs Enemy Skeletons, Wolves, and Outpost!");
        }

        private static void SpawnUnitAt(GameObject prefab, Transform parent, Vector3 targetPos, PlayerSlot owner, string id, string name, UnitRole role, int hp, int damage, float speed, float range)
        {
            if (prefab == null) return;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            {
                targetPos = hit.position;
            }
            go.transform.position = targetPos;
            go.transform.rotation = owner == PlayerSlot.P1 ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.Euler(0f, -90f, 0f);

            var unit = go.GetComponent<Unit>() ?? go.AddComponent<Unit>();
            unit.Initialize(id, name, role, hp, damage, speed, owner, range: range, cooldown: 1.2f, unitArmor: role == UnitRole.Melee ? 2 : 0);

            var combat = go.GetComponent<UnitCombat>() ?? go.AddComponent<UnitCombat>();
            var healthBar = go.GetComponent<UnitHealthBar>() ?? go.AddComponent<UnitHealthBar>();
        }
    }
}

