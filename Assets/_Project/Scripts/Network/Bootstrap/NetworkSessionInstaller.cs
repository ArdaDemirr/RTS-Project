using System;
using Emberfront.Core;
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

            // Main menu is the first scene: "-host Oda" / "-join Oda" skip it and go straight into the match.
            if (MatchLaunch.IsMenuScene(SceneManager.GetActiveScene()))
            {
                if (MatchLaunch.TryParseArgs(Environment.GetCommandLineArgs(), out var mode, out var room))
                {
                    GameLog.Info("NET", $"Command line {mode} '{room}': skipping the main menu");
                    MatchLaunch.Launch(mode, room);
                }
                return;
            }
            Install(readCommandLine: true);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single && !MatchLaunch.IsMenuScene(scene)) Install(readCommandLine: false);
        }

        static void Install(bool readCommandLine, int retries = 0)
        {
            if (MatchLaunch.IsMenuScene(SceneManager.GetActiveScene())) return;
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
            // Launched from the main menu: the lobby lives there, so the old in-game Multiplayer panel is not added.
            // Opening map_childroom directly in the Editor keeps the panel as a dev fallback.
            if (!MatchLaunch.FromMenu)
            {
                go.AddComponent<LobbyController>();
                go.AddComponent<NetworkLobbyUI>();
            }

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

    public enum LaunchMode
    {
        None,
        SinglePlayer,
        Host,
        Join
    }

    /// <summary>
    /// Main menu -> match hand-off. The menu picks a mode, this queues the network start (if any) and loads the match
    /// scene; NetworkSessionInstaller then starts it in the fresh scene. Pure parts (args, room name) are unit tested.
    /// </summary>
    public static class MatchLaunch
    {
        public const string MenuSceneName = "MainMenu";
        public const string MatchSceneName = "map_childroom";
        public const string DefaultRoom = "Oda";
        public const int MaxRoomLength = 24;

        /// <summary>True once the match was started through the menu flow (menu buttons or -host/-join).</summary>
        public static bool FromMenu { get; private set; }
        public static LaunchMode Mode { get; private set; }

        static string s_errorTitle, s_errorText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            FromMenu = false;
            Mode = LaunchMode.None;
            s_errorTitle = s_errorText = null;
        }

        public static bool IsMenuScene(Scene scene) => scene.IsValid() && scene.name == MenuSceneName;

        public static bool MenuAvailable => Application.CanStreamedLevelBeLoaded(MenuSceneName);

        /// <summary>"-host Room" / "-join Room" (case-insensitive flag, first match wins). A missing or flag-like room is rejected.</summary>
        public static bool TryParseArgs(string[] args, out LaunchMode mode, out string room)
        {
            mode = LaunchMode.None;
            room = null;
            if (args == null) return false;
            for (int i = 0; i < args.Length - 1; i++)
            {
                bool host = string.Equals(args[i], "-host", StringComparison.OrdinalIgnoreCase);
                bool join = string.Equals(args[i], "-join", StringComparison.OrdinalIgnoreCase);
                if (!host && !join) continue;
                string raw = args[i + 1];
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("-")) continue;
                mode = host ? LaunchMode.Host : LaunchMode.Join;
                room = NormalizeRoom(raw);
                return true;
            }
            return false;
        }

        /// <summary>Trimmed, control characters removed, at most MaxRoomLength; empty -> DefaultRoom.</summary>
        public static string NormalizeRoom(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return DefaultRoom;
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char c in raw)
                if (!char.IsControl(c)) sb.Append(c);
            string s = sb.ToString().Trim();
            if (s.Length > MaxRoomLength) s = s.Substring(0, MaxRoomLength).Trim();
            return s.Length == 0 ? DefaultRoom : s;
        }

        /// <summary>Loads the match scene in the chosen mode (Host/Join start there on the fresh scene).</summary>
        public static void Launch(LaunchMode mode, string room)
        {
            if (mode == LaunchMode.None) mode = LaunchMode.SinglePlayer;
            FromMenu = true;
            Mode = mode;
            s_errorTitle = s_errorText = null;
            if (mode == LaunchMode.Host || mode == LaunchMode.Join)
            {
                // Set LocalSlot before loading the match scene so a joining client never focuses on
                // or reveals the host's (P1) base while Fusion is connecting.
                GameAuthority.LocalSlot = mode == LaunchMode.Join ? PlayerSlot.P2 : PlayerSlot.P1;
                string normRoom = NormalizeRoom(room);
                Emberfront.Gameplay.Map.RTSMapGenerator.NextMatchSeedOverride =
                    Emberfront.Gameplay.Map.RTSMapGenerator.ComputeRoomSeed(normRoom);
                NetworkBootstrap.QueueStart(mode == LaunchMode.Host, normRoom);
            }
            else
            {
                GameAuthority.LocalSlot = PlayerSlot.P1;
                Emberfront.Gameplay.Map.RTSMapGenerator.NextMatchSeedOverride = 0;
                NetworkBootstrap.TakePendingStart(out _, out _);
            }
            Time.timeScale = 1f;
            GameLog.Info("NET", $"Launching match: {mode} {(mode == LaunchMode.SinglePlayer ? "" : room)}");
            SceneManager.LoadScene(MatchSceneName);
        }

        /// <summary>Leaves the match (shuts the runner down first) and opens the main menu.</summary>
        public static void ReturnToMenu() => NetworkBootstrap.ReturnToMainMenu();

        internal static void ReportError(string title, string text)
        {
            s_errorTitle = title;
            s_errorText = text;
        }

        /// <summary>The connection error to show on the main menu (consumed once), or false.</summary>
        public static bool TakeError(out string title, out string text)
        {
            title = s_errorTitle;
            text = s_errorText;
            s_errorTitle = s_errorText = null;
            return text != null;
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
