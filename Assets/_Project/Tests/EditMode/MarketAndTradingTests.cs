using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class MarketAndTradingTests
    {
        private List<GameObject> _spawnedObjects;
        private PlayerState _player;
        private MarketService _marketService;

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects = new List<GameObject>();

            if (!GameDatabase.IsLoaded)
            {
                GameDatabase.LoadAll();
            }

            // Setup PlayerState for PlayerSlot.P1
            var playerGo = new GameObject("TestPlayerState");
            _player = playerGo.AddComponent<PlayerState>();
            _player.ResetForTest(new ResourceBag(wood: 500, food: 500, gold: 500, stone: 500), initialPop: 0, initialCap: 50);
            _spawnedObjects.Add(playerGo);

            // Setup MarketService
            var marketGo = new GameObject("TestMarketService");
            _marketService = marketGo.AddComponent<MarketService>();
            _marketService.ResetRates();
            _spawnedObjects.Add(marketGo);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawnedObjects)
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
            _spawnedObjects.Clear();
        }

        [Test]
        public void MarketBuildingDefinition_MatchesHybridStatsAndOptionATechs()
        {
            var def = GameDatabase.Building("market");
            Assert.IsNotNull(def, "Market definition should exist in GameDatabase");

            Assert.AreEqual(1400, def.hp, "Market Age I base HP should be 1400 (scales to 1800/2100/2100)");
            Assert.AreEqual(2100, def.GetHpForAge(3), "Market Age III HP should reach 2100");
            Assert.AreEqual(125, def.cost.wood, "Market cost should be 125 Wood");
            Assert.AreEqual(0, def.cost.food);
            Assert.AreEqual(0, def.cost.gold);
            Assert.AreEqual(0, def.cost.stone);
            Assert.AreEqual(30f, def.build_time, "Market build time should be 30s");
            Assert.AreEqual(1, def.age, "Market should be available in Age 1");
            Assert.AreEqual(1, def.build_limit, "Market build limit should be 1");

            var expectedTechs = new[]
            {
                "hunting_dogs", "steel_traps",
                "great_coat", "blunderbuss",
                "guilds"
            };

            foreach (var techId in expectedTechs)
            {
                Assert.IsTrue(def.researches != null && def.researches.Contains(techId), $"Market researches should contain {techId}");
                var techDef = GameDatabase.Tech(techId);
                Assert.IsNotNull(techDef, $"Tech definition {techId} must exist in GameDatabase");
            }
        }

        [Test]
        public void MarketBuilding_HasProductionQueue_AndResearchableTechsConfigured()
        {
            var go = new GameObject("TestMarketInstance");
            var building = go.AddComponent<Building>();
            building.Initialize("market", "Pazar", 1400, new Vector2Int(5, 5));
            _spawnedObjects.Add(go);

            var queue = building.GetComponent<ProductionQueue>();
            Assert.IsNotNull(queue, "Building.Initialize must attach ProductionQueue to Market");
            Assert.AreEqual(5, queue.ResearchableTechs.Count, "Market should have 5 researchable technologies (Option A split)");
            Assert.IsTrue(queue.ResearchableTechs.Contains("hunting_dogs"));
            Assert.IsTrue(queue.ResearchableTechs.Contains("blunderbuss"));
            Assert.IsTrue(queue.ResearchableTechs.Contains("guilds"));
        }

        [Test]
        public void MarketService_BuyFood_DeductsGoldAndAddsFood_AndIncreasesPrices()
        {
            _player.ResetForTest(new ResourceBag(wood: 0, food: 0, gold: 500, stone: 0), initialPop: 0, initialCap: 50);

            int initialBuyPrice = _marketService.GetBuyPrice(ResourceType.Food);
            int initialSellPrice = _marketService.GetSellPrice(ResourceType.Food);
            Assert.AreEqual(120, initialBuyPrice);
            Assert.AreEqual(80, initialSellPrice);

            bool success = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Food, isBuy: true, amount: 100, out string failReason);
            Assert.IsTrue(success, $"Trade should succeed: {failReason}");

            Assert.AreEqual(500 - 120, _player.Gold, "Player gold should decrease by buy price (120)");
            Assert.AreEqual(100, _player.Food, "Player food should increase by 100");

            // Price shift: +5
            Assert.AreEqual(125, _marketService.GetBuyPrice(ResourceType.Food), "Food buy price should increase by 5");
            Assert.AreEqual(85, _marketService.GetSellPrice(ResourceType.Food), "Food sell price should increase by 5");
        }

        [Test]
        public void MarketService_SellWood_DeductsWoodAndAddsGold_AndDecreasesPrices()
        {
            _player.ResetForTest(new ResourceBag(wood: 300, food: 0, gold: 50, stone: 0), initialPop: 0, initialCap: 50);

            int initialBuyPrice = _marketService.GetBuyPrice(ResourceType.Wood);
            int initialSellPrice = _marketService.GetSellPrice(ResourceType.Wood);
            Assert.AreEqual(120, initialBuyPrice);
            Assert.AreEqual(80, initialSellPrice);

            bool success = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Wood, isBuy: false, amount: 100, out string failReason);
            Assert.IsTrue(success, $"Trade should succeed: {failReason}");

            Assert.AreEqual(300 - 100, _player.Wood, "Player wood should decrease by 100");
            Assert.AreEqual(50 + 80, _player.Gold, "Player gold should increase by sell price (80)");

            // Price shift: -5
            Assert.AreEqual(115, _marketService.GetBuyPrice(ResourceType.Wood), "Wood buy price should decrease by 5");
            Assert.AreEqual(75, _marketService.GetSellPrice(ResourceType.Wood), "Wood sell price should decrease by 5");
        }

        [Test]
        public void MarketService_StoneTrading_WorksConsistently()
        {
            _player.ResetForTest(new ResourceBag(wood: 0, food: 0, gold: 300, stone: 0), initialPop: 0, initialCap: 50);

            // Buy stone
            bool buySuccess = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Stone, isBuy: true, amount: 100, out string reason1);
            Assert.IsTrue(buySuccess, reason1);
            Assert.AreEqual(180, _player.Gold);
            Assert.AreEqual(100, _player.Stone);

            // Sell stone back
            bool sellSuccess = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Stone, isBuy: false, amount: 100, out string reason2);
            Assert.IsTrue(sellSuccess, reason2);
            // After buy, sell price shifted from 80 to 85.
            Assert.AreEqual(180 + 85, _player.Gold);
            Assert.AreEqual(0, _player.Stone);
        }

        [Test]
        public void MarketService_InsufficientFunds_FailsGracefully()
        {
            _player.ResetForTest(new ResourceBag(wood: 50, food: 50, gold: 50, stone: 50), initialPop: 0, initialCap: 50);

            // Try to buy 100 food (costs 120 gold, player only has 50)
            bool buySuccess = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Food, isBuy: true, amount: 100, out string failReason);
            Assert.IsFalse(buySuccess);
            Assert.IsNotEmpty(failReason);
            Assert.AreEqual(50, _player.Gold);
            Assert.AreEqual(50, _player.Food);

            // Try to sell 100 wood (player only has 50 wood)
            bool sellSuccess = _marketService.TryExecuteTrade(PlayerSlot.P1, ResourceType.Wood, isBuy: false, amount: 100, out string failReason2);
            Assert.IsFalse(sellSuccess);
            Assert.IsNotEmpty(failReason2);
            Assert.AreEqual(50, _player.Gold);
            Assert.AreEqual(50, _player.Wood);
        }

        [Test]
        public void TechEffects_GatherMultipliers_AndWorkerBonuses()
        {
            var effects = new TechEffects();
            Assert.AreEqual(1f, effects.GetGatherMultiplier(ResourceType.Food));
            Assert.AreEqual(1f, effects.GetGatherMultiplier(ResourceType.Wood));
            Assert.AreEqual(1f, effects.GetGatherMultiplier(ResourceType.Gold));
            Assert.AreEqual(1f, effects.GetGatherMultiplier(ResourceType.Stone));
            Assert.AreEqual(0, effects.GetWorkerHpBonus());

            // Apply food gather multiplier (Hunting Dogs: +10%)
            effects.ApplyEffect(new TechEffectDef { type = "gather_multiplier", resource = "food", value = 0.10f }, PlayerSlot.P1);
            Assert.AreEqual(1.10f, effects.GetGatherMultiplier(ResourceType.Food), 0.001f);

            // Apply stone gather multiplier (Stone Chisels: +15%)
            effects.ApplyEffect(new TechEffectDef { type = "gather_multiplier", resource = "stone", value = 0.15f }, PlayerSlot.P1);
            Assert.AreEqual(1.15f, effects.GetGatherMultiplier(ResourceType.Stone), 0.001f);

            // Apply worker HP bonus (Great Coat: +50 HP)
            effects.ApplyEffect(new TechEffectDef { type = "worker_hp_bonus", value = 50f }, PlayerSlot.P1);
            Assert.AreEqual(50, effects.GetWorkerHpBonus());

            // Apply worker damage bonus (Blunderbuss: +3 attack)
            effects.ApplyEffect(new TechEffectDef { type = "worker_damage_bonus", value = 3f }, PlayerSlot.P1);
            Assert.AreEqual(3, effects.GetDamageBonus("worker", UnitRole.Worker));
            Assert.AreEqual(0, effects.GetDamageBonus("knight", UnitRole.Melee)); // Doesn't buff soldiers
        }

        [Test]
        public void MarketTradeCommand_CodecRoundtrip()
        {
            var cmd = new MarketTradeCommand
            {
                Building = new Emberfront.Core.EntityId(42),
                Resource = ResourceType.Wood,
                IsBuy = true,
                Amount = 100
            };

            byte[] bytes = CommandCodec.Encode(cmd);
            var decoded = CommandCodec.Decode(bytes) as MarketTradeCommand;

            Assert.IsNotNull(decoded);
            Assert.AreEqual(cmd.Building.Value, decoded.Building.Value);
            Assert.AreEqual(cmd.Resource, decoded.Resource);
            Assert.AreEqual(cmd.IsBuy, decoded.IsBuy);
            Assert.AreEqual(cmd.Amount, decoded.Amount);
        }
    }
}
