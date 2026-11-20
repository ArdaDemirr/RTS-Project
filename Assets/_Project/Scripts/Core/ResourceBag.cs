using System;

namespace Emberfront.Core
{
    [Serializable]
    public struct ResourceBag : IEquatable<ResourceBag>
    {
        public int Wood;
        public int Food;
        public int Gold;
        public int Stone;

        public ResourceBag(int wood, int food, int gold) : this(wood, food, gold, 0) { }

        public ResourceBag(int wood, int food, int gold, int stone)
        {
            Wood = wood;
            Food = food;
            Gold = gold;
            Stone = stone;
        }

        public static ResourceBag Zero => new ResourceBag(0, 0, 0, 0);

        public bool IsZero => Wood <= 0 && Food <= 0 && Gold <= 0 && Stone <= 0;

        public int Get(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood: return Wood;
                case ResourceType.Food: return Food;
                case ResourceType.Gold: return Gold;
                case ResourceType.Stone: return Stone;
                default: return 0;
            }
        }

        public bool Covers(ResourceBag cost)
        {
            return Wood >= cost.Wood && Food >= cost.Food && Gold >= cost.Gold && Stone >= cost.Stone;
        }

        public static ResourceBag operator +(ResourceBag a, ResourceBag b)
        {
            return new ResourceBag(a.Wood + b.Wood, a.Food + b.Food, a.Gold + b.Gold, a.Stone + b.Stone);
        }

        public static ResourceBag operator -(ResourceBag a, ResourceBag b)
        {
            return new ResourceBag(
                Math.Max(0, a.Wood - b.Wood),
                Math.Max(0, a.Food - b.Food),
                Math.Max(0, a.Gold - b.Gold),
                Math.Max(0, a.Stone - b.Stone)
            );
        }

        public static ResourceBag operator *(ResourceBag a, int multiplier)
        {
            if (multiplier <= 0) return Zero;
            return new ResourceBag(a.Wood * multiplier, a.Food * multiplier, a.Gold * multiplier, a.Stone * multiplier);
        }

        public bool Equals(ResourceBag other)
        {
            return Wood == other.Wood && Food == other.Food && Gold == other.Gold && Stone == other.Stone;
        }

        public override bool Equals(object obj)
        {
            return obj is ResourceBag other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Wood, Food, Gold, Stone);
        }

        public static bool operator ==(ResourceBag a, ResourceBag b) => a.Equals(b);
        public static bool operator !=(ResourceBag a, ResourceBag b) => !a.Equals(b);

        public override string ToString()
        {
            return $"Wood: {Wood}, Food: {Food}, Gold: {Gold}, Stone: {Stone}";
        }
    }
}
