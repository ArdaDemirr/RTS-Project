using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Tracks a player's RTS economy, resources, population, researched technologies, and entity views.
    /// Implements IPlayerStateView to bridge Gameplay data with Core rules and AI evaluation.
    /// </summary>
    public class PlayerState : MonoBehaviour, IPlayerStateView
    {
        private static readonly Dictionary<PlayerSlot, PlayerState> _instances = new Dictionary<PlayerSlot, PlayerState>();

        /// <summary>The player on this machine (P2 on an online client).</summary>
        public static PlayerState Local => Get(GameAuthority.LocalSlot);

        /// <summary>Each player has their own economy; P1/P2 states are created on first use.</summary>
        public static PlayerState Get(PlayerSlot slot)
        {
            if (_instances.TryGetValue(slot, out var state) && state != null) return state;
            if (slot == PlayerSlot.P1 || slot == PlayerSlot.P2) return EnsureInstance(slot);
            return null;
        }

        public static void ResetAll()
        {
            _instances.Clear();
        }

        private static PlayerState EnsureInstance(PlayerSlot slot)
        {
            // Awake/OnEnable register the new state under the default slot (P1) before we can set its slot:
            // remember the real P1 and put it back afterwards
            _instances.TryGetValue(PlayerSlot.P1, out var previousP1);
            var go = new GameObject("PlayerState_" + slot);
            var state = go.AddComponent<PlayerState>();
            state.slot = slot;
            if (slot != PlayerSlot.P1)
            {
                if (previousP1 != null) _instances[PlayerSlot.P1] = previousP1;
                else _instances.Remove(PlayerSlot.P1);
            }
            _instances[slot] = state;
            return state;
        }

        /// <summary>Online client: overwrite with the host's numbers (the host is the authority on economy).</summary>
        public void ApplyNetworkSnapshot(ResourceBag newResources, int newPopulation, int newPopCap, int newAge)
        {
            if (!resources.Equals(newResources)) { resources = newResources; OnResourcesChanged?.Invoke(slot, resources); }
            if (population != newPopulation || popCap != newPopCap)
            {
                population = newPopulation; popCap = newPopCap;
                OnPopulationChanged?.Invoke(slot, population, popCap);
            }
            if (age != newAge) { age = newAge; OnAgeChanged?.Invoke(slot, age); }
        }

        [Header("Identity")]
        [SerializeField] private PlayerSlot slot = PlayerSlot.P1;

        [Header("Economy")]
        [SerializeField] private ResourceBag resources = new ResourceBag(200, 200, 100);

        [Header("Population")]
        [SerializeField] private int population = 0;
        [SerializeField] private int popCap = 10;
        [SerializeField] private int maxPopulation = 50;

        [Header("Progression")]
        [SerializeField] private int age = 1;

        private readonly HashSet<string> _researchedTechs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _completedBuildings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IEntityView> _units = new List<IEntityView>();
        private readonly List<IEntityView> _buildings = new List<IEntityView>();

        public PlayerSlot Slot => slot;
        public ResourceBag Resources => resources;
        public int Population => population;
        public int PopCap => popCap;
        public int MaxPopulation => maxPopulation;
        public int Age => age;
        public TechEffects TechEffects => TechManager.EnsureExists().GetEffects(slot);

        public IReadOnlyList<IEntityView> Units => _units;
        public IReadOnlyList<IEntityView> Buildings => _buildings;

        public static event Action<PlayerSlot, ResourceBag> OnResourcesChanged;
        public static event Action<PlayerSlot, int, int> OnPopulationChanged;
        public static event Action<PlayerSlot, int> OnAgeChanged;
        public static event Action<PlayerSlot, string> OnTechResearched;

        private void Awake()
        {
            _instances[slot] = this;
            InitializeDefaults();
        }

        private void OnEnable()
        {
            _instances[slot] = this;
        }

        private void Start()
        {
            RecalculatePopulation();
        }

        private void OnDestroy()
        {
            if (_instances.TryGetValue(slot, out var s) && s == this)
            {
                _instances.Remove(slot);
            }
        }

        public void InitializeDefaults()
        {
            try
            {
                if (GameDatabase.Config?.match != null)
                {
                    var start = GameDatabase.Config.match.start_resources;
                    if (start != null)
                    {
                        resources = new ResourceBag(start.wood, start.food, start.gold, start.stone);
                    }
                    maxPopulation = GameDatabase.Config.match.max_population;

                    if (GameDatabase.Config.match.start_units != null)
                    {
                        int startPop = 0;
                        foreach (var su in GameDatabase.Config.match.start_units)
                        {
                            int cost = GameDatabase.TryGetUnit(su.def, out var uDef) ? uDef.pop : 1;
                            startPop += cost * su.count;
                        }
                        population = startPop;
                    }
                }
            }
            catch
            {
                // Fallback to defaults if GameDatabase not loaded in isolated tests
                resources = new ResourceBag(200, 200, 100);
                maxPopulation = 50;
            }

            popCap = Mathf.Min(10, maxPopulation);
            age = 1;
            _researchedTechs.Clear();
            _completedBuildings.Clear();
            _completedBuildings.Add("town_center"); // Starter building
        }

        /// <summary>
        /// Scans active scene units and buildings to accurately set current population and population cap.
        /// </summary>
        public void RecalculatePopulation()
        {
            var allUnits = FindObjectsByType<Unit>();
            int totalPop = 0;
            for (int i = 0; i < allUnits.Length; i++)
            {
                var u = allUnits[i];
                if (u != null && u.gameObject.activeInHierarchy && !u.IsDead)
                {
                    if (u.transform.root.name.Contains("Showcase")) continue;

                    if (u.Owner == slot)
                    {
                        int popCost = 1;
                        if (GameDatabase.TryGetUnit(u.UnitId, out var uDef))
                        {
                            popCost = uDef.pop;
                        }
                        totalPop += popCost;
                    }
                }
            }

            // Fallback to start_units in config if scene has no active units yet
            if (totalPop == 0 && GameDatabase.Config?.match?.start_units != null)
            {
                foreach (var su in GameDatabase.Config.match.start_units)
                {
                    int cost = GameDatabase.TryGetUnit(su.def, out var uDef) ? uDef.pop : 1;
                    totalPop += cost * su.count;
                }
            }

            // Calculate PopCap based on constructed buildings (Town Center: 10, House: 5)
            int calculatedCap = 0;
            var allBuildings = FindObjectsByType<Building>();
            for (int i = 0; i < allBuildings.Length; i++)
            {
                var b = allBuildings[i];
                if (b != null && b.Owner == slot && b.IsConstructed)
                {
                    string cId = b.CanonicalBuildingId;
                    if (GameDatabase.TryGetBuilding(cId, out var bDef) && bDef.pop_bonus > 0)
                    {
                        calculatedCap += bDef.pop_bonus;
                    }
                    else if (cId == "town_center")
                    {
                        calculatedCap += 10;
                    }
                    else if (cId == "house")
                    {
                        calculatedCap += 5;
                    }
                }
            }

            if (calculatedCap > 0)
            {
                popCap = Mathf.Clamp(calculatedCap, 0, maxPopulation);
            }
            else
            {
                popCap = Mathf.Min(10, maxPopulation);
            }

            population = totalPop;
            OnPopulationChanged?.Invoke(slot, population, popCap);
        }

        public bool CanAfford(ResourceBag cost)
        {
            return resources.Covers(cost);
        }

        public bool TrySpendResources(ResourceBag cost)
        {
            if (!CanAfford(cost)) return false;

            resources -= cost;
            OnResourcesChanged?.Invoke(slot, resources);
            return true;
        }

        public void AddResources(ResourceBag amount)
        {
            resources += amount;
            OnResourcesChanged?.Invoke(slot, resources);
        }

        public void AddResource(ResourceType type, int amount)
        {
            if (amount <= 0) return;

            switch (type)
            {
                case ResourceType.Wood:
                    resources.Wood += amount;
                    break;
                case ResourceType.Food:
                    resources.Food += amount;
                    break;
                case ResourceType.Gold:
                    resources.Gold += amount;
                    break;
                case ResourceType.Stone:
                    resources.Stone += amount;
                    break;
            }

            OnResourcesChanged?.Invoke(slot, resources);
        }

        public void SetPopulation(int newPop, int newCap)
        {
            population = Mathf.Max(0, newPop);
            popCap = Mathf.Clamp(newCap, 0, maxPopulation);
            OnPopulationChanged?.Invoke(slot, population, popCap);
        }

        public void AddPopulation(int delta)
        {
            population = Mathf.Max(0, population + delta);
            OnPopulationChanged?.Invoke(slot, population, popCap);
        }

        public void AddPopCap(int delta)
        {
            popCap = Mathf.Clamp(popCap + delta, 0, maxPopulation);
            OnPopulationChanged?.Invoke(slot, population, popCap);
        }

        public void SetAge(int newAge)
        {
            age = Mathf.Max(1, newAge);
            OnAgeChanged?.Invoke(slot, age);
        }

        public bool HasTech(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return false;
            return _researchedTechs.Contains(techId);
        }

        public void AddTech(string techId)
        {
            if (!string.IsNullOrEmpty(techId))
            {
                _researchedTechs.Add(techId);
                OnTechResearched?.Invoke(slot, techId);
            }
        }

        public bool HasRequiredBuilding(string buildingDefId)
        {
            if (string.IsNullOrEmpty(buildingDefId)) return true;
            string norm = Building.NormalizeBuildingId(buildingDefId);
            if (_completedBuildings.Contains(norm) || _completedBuildings.Contains(buildingDefId)) return true;

            var allBuildings = FindObjectsByType<Building>();
            for (int i = 0; i < allBuildings.Length; i++)
            {
                var b = allBuildings[i];
                if (b != null && b.Owner == slot && b.IsConstructed && (b.CanonicalBuildingId == norm || b.BuildingId == buildingDefId))
                {
                    _completedBuildings.Add(norm);
                    return true;
                }
            }
            return false;
        }

        public void RegisterBuildingCompleted(string buildingDefId)
        {
            if (!string.IsNullOrEmpty(buildingDefId))
            {
                _completedBuildings.Add(buildingDefId);
                string norm = Building.NormalizeBuildingId(buildingDefId);
                if (!string.IsNullOrEmpty(norm)) _completedBuildings.Add(norm);
            }
        }

        public void RegisterBuildingDestroyed(string buildingDefId)
        {
            // Note: If multiple buildings of same type exist, keep until last is destroyed
            // Simplified for single instance tracking
        }

        public void RegisterEntityView(IEntityView entity)
        {
            if (entity == null) return;
            if (entity.Kind == EntityKind.Unit && !_units.Contains(entity))
            {
                _units.Add(entity);
            }
            else if (entity.Kind == EntityKind.Building && !_buildings.Contains(entity))
            {
                _buildings.Add(entity);
            }
        }

        public void UnregisterEntityView(IEntityView entity)
        {
            if (entity == null) return;
            _units.Remove(entity);
            _buildings.Remove(entity);
        }

        /// <summary>
        /// Resets state (useful in test suites).
        /// </summary>
        public void ResetForTest(ResourceBag initialResources, int initialPop = 0, int initialCap = 10)
        {
            _instances[slot] = this;
            resources = initialResources;
            population = initialPop;
            popCap = initialCap;
            age = 1;
            _researchedTechs.Clear();
            _completedBuildings.Clear();
            _completedBuildings.Add("town_center");
        }
    }
}
