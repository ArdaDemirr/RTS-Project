using System;
using UnityEngine;

namespace Emberfront.Core
{
    /// <summary>
    /// Decoupled bridge between the TopBar "Çok Oyunculu" HUD button + uGUI dropdown panel (Emberfront.UI)
    /// and the NetworkLobbyUI / LobbyController backend (Emberfront.Network.Lobby) without assembly coupling.
    /// </summary>
    public static class LobbyToggleBus
    {
        public static event Action ToggleRequested;
        public static event Action<string> HostRequested;
        public static event Action<string> JoinRequested;
        public static event Action LeaveRequested;

        public static bool TopBarButtonHosted;
        public static bool NativePanelHosted;

        public static string SessionName = "EmberfrontRoom";
        public static string CurrentSessionName = "";
        public static string StatusMessage = "Bağlanmaya hazır";
        public static bool IsConnected;
        public static bool IsConnecting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ToggleRequested = null;
            HostRequested = null;
            JoinRequested = null;
            LeaveRequested = null;
            TopBarButtonHosted = false;
            NativePanelHosted = false;
            SessionName = "EmberfrontRoom";
            CurrentSessionName = "";
            StatusMessage = "Bağlanmaya hazır";
            IsConnected = false;
            IsConnecting = false;
        }

        public static void RequestToggle() => ToggleRequested?.Invoke();

        public static void RequestHost(string roomName)
        {
            SessionName = string.IsNullOrWhiteSpace(roomName) ? "EmberfrontRoom" : roomName.Trim();
            HostRequested?.Invoke(SessionName);
        }

        public static void RequestJoin(string roomName)
        {
            SessionName = string.IsNullOrWhiteSpace(roomName) ? "EmberfrontRoom" : roomName.Trim();
            JoinRequested?.Invoke(SessionName);
        }

        public static void RequestLeave() => LeaveRequested?.Invoke();
    }
}
