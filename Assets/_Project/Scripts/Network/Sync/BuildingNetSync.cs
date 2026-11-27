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
        [Networked] public int MaxHp { get; set; }                  // host max HP (age-up / HP techs); clients never raise HP themselves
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

        // building defence (BuildingDefense): shots fired so far + last aim point; clients replay new shots as visual arrows
        [Networked] public int ShotCount { get; set; }
        [Networked] public Vector3 ShotTarget { get; set; }

        // gate door (WallGate, TASKS 5.3): the host decides open/closed (friendly units only); clients animate it
        [Networked] public NetworkBool GateOpen { get; set; }

        // owner slot of the latest attacker (PlayerSlot byte, None = demolish / not attacked): clients raise the
        // under-attack event for a killing blow too, and SFX knows the local player hit an enemy building
        [Networked] public byte LastHitBy { get; set; }

        // garrison (BuildingGarrison, TASKS 3.6/7.17): EntityId values of the sheltered units, in host order (castle max 20).
        // Clients mirror the list (UI, eject buttons) and hide those units; arrow bonus and worker job memory stay on the host.
        public const int MaxGarrisonSync = 20;
        [Networked, Capacity(MaxGarrisonSync)] public NetworkArray<int> GarrisonIds => default;
        [Networked] public byte GarrisonCount { get; set; }
        [Networked] public byte GarrisonCap { get; set; }

        Building _building;
        ProductionQueue _queue;
        RallyPoint _rally;
        BuildingDefense _defense;
        WallGate _gate;
        bool _siteBuilt;
        bool _hpSynced;
        int _lastMaxHp;
        bool _gateChecked;
        BuildingGarrison _garrison;
        readonly List<Unit> _garrisonUnits = new List<Unit>(MaxGarrisonSync);
        BuildingDamageFX _fx;
        readonly List<string> _ids = new List<string>(5);
        readonly List<int> _counts = new List<int>(5);

        public override void Spawned()
        {
            _building = GetComponent<Building>();
            _queue = GetComponent<ProductionQueue>();
            EntityRegistry.Assign(_building, new Emberfront.Core.EntityId(EntityRegistry.NetworkIdBase + (int)Object.Id.Raw));
            // Building.Awake adds it too; make sure every peer can show damage fires and the collapse
            _fx = GetComponent<BuildingDamageFX>();
            if (_fx == null) _fx = gameObject.AddComponent<BuildingDamageFX>();
            if (HasStateAuthority) WriteState();
        }

        /// <summary>
        /// Client safety net: if the host's despawn arrives before this peer turned the replicated HP 0 into a collapse,
        /// play the destruction visuals (ruins, fire, smoke, shards) now. The host never does this (it already collapsed
        /// locally), and a client that already collapsed is skipped, so nothing plays twice.
        /// </summary>
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (HasStateAuthority || _building == null) return;
            // client: units still listed inside a vanished building must not stay hidden
            if (_garrison == null) _garrison = GetComponent<BuildingGarrison>();
            if (_garrison != null) _garrison.ReleaseNetworkGarrison();
            if (!hasState) return;
            if (!ShouldPlayDestructionOnDespawn(Ready, Hp, _fx != null && _fx.DestructionPlayed)) return;
            BuildingDamageFX.PlayDestructionVisuals(transform.position, transform.rotation, _building.SizeInTiles, Owner, _building.CanonicalBuildingId);
            if (_fx != null) _fx.MarkDestructionPlayed();
        }

        /// <summary>Pure rule for the despawn fallback: a replicated building at 0 HP that has not collapsed on this peer yet.</summary>
        public static bool ShouldPlayDestructionOnDespawn(bool ready, int replicatedHp, bool alreadyPlayed) =>
            ready && replicatedHp <= 0 && !alreadyPlayed;

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority) WriteState();
        }

        void WriteState()
        {
            Owner = _building.Owner;
            Hp = _building.CurrentHp;
            MaxHp = _building.MaxHp;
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

            if (_defense == null) _defense = GetComponent<BuildingDefense>();
            if (_defense != null) { ShotCount = _defense.ShotCount; ShotTarget = _defense.LastShotTarget; }
            if (_gate == null) _gate = GetComponent<WallGate>();
            GateOpen = _gate != null && _gate.IsOpen;
            LastHitBy = (byte)_building.LastAttackerSlot;

            if (_garrison == null) _garrison = GetComponent<BuildingGarrison>();
            int g = 0;
            if (_garrison != null)
            {
                var recs = _garrison.GarrisonedUnits;
                for (int i = 0; i < recs.Count && g < MaxGarrisonSync; i++)
                {
                    var u = recs[i]?.Unit;
                    if (u == null) continue;
                    GarrisonIds.Set(g++, EntityRegistry.IdOf(u).Value);
                }
            }
            GarrisonCount = (byte)g;
            GarrisonCap = (byte)(_garrison != null ? Mathf.Clamp(_garrison.Capacity, 0, 255) : 0);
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
            // after progress: construction rescales HP too. Damage (incl. a killing blow, LastHitBy != None) raises the
            // under-attack event, demolish does not.
            // HP reaching 0 runs Building.Die here, so BuildingDamageFX plays the collapse (ruins, fire, smoke, shards)
            // on this client too; the host only despawns the object once its own collapse finished.
            if (_fx == null) _fx = GetComponent<BuildingDamageFX>();
            // host max HP first (age-up / HP tech); an HP change in that same snapshot is not a hit (no false under-attack alert)
            bool maxChanged = MaxHp != _lastMaxHp;
            _lastMaxHp = MaxHp;
            if (MaxHp > 0) _building.ApplyReplicatedMaxHp(MaxHp);
            _building.ApplyReplicatedHp(Hp, firstSync: !_hpSynced || maxChanged, attackerSlot: (PlayerSlot)LastHitBy);
            _hpSynced = true;

            // gate door visual (the host adds WallGate when placing the site; the pathing part only runs on the host)
            if (!_gateChecked && DefId.Length > 0)
            {
                _gateChecked = true;
                if (WallGate.IsGateId(DefId.ToString()) && GetComponent<WallGate>() == null) gameObject.AddComponent<WallGate>();
            }
            if (_gate == null) _gate = GetComponent<WallGate>();
            if (_gate != null) _gate.ApplyNetworkOpen(GateOpen);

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

            if (_defense == null) _defense = GetComponent<BuildingDefense>();   // Awake/Initialize add it from the def
            if (_defense != null) _defense.ApplyRemoteShots(ShotCount, ShotTarget);

            ApplyGarrison();
        }

        // client: mirror the host's garrison list; units that spawn later (late join) resolve on a later frame
        void ApplyGarrison()
        {
            if (_garrison == null)
            {
                if (GarrisonCount == 0 && GarrisonCap == 0) return;
                _building.EnsureGarrison();
                _garrison = GetComponent<BuildingGarrison>();
                if (_garrison == null) return;
            }
            if (GarrisonCap > 0 && _garrison.Capacity != GarrisonCap) _garrison.SetCapacity(GarrisonCap);

            _garrisonUnits.Clear();
            if (!_building.IsDead)
            {
                int n = Mathf.Min(GarrisonCount, MaxGarrisonSync);
                for (int i = 0; i < n; i++)
                {
                    var u = EntityRegistry.Resolve<Unit>(new Emberfront.Core.EntityId(GarrisonIds[i]));
                    if (u != null) _garrisonUnits.Add(u);
                }
            }
            _garrison.ApplyNetworkGarrison(_garrisonUnits);
        }
    }
}
