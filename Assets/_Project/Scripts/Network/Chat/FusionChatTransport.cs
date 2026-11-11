using System;
using System.Text;
using Emberfront.Core;
using Fusion;
using Fusion.Sockets;

namespace Emberfront.Network.Chat
{
    /// <summary>
    /// Online chat over Fusion reliable data (channel 3). A client sends plain UTF-8 text to the host; the host
    /// stamps the sender slot itself (never trusting the client), delivers locally and forwards [slot byte + text]
    /// to every other player. Clients only accept what the host forwards.
    /// </summary>
    public class FusionChatTransport
    {
        public static readonly ReliableKey ChatKey = ReliableKey.FromInts(0x454D4252, 3, 0, 0);   // "EMBR", channel 3
        const int MaxPayloadBytes = ChatBus.MaxLength * 4 + 8;   // UTF-8 worst case plus slot byte

        readonly NetworkRunner _runner;

        public FusionChatTransport(NetworkRunner runner) => _runner = runner;

        public void Send(string text)
        {
            if (_runner == null || !_runner.IsRunning) return;
            if (_runner.IsServer) { DeliverAndForward(_runner, GameAuthority.LocalSlot, text); return; }
            _runner.SendReliableDataToServer(ChatKey, Encoding.UTF8.GetBytes(text));
        }

        static void DeliverAndForward(NetworkRunner runner, PlayerSlot slot, string text)
        {
            ChatBus.Deliver(slot, text);
            var body = Encoding.UTF8.GetBytes(text);
            var bytes = new byte[body.Length + 1];
            bytes[0] = (byte)slot;
            Buffer.BlockCopy(body, 0, bytes, 1, body.Length);
            foreach (var player in runner.ActivePlayers)
                if (player != runner.LocalPlayer) runner.SendReliableDataToPlayer(player, ChatKey, bytes);
        }

        /// <summary>Runner callback. Returns false when the data is not chat.</summary>
        public static bool HandleReceived(NetworkRunner runner, PlayerRef sender, ReliableKey key, ReadOnlySpan<byte> data,
                                          Func<PlayerRef, PlayerSlot> slotOf)
        {
            if (key != ChatKey) return false;
            if (data.Length == 0 || data.Length > MaxPayloadBytes) return true;

            try
            {
                if (runner.IsServer)
                {
                    var slot = slotOf(sender);
                    if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2) return true;   // unknown sender, dropped
                    var text = ChatBus.Clean(Encoding.UTF8.GetString(data.ToArray()));
                    if (text != null) DeliverAndForward(runner, slot, text);
                }
                else
                {
                    var slot = (PlayerSlot)data[0];
                    if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2) return true;
                    var text = ChatBus.Clean(Encoding.UTF8.GetString(data.Slice(1).ToArray()));
                    if (text != null) ChatBus.Deliver(slot, text);
                }
            }
            catch (Exception e) { GameLog.Warn("NET", $"Bad chat message dropped ({e.GetType().Name})"); }
            return true;
        }
    }
}
