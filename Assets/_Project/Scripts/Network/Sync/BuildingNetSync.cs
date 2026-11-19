using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;
using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Sync adapter for one building (plan §6.5, Task N5). The host writes owner, HP and construction progress;
    /// a client turns a freshly spawned prefab into the same construction site and follows the host's progress.
    /// Buildings do not move, so position and yaw are plain networked fields instead of a NetworkTransform.
    /// </summary>
    [RequireComponent(typeof(Building))]
    public class BuildingNetSync : NetworkBehaviour
    {
        [Networked] public PlayerSlot Owner { get; set; }
        [Networked] public int Hp { get; set; }
        [Networked] public float Progress { get; set; }            // 1 = finished
        [Networked] public NetworkString<_32> DefId { get; set; }
        [Networked] public NetworkBool Ready { get; set; }
        [Networked] public Vector3 Position { get; set; }           // buildings never move: sent once, no NetworkTransform
        [Networked] public float Yaw { get; set; }

        // production queue (ProductionQueue.MaxQueueItems = 5 slots): "unitId" or "T:techId", stack count, first slot progress
        [Networked, Capacity(5)] public NetworkArray<NetworkString<_32>> QueueIds => default;
        [Networked, Capacity(5)] public NetworkArray<byte> QueueCounts => default;
        [Networked] public byte QueueLength { get; set; }
        [Networked] public float QueueProgress { get; set; }

        // rally point (RallyPoint): the host stores it from SetRallyCommand, the client mirrors it for the flag
        [Networked] public NetworkBool HasRally { get; set; }
        [Networked] public Vector3 RallyPos { get; set; }

        Building _building;
        ProductionQueue _queue;
        RallyPoint _rally;
        bool _siteBuilt;
        bool _hpSynced;
        readonly List<string> _ids = new List<string>(5);
        readonly List<int> _counts = new List<int>(5);

        public override void Spawned()
        {
            _building = GetComponent<Building>();
            _queue = GetComponent<ProductionQueue>();
            EntityRegistry.Assign(_building, new Emberfront.Core.EntityId(EntityRegistry.NetworkIdBase + (int)Object.Id.Raw));
            if (HasStateAuthority) WriteState();
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority) WriteState();
        }

        void WriteState()
        {
            Owner = _building.Owner;
            Hp = _building.CurrentHp;
            Position = transform.position;
            Yaw = transform.eulerAngles.y;
            var site = _building.Site;
            Progress = site != null && !site.IsComplete ? site.CurrentProgress : 1f;
            DefId = _building.BuildingId ?? string.Empty;

            if (_queue == null) _queue = GetComponent<ProductionQueue>();
            int n = _queue != null ? Mathf.Min(_queue.Queue.Count, 5) : 0;
            for (int i = 0; i < n; i++)
            {
                var item = _queue.Queue[i];
                QueueIds.Set(i, item.IsTech ? "T:" + item.Id : item.Id);
                QueueCounts.Set(i, (byte)Mathf.Clamp(item.Count, 0, 255));
            }
            QueueLength = (byte)n;
            QueueProgress = _queue != null ? _queue.CurrentProgress : 0f;

            if (_rally == null) _rally = GetComponent<RallyPoint>();
            HasRally = _rally != null && _rally.HasCustomRally;
            RallyPos = HasRally ? _rally.Position : Vector3.zero;
            Ready = true;
        }

        public override void Render()
        {
            if (HasStateAuthority || !Ready) return;
            if (_building.Owner != Owner) _building.SetOwner(Owner);
            if ((transform.position - Position).sqrMagnitude > 0.01f) transform.SetPositionAndRotation(Position, Quaternion.Euler(0f, Yaw, 0f));

            // a site the host placed arrives as a plain prefab: set it up the same way BuildingPlacementManager did
            if (!_siteBuilt && Progress < 1f)
            {
                _siteBuilt = true;
                var entry = BuildingPlacementManager.Instance != null ? BuildingPlacementManager.Instance.FindEntry(DefId.ToString()) : null;
                if (entry != null)
                {
                    int maxHp = _building.MaxHp > 0 ? _building.MaxHp : 500;
                    _building.Initialize(entry.buildingId, entry.displayName, maxHp, entry.size);
                }
                _building.StartConstruction();
            }

            var site = _building.Site;
            if (site != null && !site.IsComplete) site.ApplyNetworkProgress(Progress);
            // after progress: construction rescales HP too. Damage raises the under-attack event, demolish does not
            _building.ApplyReplicatedHp(Hp, firstSync: !_hpSynced);
            _hpSynced = true;

            if (_queue == null) _queue = GetComponent<ProductionQueue>();   // Initialize may add it later
            if (_queue != null)
            {
                _queue.enabled = false;   // the host trains and researches; the client only shows the queue
                _ids.Clear(); _counts.Clear();
                for (int i = 0; i < QueueLength; i++) { _ids.Add(QueueIds[i].ToString()); _counts.Add(QueueCounts[i]); }
                _queue.ApplyNetworkQueue(_ids, _counts, QueueProgress);
            }

            if (_rally == null) _rally = GetComponent<RallyPoint>();   // Initialize may add it later
            if (_rally != null) _rally.ApplyNetworkRally(HasRally, RallyPos);
        }
    }
}
