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

        /// <summary>Raised with the executor's verdict (offline/host only; a remote client learns results later via N7).</summary>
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
                transport.Send(part);
            }
        }

        public static void ReportResult(GameCommand cmd, CommandResult result) => OnResult?.Invoke(cmd, result);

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
        public static void ResetForTests() { _seq = 0; OnResult = null; }
    }
}
