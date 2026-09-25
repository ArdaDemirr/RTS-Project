using System;

namespace Emberfront.Core
{
    [Serializable]
    public readonly struct EntityId : IEquatable<EntityId>
    {
        public readonly int Value;

        public static readonly EntityId None = new EntityId(0);

        public EntityId(int value)
        {
            Value = value;
        }

        public bool IsValid => Value > 0;

        public bool Equals(EntityId other) => Value == other.Value;

        public override bool Equals(object obj) => obj is EntityId other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => $"E{Value}";

        public static bool operator ==(EntityId a, EntityId b) => a.Value == b.Value;
        public static bool operator !=(EntityId a, EntityId b) => a.Value != b.Value;
    }
}
