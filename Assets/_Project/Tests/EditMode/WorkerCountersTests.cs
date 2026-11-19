using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    public class WorkerCountersTests
    {
        [Test]
        public void FromGatherer_ActiveStateUsesNodeTypeElseCarriedType()
        {
            Assert.AreEqual(WorkerJob.Gold,
                WorkerCounts.FromGatherer(GatherState.Harvesting, true, ResourceType.Gold, ResourceType.Wood, false));
            Assert.AreEqual(WorkerJob.Food,
                WorkerCounts.FromGatherer(GatherState.MovingToDropoff, false, ResourceType.Wood, ResourceType.Food, false));
        }

        [Test]
        public void FromGatherer_IdleIsIdleUnlessBuilding()
        {
            Assert.AreEqual(WorkerJob.Idle,
                WorkerCounts.FromGatherer(GatherState.Idle, false, ResourceType.Wood, ResourceType.Wood, false));
            Assert.AreEqual(WorkerJob.Busy,
                WorkerCounts.FromGatherer(GatherState.Idle, false, ResourceType.Wood, ResourceType.Wood, true));
        }

        [Test]
        public void FromReplicated_ClientEstimateFromActivityCode()
        {
            Assert.AreEqual(WorkerJob.Wood, WorkerCounts.FromReplicated(1, 0f));
            Assert.AreEqual(WorkerJob.Gold, WorkerCounts.FromReplicated(2, 0f));
            Assert.AreEqual(WorkerJob.Food, WorkerCounts.FromReplicated(3, 0f));
            Assert.AreEqual(WorkerJob.Busy, WorkerCounts.FromReplicated(4, 0f));
            Assert.AreEqual(WorkerJob.Idle, WorkerCounts.FromReplicated(0, 0f));
            Assert.AreEqual(WorkerJob.Busy, WorkerCounts.FromReplicated(0, 2f), "walking worker is not idle");
        }

        [Test]
        public void Tally_CountsPerJobAndTotal()
        {
            var jobs = new List<WorkerJob>
            {
                WorkerJob.Food, WorkerJob.Food, WorkerJob.Wood, WorkerJob.Gold, WorkerJob.Idle, WorkerJob.Busy
            };
            var counts = new int[WorkerCounts.JobCount];
            int total = WorkerCounts.Tally(jobs, counts);
            Assert.AreEqual(6, total);
            Assert.AreEqual(2, counts[(int)WorkerJob.Food]);
            Assert.AreEqual(1, counts[(int)WorkerJob.Wood]);
            Assert.AreEqual(1, counts[(int)WorkerJob.Gold]);
            Assert.AreEqual(1, counts[(int)WorkerJob.Idle]);
            Assert.AreEqual(0, WorkerCounts.Tally(null, counts));
            Assert.AreEqual(0, counts[(int)WorkerJob.Food], "counts are reset");
        }
    }
}
