using System;
using Emberfront.Network.Lobby;
using Fusion;
using UnityEngine;

namespace Emberfront.Network.Bootstrap
{
    /// <summary>
    /// Puts the runner + lobby panel into the match scene at load time (no scene file edit).
    /// Builds can skip the panel: "-host RoomName" or "-join RoomName" on the command line.
    /// </summary>
    public static class NetworkSessionInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (NetworkBootstrap.Instance != null || UnityEngine.Object.FindAnyObjectByType<Terrain>() == null) return;

            var go = new GameObject("Network");
            go.AddComponent<NetworkRunner>();
            var bootstrap = go.AddComponent<NetworkBootstrap>();
            go.AddComponent<LobbyController>();
            go.AddComponent<NetworkLobbyUI>();

            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-host") bootstrap.StartHost(args[i + 1]);
                else if (args[i] == "-join") bootstrap.StartClient(args[i + 1]);
            }
        }
    }
}
