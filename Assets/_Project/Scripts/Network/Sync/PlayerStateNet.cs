using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Economy of both players (plan §6.5, Tasks N2/N5): the host copies each PlayerState into [Networked] fields,
    /// clients overwrite their PlayerStates with them, so the HUD and "can I afford it" checks show the host's numbers.
    /// Also carries the match result (Task N6): only the host judges win/surrender, clients show the host's result + stats.
    /// One instance per match, spawned by the host (Resources/Network/P_Net_MatchState).
    /// </summary>
    public class PlayerStateNet : NetworkBehaviour
    {
        public struct Economy : INetworkStruct
        {
            public int Wood, Food, Gold, Population, PopCap, Age;
            public ulong Techs;   // researched techs: bit i = TechIds()[i] (up to 64 techs)
            public int Stone;
            public NetworkBool AutoReseed;
            // Cami area heal (MosqueHealService): host cooldown left, casts so far + last cast point (clients replay the VFX)
            public float HealCooldown;
            public int HealCasts;
            public UnityEngine.Vector3 HealCenter;
        }

        public struct Result : INetworkStruct
        {
            public NetworkBool Over;
            public int Winner, Reason;
            public float Duration;
            public int Produced1, Produced2, Lost1, Lost2, Gathered1, Gathered2;
        }

        // index = Result.Reason; strings are MatchController.EndReason values
        static readonly string[] Reasons = { "town_center_destroyed", "surrender", "opponent_left", "wonder" };

        [Networked] public Economy P1 { get; set; }
        [Networked] public Economy P2 { get; set; }
        [Networked] public Result Match { get; set; }
        [Networked] public float Elapsed { get; set; }   // host match clock (seconds), so the client top bar shows the host time

        [Networked] public int WonderOwner { get; set; }          // 0 = no Wonder countdown, else PlayerSlot + 1 of the leading one
        [Networked] public float WonderRemaining { get; set; }    // seconds left on that countdown (host value)

        int _healSeen1 = -1, _healSeen2 = -1;   // client: last replicated heal cast counter per player (-1 = not synced yet)

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            P1 = Read(PlayerSlot.P1);
            P2 = Read(PlayerSlot.P2);
            var mc = MatchController.Instance;
            if (mc != null && !mc.IsOver) Elapsed = mc.Elapsed;
            if (mc != null) { WonderOwner = mc.WonderOwner == PlayerSlot.None ? 0 : (int)mc.WonderOwner + 1; WonderRemaining = mc.WonderRemaining; }
            if (mc != null && mc.IsOver && !Match.Over) Match = ReadResult(mc);
        }

        public override void Render()
        {
            if (HasStateAuthority) return;
            Apply(PlayerSlot.P1, P1);
            Apply(PlayerSlot.P2, P2);
            ApplyHeal(PlayerSlot.P1, P1, ref _healSeen1);
            ApplyHeal(PlayerSlot.P2, P2, ref _healSeen2);
            var mc = MatchController.Instance;
            if (mc != null) { mc.NetworkElapsed = Elapsed; mc.ApplyNetworkWonder(WonderOwner <= 0 ? PlayerSlot.None : (PlayerSlot)(WonderOwner - 1), WonderRemaining); }
            var m = Match;
            if (m.Over && mc != null && !mc.IsOver)
                mc.ApplyNetworkResult((PlayerSlot)m.Winner, Reasons[m.Reason >= 0 && m.Reason < Reasons.Length ? m.Reason : 0], m.Duration,
                    new[] { m.Produced1, m.Produced2 }, new[] { m.Lost1, m.Lost2 }, new[] { m.Gathered1, m.Gathered2 });
        }

        static Result ReadResult(MatchController mc)
        {
            var s = mc.Stats;
            return new Result
            {
                Over = true, Winner = (int)mc.Winner, Reason = System.Math.Max(0, System.Array.IndexOf(Reasons, mc.EndReason)),
                Duration = s.DurationSeconds,
                Produced1 = s.UnitsProduced[0], Produced2 = s.UnitsProduced[1], Lost1 = s.UnitsLost[0], Lost2 = s.UnitsLost[1],
                Gathered1 = s.ResourcesGathered[0], Gathered2 = s.ResourcesGathered[1]
            };
        }

        static Economy Read(PlayerSlot slot)
        {
            var p = PlayerState.Get(slot);
            var heal = MosqueHealService.Instance;
            return new Economy
            {
                Wood = p.Resources.Wood, Food = p.Resources.Food, Gold = p.Resources.Gold, Stone = p.Resources.Stone,
                Population = p.Population, PopCap = p.PopCap, Age = p.Age, Techs = TechMask(p),
                AutoReseed = p.AutoReseedFarms,
                HealCooldown = heal != null ? heal.GetRemainingCooldown(slot) : 0f,
                HealCasts = heal != null ? heal.GetCastCount(slot) : 0,
                HealCenter = heal != null ? heal.GetLastCastCenter(slot) : UnityEngine.Vector3.zero
            };
        }

        // client: cooldown for the owner's [Q] slot + replay of new casts (ring, crosses, sound); the host already healed.
        // The first value only records the counter, so a late join does not replay an old cast.
        static void ApplyHeal(PlayerSlot slot, Economy e, ref int seen)
        {
            if (e.Age == 0) return;   // nothing written by the host yet
            var heal = MosqueHealService.Instance;
            if (heal == null && (e.HealCooldown > 0f || e.HealCasts != seen)) heal = MosqueHealService.EnsureExists();
            if (heal != null) heal.ApplyNetworkCooldown(slot, e.HealCooldown);
            if (seen < 0) { seen = e.HealCasts; return; }
            if (e.HealCasts == seen) return;
            seen = e.HealCasts;
            if (heal != null) heal.PlayRemoteCast(slot, e.HealCenter);
        }

        static void Apply(PlayerSlot slot, Economy e)
        {
            if (e.Age == 0) return;   // nothing written by the host yet
            var p = PlayerState.Get(slot);
            p.ApplyNetworkSnapshot(new ResourceBag(e.Wood, e.Food, e.Gold, e.Stone), e.Population, e.PopCap, e.Age);
            p.SetAutoReseedFarms(e.AutoReseed);

            // a tech the host finished: run the same completion here so HasTech, unlocks, bonuses and UI events match
            var ids = TechIds();
            for (int i = 0; i < ids.Length; i++)
                if ((e.Techs & (1UL << i)) != 0 && !p.HasTech(ids[i]))
                    TechManager.EnsureExists().CompleteResearch(slot, ids[i]);
        }

        static ulong TechMask(PlayerState p)
        {
            var ids = TechIds();
            ulong mask = 0UL;
            for (int i = 0; i < ids.Length; i++) if (p.HasTech(ids[i])) mask |= 1UL << i;
            return mask;
        }

        // same techs.json on both machines -> same sorted order; up to 64 techs fit the ulong mask
        static string[] _techIds;
        static string[] TechIds()
        {
            if (_techIds != null && _techIds.Length > 0) return _techIds;
            var list = new System.Collections.Generic.List<string>();
            foreach (var t in Emberfront.Data.GameDatabase.Techs) if (!string.IsNullOrEmpty(t.id)) list.Add(t.id.ToLowerInvariant());
            list.Sort(System.StringComparer.Ordinal);
            if (list.Count > 64)
            {
                UnityEngine.Debug.LogWarning($"[PlayerStateNet] {list.Count} techs, only the first 64 are synced");
                list.RemoveRange(64, list.Count - 64);
            }
            _techIds = list.ToArray();
            return _techIds;
        }
    }
}
