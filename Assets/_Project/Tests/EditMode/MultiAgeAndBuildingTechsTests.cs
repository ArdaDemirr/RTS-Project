using System.Collections.Generic;
using System.Linq;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class MultiAgeAndBuildingTechsTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private PlayerState _p1;
        private PlayerState _p2;
        private TechManager _tm;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            PlayerState.ResetAll();

            var p1Go = new GameObject("TestPlayer_P1");
            _spawned.Add(p1Go);
            _p1 = p1Go.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);

            var p2Go = new GameObject("TestPlayer_P2");
            _spawned.Add(p2Go);
            _p2 = PlayerState.Get(PlayerSlot.P2);
            if (_p2 != null && _p2.gameObject != p2Go) _spawned.Add(_p2.gameObject);
            _p2.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);

            var tmGo = new GameObject("TestTechManager");
            _spawned.Add(tmGo);
            _tm = tmGo.AddComponent<TechManager>();
            _tm.ResetForTest(PlayerSlot.P1);
            _tm.ResetForTest(PlayerSlot.P2);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _spawned.Clear();
            PlayerState.ResetAll();
        }

        private Building SpawnBuilding(string id, PlayerSlot owner = PlayerSlot.P1, bool constructed = true)
        {
            var def = GameDatabase.Building(id);
            var go = new GameObject($"B_{id}");
            _spawned.Add(go);
            go.AddComponent<BoxCollider>().size = new Vector3(def.size[0], 3f, def.size[1]);
            var b = go.AddComponent<Building>();
            b.SetOwner(owner);
            b.Initialize(id, def.name, def.hp, new Vector2Int(def.size[0], def.size[1]));
            b.SetConstructionProgress(constructed ? 1f : 0f);
            b.ApplyAgeAndTechStats();
            return b;
        }

        private Unit SpawnUnit(string id, UnitRole role, PlayerSlot owner = PlayerSlot.P1)
        {
            var def = GameDatabase.Unit(id);
            var go = new GameObject($"U_{id}");
            _spawned.Add(go);
            var u = go.AddComponent<Unit>();
            u.Initialize(id, def.name, role, def.hp, def.damage, def.speed, owner, def.range, def.attack_interval, def.armor);
            return u;
        }

        [Test]
        public void FourAgeProgression_AdvancesCleanly_AndScalesAllBuildingStatsDynamically()
        {
            var tc = SpawnBuilding("town_center");
            var house = SpawnBuilding("house");
            var barracks = SpawnBuilding("barracks");
            var wall = SpawnBuilding("wall");
            var tower = SpawnBuilding("watch_tower");
            _p1.RegisterBuildingCompleted("barracks");

            // Age 1 baseline
            Assert.AreEqual(1, _p1.Age);
            Assert.AreEqual(550, house.MaxHp);
            Assert.AreEqual(0, house.Armor);
            Assert.AreEqual(1200, barracks.MaxHp);
            Assert.AreEqual(900, wall.MaxHp);
            Assert.AreEqual(1020, tower.MaxHp);

            // Damage house slightly (-100 HP -> 450/550) before Age 2 to verify positive delta healing
            house.TakeDamage(100);
            Assert.AreEqual(450, house.CurrentHp);

            // Age 1 -> Age 2
            Assert.IsTrue(_tm.CanResearch(PlayerSlot.P1, "age_2", tc, out string r2), r2);
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            Assert.AreEqual(2, _p1.Age);
            Assert.AreEqual(750, house.MaxHp);
            Assert.AreEqual(650, house.CurrentHp, "Damaged house gains +200 HP delta on Age 2");
            Assert.AreEqual(1, house.Armor);
            Assert.AreEqual(1500, barracks.MaxHp);
            Assert.AreEqual(1080, wall.MaxHp);
            Assert.AreEqual(1150, tower.MaxHp);
            Assert.IsTrue(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("archery_range")));
            Assert.IsTrue(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("stable")));
            Assert.IsTrue(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("blacksmith")));
            Assert.IsFalse(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("castle")), "Castle requires Age 3");

            // Age 2 -> Age 3
            Assert.IsTrue(_tm.CanResearch(PlayerSlot.P1, "age_3", tc, out string r3), r3);
            _tm.CompleteResearch(PlayerSlot.P1, "age_3");
            Assert.AreEqual(3, _p1.Age);
            Assert.AreEqual(900, house.MaxHp);
            Assert.AreEqual(2, house.Armor);
            Assert.AreEqual(1800, barracks.MaxHp);
            Assert.AreEqual(1800, wall.MaxHp);
            Assert.AreEqual(1350, tower.MaxHp);
            Assert.IsTrue(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("castle")));
            Assert.IsFalse(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("wonder")), "Wonder requires Age 4");

            // Age 3 -> Age 4
            Assert.IsTrue(_tm.CanResearch(PlayerSlot.P1, "age_4", tc, out string r4), r4);
            _tm.CompleteResearch(PlayerSlot.P1, "age_4");
            Assert.AreEqual(4, _p1.Age);
            Assert.AreEqual(3, house.Armor);
            Assert.AreEqual(2100, barracks.MaxHp);
            Assert.AreEqual(1600, tower.MaxHp);
            Assert.IsTrue(GameRules.BuildPrereqMet(_p1, GameDatabase.Building("wonder")));
        }

        [Test]
        public void EconomyTechSplit_WindmillBoostsFarms_CampsBoostGather_AndGuildsCutsMarketSpread()
        {
            var mill = SpawnBuilding("windmill");
            var lumber = SpawnBuilding("lumber_camp");
            var mining = SpawnBuilding("mining_camp");
            var market = SpawnBuilding("market");

            // Verify Option A split ownership
            CollectionAssert.AreEquivalent(new[] { "horse_collar", "heavy_plow", "crop_rotation" }, mill.GetComponent<ProductionQueue>().ResearchableTechs);
            CollectionAssert.AreEquivalent(new[] { "gang_saw", "log_flume", "two_man_saw" }, lumber.GetComponent<ProductionQueue>().ResearchableTechs);
            CollectionAssert.AreEquivalent(new[] { "placer_mines", "amalgamation", "stone_chisels", "blast_mining" }, mining.GetComponent<ProductionQueue>().ResearchableTechs);
            CollectionAssert.AreEquivalent(new[] { "hunting_dogs", "steel_traps", "great_coat", "blunderbuss", "guilds" }, market.GetComponent<ProductionQueue>().ResearchableTechs);

            // Spawn live farm (250 food) and research Windmill farm chain across Ages 2..4
            var farm = SpawnBuilding("farm");
            var fieldGo = new GameObject("FarmField");
            fieldGo.transform.SetParent(farm.transform, false);
            fieldGo.AddComponent<BoxCollider>();
            var node = fieldGo.AddComponent<ResourceNode>();
            node.Initialize("farm_field", ResourceType.Food, 250, 0.8f, infinite: false);

            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            _tm.CompleteResearch(PlayerSlot.P1, "horse_collar");
            Assert.AreEqual(350, node.MaxAmount);
            Assert.AreEqual(350, node.CurrentAmount);

            _tm.CompleteResearch(PlayerSlot.P1, "age_3");
            _tm.CompleteResearch(PlayerSlot.P1, "heavy_plow");
            Assert.AreEqual(475, node.CurrentAmount);

            _tm.CompleteResearch(PlayerSlot.P1, "age_4");
            _tm.CompleteResearch(PlayerSlot.P1, "crop_rotation");
            Assert.AreEqual(650, node.CurrentAmount);

            // Market Guilds cuts P1 buy/sell spread in half while P2 stays at default 120/80
            var marketSvc = new GameObject("TestMarketSvc").AddComponent<MarketService>();
            _spawned.Add(marketSvc.gameObject);
            marketSvc.ResetRates();

            Assert.AreEqual(120, marketSvc.GetBuyPriceForPlayer(PlayerSlot.P1, ResourceType.Food));
            Assert.AreEqual(80, marketSvc.GetSellPriceForPlayer(PlayerSlot.P1, ResourceType.Food));

            _tm.CompleteResearch(PlayerSlot.P1, "guilds");
            Assert.AreEqual(110, marketSvc.GetBuyPriceForPlayer(PlayerSlot.P1, ResourceType.Food));
            Assert.AreEqual(90, marketSvc.GetSellPriceForPlayer(PlayerSlot.P1, ResourceType.Food));
            Assert.AreEqual(120, marketSvc.GetBuyPriceForPlayer(PlayerSlot.P2, ResourceType.Food), "Enemy does not get P1's Guilds discount");
        }

        [Test]
        public void MilitaryAndBlacksmithTechs_ApplyArmorHpSpeedCostAndRiflingCorrectly()
        {
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            _tm.CompleteResearch(PlayerSlot.P1, "age_3");
            _tm.CompleteResearch(PlayerSlot.P1, "age_4");

            var barracks = SpawnBuilding("barracks");
            var queue = barracks.GetComponent<ProductionQueue>();
            var spear = SpawnUnit("spearman", UnitRole.Melee);
            var cav = SpawnUnit("cavalry", UnitRole.Cavalry);
            var rifle = SpawnUnit("rifleman", UnitRole.Ranged);
            var hArcher = SpawnUnit("horse_archer", UnitRole.Ranged);

            // Blacksmith 3-tier melee attack & armor
            _tm.CompleteResearch(PlayerSlot.P1, "forging");
            _tm.CompleteResearch(PlayerSlot.P1, "iron_casting");
            _tm.CompleteResearch(PlayerSlot.P1, "blast_furnace");
            Assert.AreEqual(4, _p1.TechEffects.MeleeDamageBonus);

            _tm.CompleteResearch(PlayerSlot.P1, "scale_mail");
            _tm.CompleteResearch(PlayerSlot.P1, "chain_mail");
            _tm.CompleteResearch(PlayerSlot.P1, "plate_mail");
            Assert.AreEqual(spear.Armor + 4, spear.EffectiveArmor);

            // Barracks Supplies (-15 food cost & exact refund on cancel) + Squires + Breastplate
            _tm.CompleteResearch(PlayerSlot.P1, "supplies");
            int foodBefore = _p1.Food;
            Assert.IsTrue(queue.Enqueue("spearman"));
            Assert.AreEqual(foodBefore - 45, _p1.Food, "Spearman costs 45 Food (60 - 15) after Supplies");
            Assert.IsTrue(queue.Cancel(0));
            Assert.AreEqual(foodBefore, _p1.Food, "Cancelling refunds exact 45 Food paid");

            _tm.CompleteResearch(PlayerSlot.P1, "squires");
            Assert.Greater(spear.CurrentMoveSpeed, spear.MoveSpeed);

            int spearHpBefore = spear.MaxHp;
            _tm.CompleteResearch(PlayerSlot.P1, "infantry_breastplate");
            Assert.Greater(spear.MaxHp, spearHpBefore);

            // Stable Bloodlines + Husbandry + Cavalry Cuirass
            int cavHpBefore = cav.MaxHp;
            _tm.CompleteResearch(PlayerSlot.P1, "bloodlines");
            _tm.CompleteResearch(PlayerSlot.P1, "cavalry_cuirass");
            Assert.AreEqual(cavHpBefore + 45, cav.MaxHp);

            // Archery Range Thumb Ring + Counter Rifling + Parthian Tactics
            _tm.CompleteResearch(PlayerSlot.P1, "thumb_ring");
            Assert.AreEqual(1.15f, _p1.TechEffects.GetAttackSpeedMultiplier("archer"), 0.001f);

            _tm.CompleteResearch(PlayerSlot.P1, "counter_rifling");
            Assert.AreEqual(3, _p1.TechEffects.GetDamageBonus("rifleman", UnitRole.Ranged));
            Assert.AreEqual(0, _p1.TechEffects.GetDamageBonus("archer", UnitRole.Ranged), "Counter Rifling only buffs firearms");

            _tm.CompleteResearch(PlayerSlot.P1, "parthian_tactics");
            Assert.AreEqual(2, _p1.TechEffects.GetVsUnitBonus("horse_archer", "spearman"));
            Assert.GreaterOrEqual(hArcher.EffectiveArmor, hArcher.Armor + 2);
        }

        [Test]
        public void ChurchAndFortificationTechs_BoostGarrisonHeal_Walls_Towers_Castles_AndSappers()
        {
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            _tm.CompleteResearch(PlayerSlot.P1, "age_3");
            _tm.CompleteResearch(PlayerSlot.P1, "age_4");

            var tc = SpawnBuilding("town_center");
            var wall = SpawnBuilding("wall");
            var gate = SpawnBuilding("wall_door");
            var tower = SpawnBuilding("watch_tower");
            var castle = SpawnBuilding("castle");
            var worker = SpawnUnit("worker", UnitRole.Worker);

            // Garrison healing + Herbal Medicine (4x)
            worker.TakeDamage(20);
            int damagedHp = worker.CurrentHp;
            var garrison = tc.GetComponent<BuildingGarrison>();
            Assert.IsTrue(garrison.GarrisonUnit(worker));
            _tm.CompleteResearch(PlayerSlot.P1, "herbal_medicine");
            garrison.TickHealing(1.0f); // 1.5 * 4 = 6 HP healed in 1s
            Assert.AreEqual(damagedHp + 6, worker.CurrentHp);

            // Fortified Wall boosts both Wall (+1000 HP, +2 Armor) and Gate (+1250 HP, +2 Armor)
            int wallBefore = wall.MaxHp;
            int gateBefore = gate.MaxHp;
            _tm.CompleteResearch(PlayerSlot.P1, "fortified_wall");
            Assert.AreEqual(wallBefore + 1000, wall.MaxHp);
            Assert.AreEqual(gateBefore + 1250, gate.MaxHp);

            // Guard Tower + Fortified Outpost
            int towerBefore = tower.MaxHp;
            _tm.CompleteResearch(PlayerSlot.P1, "guard_tower");
            _tm.CompleteResearch(PlayerSlot.P1, "fortified_outpost");
            Assert.AreEqual(towerBefore + 900, tower.MaxHp);
            Assert.AreEqual(6, _p1.TechEffects.GetBuildingAttackBonus("watch_tower"));
            Assert.AreEqual(1.0f, _p1.TechEffects.GetBuildingRangeBonus("watch_tower"), 0.001f);

            // Castle Star Fort + Sappers (+15 worker demolition) + Conscription
            int castleBefore = castle.MaxHp;
            _tm.CompleteResearch(PlayerSlot.P1, "star_fort");
            _tm.CompleteResearch(PlayerSlot.P1, "sappers");
            _tm.CompleteResearch(PlayerSlot.P1, "conscription");
            Assert.AreEqual(castleBefore + 1500, castle.MaxHp);
            Assert.AreEqual(15, _p1.TechEffects.GetBuildingAssaultBonus("worker", UnitRole.Worker, ArmorClass.Worker));
            Assert.Greater(_p1.TechEffects.MilitaryTrainSpeedMultiplier, 1.20f);
        }

        [Test]
        public void ProgressiveTechChains_AndAllCuratedIconsAndTurkishNames_ResolveCleanly()
        {
            // Verify Blacksmith 15 techs collapse cleanly into 5 progressive slots at any point in time
            var smithDef = GameDatabase.Building("blacksmith");
            var researched = new HashSet<string>();
            int visibleAtStart = smithDef.researches.Count(t => ActionGridUI.ShouldDisplayTechInChain(t, smithDef.researches, researched.Contains));
            Assert.AreEqual(5, visibleAtStart, "Blacksmith shows exactly 5 Tier-1 lines initially");

            researched.Add("forging");
            Assert.IsFalse(ActionGridUI.ShouldDisplayTechInChain("forging", smithDef.researches, researched.Contains));
            Assert.IsTrue(ActionGridUI.ShouldDisplayTechInChain("iron_casting", smithDef.researches, researched.Contains));
            Assert.IsFalse(ActionGridUI.ShouldDisplayTechInChain("blast_furnace", smithDef.researches, researched.Contains));

            // Every Age 1..4, every building, and every researchable tech in buildings.json has a valid Sprite & Turkish UI name
            for (int age = 1; age <= 4; age++)
            {
                Assert.IsNotNull(UiIconCatalog.GetAge(age), $"Missing Age {age} icon");
            }

            foreach (var b in GameDatabase.Buildings)
            {
                Assert.IsNotNull(UiIconCatalog.GetBuilding(b.id), $"Missing curated building icon for {b.id}");
                Assert.IsTrue(UiNames.TryName(b.id, out string trB) && !string.IsNullOrEmpty(trB), $"Missing Turkish building name for {b.id}");

                if (b.researches == null) continue;
                foreach (var tid in b.researches)
                {
                    Assert.IsNotNull(UiIconCatalog.GetTech(tid), $"Missing curated tech icon for {b.id}/{tid}");
                    Assert.IsTrue(UiNames.TryName(tid, out string trT) && !string.IsNullOrEmpty(trT), $"Missing Turkish tech name for {tid}");
                }
            }
        }
    }
}
