using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Resource node amounts (plan Task N5). The ~1000 trees/mines are not network objects: both peers number them
    /// the same way (EntityRegistry.AssignSceneIds), and the host sends "id, amount" for the nodes that changed,
    /// batched 4 times a second over Fusion reliable data. A client reaching 0 plays the normal depletion.
    /// The host also remembers every node that differs from its start amount (depleted ones included) and sends
    /// that list once to each player who joins, so a late joiner does not see full trees/mines that are gone.
    /// </summary>
    public class ResourceNodeSync : MonoBehaviour
    {
        public static readonly ReliableKey NodeKey = ReliableKey.FromInts(0x454D4252, 2, 0, 0);   // "EMBR", channel 2
        const float FlushInterval = 0.25f;

        NetworkRunner _runner;
        readonly Dictionary<int, int> _dirty = new Dictionary<int, int>();     // id -> amount, not yet sent
        readonly Dictionary<int, int> _changed = new Dictionary<int, int>();   // id -> amount, differs from start (join snapshot)
        readonly HashSet<PlayerRef> _snapshotSent = new HashSet<PlayerRef>();
        readonly List<PlayerRef> _scratch = new List<PlayerRef>();
        float _nextFlush;

        public int ChangedNodeCount => _changed.Count;

        public void Begin(NetworkRunner runner)
        {
            _runner = runner;
            _dirty.Clear();
            _changed.Clear();
            _snapshotSent.Clear();
            ResourceNode.AnyAmountChanged -= MarkDirty;
            if (runner.IsServer) ResourceNode.AnyAmountChanged += MarkDirty;
        }

        void OnDestroy() => ResourceNode.AnyAmountChanged -= MarkDirty;

        // id and amount are read now: a depleted node may be destroyed before the next flush
        void MarkDirty(ResourceNode node)
        {
            if (node == null) return;
            int id = EntityRegistry.IdOf(node).Value;
            if (id == 0) return;
            int amount = Mathf.Max(0, node.CurrentAmount);
            _dirty[id] = amount;
            ResourceNodeSnapshot.Record(_changed, id, amount, node.MaxAmount);
        }

        void Update()
        {
            if (_runner == null || !_runner.IsRunning || !_runner.IsServer) return;
            SendJoinSnapshots();
            if (_dirty.Count == 0 || Time.time < _nextFlush) return;
            _nextFlush = Time.time + FlushInterval;

            var bytes = ResourceNodeSnapshot.Encode(_dirty);
            _dirty.Clear();
            foreach (var player in _runner.ActivePlayers)
                if (player != _runner.LocalPlayer) _runner.SendReliableDataToPlayer(player, NodeKey, bytes);
        }

        // Each remote player gets the full changed-node list once, right after it shows up in ActivePlayers
        void SendJoinSnapshots()
        {
            _scratch.Clear();
            foreach (var player in _runner.ActivePlayers)
            {
                if (player == _runner.LocalPlayer) continue;
                _scratch.Add(player);
                if (!_snapshotSent.Add(player) || _changed.Count == 0) continue;
                _runner.SendReliableDataToPlayer(player, NodeKey, ResourceNodeSnapshot.Encode(_changed));
                GameLog.Info("NET", $"Sent resource snapshot ({_changed.Count} nodes) to {player}");
            }
            // a player who left forgets its flag, so a rejoin under the same PlayerRef gets a fresh snapshot
            if (_snapshotSent.Count > _scratch.Count) _snapshotSent.IntersectWith(_scratch);
        }

        /// <summary>Client side, from the runner callback. Returns false when the data is not a node update.</summary>
        public static bool HandleReceived(NetworkRunner runner, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (key != NodeKey) return false;
            if (runner.IsServer) return true;   // only the host decides amounts
            var entries = new List<KeyValuePair<int, int>>();
            if (!ResourceNodeSnapshot.TryDecode(data.ToArray(), entries))
            {
                GameLog.Warn("NET", "Bad node update dropped");
                return true;
            }
            foreach (var e in entries)
            {
                // unknown ids (e.g. a carcass this client never created) are skipped
                if (e.Key == 0) continue;
                EntityRegistry.Resolve<ResourceNode>(new Emberfront.Core.EntityId(e.Key))?.ApplyNetworkAmount(e.Value);
            }
            return true;
        }
    }
}
