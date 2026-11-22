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

        private void Awake()
        {
            _building = GetComponent<Building>();
            if (capacity <= 0 && _building != null)
            {
                capacity = GetCapacityFor(_building.CanonicalBuildingId);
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

        public bool GarrisonUnit(Unit unit)
        {
            if (!CanGarrison(unit)) return false;

            var record = new GarrisonRecord
            {
                Unit = unit
            };

            // Save worker task if gathering or building/repairing
            if (unit.TryGetComponent<Gatherer>(out var gatherer))
            {
                if (gatherer.TargetNode != null && !gatherer.TargetNode.IsDepleted)
                {
                    record.PreviousGatherNode = gatherer.TargetNode;
                }
                gatherer.CancelGathering();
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
                builder.CancelTask();
            }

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
