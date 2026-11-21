using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>A worker's current order, replicated by <see cref="UnitNetSync"/> (one byte).</summary>
    public enum NetWorkerJob : byte { None = 0, Food = 1, Wood = 2, Gold = 3, Stone = 4, Build = 5, Repair = 6 }

    /// <summary>Pure (Fusion-free, testable) mapping from the host's Gatherer / WorkerBuilder state to <see cref="NetWorkerJob"/>.</summary>
    public static class WorkerJobCode
    {
        /// <summary>
        /// Same precedence as the host's counters: an active gather trip names its resource (node type, else what is
        /// carried); otherwise a build/repair order; otherwise None. <paramref name="buildTargetIsSite"/> tells an
        /// approaching worker's build order from a repair order.
        /// </summary>
        public static NetWorkerJob FromState(GatherState gather, bool hasNode, ResourceType nodeType, ResourceType carriedType,
            WorkerBuildState build, bool buildTargetIsSite)
        {
            if (gather != GatherState.Idle) return FromResource(hasNode ? nodeType : carriedType);
            switch (build)
            {
                case WorkerBuildState.Building: return NetWorkerJob.Build;
                case WorkerBuildState.Repairing: return NetWorkerJob.Repair;
                case WorkerBuildState.Approaching: return buildTargetIsSite ? NetWorkerJob.Build : NetWorkerJob.Repair;
                default: return NetWorkerJob.None;
            }
        }

        public static NetWorkerJob FromResource(ResourceType t)
        {
            switch (t)
            {
                case ResourceType.Food: return NetWorkerJob.Food;
                case ResourceType.Gold: return NetWorkerJob.Gold;
                case ResourceType.Stone: return NetWorkerJob.Stone;
                default: return NetWorkerJob.Wood;
            }
        }

        /// <summary>Host: reads the components' public state (either may be null).</summary>
        public static NetWorkerJob Of(Gatherer gatherer, WorkerBuilder builder)
        {
            var gs = gatherer != null ? gatherer.State : GatherState.Idle;
            var node = gatherer != null ? gatherer.TargetNode : null;
            var carried = gatherer != null ? gatherer.CarriedType : ResourceType.Wood;
            var bs = builder != null ? builder.State : WorkerBuildState.Idle;
            bool site = builder != null && builder.TargetSite != null;
            return FromState(gs, node != null, node != null ? node.ResourceType : ResourceType.Wood, carried, bs, site);
        }
    }
}
