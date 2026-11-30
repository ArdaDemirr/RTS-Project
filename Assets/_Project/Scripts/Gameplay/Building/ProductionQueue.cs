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
        public bool IsTech;
        public string Id;
        public string DisplayName;
        public float TotalTime;
        public float RemainingTime;
        public ResourceBag Cost;
        public int Pop;
        public int Count;

        // Backward compatibility for existing unit tests & scripts
        public string UnitDefId => Id;
        public string UnitName => DisplayName;

        public float Progress => TotalTime > 0 ? Mathf.Clamp01(1f - (RemainingTime / TotalTime)) : 1f;

        public ProductionQueueItem(UnitDef def, int count = 1, ResourceBag? customCost = null, float customTrainTime = -1f)
        {
            IsTech = false;
            Id = def.id;
            DisplayName = def.name;
            TotalTime = Mathf.Max(0.5f, customTrainTime > 0f ? customTrainTime : def.train_time);
            RemainingTime = TotalTime;
            Cost = customCost ?? def.CostBag;
            Pop = def.pop;
            Count = count;
        }

        public ProductionQueueItem(TechDef def)
        {
            IsTech = true;
            Id = def.id;
            DisplayName = def.name;
            TotalTime = Mathf.Max(0.5f, def.time);
            RemainingTime = TotalTime;
            Cost = def.CostBag;
            Pop = 0;
            Count = 1;
        }
    }

    /// <summary>
    /// Handles RTS unit training and technology research queue for production buildings
    /// (Town Center, Barracks, Archery Range, Stables, etc.).
    /// Strictly adheres to Core GameRules (resources deducted immediately on enqueue, refunded 100% on cancel).
    /// Dispatches trained units to RallyPoint and applies researched technologies via TechManager.
    /// Supports Age of Empires style stacking: up to 5 units per slot before opening the next slot.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class ProductionQueue : MonoBehaviour
    {
        public const int MaxQueueItems = 5; // Maximum slot count displayed in UI
        public const int MaxStackPerSlot = 5; // Age of Empires style: x5 max units per slot

        [Header("Settings")]
        [SerializeField] private PlayerSlot owner = PlayerSlot.P1;
        [SerializeField] private List<string> trainableUnits = new List<string>();
        [SerializeField] private List<string> researchableTechs = new List<string>();

        private readonly List<ProductionQueueItem> _queue = new List<ProductionQueueItem>();
        private Building _building;
        private RallyPoint _rallyPoint;

        public PlayerSlot Owner => _building != null ? _building.Owner : owner;
        public IReadOnlyList<ProductionQueueItem> Queue => _queue;
        public IReadOnlyList<string> TrainableUnits => trainableUnits;
        public IReadOnlyList<string> ResearchableTechs => researchableTechs;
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
                    if (!_queue[i].IsTech)
                    {
                        total += _queue[i].Pop * _queue[i].Count;
                    }
                }
                return total;
            }
        }

        public int TotalQueuedUnits
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (!_queue[i].IsTech)
                    {
                        total += _queue[i].Count;
                    }
                }
                return total;
            }
        }

        public event Action OnQueueChanged;
        public static event Action<PlayerSlot> AnyQueueChanged;
        public event Action<Unit> OnUnitProduced;
        /// <summary>Static twin of <see cref="OnUnitProduced"/>: (producing building, unit). Raised wherever the instance event is.</summary>
        public static event Action<Building, Unit> AnyUnitProduced;

        private static readonly List<ProductionQueue> _allQueues = new List<ProductionQueue>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            AnyUnitProduced = null;
            AnyQueueChanged = null;
            _allQueues.Clear();
        }

        private void OnEnable()
        {
            if (!_allQueues.Contains(this)) _allQueues.Add(this);
        }

        private void OnDisable()
        {
            _allQueues.Remove(this);
        }

        private void OnDestroy()
        {
            _allQueues.Remove(this);
        }

        /// <summary>
        /// True when ANY living building owned by <paramref name="playerSlot"/> already has <paramref name="techId"/>
        /// queued for research (prevents starting the same tech simultaneously in two Barracks/Stables/etc.).
        /// </summary>
        public static bool IsTechQueuedByPlayer(PlayerSlot playerSlot, string techId)
        {
            if (string.IsNullOrEmpty(techId)) return false;

            bool checkedAny = false;
            for (int i = _allQueues.Count - 1; i >= 0; i--)
            {
                var q = _allQueues[i];
                if (q == null) { _allQueues.RemoveAt(i); continue; }
                checkedAny = true;
                if (q.Owner != playerSlot) continue;
                if (q._building != null && q._building.IsDead) continue;
                if (q.IsTechQueued(techId)) return true;
            }

            if (!checkedAny)
            {
                var found = UnityEngine.Object.FindObjectsByType<ProductionQueue>(FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    var q = found[i];
                    if (q == null || q.Owner != playerSlot) continue;
                    if (q._building != null && q._building.IsDead) continue;
                    if (q.IsTechQueued(techId)) return true;
                }
            }
            return false;
        }

        private void NotifyQueueChanged()
        {
            OnQueueChanged?.Invoke();
            AnyQueueChanged?.Invoke(Owner);
        }

        /// <summary>Units present this soon after scene load are the initial roster, not produced units.</summary>
        public const float ClientBaselineSeconds = 5f;

        /// <summary>Client side of <see cref="AnyUnitProduced"/> (the producing building is not known there, so it is null).
        /// Called by Unit when a replicated unit gets its owner; never on the authority, so no double fire.</summary>
        public static void ReportClientUnitAppeared(Unit unit, float timeSinceLoad = -1f)
        {
            if (unit == null || unit.Role == UnitRole.Animal) return;
            if (timeSinceLoad < 0f) timeSinceLoad = Time.timeSinceLevelLoad;
            if (timeSinceLoad < ClientBaselineSeconds) return;
            AnyUnitProduced?.Invoke(null, unit);
        }
        public event Action<string> OnResearchCompleted;

        private void Awake()
        {
            _building = GetComponent<Building>();
            _rallyPoint = GetComponent<RallyPoint>() ?? gameObject.AddComponent<RallyPoint>();
            if (!_allQueues.Contains(this)) _allQueues.Add(this);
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
            researchableTechs.Clear();

            string bId = _building.CanonicalBuildingId;

            if (GameDatabase.TryGetBuilding(bId, out var bDef))
            {
                if (bDef.trains != null && bDef.trains.Length > 0)
                {
                    trainableUnits.AddRange(bDef.trains);
                }
                if (bDef.researches != null && bDef.researches.Length > 0)
                {
                    researchableTechs.AddRange(bDef.researches);
                }
            }
            else
            {
                Debug.LogError($"[ProductionQueue] Building '{bId}' is not in buildings.json: it can train/research nothing.");
            }
        }

        /// <summary>
        /// Online client: mirror the host's queue so the production panel shows it. Entries are "unitId" or "T:techId"
        /// with a stack count; only the first entry's progress is shown. Nothing is spent or produced here.
        /// </summary>
        public void ApplyNetworkQueue(IReadOnlyList<string> entries, IReadOnlyList<int> counts, float firstProgress)
        {
            bool changed = entries.Count != _queue.Count;
            for (int i = 0; !changed && i < entries.Count; i++)
                changed = _queue[i].Count != counts[i] || (_queue[i].IsTech ? "T:" + _queue[i].Id : _queue[i].Id) != entries[i];

            if (changed)
            {
                _queue.Clear();
                for (int i = 0; i < entries.Count; i++)
                {
                    string e = entries[i];
                    if (e.StartsWith("T:"))
                    {
                        if (GameDatabase.TryGetTech(e.Substring(2), out var tech)) _queue.Add(new ProductionQueueItem(tech));
                    }
                    else if (GameDatabase.TryGetUnit(e, out var unit)) _queue.Add(new ProductionQueueItem(unit, counts[i]));
                }
                NotifyQueueChanged();
            }
            if (_queue.Count > 0) _queue[0].RemainingTime = _queue[0].TotalTime * (1f - Mathf.Clamp01(firstProgress));
        }

        private void Update()
        {
            if (_building != null && !_building.IsConstructed) return;
            if (_queue.Count == 0) return;

            var current = _queue[0];
            current.RemainingTime -= Time.deltaTime;

            if (current.RemainingTime <= 0f)
            {
                if (current.IsTech)
                {
                    CompleteCurrentResearch();
                }
                else
                {
                    CompleteCurrentTraining();
                }
            }
        }

        public bool IsTechQueued(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return false;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].IsTech && string.Equals(_queue[i].Id, techId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public bool CanTrain(string unitDefId, out string reason)
        {
            reason = string.Empty;

            if (_building != null && !_building.IsConstructed)
            {
                reason = "Building is under construction.";
                return false;
            }

            // Can stack into the last item if it matches and is under MaxStackPerSlot
            bool canStackInLastSlot = _queue.Count > 0 &&
                                      !_queue[_queue.Count - 1].IsTech &&
                                      _queue[_queue.Count - 1].Id == unitDefId &&
                                      _queue[_queue.Count - 1].Count < MaxStackPerSlot;

            if (!canStackInLastSlot && _queue.Count >= MaxQueueItems)
            {
                reason = $"Queue is full (max {MaxQueueItems} slots).";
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

            var player = PlayerState.Get(Owner) ?? PlayerState.Local;
            if (player == null)
            {
                reason = "Player state not found.";
                return false;
            }

            var techEffects = TechManager.EnsureExists().GetEffects(Owner);
            if (!techEffects.IsUnitUnlocked(unitDefId, uDef.age))
            {
                reason = $"Requires Age {uDef.age}.";
                return false;
            }

            if (!GameRules.CanAfford(player, techEffects.GetAdjustedUnitCost(uDef)))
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

        public bool CanResearch(string techId, out string reason)
        {
            reason = string.Empty;

            if (_building != null && !_building.IsConstructed)
            {
                reason = "Building is under construction.";
                return false;
            }

            if (_queue.Count >= MaxQueueItems)
            {
                reason = $"Queue is full (max {MaxQueueItems} slots).";
                return false;
            }

            if (IsTechQueued(techId) || IsTechQueuedByPlayer(Owner, techId))
            {
                reason = "Already in research queue.";
                return false;
            }

            if (!researchableTechs.Contains(techId))
            {
                reason = $"Tech '{techId}' cannot be researched at this building.";
                return false;
            }

            return TechManager.EnsureExists().CanResearch(Owner, techId, _building, out reason);
        }

        public bool Enqueue(string unitDefId)
        {
            if (!CanTrain(unitDefId, out string _)) return false;

            var uDef = GameDatabase.Unit(unitDefId);
            var player = PlayerState.Get(Owner) ?? PlayerState.Local;
            var effects = TechManager.EnsureExists().GetEffects(Owner);
            ResourceBag effectiveCost = effects.GetAdjustedUnitCost(uDef);

            // Deduct resources immediately
            if (!player.TrySpendResources(effectiveCost)) return false;

            // Stack into the last slot if unit matches and count < MaxStackPerSlot
            if (_queue.Count > 0)
            {
                var lastItem = _queue[_queue.Count - 1];
                if (!lastItem.IsTech && lastItem.Id == unitDefId && lastItem.Count < MaxStackPerSlot)
                {
                    lastItem.Count++;
                    NotifyQueueChanged();
                    return true;
                }
            }

            float effectiveTime = uDef.train_time;
            string bId = _building != null ? _building.CanonicalBuildingId : "";
            if (bId != "town_center" && effects.MilitaryTrainSpeedMultiplier > 1.0001f)
            {
                effectiveTime = uDef.train_time / effects.MilitaryTrainSpeedMultiplier;
            }

            // Otherwise, open a new slot
            var item = new ProductionQueueItem(uDef, 1, effectiveCost, effectiveTime);
            _queue.Add(item);

            NotifyQueueChanged();
            return true;
        }

        public bool EnqueueResearch(string techId)
        {
            if (!CanResearch(techId, out string _)) return false;

            var techDef = GameDatabase.Tech(techId);
            var player = PlayerState.Get(Owner) ?? PlayerState.Local;

            // Deduct resources immediately
            if (!player.TrySpendResources(techDef.CostBag)) return false;

            var item = new ProductionQueueItem(techDef);
            _queue.Add(item);

            NotifyQueueChanged();
            return true;
        }

        public bool Cancel(int index)
        {
            if (index < 0 || index >= _queue.Count) return false;

            var item = _queue[index];
            var player = PlayerState.Get(Owner) ?? PlayerState.Local;

            if (item.IsTech)
            {
                // 100% refund for tech
                if (player != null)
                {
                    player.AddResources(item.Cost);
                }
                _queue.RemoveAt(index);
            }
            else
            {
                // 100% refund for 1 unit
                if (player != null)
                {
                    player.AddResources(item.Cost);
                }

                item.Count--;
                if (item.Count <= 0)
                {
                    _queue.RemoveAt(index);
                }
            }

            NotifyQueueChanged();
            return true;
        }

        private void CompleteCurrentResearch()
        {
            if (_queue.Count == 0) return;

            var item = _queue[0];
            string techId = item.Id;

            // Apply tech effects through TechManager
            TechManager.EnsureExists().CompleteResearch(Owner, techId);

            _queue.RemoveAt(0);
            NotifyQueueChanged();
            OnResearchCompleted?.Invoke(techId);
        }

        private void CompleteCurrentTraining()
        {
            if (_queue.Count == 0) return;

            var item = _queue[0];
            int countToSpawn = Mathf.Max(1, item.Count);

            for (int i = 0; i < countToSpawn; i++)
            {
                Vector3 lateralOffset = (countToSpawn > 1)
                    ? transform.right * ((i - (countToSpawn - 1) * 0.5f) * 1.15f)
                    : Vector3.zero;
                SpawnTrainedUnit(item.Id, lateralOffset);
            }

            // Entire slot completed, all units emerge simultaneously
            _queue.RemoveAt(0);
            NotifyQueueChanged();
        }

        private void SpawnTrainedUnit(string unitDefId, Vector3 offset = default)
        {
            Vector3 baseSpawn = _rallyPoint != null ? _rallyPoint.GetDefaultSpawnPosition() : transform.position + transform.forward * 5f;
            Vector3 spawnPos = baseSpawn + offset;

            var activeTerrain = Terrain.activeTerrain;
            if (activeTerrain != null)
            {
                spawnPos.y = activeTerrain.SampleHeight(spawnPos) + activeTerrain.transform.position.y;
            }

            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            GameObject spawnedGo = null;

            // Load matching prefab: first consult the runtime catalog, then fall back to path/resources
            var prefab = UnitPrefabCatalog.Find(unitDefId);
            string prefabPath = GetUnitPrefabPath(unitDefId);
            if (prefab == null && !string.IsNullOrEmpty(prefabPath))
            {
                prefab = Resources.Load<GameObject>(prefabPath);
            }
            // Build-safe fallback: worker aliases use the catalog's worker prefab.
            if (prefab == null && (unitDefId.ToLowerInvariant() == "worker" || unitDefId.ToLowerInvariant() == "peasant"))
            {
                prefab = UnitPrefabCatalog.Find("worker");
            }
            if (prefab != null)
            {
                spawnedGo = EntitySpawner.Instantiate(prefab, spawnPos, Quaternion.LookRotation(transform.forward, Vector3.up));
            }

            // No prefab: keep a bare placeholder so production does not stall, but say loudly that the data is broken.
            if (spawnedGo == null)
            {
                Debug.LogError($"[ProductionQueue] No prefab for unit '{unitDefId}' (path '{prefabPath}', UnitPrefabCatalog has none): spawning an invisible placeholder. Add it to the catalog.");
                spawnedGo = new GameObject($"Unit_{unitDefId}");
                spawnedGo.transform.position = spawnPos;
                spawnedGo.AddComponent<NavMeshAgent>();
                spawnedGo.AddComponent<UnitMovement>();
                spawnedGo.AddComponent<UnitAnimator>();
                spawnedGo.AddComponent<Selectable>();
                var unit = spawnedGo.AddComponent<Unit>();

                UnitRole role = ResolveUnitRole(unitDefId, null);

                var pState = PlayerState.Get(Owner);
                int curAge = pState != null ? pState.Age : 1;
                if (GameDatabase.TryGetUnit(unitDefId, out var def))
                {
                    ArmorClass? explicitClass = System.Enum.TryParse<ArmorClass>(def.armor_class, true, out var ac) ? ac : (ArmorClass?)null;
                    unit.Initialize(def.id, def.name, ResolveUnitRole(unitDefId, def),
                        def.GetHpForAge(curAge), def.GetDamageForAge(curAge), def.speed, Owner,
                        def.range, def.attack_interval, def.GetArmorForAge(curAge), explicitClass);
                }
                else
                {
                    unit.SetOwner(Owner);
                }
            }

            var spawnedUnit = spawnedGo.GetComponent<Unit>();
            if (spawnedUnit != null)
            {
                var pState = PlayerState.Get(Owner);
                int curAge = pState != null ? pState.Age : 1;
                if (GameDatabase.TryGetUnit(unitDefId, out var def))
                {
                    ArmorClass? explicitClass = System.Enum.TryParse<ArmorClass>(def.armor_class, true, out var ac) ? ac : (ArmorClass?)null;
                    spawnedUnit.Initialize(def.id, def.name, ResolveUnitRole(unitDefId, def),
                        def.GetHpForAge(curAge), def.GetDamageForAge(curAge), def.speed, Owner,
                        def.range, def.attack_interval, def.GetArmorForAge(curAge), explicitClass);
                }
                else
                {
                    spawnedUnit.SetOwner(Owner);
                }

                // Register with player population
                var player = PlayerState.Get(Owner) ?? PlayerState.Local;
                if (player != null)
                {
                    int popCost = GameDatabase.TryGetUnit(unitDefId, out var uDef) ? uDef.pop : 1;
                    player.AddPopulation(popCost);
                }

                // Dispatch to rally point
                DispatchToRally(spawnedUnit);
                OnUnitProduced?.Invoke(spawnedUnit);
                AnyUnitProduced?.Invoke(_building, spawnedUnit);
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

        private static UnitRole ResolveUnitRole(string uId, UnitDef uDef)
        {
            string lower = (uId ?? string.Empty).ToLowerInvariant();
            if (lower.Contains("archer") || lower.Contains("rifle") || lower == "ranger") return UnitRole.Ranged;
            if (uDef != null)
            {
                if (uDef.armor_class == "worker") return UnitRole.Worker;
                if (uDef.armor_class == "cavalry") return UnitRole.Cavalry;
                if (uDef.armor_class == "ranged" || uDef.range >= 3.0f) return UnitRole.Ranged;
                if (uDef.armor_class == "mage") return UnitRole.Mage;
                return UnitRole.Melee;
            }
            if (lower == "worker" || lower == "peasant") return UnitRole.Worker;
            if (lower.Contains("cavalry") || lower.Contains("knight") || lower.Contains("scout") || lower.Contains("dragoon")) return UnitRole.Cavalry;
            if (lower.Contains("mage") || lower.Contains("wizard")) return UnitRole.Mage;
            return UnitRole.Melee;
        }

        private string GetUnitPrefabPath(string defId)
        {
            switch (defId.ToLowerInvariant())
            {
                case "worker":
                case "peasant":
                    return "Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Worker.prefab";
                case "peasant_male":
                    return "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantMale.prefab";
                case "peasant_female":
                    return "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantFemale.prefab";
                case "spearman":
                case "rogue":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_Rogue.prefab";
                case "swordsman":
                case "barbarian":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_Barbarian.prefab";
                case "archer":
                case "ranger":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_Ranger.prefab";
                case "rifleman":
                    return "Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_Rifleman.prefab";
                case "cavalry":
                case "scout":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_RogueHooded.prefab";
                case "knight":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_Knight.prefab";
                case "horse_archer":
                case "cavalry_archer":
                    return "Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_HorseArcher.prefab";
                case "horse_rifleman":
                case "dragoon":
                    return "Assets/_Project/Prefabs/Final Prefabs/Units/P_Toy_HorseRifleman.prefab";
                case "mage":
                case "wizard":
                    return "Assets/_Project/Prefabs/Units/Adventurers/P_Unit_Mage.prefab";
                default:
                    return string.Empty;
            }
        }
    }
}
