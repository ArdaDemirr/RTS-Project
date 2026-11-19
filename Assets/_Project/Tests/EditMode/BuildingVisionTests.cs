using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class BuildingVisionTests
    {
        private List<GameObject> _createdObjects;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
            GameAuthority.LocalSlot = PlayerSlot.P1;
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
            PlayerState.ResetAll();
        }

        private Building CreateBuilding(string id, string name, int hp, Vector2Int size)
        {
            var go = new GameObject($"Building_{id}");
            _createdObjects.Add(go);
            var b = go.AddComponent<Building>();
            b.Initialize(id, name, hp, size);
            b.SetOwner(PlayerSlot.P1);
            return b;
        }

        [Test]
        public void AllBuildings_HaveAoEStandardVisionInGameDatabase()
        {
            // Town Center: base command & start scouting (40m - upgraded to old Castle tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("town_center", out var tc));
            Assert.AreEqual(40f, tc.vision, "Town Center should have 40m sight.");

            // Watch Tower: long-range surveillance sentinel (34m - upgraded to old TC tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("watch_tower", out var tower));
            Assert.AreEqual(34f, tower.vision, "Watch Tower should have 34m vision.");

            // Castle: regional fortress citadel (48m - grand highest tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("castle", out var castle));
            Assert.AreEqual(48f, castle.vision, "Castle should have 48m vision (highest vision building).");

            // Church & Market: equal sight tier (28m - upgraded to old Watch Tower tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("church", out var church));
            Assert.AreEqual(28f, church.vision, "Church should have 28m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("market", out var market));
            Assert.AreEqual(28f, market.vision, "Market should have 28m vision (equal to Church).");

            // Military camps: barracks, archery range, stable (28m - upgraded to old Watch Tower tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("barracks", out var barracks));
            Assert.AreEqual(28f, barracks.vision, "Barracks should have 28m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("archery_range", out var archery));
            Assert.AreEqual(28f, archery.vision, "Archery Range should have 28m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("stable", out var stable));
            Assert.AreEqual(28f, stable.vision, "Stable should have 28m vision.");

            // Base tier: House, Lumber Camp, Mining Camp, Windmill, Blacksmith (16m - upgraded to old Market tier)
            Assert.IsTrue(GameDatabase.TryGetBuilding("house", out var house));
            Assert.AreEqual(16f, house.vision, "House should have 16m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("lumber_camp", out var lumber));
            Assert.AreEqual(16f, lumber.vision, "Lumber Camp should have 16m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("mining_camp", out var mine));
            Assert.AreEqual(16f, mine.vision, "Mining Camp should have 16m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("windmill", out var mill));
            Assert.AreEqual(16f, mill.vision, "Windmill should have 16m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("blacksmith", out var smith));
            Assert.AreEqual(16f, smith.vision, "Blacksmith should have 16m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("farm", out var farm));
            Assert.AreEqual(8f, farm.vision, "Farm should have 8m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("wonder", out var wonder));
            Assert.AreEqual(40f, wonder.vision, "Wonder should have 40m vision.");
        }

        [Test]
        public void AllUnits_HaveBalancedVisionInGameDatabase()
        {
            // Worker matches House tier (16m)
            Assert.IsTrue(GameDatabase.TryGetUnit("worker", out var worker));
            Assert.AreEqual(16f, worker.vision, "Worker should have 16m vision.");

            // Melee infantry (18m - 20m)
            Assert.IsTrue(GameDatabase.TryGetUnit("spearman", out var spearman));
            Assert.AreEqual(18f, spearman.vision, "Spearman should have 18m vision.");

            Assert.IsTrue(GameDatabase.TryGetUnit("swordsman", out var swordsman));
            Assert.AreEqual(20f, swordsman.vision, "Swordsman should have 20m vision.");

            // Ranged infantry (22m - 25m)
            Assert.IsTrue(GameDatabase.TryGetUnit("archer", out var archer));
            Assert.AreEqual(22f, archer.vision, "Archer should have 22m vision.");

            Assert.IsTrue(GameDatabase.TryGetUnit("rifleman", out var rifleman));
            Assert.AreEqual(25f, rifleman.vision, "Rifleman should have 25m vision.");

            // Cavalry (24m - 28m: one notch (-2m) below the old 26m - 30m tier)
            Assert.IsTrue(GameDatabase.TryGetUnit("knight", out var knight));
            Assert.AreEqual(24f, knight.vision, "Knight should have 24m vision.");

            Assert.IsTrue(GameDatabase.TryGetUnit("cavalry", out var cavalry));
            Assert.AreEqual(26f, cavalry.vision, "Cavalry should have 26m vision.");

            Assert.IsTrue(GameDatabase.TryGetUnit("horse_archer", out var horseArcher));
            Assert.AreEqual(26f, horseArcher.vision, "Horse Archer should have 26m vision.");

            Assert.IsTrue(GameDatabase.TryGetUnit("horse_rifleman", out var dragoon));
            Assert.AreEqual(28f, dragoon.vision, "Dragoon should have 28m vision.");
        }

        [Test]
        public void Building_UnderConstruction_HasMinimalFoundationVision()
        {
            var barracks = CreateBuilding("barracks", "Barracks", 700, new Vector2Int(5, 5));
            barracks.StartConstruction();

            Assert.IsFalse(barracks.IsConstructed);
            Assert.AreEqual(0f, barracks.ConstructionProgress);

            // Foundation base vision should only cover footprint (~3.5m)
            float foundationVision = barracks.CurrentVision;
            Assert.Less(foundationVision, 5.0f, "Foundation sight must only cover footprint, not map.");
            Assert.GreaterOrEqual(foundationVision, 3.5f, "Foundation sight must cover footprint radius.");
        }

        [Test]
        public void Building_UnderConstruction_ExpandsVisionDynamically_WithProgress()
        {
            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            tower.StartConstruction();

            float v0 = tower.CurrentVision; // ~3.0m
            tower.SetConstructionProgress(0.5f);
            float v50 = tower.CurrentVision; // midway
            tower.SetConstructionProgress(1.0f);
            float v100 = tower.CurrentVision; // full 34m

            Assert.Greater(v50, v0, "Vision must dynamically expand at 50% progress.");
            Assert.Greater(v100, v50, "Vision must reach full strength upon completion.");
            Assert.AreEqual(34f, v100, "Completed watchtower must have 34m base vision.");
        }

        [Test]
        public void Building_Completed_HasEffectiveVisionMatchingCurrentVision()
        {
            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            Assert.AreEqual(34f, tower.CurrentVision);
            Assert.AreEqual(34f, tower.EffectiveVisionRadius, "Effective radius matches CurrentVision.");

            var castle = CreateBuilding("castle", "Castle", 4800, new Vector2Int(6, 6));
            Assert.AreEqual(48f, castle.CurrentVision);
            Assert.AreEqual(48f, castle.EffectiveVisionRadius, "Effective radius matches CurrentVision.");
        }

        [Test]
        public void Building_Destroyed_LosesAllVisionInstantly()
        {
            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            Assert.AreEqual(34.0f, tower.EffectiveVisionRadius);

            tower.TakeDamage(2000);
            Assert.IsTrue(tower.IsDead);
            Assert.AreEqual(0f, tower.CurrentVision, "Dead building must lose all vision.");
            Assert.AreEqual(0f, tower.EffectiveVisionRadius, "Dead building effective radius must be 0.");
        }

        [Test]
        public void Building_TechnologyBonus_DynamicallyIncreasesTownCenterVision()
        {
            var tc = CreateBuilding("town_center", "Town Center", 1500, new Vector2Int(6, 6));
            Assert.AreEqual(40f, tc.CurrentVision, "Base TC vision is 40m.");

            var player = PlayerState.Get(PlayerSlot.P1);
            Assert.IsNotNull(player);

            // Apply Age II vision bonus (+2 to Town Center)
            player.TechEffects.ApplyEffect(new TechEffectDef { type = "vision_bonus", building = "town_center", value = 2f }, PlayerSlot.P1);

            Assert.AreEqual(42f, tc.CurrentVision, "TC vision must increase to 42m after Age II tech.");
            Assert.AreEqual(42f, tc.EffectiveVisionRadius, "Effective TC vision must be 42m.");
        }

        [Test]
        public void VisibilityService_RevealsBuildingSight_AndClearsOnDemolish()
        {
            var serviceGo = new GameObject("TestVisibilityService");
            _createdObjects.Add(serviceGo);
            var service = serviceGo.AddComponent<VisibilityService>();
            service.InitializeForTest(Vector2.zero, new Vector2(200f, 200f), 2f);

            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            tower.transform.position = new Vector3(100f, 0f, 100f);

            service.Refresh();

            // Effective radius is 34m. Center and points up to ~128m should be Visible
            Assert.IsTrue(service.IsVisibleTo(PlayerSlot.P1, new Vector3(100f, 0f, 100f)), "Center of tower must be Visible.");
            Assert.IsTrue(service.IsVisibleTo(PlayerSlot.P1, new Vector3(125f, 0f, 100f)), "25m from center must be Visible.");
            Assert.IsFalse(service.IsVisibleTo(PlayerSlot.P1, new Vector3(145f, 0f, 100f)), "45m away must remain Unexplored.");

            // Demolish tower: vision lost -> Visible becomes Explored
            tower.Demolish();
            service.Refresh();

            var grid = service.GridOf(PlayerSlot.P1);
            Assert.AreEqual(FogCell.Explored, grid.Get(new Vector3(100f, 0f, 100f)), "Demolished tower position must turn to Explored fog.");
            Assert.AreEqual(FogCell.Explored, grid.Get(new Vector3(120f, 0f, 100f)), "Demolished tower sight area must turn to Explored fog.");
        }
    }
}
