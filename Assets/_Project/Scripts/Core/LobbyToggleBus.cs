using System;
using UnityEngine;

namespace Emberfront.Core
{
    /// <summary>
    /// Decoupled bridge between the TopBar "Çok Oyunculu" HUD button (Emberfront.UI)
    /// and the NetworkLobbyUI overlay (Emberfront.Network.Lobby) without assembly coupling.
    /// </summary>
    public static class LobbyToggleBus
    {
        public static event Action ToggleRequested;
        public static bool TopBarButtonHosted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ToggleRequested = null;
            TopBarButtonHosted = false;
        }

        public static void RequestToggle() => ToggleRequested?.Invoke();
    }
}
