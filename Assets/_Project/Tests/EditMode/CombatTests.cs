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

                var archerDef = Emberfront.Data.GameDatabase.Unit("archer");
                Assert.AreEqual(archerDef.hp, unit.MaxHp);
                Assert.AreEqual(archerDef.damage, unit.AttackDamage);
                Assert.AreEqual(archerDef.range, unit.AttackRange, 0.1f);
                Assert.AreEqual(archerDef.attack_interval, unit.AttackCooldown, 0.1f);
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
                Assert.IsFalse(combat.IsAttackLocked);
                Assert.IsNull(combat.TargetUnit);
            }
            finally
            {
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(defenderGo);
            }
        }

        [Test]
        public void UnitCombat_AttackLock_PreventsSlidingDuringSwing_AndClearsOnCancel()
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

                // Initially not locked
                Assert.IsFalse(combat.IsAttackLocked);

                // Command attack engages target
                combat.CommandAttack(defender);
                Assert.IsTrue(combat.IsAttacking);

                // Cancelling attack clears both attacking state and attack lock
                combat.CancelAttack();
                Assert.IsFalse(combat.IsAttacking);
                Assert.IsFalse(combat.IsAttackLocked);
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
        public void UnitHealthBar_FullHpUnselected_IsHidden()
        {
            var go = new GameObject("FullHpUnselectedUnit");
            try
            {
                var sel = go.AddComponent<Selectable>();
                var unit = go.AddComponent<Unit>();
                unit.Initialize("knight", "Knight", UnitRole.Melee, 100, 10, 4.0f, PlayerSlot.P1);

                var healthBar = go.GetComponent<UnitHealthBar>();
                Assert.IsNotNull(healthBar);
                healthBar.UpdateVisibility();

                Assert.IsFalse(sel.IsSelected);
                Assert.AreEqual(100, unit.CurrentHp);
                Assert.IsFalse(healthBar.IsVisible, "Full HP unselected unit should have health bar hidden.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UnitHealthBar_DamagedUnselected_IsVisible()
        {
            var go = new GameObject("DamagedUnselectedUnit");
            try
            {
                var sel = go.AddComponent<Selectable>();
                var unit = go.AddComponent<Unit>();
                unit.Initialize("knight", "Knight", UnitRole.Melee, 100, 10, 4.0f, PlayerSlot.P1);

                var healthBar = go.GetComponent<UnitHealthBar>();
                Assert.IsNotNull(healthBar);

                unit.TakeDamage(25);
                Assert.AreEqual(75, unit.CurrentHp);
                Assert.IsFalse(sel.IsSelected);
                Assert.IsTrue(healthBar.IsVisible, "Damaged unit must display health bar even when unselected.");

                unit.Heal(25);
                Assert.AreEqual(100, unit.CurrentHp);
                Assert.IsFalse(healthBar.IsVisible, "Healed to full unselected unit should hide health bar.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UnitHealthBar_FullHpSelected_IsVisible()
        {
            var go = new GameObject("FullHpSelectedUnit");
            try
            {
                var sel = go.AddComponent<Selectable>();
                var unit = go.AddComponent<Unit>();
                unit.Initialize("knight", "Knight", UnitRole.Melee, 100, 10, 4.0f, PlayerSlot.P1);

                var healthBar = go.GetComponent<UnitHealthBar>();
                Assert.IsNotNull(healthBar);

                Assert.IsFalse(healthBar.IsVisible);

                sel.Select();
                Assert.IsTrue(sel.IsSelected);
                Assert.IsTrue(healthBar.IsVisible, "Selected unit must display health bar even if full HP.");

                sel.Deselect();
                Assert.IsFalse(sel.IsSelected);
                Assert.IsFalse(healthBar.IsVisible, "Deselected full HP unit must hide health bar.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UnitHealthBar_BuildingVisibilityRules()
        {
            var go = new GameObject("BuildingWithHealthBar");
            try
            {
                var sel = go.AddComponent<Selectable>();
                var building = go.AddComponent<Building>();
                building.Initialize("barracks", "Barracks", 1000, new Vector2Int(3, 3));
                building.SetConstructionProgress(1f);

                var healthBar = go.GetComponent<UnitHealthBar>();
                Assert.IsNotNull(healthBar);

                // Full HP unselected -> hidden
                Assert.IsFalse(healthBar.IsVisible, "Full HP unselected building should hide health bar.");

                // Damaged unselected -> visible
                building.TakeDamage(200);
                Assert.IsTrue(healthBar.IsVisible, "Damaged building must show health bar.");

                // Repair to full -> hidden
                building.Repair(200);
                Assert.IsFalse(healthBar.IsVisible, "Repaired to full unselected building must hide health bar.");

                // Selected full HP -> visible
                sel.Select();
                Assert.IsTrue(healthBar.IsVisible, "Selected building must show health bar.");

                // Deselected full HP -> hidden
                sel.Deselect();
                Assert.IsFalse(healthBar.IsVisible, "Deselected full HP building must hide health bar.");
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

        [Test]
        public void Worker_AutoAcquiresHostileEnemy_WhenInAggroRadius()
        {
            var workerGo = new GameObject("Worker", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Unit), typeof(UnitCombat));
            var enemyGo = new GameObject("EnemySoldier", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Unit));
            try
            {
                var worker = workerGo.GetComponent<Unit>();
                worker.SetOwner(PlayerSlot.P2);
                var roleField = typeof(Unit).GetField("role", BindingFlags.NonPublic | BindingFlags.Instance);
                if (roleField != null) roleField.SetValue(worker, UnitRole.Worker);

                var combat = workerGo.GetComponent<UnitCombat>();
                combat.ConfigureAggroRange();

                var aggroField = typeof(UnitCombat).GetField("aggroRange", BindingFlags.NonPublic | BindingFlags.Instance);
                float aggro = (float)aggroField.GetValue(combat);
                Assert.Greater(aggro, 0.1f, "Worker should have positive aggro range for self-defense.");

                var enemy = enemyGo.GetComponent<Unit>();
                enemy.SetOwner(PlayerSlot.P1);

                Unit.RegisterActive(worker);
                Unit.RegisterActive(enemy);

                workerGo.transform.position = Vector3.zero;
                enemyGo.transform.position = new Vector3(3f, 0f, 0f); // 3m away, well within aggro

                var scanMethod = typeof(UnitCombat).GetMethod("ScanAndEngageNextEnemy", BindingFlags.NonPublic | BindingFlags.Instance);
                scanMethod.Invoke(combat, null);

                Assert.IsTrue(combat.IsAttacking, "Worker should auto-attack enemy within aggro radius.");
                Assert.AreEqual(enemy, combat.TargetUnit);
            }
            finally
            {
                var w = workerGo.GetComponent<Unit>();
                if (w != null) Unit.UnregisterActive(w);
                var e = enemyGo.GetComponent<Unit>();
                if (e != null) Unit.UnregisterActive(e);

                Object.DestroyImmediate(workerGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void Unit_WhenDamagedByEnemy_RetaliatesAgainstAttacker()
        {
            var defenderGo = new GameObject("Defender", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Unit), typeof(UnitCombat));
            var attackerGo = new GameObject("Attacker", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Unit));
            try
            {
                var defender = defenderGo.GetComponent<Unit>();
                defender.SetOwner(PlayerSlot.P1);
                var combat = defenderGo.GetComponent<UnitCombat>();

                var attacker = attackerGo.GetComponent<Unit>();
                attacker.SetOwner(PlayerSlot.P2);

                Unit.RegisterActive(defender);
                Unit.RegisterActive(attacker);

                defender.TakeDamage(10, attacker);

                Assert.IsTrue(combat.IsAttacking, "Defender should retaliate when attacked.");
                Assert.AreEqual(attacker, combat.TargetUnit);
            }
            finally
            {
                var d = defenderGo.GetComponent<Unit>();
                if (d != null) Unit.UnregisterActive(d);
                var a = attackerGo.GetComponent<Unit>();
                if (a != null) Unit.UnregisterActive(a);

                Object.DestroyImmediate(defenderGo);
                Object.DestroyImmediate(attackerGo);
            }
        }

        [Test]
        public void UnitCombat_MeleeEffectiveRange_GivesShortVisibleGap_LongerForSpearAndCavalry()
        {
            var go = new GameObject("KnightTest");
            try
            {
                var col = go.AddComponent<CapsuleCollider>();
                col.radius = 0.5f;

                var u = go.AddComponent<Unit>();
                u.Initialize("knight", "Knight", UnitRole.Melee, 120, 15, 3.5f, PlayerSlot.P1, range: 1.8f);

                var combat = go.GetComponent<UnitCombat>() ?? go.AddComponent<UnitCombat>();
                float effRange = combat.GetEffectiveAttackRange();

                // reach = body radius (0.5) + gap; cavalry-length weapon (1.8) gap stays under 0.8 m
                float gap = effRange - 0.5f;
                Assert.GreaterOrEqual(gap, 0.5f, "still a real gap so crowded units can reach");
                Assert.LessOrEqual(gap, 0.8f, "no hitting from across the field");

                float sword = UnitCombat.MeleeReach(1.2f, 0.4f) - 0.4f;
                float spear = UnitCombat.MeleeReach(1.6f, 0.4f) - 0.4f;
                Assert.That(sword, Is.InRange(0.3f, 0.8f));
                Assert.That(spear, Is.InRange(0.3f, 0.8f));
                Assert.Greater(spear, sword, "spear reaches slightly further");
                Assert.LessOrEqual(spear + UnitCombat.BuildingReachMargin, 1.0f, "vs buildings the gap stays about 1 m or less");
                Assert.GreaterOrEqual(UnitCombat.BuildingReachMargin, 0.2f, "keeps a carve-aware margin so buildings stay attackable");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GarrisonCommand_And_UngarrisonCommand_RoundTripCodec()
        {
            var gCmd = new GarrisonCommand
            {
                Issuer = PlayerSlot.P1,
                Building = new Emberfront.Core.EntityId(42),
                Units = new[] { new Emberfront.Core.EntityId(101), new Emberfront.Core.EntityId(102) }
            };

            byte[] gBytes = CommandCodec.Encode(gCmd);
            var decodedG = CommandCodec.Decode(gBytes) as GarrisonCommand;
            Assert.IsNotNull(decodedG);
            Assert.AreEqual(PlayerSlot.P1, decodedG.Issuer);
            Assert.AreEqual(42, decodedG.Building.Value);
            Assert.AreEqual(2, decodedG.Units.Length);
            Assert.AreEqual(101, decodedG.Units[0].Value);
            Assert.AreEqual(102, decodedG.Units[1].Value);

            var uCmd = new UngarrisonCommand
            {
                Issuer = PlayerSlot.P1,
                Building = new Emberfront.Core.EntityId(42),
                BackToWork = true,
                Unit = new Emberfront.Core.EntityId(99)
            };

            byte[] uBytes = CommandCodec.Encode(uCmd);
            var decodedU = CommandCodec.Decode(uBytes) as UngarrisonCommand;
            Assert.IsNotNull(decodedU);
            Assert.AreEqual(42, decodedU.Building.Value);
            Assert.IsTrue(decodedU.BackToWork);
            Assert.AreEqual(99, decodedU.Unit.Value);
        }

        [Test]
        public void BuildingGarrison_Capacities_MatchExpectedValues()
        {
            Assert.AreEqual(15, BuildingGarrison.GetCapacityFor("town_center"));
            Assert.AreEqual(5, BuildingGarrison.GetCapacityFor("watch_tower"));
            Assert.AreEqual(20, BuildingGarrison.GetCapacityFor("castle"));
            Assert.AreEqual(0, BuildingGarrison.GetCapacityFor("barracks"));
        }

        [Test]
        public void Unit_WhenGarrisoned_CannotTakeDamage_AndBecomesInvulnerable()
        {
            var bGo = new GameObject("TownCenter");
            var uGo = new GameObject("Worker");
            try
            {
                var bld = bGo.AddComponent<Building>();
                bld.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
                bld.SetOwner(PlayerSlot.P1);
                var garrison = bGo.GetComponent<BuildingGarrison>() ?? bGo.AddComponent<BuildingGarrison>();
                garrison.SetCapacity(15);

                var unit = uGo.AddComponent<Unit>();
                unit.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 4.0f, PlayerSlot.P1);

                Assert.IsFalse(unit.IsGarrisoned);
                bool success = garrison.GarrisonUnit(unit);
                Assert.IsTrue(success);
                Assert.IsTrue(unit.IsGarrisoned);
                Assert.AreEqual(1, garrison.Count);

                // Damage while garrisoned should be completely ignored
                unit.TakeDamage(20);
                Assert.AreEqual(40, unit.CurrentHp, "Garrisoned unit must take zero damage");

                // Ungarrison
                var ejected = garrison.Ungarrison(false);
                Assert.AreEqual(1, ejected.Count);
                Assert.IsFalse(unit.IsGarrisoned);
                Assert.AreEqual(0, garrison.Count);

                // Can now take damage
                unit.TakeDamage(15);
                Assert.AreEqual(25, unit.CurrentHp);
            }
            finally
            {
                Object.DestroyImmediate(bGo);
                Object.DestroyImmediate(uGo);
            }
        }

        [Test]
        public void Ungarrison_BackToWork_RemembersPreviousResourceNode()
        {
            var bGo = new GameObject("TownCenter");
            var nGo = new GameObject("Tree");
            var uGo = new GameObject("Worker");
            try
            {
                var bld = bGo.AddComponent<Building>();
                bld.Initialize("town_center", "Town Center", 2400, new Vector2Int(4, 4));
                bld.SetOwner(PlayerSlot.P1);
                var garrison = bGo.GetComponent<BuildingGarrison>() ?? bGo.AddComponent<BuildingGarrison>();
                garrison.SetCapacity(15);

                var node = nGo.AddComponent<ResourceNode>();
                node.Initialize("tree", ResourceType.Wood, 100, 1.0f);

                var unit = uGo.AddComponent<Unit>();
                unit.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 4.0f, PlayerSlot.P1);
                var gatherer = uGo.GetComponent<Gatherer>() ?? uGo.AddComponent<Gatherer>();
                gatherer.CommandGather(node);

                Assert.AreEqual(node, gatherer.TargetNode);

                // Garrison worker
                garrison.GarrisonUnit(unit);
                Assert.IsTrue(unit.IsGarrisoned);

                // Ungarrison with BackToWork = true
                garrison.Ungarrison(backToWork: true);
                Assert.IsFalse(unit.IsGarrisoned);
                Assert.AreEqual(node, gatherer.TargetNode, "Worker should resume gathering previous resource node");
            }
            finally
            {
                Object.DestroyImmediate(bGo);
                Object.DestroyImmediate(nGo);
                Object.DestroyImmediate(uGo);
            }
        }

        [Test]
        public void BuildingDefense_FiresExtraArrows_WhenUnitsAreGarrisoned()
        {
            var bGo = new GameObject("WatchTower");
            var enemyGo = new GameObject("Enemy");
            var fGo1 = new GameObject("Friendly1");
            var fGo2 = new GameObject("Friendly2");
            try
            {
                bGo.AddComponent<BoxCollider>();
                var bld = bGo.AddComponent<Building>();
                bld.Initialize("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
                bld.SetOwner(PlayerSlot.P1);
                var garrison = bGo.GetComponent<BuildingGarrison>() ?? bGo.AddComponent<BuildingGarrison>();
                garrison.SetCapacity(5);

                var defense = bGo.GetComponent<BuildingDefense>() ?? bGo.AddComponent<BuildingDefense>();

                // Spawn enemy target
                var enemyUnit = enemyGo.AddComponent<Unit>();
                enemyUnit.Initialize("spearman", "Spearman", UnitRole.Melee, 60, 5, 3.5f, PlayerSlot.P2);
                enemyGo.transform.position = bGo.transform.position + Vector3.forward * 4f;

                // Fire once without garrison
                defense.Tick(10f); // advance past cooldown
                int baseShots = defense.ShotCount;
                Assert.AreEqual(1, baseShots, "Base tower fires 1 arrow");

                // Garrison 2 friendly units
                var fUnit1 = fGo1.AddComponent<Unit>();
                fUnit1.Initialize("archer", "Archer", UnitRole.Ranged, 45, 4, 3.5f, PlayerSlot.P1);
                garrison.GarrisonUnit(fUnit1);

                var fUnit2 = fGo2.AddComponent<Unit>();
                fUnit2.Initialize("archer", "Archer", UnitRole.Ranged, 45, 4, 3.5f, PlayerSlot.P1);
                garrison.GarrisonUnit(fUnit2);

                Assert.AreEqual(2, garrison.Count);

                // Fire second volley with 2 garrisoned units
                defense.Tick(10f);
                int totalShots = defense.ShotCount;
                // Should have fired 1 base arrow + 2 extra garrison arrows = 3 new arrows
                Assert.AreEqual(baseShots + 3, totalShots, "Tower with 2 garrisoned units should fire 1 + 2 = 3 arrows");
            }
            finally
            {
                Object.DestroyImmediate(bGo);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(fGo1);
                Object.DestroyImmediate(fGo2);
            }
        }
    }
}
