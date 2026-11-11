using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Network.Chat;
using Emberfront.Network.Commands;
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

        public async void StartHost(string sessionName = "EmberfrontRoom")
        {
            if (State == NetworkState.Connecting || State == NetworkState.Connected)
                return;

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
                PlayerCount = 2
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
                SetState(NetworkState.Connected, $"Host connected to room: {sessionName}");
                GameLog.Info("NET", $"Host session '{sessionName}' started successfully.");
            }
            else
            {
                ResetAuthority();
                SetState(NetworkState.Disconnected, $"Failed to start Host: {result.ShutdownReason}");
                GameLog.Error("NET", $"Failed to start Host: {result.ShutdownReason}");
            }
        }

        public async void StartClient(string sessionName = "EmberfrontRoom")
        {
            if (State == NetworkState.Connecting || State == NetworkState.Connected)
                return;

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
                Scene = CurrentSceneInfo()
            };

            var result = await _runner.StartGame(args);

            if (result.Ok)
            {
                GameAuthority.IsAuthority = false;
                GameAuthority.LocalSlot = PlayerSlot.P2;
                GameAuthority.IsOnline = true;
                StartWorldSync();
                FindAnyObjectByType<Emberfront.Gameplay.RTSCameraController>()?.FocusOnLocalBase();   // P2's base is elsewhere
                GameServices.Commands = new FusionCommandTransport(_runner);
                ChatBus.Transport = new FusionChatTransport(_runner).Send;
                NetworkSpawnHooks.Install(_runner);
                SetState(NetworkState.Connected, $"Client connected to room: {sessionName}");
                GameLog.Info("NET", $"Joined session '{sessionName}' as Client.");
            }
            else
            {
                ResetAuthority();
                SetState(NetworkState.Disconnected, $"Failed to connect: {result.ShutdownReason}");
                GameLog.Error("NET", $"Failed to connect: {result.ShutdownReason}");
            }
        }

        public async void Disconnect()
        {
            if (_runner != null && _runner.IsRunning)
            {
                await _runner.Shutdown();
            }
            ResetAuthority();
            SetState(NetworkState.Disconnected, "Disconnected");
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
            if (_playerSlots.ContainsKey(player))
            {
                _playerSlots.Remove(player);
            }
            OnPlayerDisconnected?.Invoke(player);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            ResetAuthority();
            SetState(NetworkState.Shutdown, $"Session shut down: {shutdownReason}");
            GameLog.Warn("NET", $"Fusion Shutdown: {shutdownReason}");
        }

        public void OnConnectedToServer(NetworkRunner runner)
        {
            GameLog.Info("NET", "Connected to Fusion Server.");
        }

        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            GameLog.Warn("NET", $"Disconnected from Fusion Server: {reason}");
            SetState(NetworkState.Disconnected, $"Disconnected: {reason}");
        }

        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            GameLog.Error("NET", $"Connect failed to {remoteAddress}: {reason}");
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
