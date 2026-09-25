using Emberfront.Core;
using Emberfront.Network.Bootstrap;
using UnityEngine;

namespace Emberfront.Network.Lobby
{
    [RequireComponent(typeof(LobbyController))]
    public class NetworkLobbyUI : MonoBehaviour
    {
        private LobbyController _controller;
        private string _sessionInput = "EmberfrontRoom";
        private string _statusMessage = "Ready to connect";

        private void Awake()
        {
            _controller = GetComponent<LobbyController>();
        }

        private void Start()
        {
            if (NetworkBootstrap.Instance != null)
            {
                NetworkBootstrap.Instance.OnStateChanged += HandleStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (NetworkBootstrap.Instance != null)
            {
                NetworkBootstrap.Instance.OnStateChanged -= HandleStateChanged;
            }
        }

        private void HandleStateChanged(NetworkState state, string message)
        {
            _statusMessage = $"[{state}] {message}";
        }

        private void OnGUI()
        {
            // Simple, immediate-mode lobby UI for testing connection
            GUILayout.BeginArea(new Rect(20, 20, 320, 260), GUI.skin.box);
            GUILayout.Label("<b>Emberfront RTS - Network Lobby</b>", GUI.skin.label);
            GUILayout.Space(8);

            var bootstrap = NetworkBootstrap.Instance;
            bool isConnected = bootstrap != null && bootstrap.State == NetworkState.Connected;
            bool isConnecting = bootstrap != null && bootstrap.State == NetworkState.Connecting;

            if (!isConnected && !isConnecting)
            {
                GUILayout.Label("Room / Session Name:");
                _sessionInput = GUILayout.TextField(_sessionInput, 30);
                _controller.SessionName = _sessionInput;
                GUILayout.Space(8);

                if (GUILayout.Button("Host Match (Player 1)", GUILayout.Height(35)))
                {
                    _controller.HostGame();
                }

                GUILayout.Space(4);

                if (GUILayout.Button("Join Match (Player 2)", GUILayout.Height(35)))
                {
                    _controller.JoinGame();
                }
            }
            else
            {
                GUILayout.Label($"Room: <b>{bootstrap?.CurrentSessionName}</b>");
                GUILayout.Label($"Role: <b>{(GameAuthority.IsAuthority ? "Host (StateAuthority)" : "Client")}</b>");
                GUILayout.Label($"Slot: <b>{GameAuthority.LocalSlot}</b>");
                GUILayout.Space(8);

                if (GUILayout.Button("Disconnect / Leave", GUILayout.Height(30)))
                {
                    _controller.LeaveGame();
                }
            }

            GUILayout.Space(10);
            GUILayout.Label($"Status: {_statusMessage}", GUI.skin.box);
            GUILayout.EndArea();
        }
    }
}
