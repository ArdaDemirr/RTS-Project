using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Editor
{
    [InitializeOnLoad]
    public static class TestBuildingsSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/map_childroom.unity";
        private const string SessionKey = "Emberfront_TestBuildingsSetup_Executed_v2";
        // Opt-in: the auto run (rebuild + scene save + Play) only happens when this EditorPrefs flag is set
        private const string AutoRunPrefKey = "Emberfront_TestBuildingsSetup_AutoRun";
        private const string AutoRunMenu = "RTS/Test Buildings Auto-Run On Editor Load";

        static TestBuildingsSetup()
        {
            EditorApplication.delayCall += OnEditorReady;
        }

        private static void OnEditorReady()
        {
            if (!EditorPrefs.GetBool(AutoRunPrefKey, false)) return;
            if (SessionState.GetBool(SessionKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            SessionState.SetBool(SessionKey, true);
            ExecuteSetup(startPlayMode: true);
        }

        [MenuItem(AutoRunMenu)]
        private static void ToggleAutoRun()
        {
            EditorPrefs.SetBool(AutoRunPrefKey, !EditorPrefs.GetBool(AutoRunPrefKey, false));
        }

        [MenuItem(AutoRunMenu, true)]
        private static bool ToggleAutoRunValidate()
        {
            Menu.SetChecked(AutoRunMenu, EditorPrefs.GetBool(AutoRunPrefKey, false));
            return true;
        }

        [MenuItem("RTS/Setup Test Buildings Row")]
        public static void ManualSetup()
        {
            ExecuteSetup(startPlayMode: false);
        }

        [MenuItem("RTS/Setup Test Buildings Row & Play")]
        public static void ManualSetupAndPlay()
        {
            ExecuteSetup(startPlayMode: true);
        }

        public static void ExecuteSetup(bool startPlayMode)
        {
            var activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != ScenePath)
            {
                activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            // Find existing test_buildings or create fresh
            var existing = GameObject.Find("test_buildings");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            var root = new GameObject("test_buildings");
            root.transform.position = Vector3.zero;

            // 14 buildings lined up side by side along the user's marked red line at Z=228, X=[248..352]
            var list = new (string name, string path, float x)[]
            {
                ("House_A", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/home_A_red.prefab", 248.0f),
                ("House_B", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/home_B_red.prefab", 254.5f),
                ("Barracks", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/barracks_red.prefab", 262.0f),
                ("Archery", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/archery_red.prefab", 270.0f),
                ("Blacksmith", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/blacksmith_red.prefab", 278.5f),
                ("Lumbermill", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/lumbermill_red.prefab", 286.5f),
                ("Minecamp", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/minecamp_red.prefab", 294.5f),
                ("Windmill", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/windmill_red.prefab", 303.0f),
                ("Watchtower_A", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/watchtower_A_red.prefab", 310.5f),
                ("Watchtower_B", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/watchtower_B_red.prefab", 317.0f),
                ("TownCenter", "Assets/_Project/Prefabs/Final Prefabs/Buildings/home tower.prefab", 323.5f),
                ("Church", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/church_red.prefab", 330.5f),
                ("Market", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/market_red.prefab", 340.0f),
                ("Castle", "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/castle_red.prefab", 351.5f)
            };

            foreach (var item in list)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.path);
                if (prefab == null)
                {
                    Debug.LogWarning($"[TestBuildingsSetup] Prefab missing at: {item.path}");
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                instance.name = item.name;
                instance.transform.position = new Vector3(item.x, 0f, 228.0f);
                instance.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

                var building = instance.GetComponent<Building>();
                if (building != null)
                {
                    building.SetOwner(PlayerSlot.P1);
                }
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);

            Debug.Log($"[TestBuildingsSetup] Successfully created 'test_buildings' with {list.Length} buildings lined up along X=[248..352] at Z=228.");

            if (startPlayMode)
            {
                EditorApplication.isPlaying = true;
            }
        }
    }
}
