using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;
using Fusion.Sockets;

namespace Emberfront.Network.Commands
{
    /// <summary>
    /// Online command path (plan §6.6, Task N3): a client sends encoded commands to the host, which stamps the real
    /// issuer from the sending PlayerRef and runs CommandExecutor; the host executes its own commands directly.
    /// Uses Fusion's reliable data stream instead of an RPC: no NetworkObject prefab or extra weaving needed,
    /// and the payload has no small RPC size cap.
    /// </summary>
    public class FusionCommandTransport : ICommandTransport
    {
        public static readonly ReliableKey CommandKey = ReliableKey.FromInts(0x454D4252, 1, 0, 0);   // "EMBR", channel 1
        public static readonly ReliableKey ResultKey = ReliableKey.FromInts(0x454D4252, 4, 0, 0);    // host -> issuing client: rejection verdict
        const int MaxPayloadBytes = 1024;   // a 32-unit move is ~150 bytes; anything far larger is garbage or abuse

        readonly NetworkRunner _runner;

        public FusionCommandTransport(NetworkRunner runner) => _runner = runner;

        public void Send(GameCommand cmd)
        {
            if (_runner == null || !_runner.IsRunning) { GameLog.Warn("CMD", $"Runner not running, dropped {cmd.Type}"); return; }
            // The host's own orders run in-process: Fusion loops host data back with sender PlayerRef.None,
            // which must stay rejected so no one can pass as "no player".
            if (_runner.IsServer) { CommandBus.ReportResult(cmd, CommandExecutor.Execute(cmd)); return; }
            _runner.SendReliableDataToServer(CommandKey, CommandCodec.Encode(cmd));
        }

        /// <summary>
        /// Called from the runner callback. Host: a client's command (execute, send a rejection back to that client).
        /// Client: the host's rejection of one of our commands. Returns false when the data was not for us.
        /// </summary>
        public static bool HandleReceived(NetworkRunner runner, PlayerRef sender, ReliableKey key, ReadOnlySpan<byte> data,
                                          Func<PlayerRef, PlayerSlot> slotOf)
        {
            if (key == ResultKey)
            {
                if (runner.IsServer) return true;   // verdicts only ever flow to clients
                if (CommandResultCodec.TryDecode(data.ToArray(), out uint seq, out var verdict)) CommandBus.ReportRemoteResult(seq, verdict);
                else GameLog.Warn("CMD", "undecodable command result dropped");
                return true;
            }
            if (key != CommandKey) return false;
            if (!runner.IsServer) return true;   // commands only ever flow to the host

            var slot = slotOf(sender);
            if (slot != PlayerSlot.P1 && slot != PlayerSlot.P2) { GameLog.Warn("CMD", $"Command from {sender} without a slot, dropped"); return true; }
            if (data.Length == 0 || data.Length > MaxPayloadBytes) { GameLog.Warn("CMD", $"{slot}: bad payload size {data.Length}, dropped"); return true; }

            GameCommand cmd;
            try { cmd = CommandCodec.Decode(data.ToArray()); }
            catch (Exception e) { GameLog.Warn("CMD", $"{slot}: undecodable command dropped ({e.GetType().Name})"); return true; }

            cmd.Issuer = slot;   // never trust the issuer the client wrote (plan §6.6)
            var result = CommandExecutor.Execute(cmd);
            CommandBus.ReportResult(cmd, result);
            // only rejections go back (accepted orders show up in the replicated state); the client's pre-checks cannot
            // see races (resources spent meanwhile, spot taken, fog, full queue), so without this it would fail silently
            if (!result.Ok && sender != runner.LocalPlayer)
                runner.SendReliableDataToPlayer(sender, ResultKey, CommandResultCodec.Encode(cmd.ClientSeq, result));
            return true;
        }
    }
}
