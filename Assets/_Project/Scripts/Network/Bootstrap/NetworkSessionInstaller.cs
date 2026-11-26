using System;
using Emberfront.Network.Lobby;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Network.Bootstrap
{
    /// <summary>
    /// Puts the runner + lobby panel into the match scene at load time (no scene file edit).
    /// Builds can skip the panel: "-host RoomName" or "-join RoomName" on the command line (first load only).
    /// N7: also re-installs after "Lobiye dön" reloads the scene, because the old runner died with the session.
    /// </summary>
    public static class NetworkSessionInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            NetworkBootstrap.TakePendingStart(out _, out _);   // drop a leftover from an earlier Play session (no domain reload)
            Install(readCommandLine: true);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Install(readCommandLine: false);
        }

        static void Install(bool readCommandLine, int retries = 0)
        {
            NetworkBootstrap.DiscardIfSpent();
            if (NetworkBootstrap.Instance != null) return;
            if (UnityEngine.Object.FindAnyObjectByType<Terrain>() == null)
            {
                // the freshly loaded match scene is not ready yet (e.g. a networked scene still unloading): retry shortly
                if (retries < 30) RetryHost.Retry(() => Install(readCommandLine, retries + 1));
                return;
            }

            // a runner left behind by a failed/ended session must not live on next to the new one
            foreach (var old in UnityEngine.Object.FindObjectsByType<NetworkRunner>())
            {
                if (old == null) continue;
                if (old.IsRunning) _ = old.Shutdown();
                else UnityEngine.Object.Destroy(old.gameObject);
            }

            var go = new GameObject("Network");
            go.AddComponent<NetworkRunner>();
            var bootstrap = go.AddComponent<NetworkBootstrap>();
            go.AddComponent<LobbyController>();
            go.AddComponent<NetworkLobbyUI>();

            // the scene was just loaded and nobody played on it yet: start right here, no extra reload
            if (NetworkBootstrap.TakePendingStart(out bool host, out string room))
            {
                bootstrap.StartInFreshScene(host, room);   // a lobby Host/Join click that reloaded the scene first
                return;
            }
            if (!readCommandLine) return;

            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-host") bootstrap.StartInFreshScene(true, args[i + 1]);
                else if (args[i] == "-join") bootstrap.StartInFreshScene(false, args[i + 1]);
            }
        }
    }

    /// <summary>Runs an action a few frames later (the installer is static and has no coroutine host).</summary>
    internal class RetryHost : MonoBehaviour
    {
        public static void Retry(Action action)
        {
            var go = new GameObject("NetworkInstallRetry");
            go.AddComponent<RetryHost>().StartCoroutine(go.GetComponent<RetryHost>().Run(action));
        }

        private System.Collections.IEnumerator Run(Action action)
        {
            yield return null;
            yield return null;
            Destroy(gameObject);
            action();
        }
    }
}
