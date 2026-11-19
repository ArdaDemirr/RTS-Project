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
        SetStance = 14   // UnitStance as a byte (Core does not know the Gameplay enum)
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
}
