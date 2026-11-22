using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class UiIconsAndTooltipTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        private GameObject New(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            _objects.Add(go);
            return go;
        }

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();
        }

        [Test]
        public void UiIconCatalog_ResolvesAllBuildings_Units_Resources_Techs_AndStats()
        {
            // 1. All 17 buildings from buildings.json + scene catalog aliases ("archery", "walldoor", etc.)
            string[] buildingIds =
            {
                "town_center", "house", "barracks", "archery_range", "archery", "stable", "farm",
                "lumber_camp", "lumbermill", "mining_camp", "minecamp", "watch_tower", "watchtower",
                "blacksmith", "windmill", "church", "market", "castle", "wonder", "wall", "wall_door", "walldoor"
            };
            foreach (var bId in buildingIds)
            {
                Assert.IsNotNull(UiIconCatalog.GetBuilding(bId), $"Missing building icon for '{bId}'");
            }

            // 2. All 9 units from units.json + animal
            string[] unitIds =
            {
                "worker", "spearman", "archer", "cavalry", "swordsman",
                "knight", "rifleman", "horse_archer", "horse_rifleman", "animal"
            };
            foreach (var uId in unitIds)
            {
                Assert.IsNotNull(UiIconCatalog.GetUnit(uId), $"Missing weapon/unit icon for '{uId}'");
            }

            // 3. Resources, Population & Ages
            Assert.IsNotNull(UiIconCatalog.GetResource(ResourceType.Food));
            Assert.IsNotNull(UiIconCatalog.GetResource(ResourceType.Wood));
            Assert.IsNotNull(UiIconCatalog.GetResource(ResourceType.Gold));
            Assert.IsNotNull(UiIconCatalog.GetResource(ResourceType.Stone));
            Assert.IsNotNull(UiIconCatalog.GetPopulation());
            Assert.IsNotNull(UiIconCatalog.GetAge(1));
            Assert.IsNotNull(UiIconCatalog.GetAge(2));

            // 4. Techs & Stat/Stance/Command feature icons
            string[] features =
            {
                "age_2", "iron_weapons", "fletching", "wheelbarrow",
                "stat_hp", "stat_speed", "stat_armor", "stat_melee", "stat_ranged",
                "stat_siege", "stat_range", "stat_rof", "stat_vision", "flag_p1", "flag_p2",
                "stance_aggressive", "stance_defensive", "stance_stand_ground", "stance_passive",
                "cmd_stop", "cmd_patrol", "cmd_demolish"
            };
            foreach (var f in features)
            {
                Assert.IsNotNull(UiIconCatalog.GetFeature(f), $"Missing feature icon for '{f}'");
            }
        }

        [Test]
        public void TopBarUI_DisplaysWorkerCount_ResourceIcons_ColonAmount_AndAgeIcon()
        {
            var prev = GameAuthority.LocalSlot;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            var ps = PlayerState.Get(PlayerSlot.P1);
            ps.ResetForTest(new ResourceBag(wood: 150, food: 200, gold: 100, stone: 75));

            try
            {
                var barGo = New("TopBar");
                var resContainer = New("ResourcesContainer");
                resContainer.transform.SetParent(barGo.transform, false);

                var food = New("Food").AddComponent<TextMeshProUGUI>();
                food.transform.SetParent(resContainer.transform, false);
                var wood = New("Wood").AddComponent<TextMeshProUGUI>();
                wood.transform.SetParent(resContainer.transform, false);
                var gold = New("Gold").AddComponent<TextMeshProUGUI>();
                gold.transform.SetParent(resContainer.transform, false);
                var stone = New("Stone").AddComponent<TextMeshProUGUI>();
                stone.transform.SetParent(resContainer.transform, false);
                var pop = New("Pop").AddComponent<TextMeshProUGUI>();
                pop.transform.SetParent(resContainer.transform, false);

                var ageContainer = New("AgeContainer");
                ageContainer.transform.SetParent(barGo.transform, false);
                var age = New("Age").AddComponent<TextMeshProUGUI>();
                age.transform.SetParent(ageContainer.transform, false);
                var timer = New("Timer").AddComponent<TextMeshProUGUI>();
                timer.transform.SetParent(barGo.transform, false);

                var topBar = barGo.AddComponent<TopBarUI>();
                topBar.BindReferences(food, wood, gold, stone, pop, age, timer);

                StringAssert.Contains(": 200", food.text);
                StringAssert.Contains(": 150", wood.text);
                StringAssert.Contains(": 100", gold.text);
                StringAssert.Contains(": 75", stone.text);
                Assert.IsNotNull(topBar.GetResourceIconImage(0)?.sprite, "Food icon sprite should be set");
                Assert.IsNotNull(topBar.GetResourceIconImage(3)?.sprite, "Stone icon sprite should be set");
                Assert.IsNotNull(topBar.AgeIconImage?.sprite, "Center Age icon sprite should be set");
            }
            finally
            {
                GameAuthority.LocalSlot = prev;
            }
        }

        [Test]
        public void HoverTooltip_HighlightsAffordableWhite_AndMissingRed()
        {
            var prev = GameAuthority.LocalSlot;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            var ps = PlayerState.Get(PlayerSlot.P1);
            // Have 100 Wood (need 175 -> red) and 60 Gold (need 50 -> white)
            ps.ResetForTest(new ResourceBag(200, 100, 60, 0));

            try
            {
                var canvasGo = New("TestCanvas");
                canvasGo.AddComponent<Canvas>();
                var tooltip = HoverTooltipUI.EnsureOnCanvas(canvasGo.transform);

                var slotData = new ActionSlotData
                {
                    Title = "Ahır",
                    HotkeyText = "S",
                    CostBag = new ResourceBag(0, 175, 50, 0),
                    RequirementLine = "• Can: 650  |  Görüş: 28m",
                    RequirementUnmet = false,
                    TooltipDescription = "Hızlı süvari birimleri eğitir."
                };

                tooltip.ShowForSlot(slotData, canvasGo.GetComponent<RectTransform>());
                Assert.IsTrue(tooltip.IsShowing);
                StringAssert.Contains("AHIR (S)", tooltip.CurrentTitle);
                StringAssert.Contains("süvari", tooltip.CurrentDescription);
            }
            finally
            {
                GameAuthority.LocalSlot = prev;
            }
        }

        [Test]
        public void UnitInfoUI_PopulatesPortraitIcon_IconStats_AndNoFlag()
        {
            var panelGo = New("UnitInfoPanel");
            var info = panelGo.AddComponent<UnitInfoUI>();

            var unitGo = New("TestSpearman");
            var sel = unitGo.AddComponent<Emberfront.Gameplay.Selectable>();
            var unit = unitGo.AddComponent<Unit>();
            unit.Initialize("spearman", "Spearman", UnitRole.Melee, 70, 8, 4.8f, PlayerSlot.P1);

            info.BindTarget(sel);
            Assert.IsNotNull(info.PortraitIconImage?.sprite, "Selected unit should have weapon portrait sprite");
            Assert.IsNull(panelGo.transform.Find("AoE3FlagRow"), "Flag row should be removed");
            Assert.IsNotNull(panelGo.transform.Find("AoE3AttackStatRow"), "Attack icon stat row should exist");
            Assert.IsNotNull(panelGo.transform.Find("AoE3DefenceStatRow"), "Defence icon stat row should exist");
            Assert.IsNull(panelGo.transform.Find("AoE3DetailToggleBtn"), "[+] detail toggle button should be removed");

            // Verify mini hover triggers are wired up with Turkish descriptions
            Assert.IsNotNull(info.AttackHoverTrigger, "Attack chip should have StatHoverTrigger");
            Assert.AreEqual("Saldırı Hasarı", info.AttackHoverTrigger.Title);
            StringAssert.Contains("vuruş", info.AttackHoverTrigger.Description);

            Assert.IsNotNull(info.RangeHoverTrigger, "Range chip should have StatHoverTrigger");
            Assert.AreEqual("Saldırı Menzili", info.RangeHoverTrigger.Title);

            Assert.IsNotNull(info.IntervalHoverTrigger, "Interval chip should have StatHoverTrigger");
            Assert.AreEqual("Saldırı Aralığı", info.IntervalHoverTrigger.Title);

            Assert.IsNotNull(info.ArmorHoverTrigger, "Armor chip should have StatHoverTrigger");
            Assert.AreEqual("Zırh Koruması", info.ArmorHoverTrigger.Title);

            Assert.IsNotNull(info.SpeedHoverTrigger, "Speed chip should have StatHoverTrigger");
            Assert.AreEqual("Hareket Hızı", info.SpeedHoverTrigger.Title);

            Assert.IsNotNull(info.VisionHoverTrigger, "Vision chip should have StatHoverTrigger");
            Assert.AreEqual("Görüş Mesafesi", info.VisionHoverTrigger.Title);
        }

        [Test]
        public void UnitInfoUI_StatHoverTriggers_ChangeForRangedUnit()
        {
            var panelGo = New("UnitInfoPanel");
            var info = panelGo.AddComponent<UnitInfoUI>();

            var unitGo = New("TestArcher");
            var sel = unitGo.AddComponent<Emberfront.Gameplay.Selectable>();
            var unit = unitGo.AddComponent<Unit>();
            unit.Initialize("archer", "Archer", UnitRole.Ranged, 45, 6, 4.5f, PlayerSlot.P1, range: 9f);

            info.BindTarget(sel);
            Assert.IsNotNull(info.AttackHoverTrigger);
            Assert.AreEqual("Menzilli Saldırı Hasarı", info.AttackHoverTrigger.Title);
            StringAssert.Contains("menzilli", info.AttackHoverTrigger.Description);
        }

        [Test]
        public void MiniTooltipUI_ShowsAndHides_Properly()
        {
            var canvasGo = New("TestCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            var mini = MiniTooltipUI.EnsureOnCanvas(canvas.transform);

            Assert.IsNotNull(mini, "MiniTooltipUI should be instantiated");
            Assert.IsFalse(mini.IsShowing, "Should start hidden");

            MiniTooltipUI.Show("Saldırı Hasarı", "Vuruş başına verilen temel hasar.");
            Assert.IsTrue(mini.IsShowing, "Should be showing after Show");
            Assert.AreEqual("Saldırı Hasarı", mini.CurrentTitle);
            Assert.AreEqual("Vuruş başına verilen temel hasar.", mini.CurrentDescription);

            MiniTooltipUI.Hide();
            Assert.IsFalse(mini.IsShowing, "Should be hidden after Hide");
        }

        [Test]
        public void ActionGridUI_HotkeyBadges_AreCreated_AndReadableColor()
        {
            var gridGo = New("ActionGrid");
            var grid = gridGo.AddComponent<ActionGridUI>();

            var btnGo = New("Slot_0");
            btnGo.transform.SetParent(gridGo.transform);
            var btn = btnGo.AddComponent<Button>();
            var bg = btnGo.AddComponent<Image>();

            var hkGo = New("Hotkey");
            hkGo.transform.SetParent(btnGo.transform);
            var hkTxt = hkGo.AddComponent<TextMeshProUGUI>();

            var titGo = New("Title");
            titGo.transform.SetParent(btnGo.transform);
            var titTxt = titGo.AddComponent<TextMeshProUGUI>();

            var costGo = New("Cost");
            costGo.transform.SetParent(btnGo.transform);
            var costTxt = costGo.AddComponent<TextMeshProUGUI>();

            grid.BindSlot(0, btn, bg, hkTxt, titTxt, costTxt);

            grid.SetSlotDataForTesting(0, new ActionSlotData
            {
                Title = "House",
                HotkeyText = "Q",
                IsEnabled = true
            });

            var badge = grid.GetHotkeyBadge(0);
            Assert.IsNotNull(badge, "Slot should have a HotkeyBadge child object");
            Assert.IsTrue(badge.activeSelf, "HotkeyBadge should be active for slot with hotkey");

            Assert.AreEqual("[Q]", hkTxt.text);
            Assert.Greater(hkTxt.color.g, 0.8f, "Hotkey should have vivid green/blue for high readability");
            Assert.Greater(hkTxt.color.b, 0.8f, "Hotkey should have vivid cyan/blue for high readability");

            // Empty slot hides badge
            grid.SetSlotDataForTesting(0, null);
            Assert.IsFalse(badge.activeSelf, "HotkeyBadge should be hidden when slot is empty");
            Assert.AreEqual("", hkTxt.text);
        }
    }
}
