using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    [Serializable]
    public class GarrisonRecord
    {
        public Unit Unit;
        public ResourceNode PreviousGatherNode;
        public ConstructionSite PreviousBuildSite;
        public Building PreviousRepairBuilding;
    }

    /// <summary>
    /// Handles sheltering units inside defensive buildings (Town Center, Watch Tower, Castle).
    /// Sheltered units are protected from harm, hidden from the scene, and provide extra arrow fire.
    /// Supports full ungarrisoning and "Back to Work" (returning workers to their previous jobs).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class BuildingGarrison : MonoBehaviour
    {
        public static event Action<BuildingGarrison> OnAnyGarrisonChanged;

        [SerializeField] private int capacity = 10;
        private readonly List<GarrisonRecord> _garrisoned = new List<GarrisonRecord>();
        private Building _building;

        public Building Building => _building != null ? _building : (_building = GetComponent<Building>());
        public int Capacity => capacity;
        public int Count => _garrisoned.Count;
        public bool IsFull => _garrisoned.Count >= capacity;
        public IReadOnlyList<GarrisonRecord> GarrisonedUnits => _garrisoned;

        public bool HasWorkers => _garrisoned.Exists(r => r.Unit != null && r.Unit.Role == UnitRole.Worker);

        public static int GetCapacityFor(string canonicalBuildingId)
        {
            if (string.IsNullOrEmpty(canonicalBuildingId)) return 0;
            return canonicalBuildingId switch
            {
                "town_center" => 15,
                "watch_tower" => 5,
                "castle" => 20,
                _ => 0
            };
        }

        public void SetCapacity(int cap) => capacity = Mathf.Max(0, cap);

        public const float BaseGarrisonHealPerSecond = 1.5f;
        private float _healAccumulator;

        private void Awake()
        {
            _building = GetComponent<Building>();
            if (capacity <= 0 && _building != null)
            {
                capacity = GetCapacityFor(_building.CanonicalBuildingId);
            }
        }

        private void Update()
        {
            if (!GameAuthority.IsAuthority || _garrisoned.Count == 0) return;
            TickHealing(Time.deltaTime);
        }

        /// <summary>Sheltered units slowly recover HP inside Town Center, Watch Tower, and Castle (boosted 4x by Herbal Medicine).</summary>
        public void TickHealing(float dt)
        {
            if (_garrisoned.Count == 0 || dt <= 0f) return;
            var b = Building;
            if (b == null || b.IsDead || !b.IsConstructed) return;

            float mult = 1f;
            var ps = PlayerState.Get(b.Owner);
            if (ps != null && ps.TechEffects != null) mult = ps.TechEffects.GarrisonHealMultiplier;

            _healAccumulator += BaseGarrisonHealPerSecond * mult * dt;
            if (_healAccumulator < 1f) return;
            int healPoints = Mathf.FloorToInt(_healAccumulator);
            _healAccumulator -= healPoints;

            for (int i = 0; i < _garrisoned.Count; i++)
            {
                var u = _garrisoned[i]?.Unit;
                if (u != null && !u.IsDead && u.CurrentHp < u.MaxHp)
                {
                    u.Heal(healPoints);
                }
            }
        }

        private void OnEnable()
        {
            if (Building != null)
            {
                Building.OnBuildingDestroyed += HandleBuildingDestroyed;
            }
        }

        private void OnDisable()
        {
            if (_building != null)
            {
                _building.OnBuildingDestroyed -= HandleBuildingDestroyed;
            }
        }

        private void HandleBuildingDestroyed(Building b)
        {
            // If the building is destroyed while units are inside, automatically evacuate them
            Ungarrison(backToWork: false);
        }

        public bool CanGarrison(Unit unit)
        {
            if (unit == null || unit.IsDead || unit.IsGarrisoned) return false;
            var b = Building;
            if (b == null || b.IsDead || !b.IsConstructed) return false;
            if (unit.Owner != b.Owner) return false;
            if (unit.Role == UnitRole.Animal || unit.Role == UnitRole.Beast) return false;
            if (capacity <= 0 && b != null)
            {
                capacity = GetCapacityFor(b.CanonicalBuildingId);
            }
            if (IsFull) return false;
            return true;
        }

        /// <summary>
        /// Snapshot of the unit's current job (gather node / build site / repair target), WITHOUT cancelling it.
        /// Call before cancelling the job, then pass the result to GarrisonUnit.
        /// </summary>
        public static GarrisonRecord CaptureJob(Unit unit)
        {
            var record = new GarrisonRecord { Unit = unit };
            if (unit == null) return record;
            if (unit.TryGetComponent<Gatherer>(out var gatherer)
                && gatherer.TargetNode != null && !gatherer.TargetNode.IsDepleted)
            {
                record.PreviousGatherNode = gatherer.TargetNode;
            }
            if (unit.TryGetComponent<WorkerBuilder>(out var builder))
            {
                if (builder.TargetSite != null && !builder.TargetSite.IsComplete)
                {
                    record.PreviousBuildSite = builder.TargetSite;
                }
                else if (builder.TargetBuilding != null && !builder.TargetBuilding.IsDead && builder.TargetBuilding.CurrentHp < builder.TargetBuilding.MaxHp)
                {
                    record.PreviousRepairBuilding = builder.TargetBuilding;
                }
            }
            return record;
        }

        /// <param name="capturedJob">Job captured by CaptureJob before the unit's tasks were cancelled (e.g. while walking to the building); null = capture now.</param>
        public bool GarrisonUnit(Unit unit, GarrisonRecord capturedJob = null)
        {
            // host-authoritative: clients only mirror the host's list (ApplyNetworkGarrison)
            if (!GameAuthority.IsAuthority) return false;
            if (!CanGarrison(unit)) return false;

            // Save worker task if gathering or building/repairing (before cancelling it)
            var record = CaptureJob(unit);
            if (capturedJob != null)
            {
                if (record.PreviousGatherNode == null && record.PreviousBuildSite == null && record.PreviousRepairBuilding == null)
                {
                    record.PreviousGatherNode = capturedJob.PreviousGatherNode;
                    record.PreviousBuildSite = capturedJob.PreviousBuildSite;
                    record.PreviousRepairBuilding = capturedJob.PreviousRepairBuilding;
                }
            }

            if (unit.TryGetComponent<Gatherer>(out var gatherer)) gatherer.CancelGathering();
            if (unit.TryGetComponent<WorkerBuilder>(out var builder)) builder.CancelTask();

            if (unit.TryGetComponent<UnitCombat>(out var combat))
            {
                combat.CancelAttack();
            }

            _garrisoned.Add(record);
            unit.SetGarrisoned(true);

            OnAnyGarrisonChanged?.Invoke(this);
            return true;
        }

        public List<Unit> Ungarrison(bool backToWork = false)
        {
            var ejected = new List<Unit>(_garrisoned.Count);
            if (_garrisoned.Count == 0) return ejected;
            // client (e.g. its own Building.Die): only show the mirrored units again; the host moves and orders them
            if (!GameAuthority.IsAuthority) { ReleaseNetworkGarrison(); return ejected; }

            Vector3 exitBase = GetExitPosition();
            var rally = GetComponent<RallyPoint>();
            int total = _garrisoned.Count;

            for (int i = 0; i < total; i++)
            {
                var rec = _garrisoned[i];
                if (rec == null || rec.Unit == null) continue;
                var unit = rec.Unit;

                float angle = (360f / Mathf.Max(1, total)) * i;
                float radius = 1.0f + 0.35f * (i / 6);
                Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                Vector3 spawnPos = exitBase + offset;

                if (NavMesh.SamplePosition(spawnPos, out var hit, 4.0f, NavMesh.AllAreas))
                {
                    spawnPos = hit.position;
                }

                unit.SetGarrisoned(false);
                if (unit.TryGetComponent<UnitMovement>(out var mov) && mov.Agent != null)
                {
                    mov.Agent.Warp(spawnPos);
                }
                else
                {
                    unit.transform.position = spawnPos;
                }

                ejected.Add(unit);

                // Handle post-ungarrison assignment
                if (backToWork && unit.Role == UnitRole.Worker)
                {
                    bool resumed = false;
                    if (rec.PreviousGatherNode != null && !rec.PreviousGatherNode.IsDepleted)
                    {
                        unit.GetComponent<Gatherer>()?.CommandGather(rec.PreviousGatherNode);
                        resumed = true;
                    }
                    else if (rec.PreviousBuildSite != null && !rec.PreviousBuildSite.IsComplete)
                    {
                        unit.GetComponent<WorkerBuilder>()?.CommandBuild(rec.PreviousBuildSite);
                        resumed = true;
                    }
                    else if (rec.PreviousRepairBuilding != null && !rec.PreviousRepairBuilding.IsDead && rec.PreviousRepairBuilding.CurrentHp < rec.PreviousRepairBuilding.MaxHp)
                    {
                        unit.GetComponent<WorkerBuilder>()?.CommandRepair(rec.PreviousRepairBuilding);
                        resumed = true;
                    }

                    if (!resumed && rally != null && rally.HasCustomRally)
                    {
                        if (rally.TargetResourceNode != null)
                            unit.GetComponent<Gatherer>()?.CommandGather(rally.TargetResourceNode);
                        else
                            unit.GetComponent<UnitMovement>()?.MoveTo(rally.Position);
                    }
                }
                else
                {
                    if (rally != null && rally.HasCustomRally)
                    {
                        if (rally.TargetResourceNode != null && unit.Role == UnitRole.Worker)
                            unit.GetComponent<Gatherer>()?.CommandGather(rally.TargetResourceNode);
                        else
                            unit.GetComponent<UnitMovement>()?.MoveTo(rally.Position);
                    }
                }
            }

            _garrisoned.Clear();
            OnAnyGarrisonChanged?.Invoke(this);
            return ejected;
        }

        public Unit UngarrisonSingleUnit(Unit targetUnit = null, string unitDefId = null, bool backToWork = false)
        {
            if (_garrisoned.Count == 0) return null;
            if (!GameAuthority.IsAuthority) return null;   // clients send UngarrisonCommand; the host ejects

            int targetIndex = -1;
            if (targetUnit != null)
            {
                targetIndex = _garrisoned.FindIndex(r => r != null && r.Unit == targetUnit);
            }
            else if (!string.IsNullOrEmpty(unitDefId))
            {
                targetIndex = _garrisoned.FindLastIndex(r => r != null && r.Unit != null && string.Equals(r.Unit.UnitId, unitDefId, StringComparison.OrdinalIgnoreCase));
            }

            if (targetIndex < 0)
            {
                targetIndex = _garrisoned.Count - 1;
            }

            var rec = _garrisoned[targetIndex];
            _garrisoned.RemoveAt(targetIndex);

            if (rec != null && rec.Unit != null)
            {
                var unit = rec.Unit;
                Vector3 exitBase = GetExitPosition();
                var rally = GetComponent<RallyPoint>();

                if (NavMesh.SamplePosition(exitBase, out var hit, 4.0f, NavMesh.AllAreas))
                {
                    exitBase = hit.position;
                }

                unit.SetGarrisoned(false);
                if (unit.TryGetComponent<UnitMovement>(out var mov) && mov.Agent != null)
                {
                    mov.Agent.Warp(exitBase);
                }
                else
                {
                    unit.transform.position = exitBase;
                }

                if (backToWork && unit.Role == UnitRole.Worker)
                {
                    bool resumed = false;
                    if (rec.PreviousGatherNode != null && !rec.PreviousGatherNode.IsDepleted)
                    {
                        unit.GetComponent<Gatherer>()?.CommandGather(rec.PreviousGatherNode);
                        resumed = true;
                    }
                    else if (rec.PreviousBuildSite != null && !rec.PreviousBuildSite.IsComplete)
                    {
                        unit.GetComponent<WorkerBuilder>()?.CommandBuild(rec.PreviousBuildSite);
                        resumed = true;
                    }
                    else if (rec.PreviousRepairBuilding != null && !rec.PreviousRepairBuilding.IsDead && rec.PreviousRepairBuilding.CurrentHp < rec.PreviousRepairBuilding.MaxHp)
                    {
                        unit.GetComponent<WorkerBuilder>()?.CommandRepair(rec.PreviousRepairBuilding);
                        resumed = true;
                    }

                    if (!resumed && rally != null && rally.HasCustomRally)
                    {
                        if (rally.TargetResourceNode != null)
                            unit.GetComponent<Gatherer>()?.CommandGather(rally.TargetResourceNode);
                        else
                            unit.GetComponent<UnitMovement>()?.MoveTo(rally.Position);
                    }
                }
                else
                {
                    if (rally != null && rally.HasCustomRally)
                    {
                        if (rally.TargetResourceNode != null && unit.Role == UnitRole.Worker)
                            unit.GetComponent<Gatherer>()?.CommandGather(rally.TargetResourceNode);
                        else
                            unit.GetComponent<UnitMovement>()?.MoveTo(rally.Position);
                    }
                }

                OnAnyGarrisonChanged?.Invoke(this);
                return unit;
            }

            OnAnyGarrisonChanged?.Invoke(this);
            return null;
        }

        /// <summary>
        /// Client replication path (BuildingNetSync): makes the local list equal to the host's units, in order.
        /// Units that left are shown again, new ones hidden (agent untouched). Worker job memory stays host-side.
        /// Returns true when the list changed (OnAnyGarrisonChanged fired).
        /// </summary>
        public bool ApplyNetworkGarrison(IReadOnlyList<Unit> units)
        {
            int n = units != null ? units.Count : 0;
            bool purged = _garrisoned.RemoveAll(r => r == null || r.Unit == null) > 0;   // despawned units
            if (SameUnits(_garrisoned, units))
            {
                if (purged) OnAnyGarrisonChanged?.Invoke(this);
                return purged;
            }

            // show units that are no longer inside
            for (int i = 0; i < _garrisoned.Count; i++)
            {
                var u = _garrisoned[i]?.Unit;
                if (u != null && !Contains(units, u)) u.ApplyNetworkGarrisoned(false);
            }
            _garrisoned.Clear();
            for (int i = 0; i < n; i++)
            {
                var u = units[i];
                if (u == null) continue;
                _garrisoned.Add(new GarrisonRecord { Unit = u });
                u.ApplyNetworkGarrisoned(true);
            }
            OnAnyGarrisonChanged?.Invoke(this);
            return true;
        }

        /// <summary>Client: empties the mirrored list and shows its units again (building gone / destroyed).</summary>
        public void ReleaseNetworkGarrison() => ApplyNetworkGarrison(null);

        /// <summary>Pure compare: same non-null units in the same order.</summary>
        public static bool SameUnits(IReadOnlyList<GarrisonRecord> records, IReadOnlyList<Unit> units)
        {
            int ri = 0, ui = 0;
            int rn = records != null ? records.Count : 0, un = units != null ? units.Count : 0;
            while (true)
            {
                while (ri < rn && (records[ri] == null || records[ri].Unit == null)) ri++;
                while (ui < un && units[ui] == null) ui++;
                if (ri >= rn || ui >= un) return ri >= rn && ui >= un;
                if (!ReferenceEquals(records[ri].Unit, units[ui])) return false;
                ri++; ui++;
            }
        }

        static bool Contains(IReadOnlyList<Unit> units, Unit u)
        {
            if (units == null) return false;
            for (int i = 0; i < units.Count; i++) if (ReferenceEquals(units[i], u)) return true;
            return false;
        }

        private Vector3 GetExitPosition()
        {
            var rally = GetComponent<RallyPoint>();
            if (rally != null)
            {
                return rally.GetDefaultSpawnPosition();
            }
            Vector3 forward = transform.forward;
            float dist = 4.0f;
            if (TryGetComponent<BoxCollider>(out var col))
            {
                dist = Mathf.Max(col.size.x, col.size.z) * 0.5f + 1.5f;
            }
            return transform.position + forward * dist;
        }
    }
}
