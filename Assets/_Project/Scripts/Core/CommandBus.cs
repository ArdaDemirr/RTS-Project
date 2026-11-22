using System;
using System.Collections.Generic;

namespace Emberfront.Core
{
    /// <summary>
    /// Single entry point for every gameplay order (plan §6.6): player input and the AI commander both submit here.
    /// Stamps the local issuer and a sequence number, splits oversized unit lists, and hands the command to
    /// GameServices.Commands (offline: direct executor; online: Fusion RPC to the host, which re-stamps Issuer).
    /// </summary>
    public static class CommandBus
    {
        public const int MaxEntitiesPerCommand = 32;   // MoveCommand & co. serialize at most 32 ids (RPC payload limit)

        static uint _seq;

        // the last sent parts, so a rejection the host sends back (by ClientSeq) can be matched to its command
        const int SentMemory = 64;
        static readonly GameCommand[] _sent = new GameCommand[SentMemory];

        /// <summary>
        /// Raised with the executor's verdict: offline/host right after execution; on a remote client only for rejections,
        /// which the host sends back (FusionCommandTransport) and <see cref="ReportRemoteResult"/> matches to the command.
        /// </summary>
        public static event Action<GameCommand, CommandResult> OnResult;

        public static void Submit(GameCommand cmd)
        {
            if (cmd == null) return;
            var transport = GameServices.Commands;
            if (transport == null)
            {
                GameLog.Warn("CMD", $"No command transport registered, dropped {cmd.Type}");
                return;
            }
            foreach (var part in Split(cmd))
            {
                part.Issuer = GameAuthority.LocalSlot;
                part.ClientSeq = ++_seq;
                _sent[part.ClientSeq % SentMemory] = part;
                transport.Send(part);
            }
        }

        public static void ReportResult(GameCommand cmd, CommandResult result) => OnResult?.Invoke(cmd, result);

        /// <summary>
        /// Client side: the host's verdict for one of this peer's commands, identified by its ClientSeq. Raises OnResult with
        /// the original command (so listeners see Type, defs and the local Issuer). Unknown or too old seqs are ignored.
        /// Returns true when it was matched.
        /// </summary>
        public static bool ReportRemoteResult(uint clientSeq, CommandResult result)
        {
            int i = (int)(clientSeq % SentMemory);
            var cmd = _sent[i];
            if (cmd == null || cmd.ClientSeq != clientSeq) return false;
            _sent[i] = null;   // one verdict per command
            ReportResult(cmd, result);
            return true;
        }

        /// <summary>Splits unit lists longer than MaxEntitiesPerCommand into several commands of the same kind.</summary>
        public static IEnumerable<GameCommand> Split(GameCommand cmd)
        {
            switch (cmd)
            {
                case MoveCommand m when m.Units.Length > MaxEntitiesPerCommand:
                {
                    // every part keeps its slot range of ONE formation (the issuer sorted the ids by slot)
                    int groupSize = m.GroupSize > 0 ? m.GroupSize : m.Units.Length;
                    int start = m.GroupStart;
                    foreach (var chunk in Chunks(m.Units))
                    {
                        yield return new MoveCommand
                        {
                            Units = chunk, Target = m.Target, Queue = m.Queue, Formation = m.Formation,
                            GroupSize = (ushort)groupSize, GroupStart = (ushort)start, HasFacing = m.HasFacing, FacingYaw = m.FacingYaw
                        };
                        start += chunk.Length;
                    }
                    yield break;
                }
                case AttackCommand a when a.Units.Length > MaxEntitiesPerCommand:
                    foreach (var chunk in Chunks(a.Units)) yield return new AttackCommand { Units = chunk, Target = a.Target };
                    yield break;
                case GatherCommand g when g.Workers.Length > MaxEntitiesPerCommand:
                    foreach (var chunk in Chunks(g.Workers)) yield return new GatherCommand { Workers = chunk, Node = g.Node };
                    yield break;
                case StopCommand s when s.Units.Length > MaxEntitiesPerCommand:
                    foreach (var chunk in Chunks(s.Units)) yield return new StopCommand { Units = chunk };
                    yield break;
                case RepairCommand r when r.Workers.Length > MaxEntitiesPerCommand:
                    foreach (var chunk in Chunks(r.Workers)) yield return new RepairCommand { Workers = chunk, Building = r.Building };
                    yield break;
                default:
                    yield return cmd;
                    yield break;
            }
        }

        static IEnumerable<EntityId[]> Chunks(EntityId[] ids)
        {
            for (int i = 0; i < ids.Length; i += MaxEntitiesPerCommand)
            {
                int n = Math.Min(MaxEntitiesPerCommand, ids.Length - i);
                var chunk = new EntityId[n];
                Array.Copy(ids, i, chunk, 0, n);
                yield return chunk;
            }
        }

        /// <summary>Restarts the sequence counter and drops stale listeners (test hook; also runs at every play start
        /// because this project disables domain reload, so statics would otherwise survive between sessions).</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForTests() { _seq = 0; OnResult = null; Array.Clear(_sent, 0, _sent.Length); }
    }

    /// <summary>
    /// Wire format of a host verdict sent back to the issuing client (only rejections are sent): ClientSeq, Ok, Code, Message.
    /// Pure (no Fusion), so it is unit-testable; the Network layer only moves the bytes.
    /// </summary>
    public static class CommandResultCodec
    {
        public const int MaxMessageChars = 160;

        public static byte[] Encode(uint clientSeq, CommandResult result)
        {
            using var ms = new System.IO.MemoryStream();
            using var w = new System.IO.BinaryWriter(ms);
            w.Write(clientSeq);
            w.Write(result.Ok);
            w.Write(result.Code ?? string.Empty);
            string msg = result.Message ?? string.Empty;
            w.Write(msg.Length > MaxMessageChars ? msg.Substring(0, MaxMessageChars) : msg);
            w.Flush();
            return ms.ToArray();
        }

        public static bool TryDecode(byte[] data, out uint clientSeq, out CommandResult result)
        {
            clientSeq = 0;
            result = default;
            if (data == null || data.Length < 7) return false;
            try
            {
                using var ms = new System.IO.MemoryStream(data);
                using var r = new System.IO.BinaryReader(ms);
                clientSeq = r.ReadUInt32();
                result = new CommandResult { Ok = r.ReadBoolean(), Code = r.ReadString(), Message = r.ReadString() };
                return ms.Position == ms.Length;
            }
            catch (Exception) { return false; }   // truncated or garbage bytes (EndOfStream, bad string length)
        }
    }
}
