using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Central manager for technology research and age advancement in Emberfront RTS.
    /// Evaluates prerequisites, applies tech effects, triggers Age advancement, and notifies UI/Audio/VFX.
    /// Strictly separated from Fusion networking.
    /// </summary>
    public class TechManager : MonoBehaviour
    {
        public static TechManager Instance { get; private set; }

        private readonly Dictionary<PlayerSlot, TechEffects> _playerEffects = new Dictionary<PlayerSlot, TechEffects>();

        public static event Action<PlayerSlot, string> OnTechResearched;
        public static event Action<PlayerSlot, int> OnAgeAdvanced;

        public static TechManager EnsureExists()
        {
            if (Instance != null) return Instance;

            var found = UnityEngine.Object.FindAnyObjectByType<TechManager>();
            if (found != null)
            {
                Instance = found;
                return found;
            }

            var go = new GameObject("TechManager");
            return go.AddComponent<TechManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitializePlayerEffects();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        private void InitializePlayerEffects()
        {
            if (!_playerEffects.ContainsKey(PlayerSlot.P1))
            {
                _playerEffects[PlayerSlot.P1] = new TechEffects();
            }
            if (!_playerEffects.ContainsKey(PlayerSlot.P2))
            {
                _playerEffects[PlayerSlot.P2] = new TechEffects();
            }
        }

        public TechEffects GetEffects(PlayerSlot slot)
        {
            if (!_playerEffects.TryGetValue(slot, out var effects))
            {
                effects = new TechEffects();
                _playerEffects[slot] = effects;
            }
            return effects;
        }

        /// <summary>
        /// Validates whether a player can research a technology at a given building.
        /// Checks building construction status, tech prerequisites (requires_age, requires buildings/techs),
        /// whether already researched, and resource costs.
        /// </summary>
        public bool CanResearch(PlayerSlot slot, string techId, Building building, out string reason)
        {
            reason = string.Empty;

            if (string.IsNullOrEmpty(techId))
            {
                reason = "Invalid tech ID.";
                return false;
            }

            if (building != null && !building.IsConstructed)
            {
                reason = "Building is under construction.";
                return false;
            }

            if (!GameDatabase.TryGetTech(techId, out var techDef))
            {
                reason = $"Tech definition '{techId}' not found.";
                return false;
            }

            // Check if building type matches researched_at (allow wall_door to also research wall upgrades)
            if (building != null && !string.IsNullOrEmpty(techDef.researched_at))
            {
                string bId = building.CanonicalBuildingId;
                bool wallMatch = techDef.researched_at == "wall" && (bId == "wall" || bId == "wall_door");
                if (!wallMatch && bId != techDef.researched_at)
                {
                    reason = $"Must be researched at {techDef.researched_at}.";
                    return false;
                }
            }

            var player = PlayerState.Get(slot) ?? PlayerState.Local;
            if (player == null)
            {
                reason = "Player state not found.";
                return false;
            }

            // Check if already researched
            if (player.HasTech(techId) || GetEffects(slot).HasTech(techId))
            {
                reason = "Already researched.";
                return false;
            }

            // Check if age requirement met
            if (player.Age < techDef.requires_age)
            {
                reason = $"Requires Age {techDef.requires_age}.";
                return false;
            }

            // Check prerequisites (e.g. barracks for age_2, age_2 for iron_weapons)
            if (techDef.requires != null && techDef.requires.Length > 0)
            {
                foreach (var req in techDef.requires)
                {
                    if (string.IsNullOrEmpty(req)) continue;

                    bool hasReqTech = player.HasTech(req) || GetEffects(slot).HasTech(req);
                    bool hasReqBuilding = player.HasRequiredBuilding(req);

                    if (!hasReqTech && !hasReqBuilding)
                    {
                        string reqName = req;
                        if (GameDatabase.TryGetBuilding(req, out var bDef)) reqName = bDef.name;
                        else if (GameDatabase.TryGetTech(req, out var tDef)) reqName = tDef.name;

                        reason = $"Requires {reqName}.";
                        return false;
                    }
                }
            }

            // Check resource affordability
            if (!GameRules.CanAfford(player, techDef.CostBag))
            {
                reason = "Insufficient resources.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Completes research of a technology, applies all effects to the player,
        /// registers tech in PlayerState, and fires notification events.
        /// </summary>
        public void CompleteResearch(PlayerSlot slot, string techId)
        {
            if (string.IsNullOrEmpty(techId)) return;

            if (!GameDatabase.TryGetTech(techId, out var techDef))
            {
                Debug.LogError($"[TechManager] Cannot complete research: Tech '{techId}' not found in GameDatabase.");
                return;
            }

            var effects = GetEffects(slot);
            var player = PlayerState.Get(slot) ?? PlayerState.Local;

            int oldAge = effects.CurrentAge;

            // Apply each effect
            if (techDef.effects != null)
            {
                foreach (var eff in techDef.effects)
                {
                    effects.ApplyEffect(eff, slot);
                }
            }

            effects.RegisterTech(techId);

            if (player != null)
            {
                player.AddTech(techId);
            }

            // Check if Age advanced
            int newAge = effects.CurrentAge;
            if (newAge > oldAge)
            {
                if (player != null)
                {
                    player.SetAge(newAge);
                }
                OnAgeAdvanced?.Invoke(slot, newAge);
                GameLog.Info("TECH", $"Player {slot} advanced to Age {newAge} via {techDef.name}!");
            }

            OnTechResearched?.Invoke(slot, techId);
            GameLog.Info("TECH", $"Player {slot} successfully researched {techDef.name} ({techId}).");

            // Play celebration feedback (VFX & UI banner)
            TriggerResearchCelebration(slot, techDef, newAge > oldAge);
        }

        private void TriggerResearchCelebration(PlayerSlot slot, TechDef tech, bool isAgeUp)
        {
            if (isAgeUp)
            {
                RTSVfxUtility.SpawnPlacementDust(Vector3.zero, 3.0f);
            }
        }

        public void ResetForTest(PlayerSlot slot)
        {
            Instance = this;
            InitializePlayerEffects();
            if (_playerEffects.TryGetValue(slot, out var effects))
            {
                effects.Reset();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
