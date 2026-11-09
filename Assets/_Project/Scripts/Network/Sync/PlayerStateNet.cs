using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Economy of both players (plan §6.5, Tasks N2/N5): the host copies each PlayerState into [Networked] fields,
    /// clients overwrite their PlayerStates with them, so the HUD and "can I afford it" checks show the host's numbers.
    /// One instance per match, spawned by the host (Resources/Network/P_Net_MatchState).
    /// </summary>
    public class PlayerStateNet : NetworkBehaviour
    {
        public struct Economy : INetworkStruct
        {
            public int Wood, Food, Gold, Population, PopCap, Age;
        }

        [Networked] public Economy P1 { get; set; }
        [Networked] public Economy P2 { get; set; }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            P1 = Read(PlayerSlot.P1);
            P2 = Read(PlayerSlot.P2);
        }

        public override void Render()
        {
            if (HasStateAuthority) return;
            Apply(PlayerSlot.P1, P1);
            Apply(PlayerSlot.P2, P2);
        }

        static Economy Read(PlayerSlot slot)
        {
            var p = PlayerState.Get(slot);
            return new Economy
            {
                Wood = p.Resources.Wood, Food = p.Resources.Food, Gold = p.Resources.Gold,
                Population = p.Population, PopCap = p.PopCap, Age = p.Age
            };
        }

        static void Apply(PlayerSlot slot, Economy e)
        {
            if (e.Age == 0) return;   // nothing written by the host yet
            PlayerState.Get(slot).ApplyNetworkSnapshot(new ResourceBag(e.Wood, e.Food, e.Gold), e.Population, e.PopCap, e.Age);
        }
    }
}
