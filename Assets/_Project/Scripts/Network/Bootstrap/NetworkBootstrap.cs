using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emberfront.Core;
using Emberfront.Network.Chat;
using Emberfront.Network.Commands;
using Emberfront.Network.Session;
using Emberfront.Network.Sync;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.Network.Bootstrap
{
    public enum NetworkState
    {
        Disconnected,
        Connecting,
        Connected,
        Shutdown
    }

    [RequireComponent(typeof(NetworkRunner))]
    public class NetworkBootstrap : MonoBehaviour, INetworkRunnerCallbacks
    {
        private static NetworkBootstrap _instance;
        public static NetworkBootstrap Instance => _instance;

        private NetworkRunner _runner;
        public NetworkRunner Runner => _runner;

        public NetworkState State { get; private set; } = NetworkState.Disconnected;
        public string CurrentSessionName { get; private set; } = string.Empty;

        public event Action<NetworkState, string> OnStateChanged;
        public event Action<PlayerRef, PlayerSlot> OnPlayerSlotAssigned;
        public event Action<PlayerRef> OnPlayerDisconnected;

        private readonly Dictionary<PlayerRef, PlayerSlot> _playerSlots = new Dictionary<PlayerRef, PlayerSlot>();

        // N7: tells an unexpected shutdown (host left, connection lost) apart from the player's own "Leave" click
        private bool _leaving;
        private bool _wasConnected;
        private NetDisconnectReason? _disconnectReason;
        private bool _started;   // StartGame was called: a NetworkRunner cannot be started a second time

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            _runner = GetComponent<NetworkRunner>();
            if (_runner == null)
            {
                _runner = gameObject.AddComponent<NetworkRunner>();
            }

            _runner.ProvideInput = true;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        // Fog/desync fix: scene take-over needs the scene exactly as it is in the build. Offline play before connecting
        // (units killed/moved/spawned) breaks the scene ObjectId mapping ("Behaviour count mismatch"), so a lobby
        // Host/Join first reloads the scene and NetworkSessionInstaller starts the session on the fresh copy.
        private static bool s_pendingHost;
        private static string s_pendingRoom;

        public void StartHost(string sessionName = "EmberfrontRoom") => RequestStart(true, sessionName);
        public void StartClient(string sessionName = "EmberfrontRoom") => RequestStart(false, sessionName);

        private void RequestStart(bool host, string sessionName)
        {
            if (State == NetworkState.Connecting || State == NetworkState.Connected) return;
            s_pendingHost = host;   // a spent runner (failed/ended session) is replaced by the reload below
            s_pendingRoom = sessionName;
            GameLog.Info("NET", $"Reloading the scene before {(host ? "hosting" : "joining")} '{sessionName}'");
            LeaveAndLoad(SceneManager.GetActiveScene().name);   // dev lobby panel: always a reload of the match scene
        }

        /// <summary>Main menu: Host/Join to start once the match scene is loaded (consumed by NetworkSessionInstaller).</summary>
        internal static void QueueStart(bool host, string sessionName)
        {
            s_pendingHost = host;
            s_pendingRoom = sessionName;
        }

        // Launched from the main menu: a failed connect goes back to the menu, which shows the reason there.
        private void ReportConnectFailed(string title, string text)
        {
            if (MatchLaunch.FromMenu) MatchLaunch.ReportError(title, text);
            else SessionEndNotice.Show(title, text);
        }

        /// <summary>Called by NetworkSessionInstaller right after it installed a runner in a freshly loaded scene.</summary>
        internal void StartInFreshScene(bool host, string sessionName)
        {
            if (host) StartHostSession(sessionName);
            else StartClientSession(sessionName);
        }

        /// <summary>The Host/Join a lobby click queued before the reload (consumed once), or false.</summary>
        internal static bool TakePendingStart(out bool host, out string sessionName)
        {
            host = s_pendingHost;
            sessionName = s_pendingRoom;
            s_pendingRoom = null;
            return sessionName != null;
        }

        private async void StartHostSession(string sessionName)
        {
            if (State == NetworkState.Connecting || State == NetworkState.Connected)
                return;

            if (_started) { SessionEndNotice.Show("Bağlantı kapandı", "Yeni bir oturum için lobiye dön."); return; }
            _started = true;
            SetState(NetworkState.Connecting, "Starting Host session...");
            CurrentSessionName = sessionName;
            _playerSlots.Clear();

            // Ensure SceneManager exists
            var sceneManager = GetComponent<NetworkSceneManagerDefault>();
            if (sceneManager == null)
            {
                sceneManager = gameObject.AddComponent<NetworkSceneManagerDefault>();
            }

            var args = new StartGameArgs
            {
                GameMode = GameMode.Host,
                SessionName = sessionName,
                SceneManager = sceneManager,
                Scene = CurrentSceneInfo(),
                PlayerCount = 2,
                CustomPhotonAppSettings = BuildRegionPinnedSettings()
            };

            var result = await _runner.StartGame(args);

            if (result.Ok)
            {
                GameAuthority.IsAuthority = true;
                GameAuthority.LocalSlot = PlayerSlot.P1;
                GameAuthority.IsOnline = true;
                GameServices.Commands = new FusionCommandTransport(_runner);
                ChatBus.Transport = new FusionChatTransport(_runner).Send;
                NetworkSpawnHooks.Install(_runner);
                SpawnMatchState();
                StartWorldSync();
                _wasConnected = true;
                SetState(NetworkState.Connected, $"Host connected to room: {sessionName}");
                GameLog.Info("NET", $"Host session '{sessionName}' started successfully.");
            }
            else
            {
                ResetAuthority();
                SetState(NetworkState.Disconnected, $"Failed to start Host: {result.ShutdownReason}");
                GameLog.Warn("NET", $"Failed to start Host: {result.ShutdownReason}");   // Warn: an Error log trips the editor's Error Pause
                if (!_leaving) ReportConnectFailed("Oda kurulamadı", ConnectFailedText(result.ShutdownReason));
                await CleanUpFailedStart();
                if (MatchLaunch.FromMenu) ReturnToLobby();
            }
        }

        private async void StartClientSession(string sessionName)
        {
            if (State == NetworkState.Connecting || State == NetworkState.Connected)
                return;

            if (_started) { SessionEndNotice.Show("Bağlantı kapandı", "Yeni bir oturum için lobiye dön."); return; }
            _started = true;
            SetState(NetworkState.Connecting, $"Connecting to room '{sessionName}' as Client...");
            CurrentSessionName = sessionName;
            _playerSlots.Clear();

            var sceneManager = GetComponent<NetworkSceneManagerDefault>();
            if (sceneManager == null)
            {
                sceneManager = gameObject.AddComponent<NetworkSceneManagerDefault>();
            }

            var args = new StartGameArgs
            {
                GameMode = GameMode.Client,
                SessionName = sessionName,
                SceneManager = sceneManager,
                Scene = CurrentSceneInfo(),
                CustomPhotonAppSettings = BuildRegionPinnedSettings()
            };

            var result = await _runner.StartGame(args);

            if (result.Ok)
            {
                GameAuthority.IsAuthority = false;
                GameAuthority.LocalSlot = PlayerSlot.P2;
                GameAuthority.IsOnline = true;
                StartWorldSync();
                Emberfront.Gameplay.VisibilityService.Instance?.ResetFogGrids();   // clear any pre-connect fog leaks
                FindAnyObjectByType<Emberfront.Gameplay.RTSCameraController>()?.FocusOnLocalBase();   // P2's base is elsewhere
                GameServices.Commands = new FusionCommandTransport(_runner);
                ChatBus.Transport = new FusionChatTransport(_runner).Send;
                NetworkSpawnHooks.Install(_runner);
                _wasConnected = true;
                SetState(NetworkState.Connected, $"Client connected to room: {sessionName}");
                GameLog.Info("NET", $"Joined session '{sessionName}' as Client.");
            }
            else
            {
                ResetAuthority();
                SetState(NetworkState.Disconnected, $"Failed to connect: {result.ShutdownReason}");
                GameLog.Warn("NET", $"Failed to connect: {result.ShutdownReason}");
                if (!_leaving) ReportConnectFailed("Bağlanılamadı", ConnectFailedText(result.ShutdownReason));
                await CleanUpFailedStart();
                if (MatchLaunch.FromMenu) ReturnToLobby();
            }
        }

        // Bug fix: a failed StartGame left its runner half torn down (Photon client still closing); the next join
        // then ran against that stale state and always hit "Join Confirmation timeout". Shut the runner down and
        // wait for it, drop the queued start, so the retry (reload + fresh bootstrap) begins from a clean slate.
        private async Task CleanUpFailedStart()
        {
            s_pendingRoom = null;
            _wasConnected = false;
            _leaving = true;   // the shutdown below is our own doing: OnShutdown must not show a second notice
            await ShutdownRunner(_runner);
        }

        private static async Task ShutdownRunner(NetworkRunner runner)
        {
            if (runner == null) return;   // Unity-destroyed already (Fusion destroys its GameObject on shutdown)
            try
            {
                if (runner.IsRunning)
                {
                    Task shutdown = runner.Shutdown();
                    await Task.WhenAny(shutdown, Task.Delay(3000));
                }
            }
            catch (Exception e)
            {
                GameLog.Warn("NET", $"Runner shutdown threw: {e.Message}");
            }
        }

        public async void Disconnect()
        {
            _leaving = true;
            if (_runner != null && _runner.IsRunning)
            {
                await _runner.Shutdown();
            }
            ResetAuthority();
            SetState(NetworkState.Disconnected, "Disconnected");
            // the shutdown removed the networked units and a runner cannot be started twice: start over from a fresh scene
            ReturnToLobby();
        }

        /// <summary>
        /// N7: back to the lobby after a session ended. A NetworkRunner can only be started once and its shutdown
        /// removes the networked units, so the match scene is reloaded; NetworkSessionInstaller adds a new runner + lobby.
        /// </summary>
        private static bool s_returning;

        // Root cause of "every join after a failed one times out" in the editor: Fusion logs a failed StartGame as an
        // error, the console's Error Pause then froze Play mode, and a paused editor runs no Fusion/Photon update,
        // so the retry could never complete its "Join Confirmation". Un-pause for a few seconds after a net failure.
#if UNITY_EDITOR
        private static double s_resumeUntil;
        private static bool s_resumeHooked;

        private static void ResumeEditorAfterNetFailure()
        {
            s_resumeUntil = UnityEditor.EditorApplication.timeSinceStartup + 6.0;
            if (s_resumeHooked) return;
            s_resumeHooked = true;
            UnityEditor.EditorApplication.update += TickResume;
        }

        private static void TickResume()
        {
            if (UnityEditor.EditorApplication.timeSinceStartup > s_resumeUntil || !UnityEditor.EditorApplication.isPlaying)
            {
                UnityEditor.EditorApplication.update -= TickResume;
                s_resumeHooked = false;
                return;
            }
            if (UnityEditor.EditorApplication.isPaused) UnityEditor.EditorApplication.isPaused = false;
        }
#else
        private static void ResumeEditorAfterNetFailure() { }
#endif

        /// <summary>
        /// "Lobiye dön" (session lost notice, Leave): the main menu when the match came from it, otherwise (match scene
        /// opened directly in the Editor) a reload of the match scene with the dev lobby panel, as before.
        /// </summary>
        public static void ReturnToLobby()
        {
            bool toMenu = MatchLaunch.FromMenu && MatchLaunch.MenuAvailable;
            LeaveAndLoad(toMenu ? MatchLaunch.MenuSceneName : SceneManager.GetActiveScene().name);
        }

        /// <summary>Esc menu / result screen "Ana Menü": shut the runner down, then open the main menu.</summary>
        public static void ReturnToMainMenu()
        {
            LeaveAndLoad(MatchLaunch.MenuAvailable ? MatchLaunch.MenuSceneName : SceneManager.GetActiveScene().name);
        }

        private static async void LeaveAndLoad(string sceneName)
        {
            if (s_returning) return;
            s_returning = true;
            try
            {
                ResumeEditorAfterNetFailure();
                var inst = _instance;
                _instance = null;
                if (inst != null)
                {
                    inst._leaving = true;   // a runner still shutting down now is our own doing
                    // Bug fix: wait for the shutdown (it also unloads/destroys networked scene objects) before reloading,
                    // otherwise the reload races it and the fresh lobby UI can get lost on the first call.
                    await ShutdownRunner(inst._runner);
                    await Task.Delay(150);   // let Photon release its sockets before a new runner starts
                    if (inst != null) Destroy(inst.gameObject);
                }
                ResetAuthority();
                Time.timeScale = 1f;
                SceneManager.LoadScene(sceneName);   // match scene: same reload as MatchController's "Play again"
            }
            finally
            {
                s_returning = false;
            }
        }

        /// <summary>Drops a bootstrap whose runner already ran and stopped (survived via DontDestroyOnLoad), so a fresh one can be installed.</summary>
        public static void DiscardIfSpent()
        {
            if (_instance == null || !_instance._started || (_instance._runner != null && _instance._runner.IsRunning)) return;
            Destroy(_instance.gameObject);
            _instance = null;   // Destroy is deferred: clear now so the new instance's Awake does not destroy itself
        }

        /// <summary>Host only: the slot a connected player was given (None if unknown).</summary>
        public PlayerSlot SlotOf(PlayerRef player) =>
            _playerSlots.TryGetValue(player, out var slot) ? slot : PlayerSlot.None;

        // One per match: replicates both players' economy (PlayerStateNet); clients receive it automatically
        private void SpawnMatchState()
        {
            var prefab = Resources.Load<NetworkObject>("Network/P_Net_MatchState");
            if (prefab == null) { GameLog.Error("NET", "Resources/Network/P_Net_MatchState missing: economy will not sync"); return; }
            _runner.Spawn(prefab);
        }

        // Non-networked world state (resource node amounts) travels as reliable-data batches
        private void StartWorldSync()
        {
            var sync = GetComponent<ResourceNodeSync>() ?? gameObject.AddComponent<ResourceNodeSync>();
            sync.Begin(_runner);
        }

        // Leaving the session must not leave a dead network transport behind; offline play installs its own on scene load
        private static void ResetAuthority()
        {
            GameAuthority.Reset();
            if (GameServices.Commands is FusionCommandTransport) GameServices.Commands = null;
            ChatBus.Transport = null;
            Emberfront.Gameplay.EntitySpawner.ResetToDefaults();
        }

        // The match scene is already open on both peers: hand it to Fusion (scene take-over, as in Fusion's own
        // FusionBootstrap) so its unit NetworkObjects are matched up instead of the scene being reloaded.
        private static NetworkSceneInfo CurrentSceneInfo()
        {
            var info = new NetworkSceneInfo();
            int index = SceneManager.GetActiveScene().buildIndex;
            if (index >= 0) info.AddSceneRef(SceneRef.FromIndex(index), LoadSceneMode.Additive);
            return info;
        }

        private void SetState(NetworkState newState, string message)
        {
            if (newState == NetworkState.Disconnected || newState == NetworkState.Shutdown) ResumeEditorAfterNetFailure();
            State = newState;
            OnStateChanged?.Invoke(newState, message);
        }

        // ================= INetworkRunnerCallbacks =================

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            GameLog.Info("NET", $"Player joined: {player}");

            if (runner.IsServer)
            {
                PlayerSlot assignedSlot = _playerSlots.Count == 0 ? PlayerSlot.P1 : PlayerSlot.P2;
                _playerSlots[player] = assignedSlot;

                if (player == runner.LocalPlayer)
                {
                    GameAuthority.LocalSlot = assignedSlot;
                }

                OnPlayerSlotAssigned?.Invoke(player, assignedSlot);
                GameLog.Info("NET", $"Assigned {player} to {assignedSlot}");
            }
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            GameLog.Info("NET", $"Player left: {player}");
            var slot = SlotOf(player);
            _playerSlots.Remove(player);
            OnPlayerDisconnected?.Invoke(player);

            // N7 host side: the opponent left (closed the game, lost connection or clicked Leave) -> host wins by forfeit
            if (runner.IsServer && player != runner.LocalPlayer && !_leaving)
            {
                var leaver = slot != PlayerSlot.None ? slot : PlayerSlot.P2;
                var mc = Emberfront.Gameplay.MatchController.Instance;
                if (mc != null && !mc.IsOver)
                {
                    GameLog.Warn("NET", $"Opponent {leaver} left: match ends by forfeit");
                    mc.OpponentLeft(leaver);
                }
            }
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            bool wasClient = !GameAuthority.IsAuthority;   // read before ResetAuthority
            ResetAuthority();
            SetState(NetworkState.Shutdown, $"Session shut down: {shutdownReason}");
            GameLog.Warn("NET", $"Fusion Shutdown: {shutdownReason}");
            if (_leaving) return;

            if (!_wasConnected)
            {
                // StartGame failed (e.g. GameNotFound: the host's room is gone); the StartGame branch shows the same notice
                ReportConnectFailed("Bağlanılamadı", ConnectFailedText(shutdownReason));
                return;
            }

            ShowSessionLost(wasClient, shutdownReason.ToString(),
                shutdownReason == ShutdownReason.ConnectionTimeout || shutdownReason == ShutdownReason.PhotonCloudTimeout || shutdownReason == ShutdownReason.OperationCanceled);
        }

        // N7 lost mid-session: freeze the half-torn-down world and offer the way back (shown once per session).
        // After a finished match the result screen already offers Play again / Quit, so only log there.
        private bool _lostShown;
        private void ShowSessionLost(bool wasClient, string reason, bool timeout)
        {
            if (_lostShown) return;
            _lostShown = true;
            var mc = Emberfront.Gameplay.MatchController.Instance;
            if (mc != null && mc.IsOver) return;
            if (mc != null) mc.Halt();
            SessionEndNotice.Show("Bağlantı koptu", LostText(wasClient, reason, timeout));
        }

        private string LostText(bool wasClient, string reason, bool timeout)
        {
            if (!wasClient) return $"Photon bağlantısı kesildi ({reason}). Maç devam edemiyor.";
            // NetDisconnectReason is compared by name so only the values we rely on matter
            string dr = _disconnectReason.HasValue ? _disconnectReason.Value.ToString() : null;
            bool hostLeft = dr == "ByRemote" || dr == "Requested";
            bool lost = timeout || dr == "Timeout" || dr == "Unknown" || Application.internetReachability == NetworkReachability.NotReachable;
            if (lost && !hostLeft) return "Bağlantı koptu (internet/Photon). Maç sona erdi.";
            if (hostLeft) return "Host oyundan ayrıldı. Maç sona erdi.";
            // clean shutdown with no disconnect callback: either the host closed the room or the link dropped
            return "Bağlantı koptu: host oyundan ayrılmış ya da internet/Photon bağlantısı kesilmiş olabilir.";
        }

        public const string DefaultRegion = "eu";

        /// <summary>Region code from `-region xx` on the command line, else DefaultRegion.</summary>
        public static string ResolveRegion()
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], "-region", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(a[i + 1]))
                    return a[i + 1].Trim().ToLowerInvariant();
            return DefaultRegion;
        }

        // Copy of the global Photon settings (App ID kept) with the region pinned, so host and client always meet in one region.
        private static Fusion.Photon.Realtime.FusionAppSettings BuildRegionPinnedSettings()
        {
            var settings = Fusion.Photon.Realtime.PhotonAppSettings.Global.AppSettings.GetCopy();
            settings.FixedRegion = ResolveRegion();
            GameLog.Info("NET", $"Photon region pinned to '{settings.FixedRegion}' (override with -region <code>).");
            return settings;
        }

        private static string ConnectFailedText(ShutdownReason reason)
        {
            switch (reason)
            {
                case ShutdownReason.GameNotFound: return "Oda bulunamadı: host oyunda değil, oda adı yanlış ya da bölge (-region) farklı.";
                case ShutdownReason.GameIsFull: return "Oda dolu (en fazla 2 oyuncu).";
                case ShutdownReason.GameIdAlreadyExists:
                case ShutdownReason.ServerInRoom: return "Bu adla bir oda zaten var. Katıl'ı kullan ya da başka bir oda adı dene.";
                default: return $"Bağlantı kurulamadı ({reason}).";
            }
        }

        public void OnConnectedToServer(NetworkRunner runner)
        {
            GameLog.Info("NET", "Connected to Fusion Server.");
        }

        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            GameLog.Warn("NET", $"Disconnected from Fusion Server: {reason}");
            _disconnectReason = reason;
            SetState(NetworkState.Disconnected, $"Disconnected: {reason}");
            if (_leaving || !_wasConnected) return;   // our own Leave, or StartGame failed (its branch shows the notice)

            // Host hard-killed / network lost: Fusion logs the timeout but may never call OnShutdown, so show the
            // notice now and stop the runner ourselves. _leaving makes the following OnShutdown only clean up.
            bool wasClient = !GameAuthority.IsAuthority;   // read before the shutdown resets authority
            ShowSessionLost(wasClient, reason.ToString(), reason == NetDisconnectReason.Timeout);
            _leaving = true;
            StartCoroutine(ShutdownNextFrame(runner));
        }

        // not from inside the runner's own callback: let the current Fusion update finish first
        private System.Collections.IEnumerator ShutdownNextFrame(NetworkRunner runner)
        {
            yield return null;
            if (runner != null && runner.IsRunning) _ = runner.Shutdown();
            else ResetAuthority();
        }

        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            GameLog.Warn("NET", $"Connect failed to {remoteAddress}: {reason}");
            SetState(NetworkState.Disconnected, $"Connect failed: {reason}");
        }

        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
#pragma warning disable CS0618
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
#pragma warning restore CS0618
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (FusionCommandTransport.HandleReceived(runner, player, key, data, SlotOf)) return;
            if (FusionChatTransport.HandleReceived(runner, player, key, data, SlotOf)) return;
            ResourceNodeSync.HandleReceived(runner, key, data);
        }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    }
}
