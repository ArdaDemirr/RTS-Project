using System;
using UnityEngine;

namespace Emberfront.UI.AiCommander
{
    /// <summary>Per-match counters of the AI Commander (read by the result screen later) and the match id sent to the gateway.</summary>
    public static class AiCommanderStats
    {
        public static int Questions { get; internal set; }
        public static int Approved { get; internal set; }
        public static int Rejected { get; internal set; }
        public static string MatchId { get; private set; } = NewId();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ResetMatch();

        public static void ResetMatch()
        {
            Questions = 0; Approved = 0; Rejected = 0;
            MatchId = NewId();
        }

        static string NewId() => "m" + Guid.NewGuid().ToString("N").Substring(0, 12);
    }
}
