using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Tracks and calculates the active modifiers, stat buffs, and unlocks granted by researched
    /// technologies for a player.
    /// Pure Gameplay layer - does NOT depend on Fusion.
    /// </summary>
    [Serializable]
    public class TechEffects
    {
        [Header("Age")]
        [SerializeField] private int currentAge = 1;

        [Header("Combat Modifiers")]
        [SerializeField] private int meleeDamageBonus = 0;
        [SerializeField] private int rangedDamageBonus = 0;
        [SerializeField] private float rangedRangeBonus = 0f;

        [Header("Economy Modifiers")]
        [SerializeField] private int workerCarryBonus = 0;
        [SerializeField] private float workerSpeedMultiplier = 1.0f;

        [Header("Building Modifiers")]
        [SerializeField] private int townCenterHpBonus = 0;
        [SerializeField] private float townCenterVisionBonus = 0f;
        [SerializeField] private float globalBuildingVisionBonus = 0f;

        private readonly HashSet<string> _unlockedUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _researchedTechs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public int CurrentAge => currentAge;
        public int MeleeDamageBonus => meleeDamageBonus;
        public int RangedDamageBonus => rangedDamageBonus;
        public float RangedRangeBonus => rangedRangeBonus;
        public int WorkerCarryBonus => workerCarryBonus;
        public float WorkerSpeedMultiplier => workerSpeedMultiplier;
        public int TownCenterHpBonus => townCenterHpBonus;
        public float TownCenterVisionBonus => townCenterVisionBonus;
        public float GlobalBuildingVisionBonus => globalBuildingVisionBonus;
        public IReadOnlyCollection<string> UnlockedUnits => _unlockedUnits;
        public IReadOnlyCollection<string> ResearchedTechs => _researchedTechs;

        public event Action<string> OnEffectApplied;

        public void Reset()
        {
            currentAge = 1;
            meleeDamageBonus = 0;
            rangedDamageBonus = 0;
            rangedRangeBonus = 0f;
            workerCarryBonus = 0;
            workerSpeedMultiplier = 1.0f;
            townCenterHpBonus = 0;
            townCenterVisionBonus = 0f;
            globalBuildingVisionBonus = 0f;
            _unlockedUnits.Clear();
            _researchedTechs.Clear();
        }

        public bool HasTech(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return false;
            return _researchedTechs.Contains(techId);
        }

        public bool IsUnitUnlocked(string unitId, int requiredAge)
        {
            if (currentAge < requiredAge) return false;
            if (_unlockedUnits.Contains(unitId)) return true;
            return requiredAge <= currentAge;
        }

        public int GetDamageBonus(string unitId, UnitRole role)
        {
            int bonus = 0;

            if (role == UnitRole.Melee || role == UnitRole.Cavalry)
            {
                bonus += meleeDamageBonus;
            }
            else if (role == UnitRole.Ranged)
            {
                bonus += rangedDamageBonus;
            }

            return bonus;
        }

        public float GetRangeBonus(string unitId, UnitRole role)
        {
            if (role == UnitRole.Ranged)
            {
                return rangedRangeBonus;
            }
            return 0f;
        }

        public int GetCarryBonus(string unitId)
        {
            return workerCarryBonus;
        }

        public float GetSpeedMultiplier(string unitId)
        {
            return workerSpeedMultiplier;
        }

        public float GetBuildingVisionBonus(string canonicalBuildingId)
        {
            float bonus = globalBuildingVisionBonus;
            if (string.Equals(canonicalBuildingId, "town_center", StringComparison.OrdinalIgnoreCase))
            {
                bonus += townCenterVisionBonus;
            }
            return bonus;
        }

        /// <summary>
        /// Applies an individual effect from TechDef.effects to the player's modifiers.
        /// </summary>
        public void ApplyEffect(TechEffectDef effect, PlayerSlot slot)
        {
            if (effect == null || string.IsNullOrEmpty(effect.type)) return;

            string type = effect.type.ToLowerInvariant();

            switch (type)
            {
                case "set_age":
                    currentAge = Mathf.Max(currentAge, Mathf.RoundToInt(effect.value));
                    var pState = PlayerState.Get(slot);
                    if (pState != null)
                    {
                        pState.SetAge(currentAge);
                    }
                    break;

                case "unlock_units":
                    if (effect.units != null)
                    {
                        foreach (var u in effect.units)
                        {
                            if (!string.IsNullOrEmpty(u))
                            {
                                _unlockedUnits.Add(u);
                            }
                        }
                    }
                    break;

                case "damage_bonus":
                    int dmg = Mathf.RoundToInt(effect.value);
                    if (effect.melee_only || (effect.classes != null && (Array.IndexOf(effect.classes, "infantry") >= 0 || Array.IndexOf(effect.classes, "cavalry") >= 0)))
                    {
                        meleeDamageBonus += dmg;
                    }
                    else if (effect.units != null && Array.IndexOf(effect.units, "archer") >= 0)
                    {
                        rangedDamageBonus += dmg;
                    }
                    else
                    {
                        meleeDamageBonus += dmg;
                    }
                    break;

                case "range_bonus":
                    rangedRangeBonus += effect.value;
                    break;

                case "carry_bonus":
                    workerCarryBonus += Mathf.RoundToInt(effect.value);
                    break;

                case "speed_multiplier":
                    workerSpeedMultiplier *= (effect.value > 0f ? effect.value : 1.1f);
                    break;

                case "building_hp_bonus":
                    if (effect.building == "town_center")
                    {
                        int hpB = Mathf.RoundToInt(effect.value);
                        townCenterHpBonus += hpB;
                        ApplyTownCenterHpBonus(slot, hpB);
                    }
                    break;

                case "vision_bonus":
                    if (string.Equals(effect.building, "town_center", StringComparison.OrdinalIgnoreCase))
                    {
                        townCenterVisionBonus += effect.value;
                    }
                    else if (string.IsNullOrEmpty(effect.building) || string.Equals(effect.building, "all", StringComparison.OrdinalIgnoreCase) || string.Equals(effect.building, "building", StringComparison.OrdinalIgnoreCase))
                    {
                        globalBuildingVisionBonus += effect.value;
                    }
                    break;

                default:
                    Debug.LogWarning($"[TechEffects] Unknown effect type: {effect.type}");
                    break;
            }

            OnEffectApplied?.Invoke(type);
        }

        public void RegisterTech(string techId)
        {
            if (!string.IsNullOrEmpty(techId))
            {
                _researchedTechs.Add(techId);
            }
        }

        private void ApplyTownCenterHpBonus(PlayerSlot slot, int hpBonus)
        {
            var buildings = UnityEngine.Object.FindObjectsByType<Building>();
            for (int i = 0; i < buildings.Length; i++)
            {
                var b = buildings[i];
                if (b != null && b.Owner == slot && b.CanonicalBuildingId == "town_center")
                {
                    b.Repair(hpBonus);
                }
            }
        }
    }
}
