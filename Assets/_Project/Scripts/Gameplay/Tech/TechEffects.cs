using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Tracks and calculates the active modifiers, stat buffs, and unlocks granted by researched
    /// technologies for a player across all 4 Ages.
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
        [SerializeField] private int workerArmorBonus = 0;
        [SerializeField] private int infantryArmorBonus = 0;
        [SerializeField] private int cavalryArmorBonus = 0;
        [SerializeField] private int rangedArmorBonus = 0;
        [SerializeField] private int infantryHpBonus = 0;
        [SerializeField] private int cavalryHpBonus = 0;
        [SerializeField] private float infantryHpMultiplier = 1.0f;
        [SerializeField] private float infantrySpeedMultiplier = 1.0f;
        [SerializeField] private float cavalrySpeedMultiplier = 1.0f;
        [SerializeField] private int infantryBuildingDamageBonus = 0;
        [SerializeField] private int workerBuildingDamageBonus = 0;
        [SerializeField] private int mountedRangedVsSpearBonus = 0;
        [SerializeField] private int infantryFoodDiscount = 0;

        [Header("Economy & Production Modifiers")]
        [SerializeField] private int workerCarryBonus = 0;
        [SerializeField] private float workerSpeedMultiplier = 1.0f;
        [SerializeField] private float foodGatherMultiplier = 1.0f;
        [SerializeField] private float woodGatherMultiplier = 1.0f;
        [SerializeField] private float goldGatherMultiplier = 1.0f;
        [SerializeField] private float stoneGatherMultiplier = 1.0f;
        [SerializeField] private int farmFoodBonus = 0;
        [SerializeField] private float buildSpeedMultiplier = 1.0f;
        [SerializeField] private float militaryTrainSpeedMultiplier = 1.0f;
        [SerializeField] private int marketFeeDiscountGold = 0;

        [Header("Worker Combat & Survival")]
        [SerializeField] private int workerHpBonus = 0;
        [SerializeField] private int workerDamageBonus = 0;

        [Header("Building & Defense Modifiers")]
        [SerializeField] private int townCenterHpBonus = 0;
        [SerializeField] private float townCenterVisionBonus = 0f;
        [SerializeField] private float globalBuildingVisionBonus = 0f;
        [SerializeField] private float globalBuildingHpMultiplier = 1.0f;
        [SerializeField] private int globalBuildingArmorBonus = 0;
        [SerializeField] private float garrisonHealMultiplier = 1.0f;

        private readonly Dictionary<string, int> _unitDamageBonuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _unitArmorBonuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _unitAttackSpeedMultipliers = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _buildingFlatHpBonuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _buildingArmorBonuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _buildingAttackBonuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _buildingRangeBonuses = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _unlockedUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _researchedTechs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public int CurrentAge => currentAge;
        public int MeleeDamageBonus => meleeDamageBonus;
        public int RangedDamageBonus => rangedDamageBonus;
        public float RangedRangeBonus => rangedRangeBonus;
        public int WorkerArmorBonus => workerArmorBonus;
        public int InfantryArmorBonus => infantryArmorBonus;
        public int CavalryArmorBonus => cavalryArmorBonus;
        public int RangedArmorBonus => rangedArmorBonus;
        public int InfantryHpBonus => infantryHpBonus;
        public int CavalryHpBonus => cavalryHpBonus;
        public float InfantryHpMultiplier => infantryHpMultiplier;
        public float InfantrySpeedMultiplier => infantrySpeedMultiplier;
        public float CavalrySpeedMultiplier => cavalrySpeedMultiplier;
        public int InfantryBuildingDamageBonus => infantryBuildingDamageBonus;
        public int WorkerBuildingDamageBonus => workerBuildingDamageBonus;
        public int MountedRangedVsSpearBonus => mountedRangedVsSpearBonus;
        public int InfantryFoodDiscount => infantryFoodDiscount;
        public int WorkerCarryBonus => workerCarryBonus;
        public float WorkerSpeedMultiplier => workerSpeedMultiplier;
        public float FoodGatherMultiplier => foodGatherMultiplier;
        public float WoodGatherMultiplier => woodGatherMultiplier;
        public float GoldGatherMultiplier => goldGatherMultiplier;
        public float StoneGatherMultiplier => stoneGatherMultiplier;
        public int FarmFoodBonus => farmFoodBonus;
        public float BuildSpeedMultiplier => buildSpeedMultiplier;
        public float MilitaryTrainSpeedMultiplier => militaryTrainSpeedMultiplier;
        public int MarketFeeDiscountGold => marketFeeDiscountGold;
        public int WorkerHpBonus => workerHpBonus;
        public int WorkerDamageBonus => workerDamageBonus;
        public int TownCenterHpBonus => townCenterHpBonus;
        public float TownCenterVisionBonus => townCenterVisionBonus;
        public float GlobalBuildingVisionBonus => globalBuildingVisionBonus;
        public float GlobalBuildingHpMultiplier => globalBuildingHpMultiplier;
        public int GlobalBuildingArmorBonus => globalBuildingArmorBonus;
        public float GarrisonHealMultiplier => garrisonHealMultiplier;
        public IReadOnlyCollection<string> UnlockedUnits => _unlockedUnits;
        public IReadOnlyCollection<string> ResearchedTechs => _researchedTechs;

        public event Action<string> OnEffectApplied;

        public void Reset()
        {
            currentAge = 1;
            meleeDamageBonus = 0;
            rangedDamageBonus = 0;
            rangedRangeBonus = 0f;
            workerArmorBonus = 0;
            infantryArmorBonus = 0;
            cavalryArmorBonus = 0;
            rangedArmorBonus = 0;
            infantryHpBonus = 0;
            cavalryHpBonus = 0;
            infantryHpMultiplier = 1.0f;
            infantrySpeedMultiplier = 1.0f;
            cavalrySpeedMultiplier = 1.0f;
            infantryBuildingDamageBonus = 0;
            workerBuildingDamageBonus = 0;
            mountedRangedVsSpearBonus = 0;
            infantryFoodDiscount = 0;
            workerCarryBonus = 0;
            workerSpeedMultiplier = 1.0f;
            foodGatherMultiplier = 1.0f;
            woodGatherMultiplier = 1.0f;
            goldGatherMultiplier = 1.0f;
            stoneGatherMultiplier = 1.0f;
            farmFoodBonus = 0;
            buildSpeedMultiplier = 1.0f;
            militaryTrainSpeedMultiplier = 1.0f;
            marketFeeDiscountGold = 0;
            workerHpBonus = 0;
            workerDamageBonus = 0;
            townCenterHpBonus = 0;
            townCenterVisionBonus = 0f;
            globalBuildingVisionBonus = 0f;
            globalBuildingHpMultiplier = 1.0f;
            globalBuildingArmorBonus = 0;
            garrisonHealMultiplier = 1.0f;
            _unitDamageBonuses.Clear();
            _unitArmorBonuses.Clear();
            _unitAttackSpeedMultipliers.Clear();
            _buildingFlatHpBonuses.Clear();
            _buildingArmorBonuses.Clear();
            _buildingAttackBonuses.Clear();
            _buildingRangeBonuses.Clear();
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

        public float GetGatherMultiplier(ResourceType type)
        {
            return type switch
            {
                ResourceType.Food => foodGatherMultiplier,
                ResourceType.Wood => woodGatherMultiplier,
                ResourceType.Gold => goldGatherMultiplier,
                ResourceType.Stone => stoneGatherMultiplier,
                _ => 1.0f
            };
        }

        public int GetWorkerHpBonus() => workerHpBonus;

        public int GetUnitHpBonus(string unitId, UnitRole role, ArmorClass armorClass, int baseHp)
        {
            if (role == UnitRole.Worker || string.Equals(unitId, "worker", StringComparison.OrdinalIgnoreCase))
            {
                return workerHpBonus;
            }

            int bonus = 0;
            if (IsCavalryUnit(unitId, role, armorClass))
            {
                bonus += cavalryHpBonus;
            }
            else if (IsInfantryUnit(unitId, role, armorClass))
            {
                bonus += infantryHpBonus;
                if (infantryHpMultiplier > 1.0001f)
                {
                    bonus += Mathf.RoundToInt(baseHp * (infantryHpMultiplier - 1.0f));
                }
            }
            return bonus;
        }

        public int GetArmorBonus(string unitId, UnitRole role, ArmorClass armorClass)
        {
            int bonus = 0;
            if (!string.IsNullOrEmpty(unitId) && _unitArmorBonuses.TryGetValue(unitId, out int unitSpec))
            {
                bonus += unitSpec;
            }

            if (role == UnitRole.Worker || string.Equals(unitId, "worker", StringComparison.OrdinalIgnoreCase))
            {
                bonus += workerArmorBonus;
            }
            else if (IsCavalryUnit(unitId, role, armorClass))
            {
                bonus += cavalryArmorBonus;
            }
            else if (role == UnitRole.Ranged || armorClass == ArmorClass.Ranged)
            {
                bonus += rangedArmorBonus;
            }
            else if (IsInfantryUnit(unitId, role, armorClass))
            {
                bonus += infantryArmorBonus;
            }
            return bonus;
        }

        public int GetDamageBonus(string unitId, UnitRole role)
        {
            int bonus = 0;
            if (!string.IsNullOrEmpty(unitId) && _unitDamageBonuses.TryGetValue(unitId, out int unitSpec))
            {
                bonus += unitSpec;
            }

            if (role == UnitRole.Worker || string.Equals(unitId, "worker", StringComparison.OrdinalIgnoreCase))
            {
                bonus += workerDamageBonus;
            }
            else if (role == UnitRole.Melee || role == UnitRole.Cavalry)
            {
                bonus += meleeDamageBonus;
            }
            else if (role == UnitRole.Ranged)
            {
                bonus += rangedDamageBonus;
            }

            return bonus;
        }

        public int GetVsUnitBonus(string attackerId, string targetId)
        {
            if (mountedRangedVsSpearBonus > 0 &&
                string.Equals(targetId, "spearman", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(attackerId, "horse_archer", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(attackerId, "horse_rifleman", StringComparison.OrdinalIgnoreCase)))
            {
                return mountedRangedVsSpearBonus;
            }
            return 0;
        }

        public int GetBuildingAssaultBonus(string unitId, UnitRole role, ArmorClass armorClass)
        {
            if (role == UnitRole.Worker || string.Equals(unitId, "worker", StringComparison.OrdinalIgnoreCase))
            {
                return workerBuildingDamageBonus;
            }
            if (IsInfantryUnit(unitId, role, armorClass))
            {
                return infantryBuildingDamageBonus;
            }
            return 0;
        }

        public float GetRangeBonus(string unitId, UnitRole role)
        {
            if (role == UnitRole.Ranged)
            {
                return rangedRangeBonus;
            }
            return 0f;
        }

        public float GetAttackSpeedMultiplier(string unitId)
        {
            if (!string.IsNullOrEmpty(unitId) && _unitAttackSpeedMultipliers.TryGetValue(unitId, out float mult))
            {
                return Mathf.Max(0.1f, mult);
            }
            return 1.0f;
        }

        public int GetCarryBonus(string unitId) => workerCarryBonus;

        public float GetSpeedMultiplier(string unitId, UnitRole role = UnitRole.Worker, ArmorClass armorClass = ArmorClass.Worker)
        {
            if (string.IsNullOrEmpty(unitId) || string.Equals(unitId, "worker", StringComparison.OrdinalIgnoreCase))
            {
                return workerSpeedMultiplier;
            }
            if (IsCavalryUnit(unitId, role, armorClass))
            {
                return cavalrySpeedMultiplier;
            }
            if (IsInfantryUnit(unitId, role, armorClass))
            {
                return infantrySpeedMultiplier;
            }
            return 1.0f;
        }

        public ResourceBag GetAdjustedUnitCost(UnitDef def)
        {
            if (def == null) return ResourceBag.Zero;
            var bag = def.CostBag;
            if (infantryFoodDiscount > 0 &&
                (string.Equals(def.id, "spearman", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(def.id, "swordsman", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(def.armor_class, "infantry", StringComparison.OrdinalIgnoreCase)))
            {
                int discountedFood = bag.Food > 0 ? Mathf.Max(15, bag.Food - infantryFoodDiscount) : 0;
                return new ResourceBag(bag.Wood, discountedFood, bag.Gold, bag.Stone);
            }
            return bag;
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

        public int GetBuildingHpBonus(string canonicalBuildingId, int ageScaledBaseHp)
        {
            if (string.IsNullOrEmpty(canonicalBuildingId)) return 0;
            int flat = 0;
            if (string.Equals(canonicalBuildingId, "town_center", StringComparison.OrdinalIgnoreCase))
            {
                flat += townCenterHpBonus;
            }
            if (_buildingFlatHpBonuses.TryGetValue(canonicalBuildingId, out int bFlat))
            {
                flat += bFlat;
            }
            int pctBonus = globalBuildingHpMultiplier > 1.0001f
                ? Mathf.RoundToInt(ageScaledBaseHp * (globalBuildingHpMultiplier - 1.0f))
                : 0;
            return flat + pctBonus;
        }

        public int GetBuildingArmorBonus(string canonicalBuildingId)
        {
            int bonus = globalBuildingArmorBonus;
            if (!string.IsNullOrEmpty(canonicalBuildingId) && _buildingArmorBonuses.TryGetValue(canonicalBuildingId, out int bArm))
            {
                bonus += bArm;
            }
            return bonus;
        }

        public int GetBuildingAttackBonus(string canonicalBuildingId)
        {
            int bonus = rangedDamageBonus; // Blacksmith Fletching/Bodkin/Bracer also strengthens arrow defenses (AoE2 standard)
            if (!string.IsNullOrEmpty(canonicalBuildingId) && _buildingAttackBonuses.TryGetValue(canonicalBuildingId, out int bAtk))
            {
                bonus += bAtk;
            }
            return bonus;
        }

        public float GetBuildingRangeBonus(string canonicalBuildingId)
        {
            float bonus = rangedRangeBonus;
            if (!string.IsNullOrEmpty(canonicalBuildingId) && _buildingRangeBonuses.TryGetValue(canonicalBuildingId, out float bRng))
            {
                bonus += bRng;
            }
            return bonus;
        }

        public static bool IsCavalryUnit(string unitId, UnitRole role, ArmorClass armorClass)
        {
            if (role == UnitRole.Cavalry || armorClass == ArmorClass.Cavalry) return true;
            if (string.IsNullOrEmpty(unitId)) return false;
            return unitId.Equals("cavalry", StringComparison.OrdinalIgnoreCase)
                || unitId.Equals("knight", StringComparison.OrdinalIgnoreCase)
                || unitId.Equals("horse_archer", StringComparison.OrdinalIgnoreCase)
                || unitId.Equals("horse_rifleman", StringComparison.OrdinalIgnoreCase)
                || unitId.Equals("dragoon", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsInfantryUnit(string unitId, UnitRole role, ArmorClass armorClass)
        {
            if (IsCavalryUnit(unitId, role, armorClass)) return false;
            if (role == UnitRole.Worker || role == UnitRole.Animal || role == UnitRole.Beast) return false;
            if (role == UnitRole.Melee || armorClass == ArmorClass.Infantry) return true;
            return !string.IsNullOrEmpty(unitId) &&
                   (unitId.Equals("spearman", StringComparison.OrdinalIgnoreCase) ||
                    unitId.Equals("swordsman", StringComparison.OrdinalIgnoreCase));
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
                    if (effect.melee_only || HasClass(effect.classes, "infantry") || HasClass(effect.classes, "cavalry"))
                    {
                        meleeDamageBonus += dmg;
                    }
                    else if (HasClass(effect.classes, "ranged") || (effect.units != null && Array.IndexOf(effect.units, "archer") >= 0))
                    {
                        rangedDamageBonus += dmg;
                    }
                    else if (effect.units != null && effect.units.Length > 0)
                    {
                        foreach (var u in effect.units)
                        {
                            if (string.IsNullOrEmpty(u)) continue;
                            _unitDamageBonuses[u] = (_unitDamageBonuses.TryGetValue(u, out int cur) ? cur : 0) + dmg;
                        }
                    }
                    else
                    {
                        meleeDamageBonus += dmg;
                    }
                    break;

                case "unit_damage_bonus":
                    if (effect.units != null)
                    {
                        int uDmg = Mathf.RoundToInt(effect.value);
                        foreach (var u in effect.units)
                        {
                            if (string.IsNullOrEmpty(u)) continue;
                            _unitDamageBonuses[u] = (_unitDamageBonuses.TryGetValue(u, out int cur) ? cur : 0) + uDmg;
                        }
                    }
                    break;

                case "armor_bonus":
                    int arm = Mathf.RoundToInt(effect.value);
                    if (HasClass(effect.classes, "worker")) workerArmorBonus += arm;
                    if (HasClass(effect.classes, "infantry")) infantryArmorBonus += arm;
                    if (HasClass(effect.classes, "cavalry")) cavalryArmorBonus += arm;
                    if (HasClass(effect.classes, "ranged")) rangedArmorBonus += arm;
                    if (effect.units != null)
                    {
                        foreach (var u in effect.units)
                        {
                            if (string.IsNullOrEmpty(u)) continue;
                            _unitArmorBonuses[u] = (_unitArmorBonuses.TryGetValue(u, out int cur) ? cur : 0) + arm;
                        }
                    }
                    break;

                case "unit_hp_bonus":
                    int uHp = Mathf.RoundToInt(effect.value);
                    if (HasClass(effect.classes, "cavalry"))
                    {
                        cavalryHpBonus += uHp;
                        ApplyLiveCavalryHpBonus(slot, uHp);
                    }
                    if (HasClass(effect.classes, "infantry"))
                    {
                        infantryHpBonus += uHp;
                        ApplyLiveInfantryFlatHpBonus(slot, uHp);
                    }
                    break;

                case "unit_hp_multiplier":
                    float hpMult = NormalizedMultiplier(effect.value, 1.15f);
                    if (HasClass(effect.classes, "infantry"))
                    {
                        float prevMult = infantryHpMultiplier;
                        infantryHpMultiplier *= hpMult;
                        ApplyLiveInfantryMultiplierBonus(slot, prevMult, infantryHpMultiplier);
                    }
                    break;

                case "vs_spearman_bonus":
                    mountedRangedVsSpearBonus += Mathf.RoundToInt(effect.value);
                    break;

                case "building_damage_bonus":
                    int bAssault = Mathf.RoundToInt(effect.value);
                    if (HasClass(effect.classes, "worker")) workerBuildingDamageBonus += bAssault;
                    if (HasClass(effect.classes, "infantry")) infantryBuildingDamageBonus += bAssault;
                    break;

                case "attack_speed_multiplier":
                    float rofMult = NormalizedMultiplier(effect.value, 1.15f);
                    if (effect.units != null)
                    {
                        foreach (var u in effect.units)
                        {
                            if (string.IsNullOrEmpty(u)) continue;
                            float prev = _unitAttackSpeedMultipliers.TryGetValue(u, out float c) ? c : 1.0f;
                            _unitAttackSpeedMultipliers[u] = prev * rofMult;
                        }
                    }
                    break;

                case "unit_cost_food_discount":
                    infantryFoodDiscount += Mathf.RoundToInt(effect.value);
                    break;

                case "range_bonus":
                    rangedRangeBonus += effect.value;
                    break;

                case "carry_bonus":
                    workerCarryBonus += Mathf.RoundToInt(effect.value);
                    break;

                case "speed_multiplier":
                    float spdMult = NormalizedMultiplier(effect.value, 1.10f);
                    if (HasClass(effect.classes, "infantry"))
                    {
                        infantrySpeedMultiplier *= spdMult;
                    }
                    else if (HasClass(effect.classes, "cavalry"))
                    {
                        cavalrySpeedMultiplier *= spdMult;
                    }
                    else
                    {
                        workerSpeedMultiplier *= spdMult;
                    }
                    break;

                case "gather_multiplier":
                    float gMult = NormalizedMultiplier(effect.value, 1.10f);
                    string res = effect.resource?.ToLowerInvariant() ?? "";
                    if (res == "food") foodGatherMultiplier *= gMult;
                    else if (res == "wood") woodGatherMultiplier *= gMult;
                    else if (res == "gold") goldGatherMultiplier *= gMult;
                    else if (res == "stone") stoneGatherMultiplier *= gMult;
                    else
                    {
                        foodGatherMultiplier *= gMult;
                        woodGatherMultiplier *= gMult;
                        goldGatherMultiplier *= gMult;
                        stoneGatherMultiplier *= gMult;
                    }
                    break;

                case "farm_food_bonus":
                    int fBonus = Mathf.RoundToInt(effect.value);
                    farmFoodBonus += fBonus;
                    ApplyLiveFarmFoodBonus(slot, fBonus);
                    break;

                case "build_speed_multiplier":
                    buildSpeedMultiplier *= NormalizedMultiplier(effect.value, 1.20f);
                    break;

                case "train_speed_multiplier":
                    militaryTrainSpeedMultiplier *= NormalizedMultiplier(effect.value, 1.20f);
                    break;

                case "market_fee_discount":
                    marketFeeDiscountGold += Mathf.RoundToInt(effect.value);
                    break;

                case "garrison_heal_multiplier":
                    garrisonHealMultiplier *= NormalizedMultiplier(effect.value, 4.0f);
                    break;

                case "worker_hp_bonus":
                    int wHp = Mathf.RoundToInt(effect.value);
                    workerHpBonus += wHp;
                    ApplyWorkerHpBonus(slot, wHp);
                    break;

                case "worker_damage_bonus":
                    workerDamageBonus += Mathf.RoundToInt(effect.value);
                    break;

                case "building_hp_bonus":
                    int hpB = Mathf.RoundToInt(effect.value);
                    if (string.Equals(effect.building, "town_center", StringComparison.OrdinalIgnoreCase))
                    {
                        townCenterHpBonus += hpB;
                    }
                    else if (string.Equals(effect.building, "wall", StringComparison.OrdinalIgnoreCase))
                    {
                        AddBuildingInt(_buildingFlatHpBonuses, "wall", hpB);
                        AddBuildingInt(_buildingFlatHpBonuses, "wall_door", Mathf.RoundToInt(hpB * 1.25f));
                    }
                    else if (!string.IsNullOrEmpty(effect.building))
                    {
                        AddBuildingInt(_buildingFlatHpBonuses, BuildingDef.NormalizeId(effect.building), hpB);
                    }
                    RefreshPlayerBuildings(slot);
                    break;

                case "building_hp_multiplier":
                    globalBuildingHpMultiplier *= NormalizedMultiplier(effect.value, 1.10f);
                    RefreshPlayerBuildings(slot);
                    break;

                case "building_armor_bonus":
                    int bArm = Mathf.RoundToInt(effect.value);
                    if (string.IsNullOrEmpty(effect.building) || string.Equals(effect.building, "all", StringComparison.OrdinalIgnoreCase))
                    {
                        globalBuildingArmorBonus += bArm;
                    }
                    else if (string.Equals(effect.building, "wall", StringComparison.OrdinalIgnoreCase))
                    {
                        AddBuildingInt(_buildingArmorBonuses, "wall", bArm);
                        AddBuildingInt(_buildingArmorBonuses, "wall_door", bArm);
                    }
                    else
                    {
                        AddBuildingInt(_buildingArmorBonuses, BuildingDef.NormalizeId(effect.building), bArm);
                    }
                    RefreshPlayerBuildings(slot);
                    break;

                case "building_attack_bonus":
                    if (!string.IsNullOrEmpty(effect.building))
                    {
                        AddBuildingInt(_buildingAttackBonuses, BuildingDef.NormalizeId(effect.building), Mathf.RoundToInt(effect.value));
                    }
                    break;

                case "building_range_bonus":
                    if (!string.IsNullOrEmpty(effect.building))
                    {
                        string key = BuildingDef.NormalizeId(effect.building);
                        _buildingRangeBonuses[key] = (_buildingRangeBonuses.TryGetValue(key, out float r) ? r : 0f) + effect.value;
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

        private static bool HasClass(string[] classes, string target)
        {
            if (classes == null) return false;
            for (int i = 0; i < classes.Length; i++)
            {
                if (string.Equals(classes[i], target, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static float NormalizedMultiplier(float raw, float fallback)
        {
            if (raw <= 0f) return fallback;
            return raw < 1.0f ? 1.0f + raw : raw;
        }

        private static void AddBuildingInt(Dictionary<string, int> dict, string key, int delta)
        {
            dict[key] = (dict.TryGetValue(key, out int cur) ? cur : 0) + delta;
        }

        private static void RefreshPlayerBuildings(PlayerSlot slot)
        {
            var buildings = UnityEngine.Object.FindObjectsByType<Building>(FindObjectsSortMode.None);
            for (int i = 0; i < buildings.Length; i++)
            {
                var b = buildings[i];
                if (b != null && b.Owner == slot && !b.IsDead)
                {
                    b.ApplyAgeAndTechStats();
                }
            }
        }

        private static void ApplyWorkerHpBonus(PlayerSlot slot, int hpBonus)
        {
            var units = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                var u = units[i];
                if (u != null && u.Owner == slot && u.Role == UnitRole.Worker && !u.IsDead)
                {
                    u.ApplyMaxHpBonus(hpBonus);
                }
            }
        }

        private static void ApplyLiveCavalryHpBonus(PlayerSlot slot, int hpBonus)
        {
            var units = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                var u = units[i];
                if (u != null && u.Owner == slot && !u.IsDead && IsCavalryUnit(u.UnitId, u.Role, u.ArmorClass))
                {
                    u.ApplyMaxHpBonus(hpBonus);
                }
            }
        }

        private static void ApplyLiveInfantryFlatHpBonus(PlayerSlot slot, int hpBonus)
        {
            var units = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                var u = units[i];
                if (u != null && u.Owner == slot && !u.IsDead && IsInfantryUnit(u.UnitId, u.Role, u.ArmorClass))
                {
                    u.ApplyMaxHpBonus(hpBonus);
                }
            }
        }

        private static void ApplyLiveInfantryMultiplierBonus(PlayerSlot slot, float prevMult, float newMult)
        {
            int slotAge = PlayerState.Get(slot)?.Age ?? 1;
            var units = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                var u = units[i];
                if (u != null && u.Owner == slot && !u.IsDead && IsInfantryUnit(u.UnitId, u.Role, u.ArmorClass))
                {
                    int baseHp = Emberfront.Data.GameDatabase.TryGetUnit(u.UnitId, out var def) ? def.GetHpForAge(slotAge) : u.MaxHp;
                    int oldBonus = prevMult > 1.0001f ? Mathf.RoundToInt(baseHp * (prevMult - 1f)) : 0;
                    int newBonus = Mathf.RoundToInt(baseHp * (newMult - 1f));
                    int diff = newBonus - oldBonus;
                    if (diff > 0) u.ApplyMaxHpBonus(diff);
                }
            }
        }

        private static void ApplyLiveFarmFoodBonus(PlayerSlot slot, int foodBonus)
        {
            var nodes = ResourceNode.AllNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n != null && n.IsFarmField && !n.IsDepleted && n.Farm != null && n.Farm.Owner == slot)
                {
                    n.AddBonusAmount(foodBonus);
                }
            }
        }
    }
}
