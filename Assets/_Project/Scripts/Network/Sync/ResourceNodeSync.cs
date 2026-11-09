using System;
using System.Collections.Generic;
using System.IO;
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
    /// </summary>
    public class ResourceNodeSync : MonoBehaviour
    {
        public static readonly ReliableKey NodeKey = ReliableKey.FromInts(0x454D4252, 2, 0, 0);   // "EMBR", channel 2
        const float FlushInterval = 0.25f;

        NetworkRunner _runner;
        readonly HashSet<ResourceNode> _dirty = new HashSet<ResourceNode>();
        float _nextFlush;

        public void Begin(NetworkRunner runner)
        {
            _runner = runner;
            ResourceNode.AnyAmountChanged -= MarkDirty;
            if (runner.IsServer) ResourceNode.AnyAmountChanged += MarkDirty;
        }

        void OnDestroy() => ResourceNode.AnyAmountChanged -= MarkDirty;

        void MarkDirty(ResourceNode node) => _dirty.Add(node);

        void Update()
        {
            if (_runner == null || !_runner.IsRunning || !_runner.IsServer || _dirty.Count == 0 || Time.time < _nextFlush) return;
            _nextFlush = Time.time + FlushInterval;

            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                w.Write(_dirty.Count);
                foreach (var node in _dirty)
                {
                    w.Write(node != null ? EntityRegistry.IdOf(node).Value : 0);
                    w.Write(node != null ? node.CurrentAmount : 0);
                }
            }
            _dirty.Clear();
            var bytes = ms.ToArray();
            foreach (var player in _runner.ActivePlayers)
                if (player != _runner.LocalPlayer) _runner.SendReliableDataToPlayer(player, NodeKey, bytes);
        }

        /// <summary>Client side, from the runner callback. Returns false when the data is not a node update.</summary>
        public static bool HandleReceived(NetworkRunner runner, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (key != NodeKey) return false;
            if (runner.IsServer) return true;   // only the host decides amounts
            try
            {
                using var r = new BinaryReader(new MemoryStream(data.ToArray()));
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    int id = r.ReadInt32(), amount = r.ReadInt32();
                    // unknown ids (e.g. a carcass this client never created) are skipped
                    EntityRegistry.Resolve<ResourceNode>(new Emberfront.Core.EntityId(id))?.ApplyNetworkAmount(amount);
                }
            }
            catch (Exception e) { GameLog.Warn("NET", $"Bad node update dropped ({e.GetType().Name})"); }
            return true;
        }
    }
}
