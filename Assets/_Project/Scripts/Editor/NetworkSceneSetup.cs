#if UNITY_EDITOR
using Emberfront.Network.Bootstrap;
using Emberfront.Network.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Editor
{
    public static class NetworkSceneSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Sandbox_Can_Network.unity";

        [MenuItem("Tools/Emberfront/Setup Network Sandbox Scene")]
        public static void CreateOrSetupNetworkSandbox()
        {
            Scene scene;
            if (System.IO.File.Exists(ScenePath))
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            else
            {
                // Ensure directory exists
                System.IO.Directory.CreateDirectory("Assets/_Project/Scenes");
                scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            }

            // Find or create [NetworkSystem]
            var netSystem = GameObject.Find("[NetworkSystem]");
            if (netSystem == null)
            {
                netSystem = new GameObject("[NetworkSystem]");
            }

            if (netSystem.GetComponent<NetworkBootstrap>() == null)
            {
                netSystem.AddComponent<NetworkBootstrap>();
            }

            if (netSystem.GetComponent<LobbyController>() == null)
            {
                netSystem.AddComponent<LobbyController>();
            }

            if (netSystem.GetComponent<NetworkLobbyUI>() == null)
            {
                netSystem.AddComponent<NetworkLobbyUI>();
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            Debug.Log($"<color=green>[Emberfront]</color> Successfully configured network test scene at: {ScenePath}");
        }
    }
}
#endif
