using Emberfront.Core;
using Emberfront.Network.Bootstrap;
using UnityEngine;

namespace Emberfront.Network.Lobby
{
    public class LobbyController : MonoBehaviour
    {
        [SerializeField] private string defaultSessionName = "EmberfrontMatch";

        public string SessionName { get; set; }

        private void Start()
        {
            if (string.IsNullOrEmpty(SessionName))
            {
                SessionName = defaultSessionName;
            }
        }

        public void HostGame()
        {
            if (NetworkBootstrap.Instance == null)
            {
                CreateBootstrapIfNeeded();
            }

            string session = string.IsNullOrWhiteSpace(SessionName) ? defaultSessionName : SessionName.Trim();
            GameLog.Info("LOBBY", $"Requesting Host on session: {session}");
            NetworkBootstrap.Instance.StartHost(session);
        }

        public void JoinGame()
        {
            if (NetworkBootstrap.Instance == null)
            {
                CreateBootstrapIfNeeded();
            }

            string session = string.IsNullOrWhiteSpace(SessionName) ? defaultSessionName : SessionName.Trim();
            GameLog.Info("LOBBY", $"Requesting Join on session: {session}");
            NetworkBootstrap.Instance.StartClient(session);
        }

        public void LeaveGame()
        {
            if (NetworkBootstrap.Instance != null)
            {
                NetworkBootstrap.Instance.Disconnect();
            }
        }

        private void CreateBootstrapIfNeeded()
        {
            var go = new GameObject("NetworkBootstrap");
            go.AddComponent<NetworkBootstrap>();
        }
    }
}
