using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class UnitsHealAndAutoReseedTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private PlayerState _p1;
        private PlayerState _p2;
        private TechManager _tm;
        private MosqueHealService _healSvc;

        [SetUp]
        public void SetUp()
        {
            GameDatabase.LoadAll();
            PlayerState.ResetAll();
            CommandExecutor.ResetForTests();
            GameAuthority.LocalSlot = PlayerSlot.P1;

            var p1Go = Track(new GameObject("TestPlayer_P1"));
            _p1 = p1Go.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(2000, 2000, 2000, 2000), initialPop: 0, initialCap: 50);

            _p2 = PlayerState.Get(PlayerSlot.P2);
            if (_p2 != null) Track(_p2.gameObject);
            _p2.ResetForTest(new ResourceBag(2000, 2000, 2000, 2000), initialPop: 0, initialCap: 50);

            var tmGo = Track(new GameObject("TestTechManager"));
            _tm = tmGo.AddComponent<TechManager>();
            _tm.ResetForTest(PlayerSlot.P1);
            _tm.ResetForTest(PlayerSlot.P2);

            _healSvc = MosqueHealService.EnsureExists();
            Track(_healSvc.gameObject);
            _healSvc.ResetForTest();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null) Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
            PlayerState.ResetAll();
            CommandExecutor.ResetForTests();
        }

        private GameObject Track(GameObject go)
        {
            if (go != null && !_spawned.Contains(go)) _spawned.Add(go);
            return go;
        }

        private Building SpawnBuilding(string id, PlayerSlot owner = PlayerSlot.P1, bool constructed = true)
        {
            var def = GameDatabase.Building(id);
            var go = Track(new GameObject($"TestB_{id}"));
            go.AddComponent<BoxCollider>().size = new Vector3(def.size[0], 3f, def.size[1]);

            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);

            var b = go.AddComponent<Building>();
            b.SetOwner(owner);
            b.Initialize(id, def.name, def.hp, new Vector2Int(def.size[0], def.size[1]));
            b.SetConstructionProgress(constructed ? 1f : 0f);
            b.ApplyAgeAndTechStats();
            return b;
        }

        private Unit SpawnUnit(string id, UnitRole role, Vector3 pos, PlayerSlot owner = PlayerSlot.P1)
        {
            var def = GameDatabase.Unit(id);
            var go = Track(new GameObject($"TestU_{id}"));
            go.transform.position = pos;
            var u = go.AddComponent<Unit>();
            int curAge = PlayerState.Get(owner)?.Age ?? 1;
            ArmorClass? ac = System.Enum.TryParse<ArmorClass>(def.armor_class, true, out var parsed) ? parsed : (ArmorClass?)null;
            u.Initialize(id, def.name, role, def.GetHpForAge(curAge), def.GetDamageForAge(curAge), def.speed, owner, def.range, def.attack_interval, def.GetArmorForAge(curAge), ac);
            return u;
        }

        [Test]
        public void TurkishNames_AndAllUnitMosqueAndAbilityIcons_AreCuratedCleanly()
        {
            UiIconCatalog.ClearCache();

            Assert.AreEqual("Kılıçlı", UiNames.UnitName("swordsman"));
            Assert.AreEqual("Cami", UiNames.BuildingName("church"));
            Assert.IsNotNull(UiIconCatalog.GetBuilding("church"), "Cami (Mosque) icon must load");
            Assert.IsNotNull(UiIconCatalog.GetFeature("area_heal"), "Cami Q area_heal icon must load");
            Assert.IsNotNull(UiIconCatalog.GetFeature("auto_reseed"), "Windmill/Farm auto_reseed icon must load");

            string[] allUnitIcons = { "worker", "spearman", "archer", "cavalry", "swordsman", "knight", "rifleman", "horse_archer", "horse_rifleman", "animal" };
            foreach (var uid in allUnitIcons)
            {
                Assert.IsNotNull(UiIconCatalog.GetUnit(uid), $"Missing unit icon for '{uid}'");
            }
        }

        [Test]
        public void AllUnits_ScaleAcrossFourAges_AndWorldResourcesAreBalanced()
        {
            var worker = SpawnUnit("worker", UnitRole.Worker, Vector3.zero);
            var spear = SpawnUnit("spearman", UnitRole.Melee, new Vector3(2f, 0f, 0f));

            Assert.AreEqual(40, worker.MaxHp);
            Assert.AreEqual(65, spear.MaxHp);
            Assert.AreEqual(7, spear.AttackDamage);

            // Damage spearman by 15 HP (50/65) before Age II -> should gain positive +15 HP delta (65/80)
            spear.TakeDamage(15);
            Assert.AreEqual(50, spear.CurrentHp);

            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            Assert.AreEqual(45, worker.MaxHp);
            Assert.AreEqual(4, worker.AttackDamage);
            Assert.AreEqual(80, spear.MaxHp);
            Assert.AreEqual(65, spear.CurrentHp, "Living damaged unit gains positive Age-Up HP delta");
            Assert.AreEqual(9, spear.AttackDamage);
            Assert.AreEqual(1, spear.Armor);

            _tm.CompleteResearch(PlayerSlot.P1, "age_3");
            _tm.CompleteResearch(PlayerSlot.P1, "age_4");
            Assert.AreEqual(55, worker.MaxHp);
            Assert.AreEqual(110, spear.MaxHp);
            Assert.AreEqual(13, spear.AttackDamage);
            Assert.AreEqual(2, spear.Armor);

            // Dragoon (horse_rifleman) anti-cavalry counter multiplier
            Assert.AreEqual(1.5f, GameDatabase.Multiplier("horse_rifleman", ArmorClass.Cavalry), 0.001f);

            // World resource longevity checks
            Assert.IsTrue(GameDatabase.TryGetResourceNode("tree", out var tree) && tree.amount == 250);
            Assert.IsTrue(GameDatabase.TryGetResourceNode("food_carcass", out var carcass) && carcass.amount == 350);
            Assert.IsTrue(GameDatabase.TryGetResourceNode("gold_mine", out var gold) && gold.amount == 1600);
            Assert.IsTrue(GameDatabase.TryGetResourceNode("stone_mine", out var stone) && stone.amount == 1200);
            Assert.IsTrue(GameDatabase.TryGetResourceNode("farm_field", out var farm) && farm.amount == 250);
        }

        [Test]
        public void WallAndGateVisuals_StayWoodenOnAgeUp_AndSwapToStoneOnlyWhenFortifiedWallResearched()
        {
            var stoneSource = Track(new GameObject("StoneWallSource"));
            var srcVis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            srcVis.name = "Visual";
            Object.DestroyImmediate(srcVis.GetComponent<Collider>());
            srcVis.transform.SetParent(stoneSource.transform, false);

            var wall = SpawnBuilding("wall");
            var gate = SpawnBuilding("wall_door");
            var wallVis = wall.GetComponent<BuildingAgeVisuals>();
            var gateVis = gate.GetComponent<BuildingAgeVisuals>();
            wallVis.SetAgePrefabs(stoneSource);
            gateVis.SetAgePrefabs(stoneSource);
            wallVis.RefreshVisualForCurrentAge();
            gateVis.RefreshVisualForCurrentAge();

            // Verify Fortified Wall is gated to Age II with Wood + Stone cost
            var fwDef = GameDatabase.Tech("fortified_wall");
            Assert.AreEqual(2, fwDef.requires_age);
            Assert.AreEqual(150, fwDef.CostBag.Wood);
            Assert.AreEqual(100, fwDef.CostBag.Stone);

            // Advancing to Age II alone MUST NOT swap wooden walls/gates to stone!
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            Assert.IsNull(wallVis.DynamicVisualInstance, "Wall must stay wooden in Age II before Fortified Wall is researched");
            Assert.IsNull(gateVis.DynamicVisualInstance, "Gate must stay wooden in Age II before Fortified Wall is researched");

            // Researching Fortified Wall on one wall upgrades ALL existing walls and gates to Stone!
            Assert.IsTrue(_tm.CanResearch(PlayerSlot.P1, "fortified_wall", wall, out string reason), reason);
            _tm.CompleteResearch(PlayerSlot.P1, "fortified_wall");

            Assert.IsNotNull(wallVis.DynamicVisualInstance, "Wall transforms to Stone visual on Fortified Wall");
            Assert.IsNotNull(gateVis.DynamicVisualInstance, "Gate transforms to Stone visual on Fortified Wall");

            // Newly built wall after Fortified Wall also starts as Stone immediately
            var laterWall = SpawnBuilding("wall");
            var laterVis = laterWall.GetComponent<BuildingAgeVisuals>();
            laterVis.SetAgePrefabs(stoneSource);
            laterVis.RefreshVisualForCurrentAge();
            Assert.IsNotNull(laterVis.DynamicVisualInstance, "Future walls also use Stone visual once Fortified Wall is researched");
        }

        [Test]
        public void MosqueAreaHeal_QSlot_HealsFriendlyUnitsOverTwoSeconds_ChargesGold_AndEnforcesCooldown()
        {
            var mosque = SpawnBuilding("church");
            Vector3 healCenter = new Vector3(20f, 0f, 20f);

            var ally1 = SpawnUnit("knight", UnitRole.Cavalry, healCenter + new Vector3(2f, 0f, 0f), PlayerSlot.P1);
            var ally2 = SpawnUnit("swordsman", UnitRole.Melee, healCenter + new Vector3(-4f, 0f, 3f), PlayerSlot.P1);
            var allyFar = SpawnUnit("swordsman", UnitRole.Melee, healCenter + new Vector3(25f, 0f, 0f), PlayerSlot.P1);
            var enemyInCircle = SpawnUnit("knight", UnitRole.Cavalry, healCenter + new Vector3(1f, 0f, 1f), PlayerSlot.P2);

            ally1.TakeDamage(100);
            ally2.TakeDamage(50);
            allyFar.TakeDamage(50);
            enemyInCircle.TakeDamage(100);

            int ally1Start = ally1.CurrentHp;
            int ally2Start = ally2.CurrentHp;
            int allyFarStart = allyFar.CurrentHp;
            int enemyStart = enemyInCircle.CurrentHp;
            int goldBefore = _p1.Gold;

            // Round-trip command through CommandCodec to verify MP binary codec
            var rawCmd = new CastAreaHealCommand { Issuer = PlayerSlot.P1, Building = EntityRegistry.IdOf(mosque), Center = healCenter };
            var decoded = (CastAreaHealCommand)CommandCodec.Decode(CommandCodec.Encode(rawCmd));
            decoded.Issuer = PlayerSlot.P1;

            var res = CommandExecutor.Execute(decoded);
            Assert.IsTrue(res.Ok, res.Message);
            Assert.AreEqual(goldBefore - MosqueHealService.GoldCost, _p1.Gold, "Gold cost deducted on cast");
            Assert.Greater(_healSvc.GetRemainingCooldown(PlayerSlot.P1), 20f, "Cooldown started");

            // Immediate pulse 1 applied (+20 HP), zone active for 2.0s
            Assert.AreEqual(ally1Start + 20, ally1.CurrentHp);
            Assert.AreEqual(1, _healSvc.ActiveZoneCount);

            // Second cast while on cooldown must be rejected without charging gold
            var resCooldown = CommandExecutor.Execute(decoded);
            Assert.IsFalse(resCooldown.Ok, "Cannot cast again while on cooldown");
            Assert.AreEqual(goldBefore - MosqueHealService.GoldCost, _p1.Gold);

            // Advance full 2.0s duration -> remaining 3 pulses complete (+80 HP total, clamped to MaxHp)
            _healSvc.Tick(1.0f);
            _healSvc.Tick(1.0f);

            Assert.AreEqual(0, _healSvc.ActiveZoneCount, "2-second heal zone finishes cleanly after 2.0s");
            Assert.AreEqual(ally1Start + MosqueHealService.TotalHealAmount, ally1.CurrentHp);
            Assert.AreEqual(ally2.MaxHp, ally2.CurrentHp, "Clamped cleanly at MaxHp");
            Assert.AreEqual(allyFarStart, allyFar.CurrentHp, "Unit outside 9m circle is not healed");
            Assert.AreEqual(enemyStart, enemyInCircle.CurrentHp, "Enemy unit inside circle is not healed");
        }

        [Test]
        public void FarmAutoReseed_Spends60WoodAndRefillsWithWindmillBonusWithoutDestroyingFarm()
        {
            var farm = SpawnBuilding("farm");
            var fieldGo = new GameObject("FarmField");
            fieldGo.transform.SetParent(farm.transform, false);
            fieldGo.AddComponent<BoxCollider>().size = new Vector3(4f, 0.6f, 4f);
            var node = fieldGo.AddComponent<ResourceNode>();
            node.Initialize("farm_field", ResourceType.Food, 250, 0.64f, infinite: false);

            // Research Horse Collar (+100 Farm Food -> 350 total)
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            _tm.CompleteResearch(PlayerSlot.P1, "horse_collar");
            Assert.AreEqual(350, node.CurrentAmount);

            // Enable Auto-Reseed via networked SetAutoReseedCommand
            var toggleCmd = (SetAutoReseedCommand)CommandCodec.Decode(CommandCodec.Encode(new SetAutoReseedCommand { Enabled = true }));
            toggleCmd.Issuer = PlayerSlot.P1;
            Assert.IsTrue(CommandExecutor.Execute(toggleCmd).Ok);
            Assert.IsTrue(_p1.AutoReseedFarms);

            int woodBefore = _p1.Wood;
            int harvested = node.Harvest(350);
            Assert.AreEqual(350, harvested);
            Assert.IsTrue(farm != null && !farm.IsDead, "Farm must NOT be destroyed when Auto-Reseed succeeds");
            Assert.IsFalse(node.IsDepleted, "Farm field must be immediately reseeded");
            Assert.AreEqual(350, node.CurrentAmount, "Reseeded farm includes Windmill tech bonus (250 + 100)");
            Assert.AreEqual(woodBefore - 60, _p1.Wood, "Auto-Reseed spends exact 60 Wood farm cost");

            // Drain Wood below 60 -> next depletion gracefully falls back to destroying the farm
            _p1.TrySpendResources(new ResourceBag(_p1.Wood - 10, 0, 0, 0));
            Assert.AreEqual(10, _p1.Wood);
            node.Harvest(350);
            Assert.IsTrue(farm == null, "When wood < 60, depleted farm collapses normally");
        }

        [Test]
        public void TechQueueSync_BlocksSameTechAcrossTwoBuildingsOfSamePlayer_UntilCancelled()
        {
            _tm.CompleteResearch(PlayerSlot.P1, "age_2");
            var barracksA = SpawnBuilding("barracks", PlayerSlot.P1);
            var barracksB = SpawnBuilding("barracks", PlayerSlot.P1);
            var enemyBarracks = SpawnBuilding("barracks", PlayerSlot.P2);

            var qA = barracksA.GetComponent<ProductionQueue>();
            var qB = barracksB.GetComponent<ProductionQueue>();
            var qEnemy = enemyBarracks.GetComponent<ProductionQueue>();

            Assert.IsTrue(qA.CanResearch("supplies", out _));
            Assert.IsTrue(qB.CanResearch("supplies", out _));

            // Queueing 'supplies' in Barracks A must immediately block Barracks B from queueing it too
            Assert.IsTrue(qA.EnqueueResearch("supplies"));
            Assert.IsTrue(ProductionQueue.IsTechQueuedByPlayer(PlayerSlot.P1, "supplies"));
            Assert.IsFalse(qB.CanResearch("supplies", out string reason), "Second Barracks must not double-queue same tech");
            StringAssert.Contains("queue", reason.ToLowerInvariant());

            // Enemy P2 can still research 'supplies' independently
            _tm.CompleteResearch(PlayerSlot.P2, "age_2");
            Assert.IsTrue(qEnemy.CanResearch("supplies", out _), "Enemy player is unaffected by P1's queue");

            // Cancelling in Barracks A immediately unlocks Barracks B
            Assert.IsTrue(qA.Cancel(0));
            Assert.IsFalse(ProductionQueue.IsTechQueuedByPlayer(PlayerSlot.P1, "supplies"));
            Assert.IsTrue(qB.CanResearch("supplies", out _), "Cancelling in Barracks A unlocks Barracks B");
        }

        [Test]
        public void MosqueHealService_BeginTargeting_CreatesCursorRingWithoutMissingComponentException()
        {
            var mosque = SpawnBuilding("church", PlayerSlot.P1);
            Assert.DoesNotThrow(() => _healSvc.BeginTargeting(mosque));
            Assert.IsTrue(_healSvc.IsTargeting);
            _healSvc.CancelTargeting();
            Assert.IsFalse(_healSvc.IsTargeting);
        }
    }
}
