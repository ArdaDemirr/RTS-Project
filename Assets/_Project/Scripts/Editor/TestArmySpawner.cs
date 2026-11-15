using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Editor
{
    public static class TestArmySpawner
    {
        private const string RootName = "TestEntities";

        [MenuItem("Emberfront/Combat/Spawn Test Armies In Scene")]
        public static void SpawnTestArmies()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.name != "map_childroom")
            {
                var scenePath = "Assets/_Project/Scenes/map_childroom.unity";
                scene = EditorSceneManager.OpenScene(scenePath);
            }

            // Remove existing TestEntities if present
            var existing = GameObject.Find(RootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            var rootGo = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(rootGo, "Spawn Test Armies");

            // Open plain coordinates far from both Town Centers:
            // P1 TC is at (175, 41) [South], P2 TC is at (105, 334) [North]
            // We place the battlefield in the central-east open clearing:
            // P1 base at Z = 168 (facing North), P2 base at Z = 212 (facing South)
            Vector3 p1Center = new Vector3(170f, 0f, 168f);
            Vector3 p2Center = new Vector3(170f, 0f, 212f);

            var p1Group = new GameObject("P1_Test_Army");
            p1Group.transform.SetParent(rootGo.transform, false);

            var p2Group = new GameObject("P2_Test_Army");
            p2Group.transform.SetParent(rootGo.transform, false);

            // Unit Prefabs
            var workerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Worker.prefab");
            var swordsmanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Swordsman.prefab");
            var archerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Archer.prefab");
            var spearmanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Spearman.prefab");
            var horseSwordsmanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_HorseSwordsman.prefab");

            // Building Prefabs
            var barracksBlue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/barracks_blue.prefab");
            var barracksRed = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/barracks_red.prefab");

            var homeBlue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/home_A_blue.prefab");
            var homeRed = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/home_A_red.prefab");

            var towerBlue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/watchtower_A_blue.prefab");
            var towerRed = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/watchtower_A_red.prefab");

            // ── SPAWN P1 SET (Blue, South of battlefront, facing North) ──────────
            SpawnBuilding(barracksBlue, new Vector3(158f, 0f, 160f), Quaternion.identity, PlayerSlot.P1, p1Group.transform);
            SpawnBuilding(homeBlue, new Vector3(164f, 0f, 158f), Quaternion.identity, PlayerSlot.P1, p1Group.transform);
            SpawnBuilding(towerBlue, new Vector3(180f, 0f, 162f), Quaternion.identity, PlayerSlot.P1, p1Group.transform);

            // P1 Workers
            SpawnUnit(workerPrefab, new Vector3(166f, 0f, 168f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(workerPrefab, new Vector3(168f, 0f, 168f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(workerPrefab, new Vector3(170f, 0f, 168f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);

            // P1 Combat Line
            SpawnUnit(swordsmanPrefab, new Vector3(168f, 0f, 172f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(swordsmanPrefab, new Vector3(172f, 0f, 172f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(archerPrefab, new Vector3(166f, 0f, 170f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(archerPrefab, new Vector3(174f, 0f, 170f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(spearmanPrefab, new Vector3(170f, 0f, 173f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);
            SpawnUnit(horseSwordsmanPrefab, new Vector3(176f, 0f, 172f), Quaternion.Euler(0f, 0f, 0f), PlayerSlot.P1, p1Group.transform);

            // ── SPAWN P2 SET (Red, North of battlefront, facing South) ──────────
            SpawnBuilding(barracksRed, new Vector3(158f, 0f, 220f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnBuilding(homeRed, new Vector3(164f, 0f, 222f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnBuilding(towerRed, new Vector3(180f, 0f, 218f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);

            // P2 Workers
            SpawnUnit(workerPrefab, new Vector3(166f, 0f, 212f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(workerPrefab, new Vector3(168f, 0f, 212f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(workerPrefab, new Vector3(170f, 0f, 212f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);

            // P2 Combat Line
            SpawnUnit(swordsmanPrefab, new Vector3(168f, 0f, 208f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(swordsmanPrefab, new Vector3(172f, 0f, 208f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(archerPrefab, new Vector3(166f, 0f, 210f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(archerPrefab, new Vector3(174f, 0f, 210f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(spearmanPrefab, new Vector3(170f, 0f, 207f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);
            SpawnUnit(horseSwordsmanPrefab, new Vector3(176f, 0f, 208f), Quaternion.Euler(0f, 180f, 0f), PlayerSlot.P2, p2Group.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[TestArmySpawner] Successfully spawned test armies and buildings under '{RootName}' at x=170, z=168..212!");
        }

        [MenuItem("Emberfront/Combat/Clear Test Armies From Scene")]
        public static void ClearTestArmies()
        {
            var existing = GameObject.Find(RootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
                var scene = EditorSceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[TestArmySpawner] Removed '{RootName}' and saved scene.");
            }
            else
            {
                Debug.Log($"[TestArmySpawner] No '{RootName}' found in current scene.");
            }
        }

        private static GameObject SpawnUnit(GameObject prefab, Vector3 pos, Quaternion rot, PlayerSlot owner, Transform parent)
        {
            if (prefab == null) return null;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.transform.position = pos;
            instance.transform.rotation = rot;

            var unit = instance.GetComponent<Unit>();
            if (unit != null)
            {
                unit.SetOwner(owner);
            }

            var teamColor = instance.GetComponent<TeamColor>();
            if (teamColor != null)
            {
                teamColor.Refresh();
            }

            return instance;
        }

        private static GameObject SpawnBuilding(GameObject prefab, Vector3 pos, Quaternion rot, PlayerSlot owner, Transform parent)
        {
            if (prefab == null) return null;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.transform.position = pos;
            instance.transform.rotation = rot;

            var b = instance.GetComponent<Building>();
            if (b != null)
            {
                b.SetOwner(owner);
            }

            var teamColor = instance.GetComponent<TeamColor>();
            if (teamColor != null)
            {
                teamColor.Refresh();
            }

            return instance;
        }
    }
}
