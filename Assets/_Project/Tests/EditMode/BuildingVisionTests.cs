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
            // Town Center: base command & start scouting (34m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("town_center", out var tc));
            Assert.AreEqual(34f, tc.vision, "Town Center should have 34m sight.");

            // Watch Tower: long-range surveillance sentinel, slightly less than TC (28m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("watch_tower", out var tower));
            Assert.AreEqual(28f, tower.vision, "Watch Tower should have 28m vision (less than TC).");

            // Castle: regional fortress citadel, slightly more than TC (40m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("castle", out var castle));
            Assert.AreEqual(40f, castle.vision, "Castle should have 40m vision (more than TC).");

            // Church & Market: equal sight tier (16m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("church", out var church));
            Assert.AreEqual(16f, church.vision, "Church should have 16m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("market", out var market));
            Assert.AreEqual(16f, market.vision, "Market should have 16m vision (equal to Church).");

            // Military camps: barracks, archery range, stable - slightly more than Church/Market (20m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("barracks", out var barracks));
            Assert.AreEqual(20f, barracks.vision, "Barracks should have 20m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("archery_range", out var archery));
            Assert.AreEqual(20f, archery.vision, "Archery Range should have 20m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("stable", out var stable));
            Assert.AreEqual(20f, stable.vision, "Stable should have 20m vision.");

            // Base tier: House, Lumber Camp, Mining Camp, Windmill, Blacksmith all have identical vision (12m)
            Assert.IsTrue(GameDatabase.TryGetBuilding("house", out var house));
            Assert.AreEqual(12f, house.vision, "House should have 12m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("lumber_camp", out var lumber));
            Assert.AreEqual(12f, lumber.vision, "Lumber Camp should have 12m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("mining_camp", out var mine));
            Assert.AreEqual(12f, mine.vision, "Mining Camp should have 12m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("windmill", out var mill));
            Assert.AreEqual(12f, mill.vision, "Windmill should have 12m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("blacksmith", out var smith));
            Assert.AreEqual(12f, smith.vision, "Blacksmith should have 12m vision (equal to House).");

            Assert.IsTrue(GameDatabase.TryGetBuilding("farm", out var farm));
            Assert.AreEqual(6f, farm.vision, "Farm should have 6m vision.");

            Assert.IsTrue(GameDatabase.TryGetBuilding("wonder", out var wonder));
            Assert.AreEqual(34f, wonder.vision, "Wonder should have 34m vision.");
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
            float v50 = tower.CurrentVision; // midway ~15.5m
            tower.SetConstructionProgress(1.0f);
            float v100 = tower.CurrentVision; // full 28m

            Assert.Greater(v50, v0, "Vision must dynamically expand at 50% progress.");
            Assert.Greater(v100, v50, "Vision must reach full strength upon completion.");
            Assert.AreEqual(28f, v100, "Completed watchtower must have 28m base vision.");
        }

        [Test]
        public void Building_Completed_HasEffectiveVisionMatchingCurrentVision()
        {
            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            Assert.AreEqual(28f, tower.CurrentVision);
            Assert.AreEqual(28f, tower.EffectiveVisionRadius, "Effective radius matches CurrentVision.");

            var castle = CreateBuilding("castle", "Castle", 4800, new Vector2Int(6, 6));
            Assert.AreEqual(40f, castle.CurrentVision);
            Assert.AreEqual(40f, castle.EffectiveVisionRadius, "Effective radius matches CurrentVision.");
        }

        [Test]
        public void Building_Destroyed_LosesAllVisionInstantly()
        {
            var tower = CreateBuilding("watch_tower", "Watch Tower", 1020, new Vector2Int(4, 4));
            Assert.AreEqual(28.0f, tower.EffectiveVisionRadius);

            tower.TakeDamage(2000);
            Assert.IsTrue(tower.IsDead);
            Assert.AreEqual(0f, tower.CurrentVision, "Dead building must lose all vision.");
            Assert.AreEqual(0f, tower.EffectiveVisionRadius, "Dead building effective radius must be 0.");
        }

        [Test]
        public void Building_TechnologyBonus_DynamicallyIncreasesTownCenterVision()
        {
            var tc = CreateBuilding("town_center", "Town Center", 1500, new Vector2Int(6, 6));
            Assert.AreEqual(35f, tc.CurrentVision, "Base TC vision is 35m.");

            var player = PlayerState.Get(PlayerSlot.P1);
            Assert.IsNotNull(player);

            // Apply Age II vision bonus (+2 to Town Center)
            player.TechEffects.ApplyEffect(new TechEffectDef { type = "vision_bonus", building = "town_center", value = 2f }, PlayerSlot.P1);

            Assert.AreEqual(37f, tc.CurrentVision, "TC vision must increase to 37m after Age II tech.");
            Assert.AreEqual(40f, tc.EffectiveVisionRadius, "Effective TC vision must be 37 + 3 = 40m.");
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

            // Effective radius is 26m. Center and points up to ~124m should be Visible
            Assert.IsTrue(service.IsVisibleTo(PlayerSlot.P1, new Vector3(100f, 0f, 100f)), "Center of tower must be Visible.");
            Assert.IsTrue(service.IsVisibleTo(PlayerSlot.P1, new Vector3(120f, 0f, 100f)), "20m from center must be Visible.");
            Assert.IsFalse(service.IsVisibleTo(PlayerSlot.P1, new Vector3(135f, 0f, 100f)), "35m away must remain Unexplored.");

            // Demolish tower: vision lost -> Visible becomes Explored
            tower.Demolish();
            service.Refresh();

            var grid = service.GridOf(PlayerSlot.P1);
            Assert.AreEqual(FogCell.Explored, grid.Get(new Vector3(100f, 0f, 100f)), "Demolished tower position must turn to Explored fog.");
            Assert.AreEqual(FogCell.Explored, grid.Get(new Vector3(120f, 0f, 100f)), "Demolished tower sight area must turn to Explored fog.");
        }
    }
}
