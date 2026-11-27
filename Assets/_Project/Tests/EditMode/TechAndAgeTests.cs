using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class TechAndAgeTests
    {
        private List<GameObject> _spawnedObjects;
        private PlayerState _player;
        private TechManager _techManager;

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects = new List<GameObject>();

            // Setup PlayerState
            var playerGo = new GameObject("TestPlayerState");
            _player = playerGo.AddComponent<PlayerState>();
            _player.ResetForTest(new ResourceBag(wood: 1000, food: 1000, gold: 1000), initialPop: 0, initialCap: 20);
            _spawnedObjects.Add(playerGo);

            // Setup TechManager
            var tmGo = new GameObject("TestTechManager");
            _techManager = tmGo.AddComponent<TechManager>();
            _techManager.ResetForTest(PlayerSlot.P1);
            _spawnedObjects.Add(tmGo);

            if (!GameDatabase.IsLoaded)
            {
                GameDatabase.LoadAll();
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawnedObjects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _spawnedObjects.Clear();
        }

        private Building CreateBuilding(string defId, string name, int hp, bool constructed = true)
        {
            var go = new GameObject($"TestBuilding_{defId}");
            go.AddComponent<BoxCollider>();
            var building = go.AddComponent<Building>();
            building.Initialize(defId, name, hp, new Vector2Int(5, 5));
            building.SetConstructionProgress(constructed ? 1.0f : 0.0f);
            _spawnedObjects.Add(go);
            return building;
        }

        [Test]
        public void TechManager_InitialState_PlayerIsAge1WithNoTechs()
        {
            var effects = _techManager.GetEffects(PlayerSlot.P1);
            Assert.AreEqual(1, effects.CurrentAge);
            Assert.AreEqual(0, effects.MeleeDamageBonus);
            Assert.AreEqual(0, effects.RangedDamageBonus);
            Assert.AreEqual(0, effects.WorkerCarryBonus);
            Assert.AreEqual(1.0f, effects.WorkerSpeedMultiplier);
            Assert.IsFalse(_player.HasTech("age_2"));
            Assert.IsFalse(_player.HasTech("iron_weapons"));
        }

        [Test]
        public void TechManager_ResearchAge2_RequiresBarracksPrerequisite()
        {
            var tc = CreateBuilding("town_center", "Town Center", 1500);

            // Without barracks, age_2 research must fail
            bool canResearch = _techManager.CanResearch(PlayerSlot.P1, "age_2", tc, out string reason);
            Assert.IsFalse(canResearch, "Age II should require Barracks.");
            Assert.IsTrue(reason.Contains("Barracks") || reason.Contains("Kışla"), $"Reason should mention Barracks: {reason}");

            // Now build a completed Barracks
            var barracks = CreateBuilding("barracks", "Barracks", 700, constructed: true);
            _player.RegisterBuildingCompleted("barracks");

            bool canResearchNow = _techManager.CanResearch(PlayerSlot.P1, "age_2", tc, out reason);
            Assert.IsTrue(canResearchNow, $"Age II should be researchable once Barracks is built. Reason: {reason}");
        }

        [Test]
        public void TechManager_CompleteAge2_AdvancesPlayerAgeAndUnlocksUnits()
        {
            var tc = CreateBuilding("town_center", "Town Center", 1500);
            var queue = tc.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue);

            // Swordsman requires Age 2; in Age 1 it must be blocked
            bool canTrainSwordsmanBefore = queue.CanTrain("swordsman", out string reasonBefore);
            Assert.IsFalse(canTrainSwordsmanBefore, "Swordsman must require Age 2.");

            // Complete Age 2 research
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");

            // Verify Age advanced
            var effects = _techManager.GetEffects(PlayerSlot.P1);
            Assert.AreEqual(2, effects.CurrentAge);
            Assert.AreEqual(2, _player.Age);
            Assert.IsTrue(_player.HasTech("age_2"));

            // Verify unlocked Age 2 units & dynamic TC HP scaling (2400 -> 2600)
            Assert.IsTrue(effects.IsUnitUnlocked("swordsman", 2));
            Assert.IsTrue(effects.IsUnitUnlocked("archer", 2));
            Assert.IsTrue(effects.IsUnitUnlocked("cavalry", 2));
            Assert.AreEqual(2600, tc.MaxHp, "Town Center MaxHp scales dynamically to Age II (2600).");
        }

        [Test]
        public void TechManager_IronWeapons_RequiresAge2AndAddsMeleeDamage()
        {
            var barracks = CreateBuilding("barracks", "Barracks", 700);

            // In Age 1, Iron Weapons cannot be researched
            bool canResearchInAge1 = _techManager.CanResearch(PlayerSlot.P1, "iron_weapons", barracks, out string reason);
            Assert.IsFalse(canResearchInAge1, "Iron Weapons requires Age II.");

            // Advance to Age 2
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");

            bool canResearchInAge2 = _techManager.CanResearch(PlayerSlot.P1, "iron_weapons", barracks, out reason);
            Assert.IsTrue(canResearchInAge2, $"Iron weapons should be allowed in Age 2. Reason: {reason}");

            // Complete Iron Weapons
            _techManager.CompleteResearch(PlayerSlot.P1, "iron_weapons");

            var effects = _techManager.GetEffects(PlayerSlot.P1);
            Assert.IsTrue(_player.HasTech("iron_weapons"));
            Assert.AreEqual(2, effects.MeleeDamageBonus, "Iron Weapons must grant +2 melee damage bonus.");

            // Verify GameRules damage calculation includes tech bonus (+2)
            int baseDamage = 8; // Spearman
            float multiplier = 1.0f;
            int techBonus = effects.GetDamageBonus("spearman", UnitRole.Melee);
            int targetArmor = 1;

            int damageWithTech = GameRules.CalculateDamage(baseDamage, multiplier, techBonus, targetArmor, 0);
            int damageWithoutTech = GameRules.CalculateDamage(baseDamage, multiplier, 0, targetArmor, 0);

            Assert.AreEqual(damageWithoutTech + 2, damageWithTech, "Spearman should deal +2 damage after Iron Weapons research.");
        }

        [Test]
        public void TechManager_Fletching_IncreasesRangedDamageAndRange()
        {
            var smith = CreateBuilding("blacksmith", "Blacksmith", 1800);
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");

            _techManager.CompleteResearch(PlayerSlot.P1, "fletching");

            var effects = _techManager.GetEffects(PlayerSlot.P1);
            Assert.IsTrue(_player.HasTech("fletching"));
            Assert.AreEqual(1, effects.RangedDamageBonus);
            Assert.AreEqual(1.0f, effects.RangedRangeBonus);

            Assert.AreEqual(1, effects.GetDamageBonus("archer", UnitRole.Ranged));
            Assert.AreEqual(1.0f, effects.GetRangeBonus("archer", UnitRole.Ranged));
        }

        [Test]
        public void TechManager_Wheelbarrow_IncreasesCarryCapacityAndSpeed()
        {
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");
            _techManager.CompleteResearch(PlayerSlot.P1, "wheelbarrow");

            var effects = _techManager.GetEffects(PlayerSlot.P1);
            Assert.IsTrue(_player.HasTech("wheelbarrow"));
            Assert.AreEqual(5, effects.WorkerCarryBonus);
            Assert.Greater(effects.WorkerSpeedMultiplier, 1.0f);

            Assert.AreEqual(5, effects.GetCarryBonus("worker"));
        }

        [Test]
        public void ProductionQueue_ResearchTech_DeductsResourcesAndRefundingOnCancel()
        {
            var tc = CreateBuilding("town_center", "Town Center", 2400);
            var queue = tc.GetComponent<ProductionQueue>();

            // Give resources & Age 2 so Wheelbarrow (150 Food, 50 Wood) can be researched
            _player.ResetForTest(new ResourceBag(wood: 200, food: 300, gold: 200), initialPop: 0, initialCap: 10);
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");

            int startFood = _player.Resources.Food;
            int startWood = _player.Resources.Wood;

            bool enqueued = queue.EnqueueResearch("wheelbarrow");
            Assert.IsTrue(enqueued, "Wheelbarrow should enqueue in Town Center.");
            Assert.AreEqual(1, queue.QueueCount);
            Assert.IsTrue(queue.Queue[0].IsTech);
            Assert.AreEqual("wheelbarrow", queue.Queue[0].Id);

            // Verify resources deducted immediately
            Assert.AreEqual(startFood - 150, _player.Resources.Food);
            Assert.AreEqual(startWood - 50, _player.Resources.Wood);

            // Now cancel research item from queue
            bool cancelled = queue.Cancel(0);
            Assert.IsTrue(cancelled, "Cancelling tech research should succeed.");
            Assert.AreEqual(0, queue.QueueCount);

            // Verify 100% refund
            Assert.AreEqual(startFood, _player.Resources.Food, "Food should be 100% refunded.");
            Assert.AreEqual(startWood, _player.Resources.Wood, "Wood should be 100% refunded.");
        }

        [Test]
        public void BuildingAgeVisuals_AdvanceToAge2_DoesNotCauseRecursiveLoop()
        {
            var tc = CreateBuilding("town_center", "Town Center", 1500);
            var visuals = tc.GetComponent<BuildingAgeVisuals>();
            Assert.IsNotNull(visuals);

            int childCountBefore = tc.transform.childCount;

            // Trigger Age advance via tech research
            _techManager.CompleteResearch(PlayerSlot.P1, "age_2");

            int childCountAfter = tc.transform.childCount;
            // Child count should increase by at most 1 (the single visual instance), NOT explode
            Assert.LessOrEqual(childCountAfter - childCountBefore, 1,
                "Advancing to Age 2 should at most instantiate a single visual instance, never recursively loop.");
        }
    }
}
