using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    [Serializable]
    public class ProductionQueueItem
    {
        public string UnitDefId;
        public string UnitName;
        public float TotalTime;
        public float RemainingTime;
        public ResourceBag Cost;
        public int Pop;

        public float Progress => TotalTime > 0 ? Mathf.Clamp01(1f - (RemainingTime / TotalTime)) : 1f;

        public ProductionQueueItem(UnitDef def)
        {
            UnitDefId = def.id;
            UnitName = def.name;
            TotalTime = Mathf.Max(0.5f, def.train_time);
            RemainingTime = TotalTime;
            Cost = def.CostBag;
            Pop = def.pop;
        }
    }

    /// <summary>
    /// Handles RTS unit training queue for production buildings (Town Center, Barracks, Stables, etc.).
    /// Strictly adheres to Core GameRules (resources deducted immediately on enqueue, refunded 100% on cancel).
    /// Dispatches trained units to the building's RallyPoint.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class ProductionQueue : MonoBehaviour
    {
        public const int MaxQueueItems = 5;

        [Header("Settings")]
        [SerializeField] private PlayerSlot owner = PlayerSlot.P1;
        [SerializeField] private List<string> trainableUnits = new List<string>();

        private readonly List<ProductionQueueItem> _queue = new List<ProductionQueueItem>();
        private Building _building;
        private RallyPoint _rallyPoint;

        public PlayerSlot Owner => owner;
        public IReadOnlyList<ProductionQueueItem> Queue => _queue;
        public IReadOnlyList<string> TrainableUnits => trainableUnits;
        public int QueueCount => _queue.Count;
        public bool IsTraining => _queue.Count > 0;

        public float CurrentProgress => _queue.Count > 0 ? _queue[0].Progress : 0f;
        public ProductionQueueItem CurrentItem => _queue.Count > 0 ? _queue[0] : null;

        public int QueuedPopulation
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _queue.Count; i++)
                {
                    total += _queue[i].Pop;
                }
                return total;
            }
        }

        public event Action OnQueueChanged;
        public event Action<Unit> OnUnitProduced;

        private void Awake()
        {
            _building = GetComponent<Building>();
            _rallyPoint = GetComponent<RallyPoint>() ?? gameObject.AddComponent<RallyPoint>();
            ConfigureTrainableUnits();
        }

        private void Start()
        {
            ConfigureTrainableUnits();
        }

        public void SetOwner(PlayerSlot player)
        {
            owner = player;
        }

        public void ConfigureTrainableUnits()
        {
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null) return;

            trainableUnits.Clear();
            string bId = _building.BuildingId?.ToLowerInvariant();

            if (GameDatabase.TryGetBuilding(bId, out var bDef) && bDef.trains != null)
            {
                trainableUnits.AddRange(bDef.trains);
            }
            else
            {
                // Fallbacks if GameDatabase is loading
                if (bId == "town_center") trainableUnits.Add("worker");
                else if (bId == "barracks") { trainableUnits.Add("spearman"); trainableUnits.Add("swordsman"); }
                else if (bId == "archery_range") trainableUnits.Add("archer");
                else if (bId == "stable") { trainableUnits.Add("cavalry"); trainableUnits.Add("knight"); }
            }
        }

        private void Update()
        {
            if (_building != null && !_building.IsConstructed) return;
            if (_queue.Count == 0) return;

            var current = _queue[0];
            current.RemainingTime -= Time.deltaTime;

            if (current.RemainingTime <= 0f)
            {
                CompleteCurrentTraining();
            }
        }

        public bool CanTrain(string unitDefId, out string reason)
        {
            reason = string.Empty;

            if (_building != null && !_building.IsConstructed)
            {
                reason = "Building is under construction.";
                return false;
            }

            if (_queue.Count >= MaxQueueItems)
            {
                reason = "Queue is full (max 5).";
                return false;
            }

            if (!trainableUnits.Contains(unitDefId))
            {
                reason = $"Unit '{unitDefId}' cannot be trained at this building.";
                return false;
            }

            if (!GameDatabase.TryGetUnit(unitDefId, out var uDef))
            {
                reason = $"Unit definition '{unitDefId}' not found.";
                return false;
            }

            var player = PlayerState.Get(owner);
            if (player == null)
            {
                reason = "Player state not found.";
                return false;
            }

            if (!GameRules.AgeAllows(player, uDef))
            {
                reason = $"Requires Age {uDef.age}.";
                return false;
            }

            if (!GameRules.CanAfford(player, uDef.CostBag))
            {
                reason = "Insufficient resources.";
                return false;
            }

            if (!GameRules.HasPopulationCapacity(player, uDef, 1, QueuedPopulation))
            {
                reason = "Population limit reached.";
                return false;
            }

            return true;
        }

        public bool Enqueue(string unitDefId)
        {
            if (!CanTrain(unitDefId, out string _)) return false;

            var uDef = GameDatabase.Unit(unitDefId);
            var player = PlayerState.Get(owner);

            // Deduct resources immediately
            if (!player.TrySpendResources(uDef.CostBag)) return false;

            var item = new ProductionQueueItem(uDef);
            _queue.Add(item);

            OnQueueChanged?.Invoke();
            return true;
        }

        public bool Cancel(int index)
        {
            if (index < 0 || index >= _queue.Count) return false;

            var item = _queue[index];
            _queue.RemoveAt(index);

            // 100% refund
            var player = PlayerState.Get(owner);
            if (player != null)
            {
                player.AddResources(item.Cost);
            }

            OnQueueChanged?.Invoke();
            return true;
        }

        private void CompleteCurrentTraining()
        {
            if (_queue.Count == 0) return;

            var item = _queue[0];
            _queue.RemoveAt(0);

            SpawnTrainedUnit(item.UnitDefId);
            OnQueueChanged?.Invoke();
        }

        private void SpawnTrainedUnit(string unitDefId)
        {
            Vector3 spawnPos = _rallyPoint != null ? _rallyPoint.GetDefaultSpawnPosition() : transform.position + transform.forward * 4f;

            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            GameObject spawnedGo = null;

            // Load matching prefab
            string prefabPath = GetUnitPrefabPath(unitDefId);
            if (!string.IsNullOrEmpty(prefabPath))
            {
                var prefab = Resources.Load<GameObject>(prefabPath);
#if UNITY_EDITOR
                if (prefab == null)
                {
                    prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                }
                if (prefab == null && (unitDefId.ToLowerInvariant() == "worker" || unitDefId.ToLowerInvariant() == "peasant"))
                {
                    prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantMale.prefab");
                }
#endif
                if (prefab != null)
                {
                    spawnedGo = Instantiate(prefab, spawnPos, Quaternion.LookRotation(transform.forward, Vector3.up));
                }
            }

            // Fallback dynamic unit creation if prefab not found
            if (spawnedGo == null)
            {
                spawnedGo = new GameObject($"Unit_{unitDefId}");
                spawnedGo.transform.position = spawnPos;
                spawnedGo.AddComponent<NavMeshAgent>();
                spawnedGo.AddComponent<UnitMovement>();
                spawnedGo.AddComponent<UnitAnimator>();
                spawnedGo.AddComponent<Selectable>();
                var unit = spawnedGo.AddComponent<Unit>();

                UnitRole role = unitDefId == "worker" ? UnitRole.Worker :
                                unitDefId == "archer" ? UnitRole.Ranged :
                                unitDefId == "cavalry" || unitDefId == "knight" ? UnitRole.Cavalry : UnitRole.Melee;

                if (GameDatabase.TryGetUnit(unitDefId, out var def))
                {
                    unit.Initialize(def.id, def.name, role, def.hp, def.damage, def.speed);
                }
            }

            var spawnedUnit = spawnedGo.GetComponent<Unit>();
            if (spawnedUnit != null)
            {
                // Register with player population
                var player = PlayerState.Get(owner);
                if (player != null)
                {
                    int popCost = GameDatabase.TryGetUnit(unitDefId, out var uDef) ? uDef.pop : 1;
                    player.AddPopulation(popCost);
                }

                // Dispatch to rally point
                DispatchToRally(spawnedUnit);
                OnUnitProduced?.Invoke(spawnedUnit);
            }
        }

        private void DispatchToRally(Unit unit)
        {
            if (_rallyPoint == null || unit == null) return;

            // If rally point is a resource node and unit is a worker, auto gather
            if (_rallyPoint.TargetResourceNode != null && unit.Role == UnitRole.Worker)
            {
                var gatherer = unit.GetComponent<Gatherer>() ?? unit.gameObject.AddComponent<Gatherer>();
                gatherer.CommandGather(_rallyPoint.TargetResourceNode);
                return;
            }

            // Otherwise, walk to rally position if custom rally set
            if (_rallyPoint.HasCustomRally && unit.Movement != null)
            {
                unit.Movement.MoveTo(_rallyPoint.Position);
            }
        }

        private string GetUnitPrefabPath(string defId)
        {
            switch (defId.ToLowerInvariant())
            {
                case "worker": return "Assets/_Project/Prefabs/Units/P_Unit_Worker.prefab";
                case "peasant": return "Assets/_Project/Prefabs/Units/P_Unit_Worker.prefab";
                case "peasant_male": return "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantMale.prefab";
                case "peasant_female": return "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantFemale.prefab";
                case "spearman": return "Assets/_Project/Prefabs/Units/Infantry/P_Unit_Infantry_Spearman.prefab";
                case "swordsman": return "Assets/_Project/Prefabs/Units/Infantry/P_Unit_Infantry_Swordsman.prefab";
                case "archer": return "Assets/_Project/Prefabs/Units/Ranged/P_Unit_Ranged_Archer.prefab";
                case "cavalry": return "Assets/_Project/Prefabs/Units/Cavalry/P_Unit_Cavalry_Scout.prefab";
                case "knight": return "Assets/_Project/Prefabs/Units/Cavalry/P_Unit_Cavalry_Knight.prefab";
                default: return string.Empty;
            }
        }
    }
}
