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
            return BuildPrereqProblem(player, def, out _) == null;
        }

        /// <summary>
        /// Why <paramref name="def"/> cannot be placed yet, or null when it can. Returns <see cref="ErrorCodes.AgeTooLow"/>
        /// (missingId = "age_N") or <see cref="ErrorCodes.MissingPrerequisite"/> (missingId = the first required building id
        /// the player has no COMPLETED copy of; IPlayerStateView.HasRequiredBuilding counts finished buildings only).
        /// </summary>
        public static string BuildPrereqProblem(IPlayerStateView player, BuildingDef def, out string missingId)
        {
            missingId = null;
            if (player == null || def == null) return ErrorCodes.MissingPrerequisite;
            if (player.Age < def.age) { missingId = "age_" + def.age; return ErrorCodes.AgeTooLow; }
            if (def.requires == null) return null;

            foreach (var req in def.requires)
            {
                if (string.IsNullOrEmpty(req)) continue;
                if (!player.HasRequiredBuilding(req)) { missingId = req; return ErrorCodes.MissingPrerequisite; }
            }
            return null;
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
