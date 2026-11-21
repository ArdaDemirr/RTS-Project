using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class BuildingDefenseTests
    {
        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            GameAuthority.IsAuthority = true;
        }

        // ---------- data ----------

        [Test]
        public void Data_TowerCastleTownCenter_HaveAttack_OthersDoNot()
        {
            foreach (var id in new[] { "watch_tower", "castle", "town_center" })
            {
                Assert.IsTrue(GameDatabase.TryGetBuilding(id, out var def), id);
                Assert.IsTrue(def.HasAttack, id + " should have an attack block");
                Assert.Greater(def.attack.damage, 0, id);
                Assert.Greater(def.attack.range, 0f, id);
                Assert.Greater(def.attack.interval, 0f, id);
                Assert.IsFalse(def.attack.vs_building, id);
            }
            foreach (var id in new[] { "house", "barracks", "farm", "wall" })
            {
                Assert.IsTrue(GameDatabase.TryGetBuilding(id, out var def), id);
                Assert.IsFalse(def.HasAttack, id + " must not shoot");
            }
        }

        [Test]
        public void Data_TowerValues_ParsedFromJson()
        {
            var tower = GameDatabase.Building("watch_tower").attack;
            Assert.AreEqual(9, tower.damage);
            Assert.AreEqual(11f, tower.range, 0.001f);
            Assert.AreEqual(2f, tower.interval, 0.001f);
            // outranges archers (9 m): they cannot plink it from outside its reach
            Assert.Greater(tower.range, GameDatabase.Unit("archer").range);
        }

        [Test]
        public void Data_MissingAttackBlock_ReadsAsNoAttack()
        {
            var def = JsonUtility.FromJson<BuildingDef>("{\"id\":\"x\",\"hp\":10}");
            Assert.IsFalse(def.HasAttack);
            var partial = JsonUtility.FromJson<BuildingDef>("{\"id\":\"x\",\"attack\":{\"damage\":5}}");
            Assert.IsFalse(partial.HasAttack, "range/interval missing -> no attack");
        }

        // ---------- pure rules ----------

        [Test]
        public void CanFire_OnlyCompletedLivingPlayerBuildings()
        {
            Assert.IsTrue(BuildingDefenseRules.CanFire(true, false, PlayerSlot.P1));
            Assert.IsFalse(BuildingDefenseRules.CanFire(false, false, PlayerSlot.P1), "under construction");
            Assert.IsFalse(BuildingDefenseRules.CanFire(true, true, PlayerSlot.P1), "destroyed");
            Assert.IsFalse(BuildingDefenseRules.CanFire(true, false, PlayerSlot.None), "neutral");
        }

        [Test]
        public void SelectNearest_PicksNearestEnemy_IgnoresOwnAnimalsDeadAndOutOfRange()
        {
            var c = new List<DefenseCandidate>
            {
                new DefenseCandidate(new Vector3(2, 0, 0), PlayerSlot.P1, false, false),     // own unit
                new DefenseCandidate(new Vector3(3, 0, 0), PlayerSlot.None, false, true),    // animal
                new DefenseCandidate(new Vector3(4, 0, 0), PlayerSlot.P2, true, false),      // dead enemy
                new DefenseCandidate(new Vector3(9, 0, 0), PlayerSlot.P2, false, false),     // far enemy
                new DefenseCandidate(new Vector3(0, 5, 6), PlayerSlot.P2, false, false),     // nearest enemy (height ignored)
                new DefenseCandidate(new Vector3(30, 0, 0), PlayerSlot.P2, false, false),    // out of range
            };
            Assert.AreEqual(4, BuildingDefenseRules.SelectNearest(Vector3.zero, 13f, PlayerSlot.P1, c));
            Assert.AreEqual(-1, BuildingDefenseRules.SelectNearest(Vector3.zero, 5f, PlayerSlot.P1, c));
            Assert.AreEqual(-1, BuildingDefenseRules.SelectNearest(Vector3.zero, 13f, PlayerSlot.P1, new List<DefenseCandidate>()));
        }

        [Test]
        public void Reach_AddsFootprint_Damage_UsesArmor()
        {
            Assert.AreEqual(13f, BuildingDefenseRules.Reach(11f, 2f), 0.001f);
            Assert.AreEqual(8, BuildingDefenseRules.Damage(9, 1f, 1));   // tower vs spearman
            Assert.AreEqual(1, BuildingDefenseRules.Damage(2, 1f, 5));   // never below 1
            Assert.AreEqual(1f, GameDatabase.Multiplier("watch_tower", ArmorClass.Infantry), 0.001f, "no combat.json row -> plain damage");
        }

        // ---------- component ----------

        [Test]
        public void Building_Initialize_AddsDefenseOnlyWhenDefHasAttack()
        {
            var towerGo = new GameObject("Tower");
            var houseGo = new GameObject("House");
            try
            {
                towerGo.AddComponent<Building>().Initialize("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
                houseGo.AddComponent<Building>().Initialize("house", "House", 250, new Vector2Int(3, 3));
                Assert.IsNotNull(towerGo.GetComponent<BuildingDefense>());
                Assert.IsNull(houseGo.GetComponent<BuildingDefense>());
            }
            finally
            {
                Object.DestroyImmediate(towerGo);
                Object.DestroyImmediate(houseGo);
            }
        }

        [Test]
        public void Tick_FiresAtEnemyOnlyWhenCompleted_ThenWaitsInterval()
        {
            var towerGo = new GameObject("Tower");
            var enemyGo = new GameObject("Enemy");
            var friendGo = new GameObject("Friend");
            try
            {
                var tower = towerGo.AddComponent<Building>();
                tower.Initialize("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
                tower.SetOwner(PlayerSlot.P1);
                var defense = towerGo.GetComponent<BuildingDefense>();

                var friend = friendGo.AddComponent<Unit>();
                friend.Initialize("spearman", "Spearman", UnitRole.Melee, 70, 8, 4.8f, PlayerSlot.P1);
                friendGo.transform.position = new Vector3(3f, 0f, 0f);
                Assert.IsFalse(defense.Tick(10f), "no enemy in range -> no shot");

                var enemy = enemyGo.AddComponent<Unit>();
                enemy.Initialize("spearman", "Spearman", UnitRole.Melee, 70, 8, 4.8f, PlayerSlot.P2);
                enemyGo.transform.position = new Vector3(8f, 0f, 0f);

                tower.SetConstructionProgress(0.5f);
                Assert.IsFalse(defense.Tick(10f), "unfinished building must not shoot");
                Assert.AreEqual(0, defense.ShotCount);

                tower.SetConstructionProgress(1f);
                Assert.IsTrue(defense.Tick(10f), "completed tower shoots the enemy in range");
                Assert.AreEqual(1, defense.ShotCount);
                Assert.AreEqual(enemyGo.transform.position, defense.LastShotTarget);
                Assert.IsFalse(defense.Tick(0.5f), "cooldown (2 s) not over yet");
                Assert.IsTrue(defense.Tick(2f));
                Assert.AreEqual(2, defense.ShotCount);

                enemyGo.transform.position = new Vector3(40f, 0f, 0f);
                Assert.IsFalse(defense.Tick(10f), "enemy left the range");
            }
            finally
            {
                foreach (var p in Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include))
                    Object.DestroyImmediate(p.gameObject);
                Object.DestroyImmediate(towerGo);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(friendGo);
            }
        }

        // ---------- unit shot replication ----------

        [Test]
        public void ShotCodec_EncodeDecode_RoundTripsCountAndType()
        {
            foreach (ProjectileType t in System.Enum.GetValues(typeof(ProjectileType)))
            {
                byte code = ShotCodec.Encode(5, t);
                Assert.AreEqual(5, ShotCodec.DecodeCount(code));
                Assert.AreEqual(t, ShotCodec.DecodeType(code));
            }
            Assert.AreEqual(0, ShotCodec.DecodeCount(ShotCodec.Encode(64, ProjectileType.Arrow)), "counter wraps at 64");
            Assert.AreEqual(ProjectileType.Bullet, ShotCodec.DecodeType(ShotCodec.Encode(70, ProjectileType.Bullet)));
            Assert.IsTrue(ShotCodec.IsNewShot(ShotCodec.Encode(1, ProjectileType.Arrow), ShotCodec.Encode(2, ProjectileType.Arrow)));
            Assert.IsFalse(ShotCodec.IsNewShot(ShotCodec.Encode(3, ProjectileType.Arrow), ShotCodec.Encode(3, ProjectileType.Arrow)));
        }

        [Test]
        public void ApplyRemoteShot_FirstSyncSilent_ThenOneVisualPerNewShot()
        {
            var go = new GameObject("RemoteArcher");
            try
            {
                var unit = go.AddComponent<Unit>();
                unit.Initialize("archer", "Archer", UnitRole.Ranged, 45, 9, 5.1f, PlayerSlot.P2);
                var combat = go.GetComponent<UnitCombat>() ?? go.AddComponent<UnitCombat>();
                int before = Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include).Length;

                combat.ApplyRemoteShot(ShotCodec.Encode(3, ProjectileType.Arrow), Vector3.one);   // join mid-game: no replay
                Assert.AreEqual(before, Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include).Length);
                combat.ApplyRemoteShot(ShotCodec.Encode(3, ProjectileType.Arrow), Vector3.one);
                Assert.AreEqual(before, Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include).Length);
                combat.ApplyRemoteShot(ShotCodec.Encode(4, ProjectileType.Arrow), Vector3.one);
                Assert.AreEqual(before + 1, Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include).Length);
            }
            finally
            {
                foreach (var p in Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include))
                    Object.DestroyImmediate(p.gameObject);
                Object.DestroyImmediate(go);
            }
        }

        // ---------- retaliation against buildings ----------

        [Test]
        public void ShouldRetaliate_IdleSoldiersOnly()
        {
            Assert.IsTrue(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Melee, UnitStance.Aggressive, false, false, false, 5f, 1.5f));
            Assert.IsTrue(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Ranged, UnitStance.Defensive, false, false, false, 5f, 9f));
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Worker, UnitStance.Defensive, false, false, false, 1f, 1.5f), "workers ignore");
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Animal, UnitStance.Aggressive, false, false, false, 1f, 1.5f));
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Melee, UnitStance.Passive, false, false, false, 1f, 1.5f), "passive");
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Melee, UnitStance.Aggressive, true, true, false, 1f, 1.5f), "already fighting");
            Assert.IsTrue(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Melee, UnitStance.Aggressive, true, false, false, 1f, 1.5f), "stale attack state");
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Cavalry, UnitStance.Aggressive, false, false, true, 1f, 1.5f), "on a move order");
            Assert.IsFalse(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Ranged, UnitStance.StandGround, false, false, false, 12f, 9f), "stand ground, out of range");
            Assert.IsTrue(UnitCombat.ShouldRetaliateAgainstBuilding(UnitRole.Ranged, UnitStance.StandGround, false, false, false, 8f, 9f));
        }

        [Test]
        public void TowerShot_MakesIdleEnemySoldierAttackTower()
        {
            var towerGo = new GameObject("Tower");
            var enemyGo = new GameObject("Enemy");
            try
            {
                var tower = towerGo.AddComponent<Building>();
                tower.Initialize("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
                tower.SetOwner(PlayerSlot.P1);
                var enemy = enemyGo.AddComponent<Unit>();
                enemy.Initialize("swordsman", "Swordsman", UnitRole.Melee, 90, 12, 4.5f, PlayerSlot.P2);
                enemyGo.transform.position = new Vector3(6f, 0f, 0f);
                var combat = enemyGo.GetComponent<UnitCombat>() ?? enemyGo.AddComponent<UnitCombat>();
                combat.Stance = UnitStance.Aggressive;

                Assert.IsTrue(towerGo.GetComponent<BuildingDefense>().Tick(10f));
                Assert.IsTrue(combat.IsAttacking);
                Assert.AreEqual(tower, combat.TargetBuilding);
            }
            finally
            {
                foreach (var p in Object.FindObjectsByType<Projectile>(FindObjectsInactive.Include))
                    Object.DestroyImmediate(p.gameObject);
                Object.DestroyImmediate(towerGo);
                Object.DestroyImmediate(enemyGo);
            }
        }

        // ---------- HP from buildings.json ----------

        [Test]
        public void ApplyDefinitionStats_EveryBuildingTakesJsonHp()
        {
            foreach (var def in GameDatabase.Buildings)
            {
                var go = new GameObject("B_" + def.id);
                try
                {
                    var b = go.AddComponent<Building>();
                    b.Initialize(def.id, def.name, 500, new Vector2Int(3, 3));   // stale prefab/catalog HP
                    b.ApplyDefinitionStats();
                    Assert.AreEqual(def.hp, b.MaxHp, def.id);
                    Assert.AreEqual(def.hp, b.CurrentHp, def.id + " full stays full");
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        [Test]
        public void ApplyDefinitionStats_KeepsDamageRatio()
        {
            var go = new GameObject("Tower");
            try
            {
                var b = go.AddComponent<Building>();
                b.Initialize("watch_tower", "Watch Tower", 500, new Vector2Int(4, 4));
                b.SetCurrentHp(250);
                Assert.IsTrue(b.ApplyDefinitionStats());
                Assert.AreEqual(1020, b.MaxHp);
                Assert.AreEqual(510, b.CurrentHp);
                Assert.IsFalse(b.ApplyDefinitionStats(), "already matches");
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ---------- UI ----------

        [Test]
        public void Tooltip_UsesFullBuildingName_NotShortGridLabel()
        {
            var m = TooltipText.ForBuilding(GameDatabase.Building("watch_tower"), "Gözetleme", "R", null, ResourceBag.Zero);
            Assert.AreEqual("Gözetleme Kulesi", m.Title);
        }

        [Test]
        public void Ui_MainCardRow_JoinsProducesAndDefense()
        {
            Assert.AreEqual("Savunma: 9 hasar, 11 m", InfoStatRows.DefenseShort(GameDatabase.Building("watch_tower")));
            Assert.AreEqual("", InfoStatRows.DefenseShort(GameDatabase.Building("barracks")));
            Assert.AreEqual("Üretir: İşçi   |   Savunma: 6 hasar, 10 m",
                InfoStatRows.JoinRow(InfoStatRows.BuildingProducesRow(new[] { "worker" }), InfoStatRows.DefenseShort(GameDatabase.Building("town_center"))));
            Assert.AreEqual("Savunma: 9 hasar, 11 m", InfoStatRows.JoinRow("", InfoStatRows.DefenseShort(GameDatabase.Building("watch_tower"))));
        }

        [Test]
        public void Ui_DefenseRow_InDetailsAndTooltip()
        {
            var tower = GameDatabase.Building("watch_tower");
            Assert.AreEqual("Savunma: 9 hasar, 11 m menzil", InfoStatRows.DefenseRow(tower));
            Assert.AreEqual("", InfoStatRows.DefenseRow(GameDatabase.Building("house")));
            CollectionAssert.Contains(InfoStatRows.BuildingDetailLines(tower), "Savunma: 9 hasar, 11 m menzil   |   Atış Aralığı: 2s");
            var m = TooltipText.ForBuilding(tower, "Gözetleme Kulesi", "", null, tower.CostBag);
            CollectionAssert.Contains(m.Stats, "Savunma: 9 hasar, 11 m menzil");
        }
    }
}
