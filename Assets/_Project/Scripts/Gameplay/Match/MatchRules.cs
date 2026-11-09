using Emberfront.Core;

namespace Emberfront.Gameplay
{
    /// <summary>Win condition (plan §7.8): a player loses when their Town Center is destroyed. Pure, unit-testable.</summary>
    public static class MatchRules
    {
        /// <summary>
        /// Winner given whether each player still has a living Town Center.
        /// Returns PlayerSlot.None while the match goes on (and for the unlikely mutual destruction: a draw).
        /// </summary>
        public static PlayerSlot Winner(bool p1HasTownCenter, bool p2HasTownCenter)
        {
            if (p1HasTownCenter && !p2HasTownCenter) return PlayerSlot.P1;
            if (p2HasTownCenter && !p1HasTownCenter) return PlayerSlot.P2;
            return PlayerSlot.None;
        }

        public static bool IsOver(bool p1HasTownCenter, bool p2HasTownCenter) => !(p1HasTownCenter && p2HasTownCenter);

        public static PlayerSlot Opponent(PlayerSlot slot) =>
            slot == PlayerSlot.P1 ? PlayerSlot.P2 : slot == PlayerSlot.P2 ? PlayerSlot.P1 : PlayerSlot.None;
    }
}
