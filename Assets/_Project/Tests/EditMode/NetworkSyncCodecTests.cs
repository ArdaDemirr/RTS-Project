using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.Network.Sync;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Pure parts of the late-join resource snapshot and the replicated worker job (no Fusion runner needed).</summary>
    public class NetworkSyncCodecTests
    {
        // ---- resource node snapshot ----

        [Test]
        public void Snapshot_EncodeDecodeRoundTrip()
        {
            var changed = new Dictionary<int, int> { { (1 << 29) + 5, 0 }, { (1 << 29) + 77, 140 }, { 1 << 30, 12 } };
            var bytes = ResourceNodeSnapshot.Encode(changed);
            Assert.AreEqual(4 + 3 * 8, bytes.Length, "count + 8 bytes per node");

            var decoded = new List<KeyValuePair<int, int>>();
            Assert.IsTrue(ResourceNodeSnapshot.TryDecode(bytes, decoded));
            Assert.AreEqual(3, decoded.Count);
            var back = new Dictionary<int, int>();
            foreach (var e in decoded) back[e.Key] = e.Value;
            CollectionAssert.AreEquivalent(changed, back);
        }

        [Test]
        public void Snapshot_EmptyAndMalformed()
        {
            var decoded = new List<KeyValuePair<int, int>>();
            Assert.IsTrue(ResourceNodeSnapshot.TryDecode(ResourceNodeSnapshot.Encode(new Dictionary<int, int>()), decoded));
            Assert.AreEqual(0, decoded.Count);

            var bytes = ResourceNodeSnapshot.Encode(new Dictionary<int, int> { { 7, 3 } });
            var truncated = new byte[bytes.Length - 1];
            System.Array.Copy(bytes, truncated, truncated.Length);
            Assert.IsFalse(ResourceNodeSnapshot.TryDecode(truncated, decoded));
            Assert.IsFalse(ResourceNodeSnapshot.TryDecode(null, decoded));
            Assert.IsFalse(ResourceNodeSnapshot.TryDecode(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, decoded), "negative count");
            Assert.AreEqual(0, decoded.Count);
        }

        [Test]
        public void Snapshot_RecordKeepsOnlyNodesDifferingFromStart()
        {
            var changed = new Dictionary<int, int>();
            ResourceNodeSnapshot.Record(changed, 10, 200, 200);
            Assert.AreEqual(0, changed.Count, "untouched node is not sent");
            ResourceNodeSnapshot.Record(changed, 10, 150, 200);
            ResourceNodeSnapshot.Record(changed, 11, 0, 300);
            Assert.AreEqual(150, changed[10]);
            Assert.AreEqual(0, changed[11], "depleted node is kept (snapshot must deplete it)");
            ResourceNodeSnapshot.Record(changed, 10, 120, 200);
            Assert.AreEqual(120, changed[10], "latest amount wins");
            ResourceNodeSnapshot.Record(changed, 10, 200, 200);
            Assert.IsFalse(changed.ContainsKey(10), "back at start amount: dropped");
            ResourceNodeSnapshot.Record(changed, 0, 5, 200);
            Assert.IsFalse(changed.ContainsKey(0), "id 0 (unnumbered) ignored");
        }

        // ---- worker job ----

        [Test]
        public void Job_GatheringUsesNodeTypeElseCarried()
        {
            Assert.AreEqual(NetWorkerJob.Gold, WorkerJobCode.FromState(GatherState.Harvesting, true, ResourceType.Gold,
                ResourceType.Wood, WorkerBuildState.Idle, false));
            Assert.AreEqual(NetWorkerJob.Food, WorkerJobCode.FromState(GatherState.MovingToDropoff, false, ResourceType.Wood,
                ResourceType.Food, WorkerBuildState.Idle, false));
            Assert.AreEqual(NetWorkerJob.Stone, WorkerJobCode.FromState(GatherState.MovingToNode, true, ResourceType.Stone,
                ResourceType.Wood, WorkerBuildState.Idle, false));
        }

        [Test]
        public void Job_PausedGathererKeepsItsJob()
        {
            // a gatherer standing still at the node (no harvest animation) is still a wood worker
            Assert.AreEqual(NetWorkerJob.Wood, WorkerJobCode.FromState(GatherState.Depositing, true, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Idle, false));
        }

        [Test]
        public void Job_BuildRepairAndIdle()
        {
            Assert.AreEqual(NetWorkerJob.None, WorkerJobCode.FromState(GatherState.Idle, false, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Idle, false));
            Assert.AreEqual(NetWorkerJob.Build, WorkerJobCode.FromState(GatherState.Idle, false, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Building, true));
            Assert.AreEqual(NetWorkerJob.Repair, WorkerJobCode.FromState(GatherState.Idle, false, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Repairing, false));
            Assert.AreEqual(NetWorkerJob.Build, WorkerJobCode.FromState(GatherState.Idle, false, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Approaching, true));
            Assert.AreEqual(NetWorkerJob.Repair, WorkerJobCode.FromState(GatherState.Idle, false, ResourceType.Wood,
                ResourceType.Wood, WorkerBuildState.Approaching, false));
        }

        [Test]
        public void Job_NullComponentsAreNone()
        {
            Assert.AreEqual(NetWorkerJob.None, WorkerJobCode.Of(null, null));
        }

        [Test]
        public void Counters_FromNetJob()
        {
            Assert.AreEqual(WorkerJob.Idle, WorkerCounts.FromNetJob(NetWorkerJob.None));
            Assert.AreEqual(WorkerJob.Food, WorkerCounts.FromNetJob(NetWorkerJob.Food));
            Assert.AreEqual(WorkerJob.Wood, WorkerCounts.FromNetJob(NetWorkerJob.Wood));
            Assert.AreEqual(WorkerJob.Gold, WorkerCounts.FromNetJob(NetWorkerJob.Gold));
            Assert.AreEqual(WorkerJob.Stone, WorkerCounts.FromNetJob(NetWorkerJob.Stone));
            Assert.AreEqual(WorkerJob.Busy, WorkerCounts.FromNetJob(NetWorkerJob.Build));
            Assert.AreEqual(WorkerJob.Busy, WorkerCounts.FromNetJob(NetWorkerJob.Repair));
            Assert.AreEqual(WorkerJob.Busy, WorkerCounts.FromNetJob((NetWorkerJob)99), "unknown code is not idle");
        }
    }
}
