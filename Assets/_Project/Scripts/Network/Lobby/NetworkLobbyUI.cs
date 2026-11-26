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
        private string _statusMessage = "Bağlanmaya hazır";
        // "Gizle" collapses it to one button so the panel does not cover the game. The default follows the session:
        // expanded in the lobby (no running/connecting session, also after leaving or play-again), collapsed once a
        // match runs. The player's own toggle holds until the session state flips again.
        private bool _open;
        // below the top bar (60) + worker/group banners (128) so the panel never covers them
        private const float PanelTop = 200f;
        private bool? _lastInSession;

        private void Awake()
        {
            _controller = GetComponent<LobbyController>();
        }

        private void OnEnable()
        {
            LobbyToggleBus.ToggleRequested += HandleExternalToggle;
            LobbyToggleBus.HostRequested += HandleHostRequested;
            LobbyToggleBus.JoinRequested += HandleJoinRequested;
            LobbyToggleBus.LeaveRequested += HandleLeaveRequested;
        }

        private void OnDisable()
        {
            LobbyToggleBus.ToggleRequested -= HandleExternalToggle;
            LobbyToggleBus.HostRequested -= HandleHostRequested;
            LobbyToggleBus.JoinRequested -= HandleJoinRequested;
            LobbyToggleBus.LeaveRequested -= HandleLeaveRequested;
        }

        private void HandleExternalToggle()
        {
            _open = !_open;
        }

        private void HandleHostRequested(string roomName)
        {
            _sessionInput = roomName;
            if (_controller != null)
            {
                _controller.SessionName = roomName;
                _controller.HostGame();
            }
        }

        private void HandleJoinRequested(string roomName)
        {
            _sessionInput = roomName;
            if (_controller != null)
            {
                _controller.SessionName = roomName;
                _controller.JoinGame();
            }
        }

        private void HandleLeaveRequested()
        {
            if (_controller != null) _controller.LeaveGame();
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
            _statusMessage = $"[{StateLabel(state)}] {TranslateMessage(message)}";
            LobbyToggleBus.StatusMessage = _statusMessage;
        }

        private static string StateLabel(NetworkState s) => s switch
        {
            NetworkState.Disconnected => "Bağlı değil",
            NetworkState.Connecting => "Bağlanıyor",
            NetworkState.Connected => "Bağlı",
            NetworkState.Shutdown => "Kapandı",
            _ => s.ToString()
        };

        // NetworkBootstrap messages are English (log-style); show them in Turkish to the player.
        private static string TranslateMessage(string m)
        {
            if (string.IsNullOrEmpty(m)) return m;
            if (m == "Starting Host session...") return "Oda kuruluyor...";
            if (m == "Disconnected") return "Bağlantı kesildi";
            if (m.StartsWith("Host connected to room: ")) return "Oda kuruldu: " + m.Substring(24);
            if (m.StartsWith("Client connected to room: ")) return "Odaya katıldın: " + m.Substring(26);
            if (m.StartsWith("Failed to start Host: ")) return "Oda kurulamadı: " + m.Substring(22);
            if (m.StartsWith("Failed to connect: ")) return "Bağlanılamadı: " + m.Substring(19);
            if (m.StartsWith("Connecting to room '")) return "Odaya bağlanılıyor: " + m.Substring(20).Replace("' as Client...", "");
            if (m.StartsWith("Session shut down: ")) return "Oturum kapandı: " + m.Substring(19);
            if (m.StartsWith("Disconnected: ")) return "Bağlantı kesildi: " + m.Substring(14);
            if (m.StartsWith("Connect failed: ")) return "Bağlantı başarısız: " + m.Substring(16);
            return m;
        }

        private void Update()
        {
            var net = NetworkBootstrap.Instance;
            LobbyToggleBus.IsConnected = net != null && net.State == NetworkState.Connected;
            LobbyToggleBus.IsConnecting = net != null && net.State == NetworkState.Connecting;
            LobbyToggleBus.CurrentSessionName = net != null ? (net.CurrentSessionName ?? "") : "";
            LobbyToggleBus.StatusMessage = _statusMessage;
        }

        private void OnGUI()
        {
            if (LobbyToggleBus.NativePanelHosted) return;

            // Fallback immediate-mode lobby UI when TopBar uGUI dropdown is not present
            var net = NetworkBootstrap.Instance;
            bool inSession = net != null && (net.State == NetworkState.Connected || net.State == NetworkState.Connecting);
            if (_lastInSession != inSession) { _lastInSession = inSession; _open = false; }   // collapsed offline and while connected; the player opens it on click

            if (!_open)
            {
                if (!LobbyToggleBus.TopBarButtonHosted)
                {
                    if (GUI.Button(new Rect(20, PanelTop, 120, 26), "Çok Oyunculu")) _open = true;
                }
                return;
            }
            float panelX = LobbyToggleBus.TopBarButtonHosted ? Mathf.Max(20f, Screen.width - 700f) : 20f;
            float panelY = LobbyToggleBus.TopBarButtonHosted ? 68f : PanelTop;
            GUILayout.BeginArea(new Rect(panelX, panelY, 320, 290), GUI.skin.box);
            if (GUILayout.Button("Gizle", GUILayout.Width(60))) _open = false;
            GUILayout.Label("<b>Emberfront - Çok Oyunculu Lobi</b>", GUI.skin.label);
            GUILayout.Space(8);

            var bootstrap = NetworkBootstrap.Instance;
            bool isConnected = bootstrap != null && bootstrap.State == NetworkState.Connected;
            bool isConnecting = bootstrap != null && bootstrap.State == NetworkState.Connecting;

            if (!isConnected && !isConnecting)
            {
                GUILayout.Label("Oda / Oturum Adı:");
                _sessionInput = GUILayout.TextField(_sessionInput, 30);
                _controller.SessionName = _sessionInput;
                GUILayout.Space(8);

                if (GUILayout.Button("Maçı Kur (Oyuncu 1)", GUILayout.Height(35)))
                {
                    _controller.HostGame();
                }

                GUILayout.Space(4);

                if (GUILayout.Button("Maça Katıl (Oyuncu 2)", GUILayout.Height(35)))
                {
                    _controller.JoinGame();
                }
            }
            else
            {
                GUILayout.Label($"Oda: <b>{bootstrap?.CurrentSessionName}</b>");
                GUILayout.Label($"Rol: <b>{(GameAuthority.IsAuthority ? "Ev Sahibi" : "Katılımcı")}</b>");
                GUILayout.Label($"Oyuncu: <b>{GameAuthority.LocalSlot}</b>");
                GUILayout.Space(8);

                if (GUILayout.Button("Bağlantıyı Kes / Ayrıl", GUILayout.Height(30)))
                {
                    _controller.LeaveGame();
                }
            }

            GUILayout.Space(10);
            GUILayout.Label($"Durum: {_statusMessage}", GUI.skin.box);
            GUILayout.EndArea();
        }
    }
}
