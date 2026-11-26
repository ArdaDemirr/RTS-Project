using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.Gameplay.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberfront.Editor
{
    /// <summary>
    /// Creates a single "Test" root GameObject in the active scene, far from both P1 and P2 bases, containing:
    /// - "TestUnits": all 9 P1 units in a clean formation
    /// - "Enemy_Barracks": 1 P2 enemy building facing the P1 units
    /// - "Enemy_Soldiers": 4 P2 enemy soldiers standing in front of the enemy building
    /// </summary>
    public static class TestUnitsSpawner
    {
        private const string BarracksPrefabGuid = "b219df2b81d046343863528c9d1a8950";

        private static readonly string[] AllNineUnits =
        {
            "worker", "spearman", "swordsman", "archer", "rifleman",
            "cavalry", "knight", "horse_archer", "horse_rifleman"
        };

        private static readonly string[] EnemySoldierIds =
        {
            "spearman", "swordsman", "archer", "cavalry"
        };

        [MenuItem("Emberfront/Test/Spawn Test Arena (All 9 + Enemy)")]
        public static void SpawnTestArena()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();

            // Clean up any previous Test / TestUnits root
            DestroyIfExists("Test");
            DestroyIfExists("TestUnits");

            Vector3 anchor = FindIsolatedArenaPoint();
            var root = new GameObject("Test");
            Undo.RegisterCreatedObjectUndo(root, "Create Test Arena");
            root.transform.position = anchor;

            // 1. All 9 P1 units under Test/TestUnits, facing +X toward the enemy
            var p1Group = new GameObject("TestUnits");
            p1Group.transform.SetParent(root.transform, false);
            p1Group.transform.localPosition = Vector3.zero;

            int p1Spawned = 0;
            for (int i = 0; i < AllNineUnits.Length; i++)
            {
                string uid = AllNineUnits[i];
                GameObject prefab = UnitPrefabCatalog.Find(uid);
                if (prefab == null)
                {
                    Debug.LogWarning($"[TestUnitsSpawner] Prefab not found for '{uid}' in UnitPrefabCatalog.");
                    continue;
                }

                // 2 columns (back row: ranged/worker, front row: melee/cavalry) along Z, facing +X
                int col = i / 5;
                int row = i % 5;
                Vector3 pos = SnapToTerrain(anchor + new Vector3(-col * 3.2f, 0f, (row - 2f) * 3.0f));

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, p1Group.transform);
                inst.name = $"P1_{uid}";
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

                if (inst.TryGetComponent<Unit>(out var unit))
                {
                    unit.SetOwner(PlayerSlot.P1);
                }
                p1Spawned++;
            }

            // 2. Enemy (P2) building directly across (+X, 28m away so no accidental aggro on start)
            string barracksPath = AssetDatabase.GUIDToAssetPath(BarracksPrefabGuid);
            GameObject barracksPrefab = !string.IsNullOrEmpty(barracksPath)
                ? AssetDatabase.LoadAssetAtPath<GameObject>(barracksPath)
                : null;

            bool buildingSpawned = false;
            if (barracksPrefab != null)
            {
                Vector3 bPos = SnapToTerrain(anchor + new Vector3(28f, 0f, 0f));
                var bInst = (GameObject)PrefabUtility.InstantiatePrefab(barracksPrefab, root.transform);
                bInst.name = "Enemy_Barracks";
                bInst.transform.position = bPos;
                bInst.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

                if (bInst.TryGetComponent<Building>(out var b))
                {
                    b.SetOwner(PlayerSlot.P2);
                }
                buildingSpawned = true;
            }
            else
            {
                Debug.LogWarning($"[TestUnitsSpawner] Could not load barracks prefab (GUID {BarracksPrefabGuid}).");
            }

            // 3. Enemy (P2) soldiers lined up in front of the enemy building (+X, 21m away, facing -X)
            var enemyGroup = new GameObject("Enemy_Soldiers");
            enemyGroup.transform.SetParent(root.transform, false);
            enemyGroup.transform.localPosition = new Vector3(21f, 0f, 0f);

            int enemySpawned = 0;
            for (int i = 0; i < EnemySoldierIds.Length; i++)
            {
                string uid = EnemySoldierIds[i];
                GameObject prefab = UnitPrefabCatalog.Find(uid);
                if (prefab == null) continue;

                Vector3 pos = SnapToTerrain(anchor + new Vector3(21f, 0f, (i - 1.5f) * 3.0f));
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, enemyGroup.transform);
                inst.name = $"Enemy_{uid}";
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

                if (inst.TryGetComponent<Unit>(out var unit))
                {
                    unit.SetOwner(PlayerSlot.P2);
                }
                enemySpawned++;
            }

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log($"[TestUnitsSpawner] Created 'Test' at {anchor} (P1 units: {p1Spawned}/9, Enemy building: {buildingSpawned}, Enemy soldiers: {enemySpawned}/4).");
        }

        private static void DestroyIfExists(string name)
        {
            var existing = GameObject.Find(name);
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
            }
        }

        private static Vector3 FindIsolatedArenaPoint()
        {
            Vector3 p1 = new Vector3(175f, 0f, 41f);
            Vector3 p2 = new Vector3(104f, 0f, 334f);

            var gen = Object.FindAnyObjectByType<RTSMapGenerator>();
            if (gen != null)
            {
                if (gen.p1SpawnPoint.sqrMagnitude > 1f) p1 = gen.p1SpawnPoint;
                if (gen.p2SpawnPoint.sqrMagnitude > 1f) p2 = gen.p2SpawnPoint;
            }

            var buildings = Object.FindObjectsByType<Building>(FindObjectsInactive.Exclude);
            for (int i = 0; i < buildings.Length; i++)
            {
                var b = buildings[i];
                if (b == null || b.CanonicalBuildingId != "town_center") continue;
                if (b.Owner == PlayerSlot.P1) p1 = b.transform.position;
                else if (b.Owner == PlayerSlot.P2) p2 = b.transform.position;
            }

            // Pick a spacious point inside the 384x384 map maximizing minimum distance to both bases
            Vector3[] candidates =
            {
                new Vector3(310f, 0f, 192f),
                new Vector3(74f, 0f, 192f),
                new Vector3(310f, 0f, 300f),
                new Vector3(310f, 0f, 84f),
                new Vector3(74f, 0f, 84f),
                new Vector3(74f, 0f, 300f),
                new Vector3(192f, 0f, 192f),
            };

            Vector3 best = candidates[0];
            float bestMinDist = -1f;
            for (int i = 0; i < candidates.Length; i++)
            {
                float d1 = Vector2.Distance(new Vector2(candidates[i].x, candidates[i].z), new Vector2(p1.x, p1.z));
                float d2 = Vector2.Distance(new Vector2(candidates[i].x, candidates[i].z), new Vector2(p2.x, p2.z));
                float minD = Mathf.Min(d1, d2);
                if (minD > bestMinDist)
                {
                    bestMinDist = minD;
                    best = candidates[i];
                }
            }

            return SnapToTerrain(best);
        }

        private static Vector3 SnapToTerrain(Vector3 worldPos)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                worldPos.y = terrain.SampleHeight(worldPos) + terrain.transform.position.y;
            }
            return worldPos;
        }
    }
}
