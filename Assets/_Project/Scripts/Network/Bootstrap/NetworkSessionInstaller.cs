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

        static void Install(bool readCommandLine)
        {
            NetworkBootstrap.DiscardIfSpent();
            if (NetworkBootstrap.Instance != null || UnityEngine.Object.FindAnyObjectByType<Terrain>() == null) return;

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
}
