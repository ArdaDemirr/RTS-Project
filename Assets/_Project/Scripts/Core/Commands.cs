using System;
using System.IO;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Core
{
    public enum CommandType : byte
    {
        Move = 1,
        Attack = 2,
        Gather = 3,
        Build = 4,
        Train = 5,
        Research = 6,
        Stop = 7,
        CancelQueue = 8,
        SetRally = 9,
        Surrender = 10,
        Repair = 11,  // workers help an unfinished construction site or repair a damaged own building
        Demolish = 12,
        Deposit = 13,
        SetStance = 14,  // UnitStance as a byte (Core does not know the Gameplay enum)
        BuildLine = 15,  // TASKS 5.1 wall drag: several pieces, each validated and charged on its own by the host
        ConvertToGate = 16,  // TASKS 5.2: replace one own wall segment with a gate site in place
        Garrison = 17,       // TASKS 3.6 units take shelter inside Town Center, Tower, Castle
        Ungarrison = 18,     // TASKS 3.6 eject units or back to work
        MarketTrade = 19,    // TASKS 7.18 / AoE3 market resource exchange (buy/sell)
        CastAreaHeal = 20,   // Cami [Q] 2s circle-targeted area heal
        SetAutoReseed = 21   // Windmill / Farm AoE2-style Auto-Reseed toggle
    }

    public abstract class GameCommand
    {
        public PlayerSlot Issuer;
        public uint ClientSeq;

        public abstract CommandType Type { get; }

        public virtual void Write(BinaryWriter writer)
        {
            writer.Write((byte)Issuer);
            writer.Write(ClientSeq);
        }

        public virtual void Read(BinaryReader reader)
        {
            Issuer = (PlayerSlot)reader.ReadByte();
            ClientSeq = reader.ReadUInt32();
        }
    }

    public class MoveCommand : GameCommand
    {
        public override CommandType Type => CommandType.Move;

        public EntityId[] Units = Array.Empty<EntityId>();
        public Vector3 Target;
        public bool Queue;
        public byte Formation;   // formation chosen in the issuer's UI; the executor (host) lays out the slots
        // One formation across split commands (CommandBus splits >32 ids): this part holds slots
        // [GroupStart, GroupStart + Units.Length) of a GroupSize-unit layout facing FacingYaw. GroupSize 0 = standalone.
        public ushort GroupSize;
        public ushort GroupStart;
        public bool HasFacing;
        public float FacingYaw;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Units?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(Units[i].Value);
            }
            writer.Write(Target.x);
            writer.Write(Target.y);
            writer.Write(Target.z);
            writer.Write(Queue);
            writer.Write(Formation);
            writer.Write(GroupSize);
            writer.Write(GroupStart);
            writer.Write(HasFacing);
            writer.Write(FacingYaw);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Units = new EntityId[count];
            for (int i = 0; i < count; i++)
            {
                Units[i] = new EntityId(reader.ReadInt32());
            }
            Target = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            Queue = reader.ReadBoolean();
            Formation = reader.ReadByte();
            GroupSize = reader.ReadUInt16();
            GroupStart = reader.ReadUInt16();
            HasFacing = reader.ReadBoolean();
            FacingYaw = reader.ReadSingle();
        }
    }

    public class AttackCommand : GameCommand
    {
        public override CommandType Type => CommandType.Attack;

        public EntityId[] Units = Array.Empty<EntityId>();
        public EntityId Target;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Units?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(Units[i].Value);
            }
            writer.Write(Target.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Units = new EntityId[count];
            for (int i = 0; i < count; i++)
            {
                Units[i] = new EntityId(reader.ReadInt32());
            }
            Target = new EntityId(reader.ReadInt32());
        }
    }

    public class GatherCommand : GameCommand
    {
        public override CommandType Type => CommandType.Gather;

        public EntityId[] Workers = Array.Empty<EntityId>();
        public EntityId Node;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(Workers[i].Value);
            }
            writer.Write(Node.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++)
            {
                Workers[i] = new EntityId(reader.ReadInt32());
            }
            Node = new EntityId(reader.ReadInt32());
        }
    }

    public class BuildCommand : GameCommand
    {
        public override CommandType Type => CommandType.Build;

        public EntityId[] Workers = Array.Empty<EntityId>();
        public string BuildingDefId = string.Empty;
        public Vector3 Position;
        public float Yaw;
        public bool Queue;   // TASKS 3.2 Shift placement: append to the workers' build queue instead of replacing their task

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(Workers[i].Value);
            }
            writer.Write(BuildingDefId ?? string.Empty);
            writer.Write(Position.x);
            writer.Write(Position.y);
            writer.Write(Position.z);
            writer.Write(Yaw);
            writer.Write(Queue);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++)
            {
                Workers[i] = new EntityId(reader.ReadInt32());
            }
            BuildingDefId = reader.ReadString();
            Position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            Yaw = reader.ReadSingle();
            Queue = reader.ReadBoolean();
        }
    }

    /// <summary>
    /// TASKS 5.1: one dragged wall line. Every piece is checked (prereq/age, spot, fog) and charged on its own by the
    /// host, like a BuildCommand; pieces that fail are skipped. Workers build the pieces in this order.
    /// </summary>
    public class BuildLineCommand : GameCommand
    {
        public const int MaxPieces = 64;

        public override CommandType Type => CommandType.BuildLine;

        public EntityId[] Workers = Array.Empty<EntityId>();
        public string[] DefIds = Array.Empty<string>();      // per piece: "wall" or the gate id
        public Vector3[] Positions = Array.Empty<Vector3>();
        public float Yaw;
        public bool Queue;   // Shift held: append to the workers' build queue

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Workers[i].Value);
            int pieces = Math.Min(Math.Min(DefIds?.Length ?? 0, Positions?.Length ?? 0), MaxPieces);
            writer.Write((byte)pieces);
            for (int i = 0; i < pieces; i++)
            {
                writer.Write(DefIds[i] ?? string.Empty);
                writer.Write(Positions[i].x);
                writer.Write(Positions[i].y);
                writer.Write(Positions[i].z);
            }
            writer.Write(Yaw);
            writer.Write(Queue);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++) Workers[i] = new EntityId(reader.ReadInt32());
            byte pieces = reader.ReadByte();
            DefIds = new string[pieces];
            Positions = new Vector3[pieces];
            for (int i = 0; i < pieces; i++)
            {
                DefIds[i] = reader.ReadString();
                Positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            }
            Yaw = reader.ReadSingle();
            Queue = reader.ReadBoolean();
        }
    }

    /// <summary>
    /// TASKS 5.2: turn one own wall segment into a gate (AoE "convert to gate"). The host checks owner, wall id, gate
    /// prerequisites/age and price, removes the wall and starts a gate construction site at the wall's position and yaw.
    /// Sent by the wall's action panel button and by gate placement snapped onto a wall line.
    /// </summary>
    public class ConvertToGateCommand : GameCommand
    {
        public override CommandType Type => CommandType.ConvertToGate;

        public EntityId Wall;
        public EntityId[] Workers = Array.Empty<EntityId>();   // optional builders; empty = the owner's nearest free worker
        public bool Queue;   // Shift held: append to the workers' build queue

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Wall.Value);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Workers[i].Value);
            writer.Write(Queue);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Wall = new EntityId(reader.ReadInt32());
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++) Workers[i] = new EntityId(reader.ReadInt32());
            Queue = reader.ReadBoolean();
        }
    }

    public class TrainCommand : GameCommand
    {
        public override CommandType Type => CommandType.Train;

        public EntityId Building;
        public string UnitDefId = string.Empty;
        public int Count = 1;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(UnitDefId ?? string.Empty);
            writer.Write(Count);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            UnitDefId = reader.ReadString();
            Count = reader.ReadInt32();
        }
    }

    public class ResearchCommand : GameCommand
    {
        public override CommandType Type => CommandType.Research;

        public EntityId Building;
        public string TechId = string.Empty;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(TechId ?? string.Empty);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            TechId = reader.ReadString();
        }
    }

    public class StopCommand : GameCommand
    {
        public override CommandType Type => CommandType.Stop;

        public EntityId[] Units = Array.Empty<EntityId>();

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Units?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(Units[i].Value);
            }
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Units = new EntityId[count];
            for (int i = 0; i < count; i++)
            {
                Units[i] = new EntityId(reader.ReadInt32());
            }
        }
    }

    public class CancelQueueCommand : GameCommand
    {
        public override CommandType Type => CommandType.CancelQueue;

        public EntityId Building;
        public int QueueIndex;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(QueueIndex);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            QueueIndex = reader.ReadInt32();
        }
    }

    public class DemolishCommand : GameCommand
    {
        public override CommandType Type => CommandType.Demolish;

        public EntityId Building;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
        }
    }

    public class SetRallyCommand : GameCommand
    {
        public override CommandType Type => CommandType.SetRally;

        public EntityId Building;
        public Vector3 RallyPoint;
        public EntityId Node;   // optional: rally onto a resource node (new workers start gathering it)

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(RallyPoint.x);
            writer.Write(RallyPoint.y);
            writer.Write(RallyPoint.z);
            writer.Write(Node.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            RallyPoint = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            Node = new EntityId(reader.ReadInt32());
        }
    }

    public class SurrenderCommand : GameCommand
    {
        public override CommandType Type => CommandType.Surrender;
    }

    public class RepairCommand : GameCommand
    {
        public override CommandType Type => CommandType.Repair;

        public EntityId[] Workers = Array.Empty<EntityId>();
        public EntityId Building;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Workers[i].Value);
            writer.Write(Building.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++) Workers[i] = new EntityId(reader.ReadInt32());
            Building = new EntityId(reader.ReadInt32());
        }
    }

    public class DepositCommand : GameCommand
    {
        public override CommandType Type => CommandType.Deposit;

        public EntityId[] Workers = Array.Empty<EntityId>();
        public EntityId Building;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Workers?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Workers[i].Value);
            writer.Write(Building.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Workers = new EntityId[count];
            for (int i = 0; i < count; i++) Workers[i] = new EntityId(reader.ReadInt32());
            Building = new EntityId(reader.ReadInt32());
        }
    }

    public class SetStanceCommand : GameCommand
    {
        public override CommandType Type => CommandType.SetStance;

        public EntityId[] Units = Array.Empty<EntityId>();
        public byte Stance;   // Emberfront.Gameplay.UnitStance

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Units?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Units[i].Value);
            writer.Write(Stance);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Units = new EntityId[count];
            for (int i = 0; i < count; i++) Units[i] = new EntityId(reader.ReadInt32());
            Stance = reader.ReadByte();
        }
    }

    public class GarrisonCommand : GameCommand
    {
        public override CommandType Type => CommandType.Garrison;

        public EntityId[] Units = Array.Empty<EntityId>();
        public EntityId Building;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            byte count = (byte)Math.Min(Units?.Length ?? 0, 32);
            writer.Write(count);
            for (int i = 0; i < count; i++) writer.Write(Units[i].Value);
            writer.Write(Building.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            byte count = reader.ReadByte();
            Units = new EntityId[count];
            for (int i = 0; i < count; i++) Units[i] = new EntityId(reader.ReadInt32());
            Building = new EntityId(reader.ReadInt32());
        }
    }

    public class UngarrisonCommand : GameCommand
    {
        public override CommandType Type => CommandType.Ungarrison;

        public EntityId Building;
        public bool BackToWork;
        public EntityId Unit;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(BackToWork);
            writer.Write(Unit.Value);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            BackToWork = reader.ReadBoolean();
            Unit = new EntityId(reader.ReadInt32());
        }
    }

    public class MarketTradeCommand : GameCommand
    {
        public override CommandType Type => CommandType.MarketTrade;

        public EntityId Building;
        public ResourceType Resource; // Food, Wood, Stone
        public bool IsBuy; // true = Buy (Spend Gold -> Gain Resource), false = Sell (Spend Resource -> Gain Gold)
        public int Amount = 100;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write((byte)Resource);
            writer.Write(IsBuy);
            writer.Write(Amount);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            Resource = (ResourceType)reader.ReadByte();
            IsBuy = reader.ReadBoolean();
            Amount = reader.ReadInt32();
        }
    }

    public class CastAreaHealCommand : GameCommand
    {
        public override CommandType Type => CommandType.CastAreaHeal;

        public EntityId Building;
        public Vector3 Center;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Building.Value);
            writer.Write(Center.x);
            writer.Write(Center.y);
            writer.Write(Center.z);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Building = new EntityId(reader.ReadInt32());
            Center = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }
    }

    public class SetAutoReseedCommand : GameCommand
    {
        public override CommandType Type => CommandType.SetAutoReseed;

        public bool Enabled;

        public override void Write(BinaryWriter writer)
        {
            base.Write(writer);
            writer.Write(Enabled);
        }

        public override void Read(BinaryReader reader)
        {
            base.Read(reader);
            Enabled = reader.ReadBoolean();
        }
    }
}
