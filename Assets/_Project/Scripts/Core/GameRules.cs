using System;

namespace Emberfront.Core
{
    public static class GameRules
    {
        public static ResourceBag UnitCost(UnitDef def, int count)
        {
            if (def == null || count <= 0) return ResourceBag.Zero;
            return def.CostBag * count;
        }

        public static bool CanAfford(IPlayerStateView player, ResourceBag cost)
        {
            if (player == null) return false;
            return player.Resources.Covers(cost);
        }

        public static bool HasRequiredBuilding(IPlayerStateView player, UnitDef def)
        {
            if (player == null || def == null) return false;
            if (string.IsNullOrEmpty(def.trained_at)) return true;
            return player.HasRequiredBuilding(def.trained_at);
        }

        public static bool AgeAllows(IPlayerStateView player, UnitDef def)
        {
            if (player == null || def == null) return false;
            return player.Age >= def.age;
        }

        public static bool HasPopulationCapacity(IPlayerStateView player, UnitDef def, int count, int alreadyQueuedPop = 0)
        {
            if (player == null || def == null || count <= 0) return false;
            int requestedPop = def.pop * count;
            return (player.Population + alreadyQueuedPop + requestedPop) <= player.PopCap;
        }

        public static int CalculateDamage(int baseDamage, float multiplier, int attackBonus, int targetArmor, int armorBonus)
        {
            int effectiveArmor = targetArmor + armorBonus;
            float rawDamage = (baseDamage * multiplier) + attackBonus;
            int finalDamage = (int)MathF.Round(rawDamage) - effectiveArmor;
            return Math.Max(1, finalDamage);
        }

        public static bool BuildPrereqMet(IPlayerStateView player, BuildingDef def)
        {
            if (player == null || def == null) return false;
            if (player.Age < def.age) return false;
            if (def.requires == null || def.requires.Length == 0) return true;

            foreach (var req in def.requires)
            {
                if (!player.HasRequiredBuilding(req)) return false;
            }
            return true;
        }

        public static bool TechPrereqMet(IPlayerStateView player, TechDef def)
        {
            if (player == null || def == null) return false;
            if (player.Age < def.requires_age) return false;
            if (player.HasTech(def.id)) return false; // already researched
            if (def.requires == null || def.requires.Length == 0) return true;

            foreach (var req in def.requires)
            {
                if (!player.HasTech(req) && !player.HasRequiredBuilding(req))
                    return false;
            }
            return true;
        }
    }
}
