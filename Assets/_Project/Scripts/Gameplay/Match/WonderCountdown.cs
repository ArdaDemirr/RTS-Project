using Emberfront.Core;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Wonder victory (AoE style): once a player's Wonder is finished a countdown runs; if the Wonder is still
    /// alive when it ends, that player wins. Destroyed Wonder = countdown cancelled. Pure logic, time passed in,
    /// so it is unit-testable; MatchController feeds it on the host.
    /// </summary>
    public sealed class WonderCountdown
    {
        public const float DefaultDuration = 60f;

        public float Duration { get; }
        readonly float[] _start = { -1f, -1f };

        public WonderCountdown(float duration = DefaultDuration) { Duration = duration > 0f ? duration : DefaultDuration; }

        public static float ConfiguredDuration()
        {
            float d = Emberfront.Data.GameDatabase.Config.match.wonder_victory_seconds;
            return d > 0f ? d : DefaultDuration;
        }

        static int Index(PlayerSlot s) => s == PlayerSlot.P1 ? 0 : s == PlayerSlot.P2 ? 1 : -1;
        static PlayerSlot Slot(int i) => i == 0 ? PlayerSlot.P1 : PlayerSlot.P2;

        public bool IsRunning(PlayerSlot slot) => Index(slot) >= 0 && _start[Index(slot)] >= 0f;

        public float Remaining(PlayerSlot slot, float now)
        {
            int i = Index(slot);
            if (i < 0 || _start[i] < 0f) return -1f;
            return System.Math.Max(0f, Duration - (now - _start[i]));
        }

        /// <summary>The running countdown with the least time left (None when none runs).</summary>
        public PlayerSlot Leader(float now)
        {
            PlayerSlot best = PlayerSlot.None; float bestRem = float.MaxValue;
            for (int i = 0; i < 2; i++)
            {
                if (_start[i] < 0f) continue;
                float r = Remaining(Slot(i), now);
                if (r < bestRem) { bestRem = r; best = Slot(i); }
            }
            return best;
        }

        /// <summary>
        /// Feed which players currently own a finished, living Wonder. Returns the winner once a countdown has
        /// run out (PlayerSlot.None otherwise). Fires started/cancelled for UI and notices.
        /// </summary>
        public PlayerSlot Update(float now, bool p1HasWonder, bool p2HasWonder, out PlayerSlot started, out PlayerSlot cancelled)
        {
            started = PlayerSlot.None; cancelled = PlayerSlot.None;
            var winner = PlayerSlot.None;
            for (int i = 0; i < 2; i++)
            {
                bool has = i == 0 ? p1HasWonder : p2HasWonder;
                if (has && _start[i] < 0f) { _start[i] = now; started = Slot(i); }
                else if (!has && _start[i] >= 0f) { _start[i] = -1f; cancelled = Slot(i); }
                else if (has && now - _start[i] >= Duration && winner == PlayerSlot.None) winner = Slot(i);
            }
            return winner;
        }
    }
}
