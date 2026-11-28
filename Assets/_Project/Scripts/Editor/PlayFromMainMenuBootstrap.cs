using UnityEditor;
using UnityEditor.SceneManagement;

namespace Emberfront.Editor
{
    /// <summary>
    /// Ensures pressing Play in the Unity Editor always starts from MainMenu.unity (build index 0),
    /// matching standalone builds. Can be toggled via Emberfront/Play From Main Menu.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromMainMenuBootstrap
    {
        private const string MenuPath = "Emberfront/Play From Main Menu";
        private const string PrefKey = "Emberfront.PlayFromMainMenu";
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";

        static PlayFromMainMenuBootstrap()
        {
            EditorApplication.delayCall += ApplyStartScene;
        }

        private static bool IsEnabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        private static void ApplyStartScene()
        {
            if (IsEnabled)
            {
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath);
                EditorSceneManager.playModeStartScene = sceneAsset;
            }
            else
            {
                EditorSceneManager.playModeStartScene = null;
            }
            Menu.SetChecked(MenuPath, IsEnabled);
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            IsEnabled = !IsEnabled;
            ApplyStartScene();
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, IsEnabled);
            return true;
        }
    }
}
