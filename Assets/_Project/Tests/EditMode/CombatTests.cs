using System.Collections;
using System.Reflection;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Emberfront.Tests.EditMode
{
    public class CombatTests
    {
        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded)
            {
                GameDatabase.LoadAll();
            }
        }

        [Test]
        public void DamageCalculation_SpearmanVsCavalry_DealsDoubleDamage()
        {
            // Spearman base damage = 8
            // Multiplier vs cavalry = 2.0
            // 8 * 2.0 = 16. Target armor = 1 -> final damage = 15
            float mult = GameDatabase.Multiplier("spearman", ArmorClass.Cavalry);
            Assert.AreEqual(2.0f, mult, 0.01f);

            int finalDamage = GameRules.CalculateDamage(8, mult, 0, 1, 0);
            Assert.AreEqual(15, finalDamage);
        }

        [Test]
        public void DamageCalculation_ArcherVsInfantry_DealsBonusDamage()
        {
            // Archer base damage = 9
            // Multiplier vs infantry = 1.5
            // 9 * 1.5 = 13.5 -> round to 14. Target armor = 1 -> final damage = 13
            float mult = GameDatabase.Multiplier("archer", ArmorClass.Infantry);
            Assert.AreEqual(1.5f, mult, 0.01f);

            int finalDamage = GameRules.CalculateDamage(9, mult, 0, 1, 0);
            Assert.AreEqual(13, finalDamage);
        }

        [Test]
        public void DamageCalculation_SwordsmanVsBuilding_DealsDoubleDamage()
        {
            // Swordsman vs building = 2.0x
            float mult = GameDatabase.Multiplier("swordsman", ArmorClass.Building);
            Assert.AreEqual(2.0f, mult, 0.01f);

            int finalDamage = GameRules.CalculateDamage(12, mult, 0, 2, 0);
            Assert.AreEqual(22, finalDamage); // (12 * 2) - 2 = 22
        }

        [Test]
        public void DamageCalculation_WorkerVsBuilding_ReducedDamage()
        {
            // Worker vs building = 0.5x
            float mult = GameDatabase.Multiplier("worker", ArmorClass.Building);
            Assert.AreEqual(0.5f, mult, 0.01f);

            int finalDamage = GameRules.CalculateDamage(4, mult, 0, 0, 0);
            Assert.AreEqual(2, finalDamage);
        }

        [Test]
        public void DamageCalculation_AlwaysDealsMinimumOneDamage()
        {
            // Extreme armor scenario
            int finalDamage = GameRules.CalculateDamage(5, 1.0f, 0, 999, 0);
            Assert.AreEqual(1, finalDamage);
        }

        [Test]
        public void Unit_SyncWithGameData_LoadsTrueGameDataStats()
        {
            var go = new GameObject("TestArcher");
            try
            {
                var unit = go.AddComponent<Unit>();
                unit.Initialize("archer", "Archer", UnitRole.Ranged, 10, 1, 1f, PlayerSlot.P1);
                unit.SyncWithGameData();

                Assert.AreEqual(45, unit.MaxHp);
                Assert.AreEqual(9, unit.AttackDamage);
                Assert.AreEqual(9.0f, unit.AttackRange, 0.1f);
                Assert.AreEqual(1.4f, unit.AttackCooldown, 0.1f);
                Assert.AreEqual(ArmorClass.Ranged, unit.ArmorClass);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UnitCombat_CommandAttack_EngagesTargetUnit()
        {
            var attackerGo = new GameObject("Attacker");
            var defenderGo = new GameObject("Defender");
            try
            {
                var attacker = attackerGo.AddComponent<Unit>();
                attacker.Initialize("knight", "Knight", UnitRole.Melee, 100, 15, 4.0f, PlayerSlot.P1);
                var combat = attackerGo.GetComponent<UnitCombat>() ?? attackerGo.AddComponent<UnitCombat>();

                var defender = defenderGo.AddComponent<Unit>();
                defender.Initialize("peasant", "Peasant", UnitRole.Worker, 40, 2, 3.0f, PlayerSlot.P2);

                combat.CommandAttack(defender);

                Assert.IsTrue(combat.IsAttacking);
                Assert.AreEqual(defender, combat.TargetUnit);
                Assert.IsNull(combat.TargetBuilding);

                combat.CancelAttack();
                Assert.IsFalse(combat.IsAttacking);
                Assert.IsNull(combat.TargetUnit);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(defenderGo);
            }
        }

        [Test]
        public void UnitCombat_CommandAttack_EngagesTargetBuilding()
        {
            var attackerGo = new GameObject("Attacker");
            var buildingGo = new GameObject("EnemyTownCenter");
            try
            {
                var attacker = attackerGo.AddComponent<Unit>();
                attacker.Initialize("swordsman", "Swordsman", UnitRole.Melee, 90, 12, 3.0f, PlayerSlot.P1);
                var combat = attackerGo.GetComponent<UnitCombat>() ?? attackerGo.AddComponent<UnitCombat>();

                var building = buildingGo.AddComponent<Building>();
                building.Initialize("town_center", "Town Center", 1500, new Vector2Int(5, 5));
                building.SetOwner(PlayerSlot.P2);

                combat.CommandAttack(building);

                Assert.IsTrue(combat.IsAttacking);
                Assert.AreEqual(building, combat.TargetBuilding);
                Assert.IsNull(combat.TargetUnit);

                combat.CancelAttack();
                Assert.IsFalse(combat.IsAttacking);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(buildingGo);
            }
        }

        [Test]
        public void UnitHealthBar_AttachesAndUpdatesOnDamage()
        {
            var go = new GameObject("TestUnitWithHealthBar");
            try
            {
                var unit = go.AddComponent<Unit>();
                unit.Initialize("knight", "Knight", UnitRole.Melee, 100, 10, 4.0f, PlayerSlot.P1);

                var healthBar = go.GetComponent<UnitHealthBar>();
                Assert.IsNotNull(healthBar);

                unit.TakeDamage(40);
                Assert.AreEqual(60, unit.CurrentHp);

                unit.TakeDamage(60);
                Assert.IsTrue(unit.IsDead);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Projectile_SpawnArrow_InitializesCorrectly()
        {
            var attackerGo = new GameObject("Attacker");
            var defenderGo = new GameObject("Defender");
            try
            {
                var attacker = attackerGo.AddComponent<Unit>();
                var defender = defenderGo.AddComponent<Unit>();

                var proj = Projectile.Spawn(
                    ProjectileType.Arrow,
                    attackerGo.transform.position,
                    defender,
                    null,
                    defenderGo.transform.position,
                    15,
                    attacker
                );

                Assert.IsNotNull(proj);
                Object.DestroyImmediate(proj.gameObject);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(defenderGo);
            }
        }

        [Test]
        public void Projectile_SpawnFireball_InitializesCorrectly()
        {
            var attackerGo = new GameObject("Mage");
            var buildingGo = new GameObject("Building");
            try
            {
                var attacker = attackerGo.AddComponent<Unit>();
                var building = buildingGo.AddComponent<Building>();

                var proj = Projectile.Spawn(
                    ProjectileType.Fireball,
                    attackerGo.transform.position,
                    null,
                    building,
                    buildingGo.transform.position,
                    24,
                    attacker
                );

                Assert.IsNotNull(proj);
                Object.DestroyImmediate(proj.gameObject);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(buildingGo);
            }
        }
    }
}
