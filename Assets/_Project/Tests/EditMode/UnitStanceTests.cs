using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class UnitStanceTests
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
        public void UnitStance_DefaultConfiguration_FollowsRoleDefaults()
        {
            var militaryGo = new GameObject("MilitaryUnit");
            var workerGo = new GameObject("WorkerUnit");
            var animalGo = new GameObject("AnimalUnit");

            try
            {
                var milUnit = militaryGo.AddComponent<Unit>();
                milUnit.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P1);
                var milCombat = militaryGo.AddComponent<UnitCombat>();
                milCombat.ConfigureAggroRange();

                var workerUnit = workerGo.AddComponent<Unit>();
                workerUnit.Initialize("worker", "Worker", UnitRole.Worker, 50, 5, 3.0f, PlayerSlot.P1);
                var workerCombat = workerGo.AddComponent<UnitCombat>();
                workerCombat.ConfigureAggroRange();

                var animalUnit = animalGo.AddComponent<Unit>();
                animalUnit.Initialize("deer", "Deer", UnitRole.Animal, 30, 0, 4.0f, PlayerSlot.None);
                var animalCombat = animalGo.AddComponent<UnitCombat>();
                animalCombat.ConfigureAggroRange();

                Assert.AreEqual(UnitStance.Aggressive, milCombat.Stance, "Military units must default to Aggressive stance.");
                Assert.AreEqual(UnitStance.Defensive, workerCombat.Stance, "Workers must default to Defensive stance.");
                Assert.AreEqual(UnitStance.Passive, animalCombat.Stance, "Peaceful animals must default to Passive stance.");
            }
            finally
            {
                Object.DestroyImmediate(militaryGo);
                Object.DestroyImmediate(workerGo);
                Object.DestroyImmediate(animalGo);
            }
        }

        [Test]
        public void UnitStance_Passive_CancelsActiveAttack()
        {
            var unitGo = new GameObject("MyUnit");
            var enemyGo = new GameObject("EnemyUnit");

            try
            {
                var unit = unitGo.AddComponent<Unit>();
                unit.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P1);
                var combat = unitGo.AddComponent<UnitCombat>();

                var enemy = enemyGo.AddComponent<Unit>();
                enemy.Initialize("enemy_swordsman", "Enemy Swordsman", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P2);

                combat.CommandAttack(enemy, false);
                Assert.IsTrue(combat.IsAttacking);
                Assert.AreEqual(enemy, combat.TargetUnit);

                // Set stance to Passive -> must immediately cancel attack
                combat.SetStance(UnitStance.Passive);
                Assert.IsFalse(combat.IsAttacking, "Setting stance to Passive must immediately cancel attack.");
                Assert.IsNull(combat.TargetUnit);
            }
            finally
            {
                Object.DestroyImmediate(unitGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void UnitStance_StandGround_OutOfRange_CancelsAttack()
        {
            var unitGo = new GameObject("MyUnit");
            var enemyGo = new GameObject("EnemyUnit");

            try
            {
                unitGo.transform.position = Vector3.zero;
                enemyGo.transform.position = new Vector3(10f, 0f, 0f); // 10m away (out of melee range)

                var unit = unitGo.AddComponent<Unit>();
                unit.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P1, range: 1.5f);
                var combat = unitGo.AddComponent<UnitCombat>();

                var enemy = enemyGo.AddComponent<Unit>();
                enemy.Initialize("enemy", "Enemy", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P2);

                // In StandGround stance, out of range target should not be engaged
                combat.SetStance(UnitStance.StandGround);
                combat.CommandAttack(enemy, false);

                Assert.IsFalse(combat.IsAttacking, "StandGround unit must not engage enemy outside attack range.");
            }
            finally
            {
                Object.DestroyImmediate(unitGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        [Test]
        public void UnitStance_Defensive_GuardOriginUpdatedByMove()
        {
            var unitGo = new GameObject("DefensiveUnit");

            try
            {
                unitGo.transform.position = Vector3.zero;
                var unit = unitGo.AddComponent<Unit>();
                unit.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P1);
                var combat = unitGo.AddComponent<UnitCombat>();

                combat.SetStance(UnitStance.Defensive);
                Assert.AreEqual(Vector3.zero, combat.GuardOriginPos);

                // Set guard origin to new location
                Vector3 newPost = new Vector3(25f, 0f, 15f);
                combat.SetGuardOrigin(newPost);
                Assert.AreEqual(newPost, combat.GuardOriginPos, "Guard origin position must update to commanded move position.");
            }
            finally
            {
                Object.DestroyImmediate(unitGo);
            }
        }

        [Test]
        public void UnitStance_SelectionManager_AppliesStanceToAllSelectedUnits()
        {
            var selMgrGo = new GameObject("SelectionManager");
            var unit1Go = new GameObject("Unit1");
            var unit2Go = new GameObject("Unit2");

            try
            {
                var selMgr = selMgrGo.AddComponent<SelectionManager>();
                var u1 = unit1Go.AddComponent<Unit>();
                u1.Initialize("swordsman", "Swordsman 1", UnitRole.Melee, 100, 10, 3.5f, PlayerSlot.P1);
                var c1 = unit1Go.AddComponent<UnitCombat>();
                var s1 = unit1Go.AddComponent<Selectable>();

                var u2 = unit2Go.AddComponent<Unit>();
                u2.Initialize("archer", "Archer 1", UnitRole.Ranged, 80, 8, 4.0f, PlayerSlot.P1, range: 8f);
                var c2 = unit2Go.AddComponent<UnitCombat>();
                var s2 = unit2Go.AddComponent<Selectable>();

                // Select both units
                s1.Select();
                s2.Select();

                bool eventFired = false;
                SelectionManager.OnStanceChangedStatic += () => eventFired = true;

                // Change stance via SelectionManager
                selMgr.SetSelectedUnitsStance(UnitStance.StandGround);

                Assert.IsTrue(eventFired, "OnStanceChanged event must fire when stance changes.");
                Assert.AreEqual(UnitStance.StandGround, c1.Stance, "Unit 1 must have StandGround stance.");
                Assert.AreEqual(UnitStance.StandGround, c2.Stance, "Unit 2 must have StandGround stance.");
                Assert.AreEqual(UnitStance.StandGround, selMgr.GetSelectedUnitsPrimaryStance(), "Primary stance must reflect StandGround.");
            }
            finally
            {
                Object.DestroyImmediate(selMgrGo);
                Object.DestroyImmediate(unit1Go);
                Object.DestroyImmediate(unit2Go);
            }
        }
    }
}
