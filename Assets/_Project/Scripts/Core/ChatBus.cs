using System;

namespace Emberfront.Core
{
    /// <summary>
    /// Chat entry point: UI calls Send; offline the message is shown locally, online the installed Transport
    /// (Fusion, in the Network assembly) routes it through the host, which calls Deliver on every peer.
    /// </summary>
    public static class ChatBus
    {
        public const int MaxLength = 200;

        public static event Action<PlayerSlot, string> MessageReceived;

        /// <summary>Set by the network layer while a session is running; null offline.</summary>
        public static Action<string> Transport { get; set; }

        public static void Send(string text)
        {
            text = Clean(text);
            if (text == null) return;
            if (Transport != null) Transport(text);
            else Deliver(GameAuthority.LocalSlot, text);
        }

        /// <summary>Trims and caps a message; null when empty.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            return text.Length > MaxLength ? text.Substring(0, MaxLength) : text;
        }

        public static void Deliver(PlayerSlot from, string text) => MessageReceived?.Invoke(from, text);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { MessageReceived = null; Transport = null; }
    }
}
