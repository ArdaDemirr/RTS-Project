using System;
using System.IO;

namespace Emberfront.Core
{
    public static class CommandCodec
    {
        public static byte[] Encode(GameCommand cmd)
        {
            if (cmd == null) throw new ArgumentNullException(nameof(cmd));

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);

            writer.Write((byte)cmd.Type);
            cmd.Write(writer);
            writer.Flush();
            return ms.ToArray();
        }

        public static GameCommand Decode(byte[] data)
        {
            if (data == null || data.Length == 0)
                throw new ArgumentException("Command data cannot be null or empty", nameof(data));

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);

            CommandType type = (CommandType)reader.ReadByte();
            GameCommand cmd = CreateInstance(type);
            cmd.Read(reader);
            return cmd;
        }

        private static GameCommand CreateInstance(CommandType type)
        {
            return type switch
            {
                CommandType.Move => new MoveCommand(),
                CommandType.Attack => new AttackCommand(),
                CommandType.Gather => new GatherCommand(),
                CommandType.Build => new BuildCommand(),
                CommandType.Train => new TrainCommand(),
                CommandType.Research => new ResearchCommand(),
                CommandType.Stop => new StopCommand(),
                CommandType.CancelQueue => new CancelQueueCommand(),
                CommandType.SetRally => new SetRallyCommand(),
                CommandType.Surrender => new SurrenderCommand(),
                CommandType.Repair => new RepairCommand(),
                CommandType.Demolish => new DemolishCommand(),
                CommandType.Deposit => new DepositCommand(),
                CommandType.SetStance => new SetStanceCommand(),
                CommandType.BuildLine => new BuildLineCommand(),
                CommandType.ConvertToGate => new ConvertToGateCommand(),
                CommandType.Garrison => new GarrisonCommand(),
                CommandType.Ungarrison => new UngarrisonCommand(),
                CommandType.MarketTrade => new MarketTradeCommand(),
                CommandType.CastAreaHeal => new CastAreaHealCommand(),
                CommandType.SetAutoReseed => new SetAutoReseedCommand(),
                _ => throw new NotSupportedException($"Unknown command type: {type}")
            };
        }
    }
}
