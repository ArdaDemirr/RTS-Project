using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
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
    /// <summary>
    /// The worker's Tactical HUD build menu (ActionGridUI, 12 slots, Ekonomi/Askeri tabs) lists Farm and Stable
    /// with Turkish names, grid hotkeys and buildings.json costs, and the scene catalog fits the 12-slot pages.
    /// </summary>
    public class WorkerBuildMenuTests
    {
        const string MainScene = "Assets/_Project/Scenes/map_childroom.unity";
        const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags PrivStatic = BindingFlags.NonPublic | BindingFlags.Static;

        readonly List<GameObject> _objects = new List<GameObject>();
        SelectionManager _prevSel;
        BuildingPlacementManager _prevBpm;
        PlayerSlot _prevLocal;
        ActionGridUI _grid;
        BuildingPlacementManager _bpm;
        TextMeshProUGUI[] _hotkeys, _titles, _costs;

        GameObject New(string name) { var go = new GameObject(name); _objects.Add(go); return go; }

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            _prevLocal = GameAuthority.LocalSlot;
            GameAuthority.LocalSlot = PlayerSlot.P1;

            var selField = typeof(SelectionManager).GetField("_instance", PrivStatic);
            _prevSel = (SelectionManager)selField.GetValue(null);
            var sm = New("Test_SelectionManager").AddComponent<SelectionManager>();
            selField.SetValue(null, sm);

            var bpmProp = typeof(BuildingPlacementManager).GetProperty("Instance");
            _prevBpm = BuildingPlacementManager.Instance;
            _bpm = New("Test_BPM").AddComponent<BuildingPlacementManager>();
            bpmProp.SetValue(null, _bpm);
            _bpm.SetupFinalBuildingCatalog();   // the same catalog the scene was baked from (incl. farm=C, stable=S)

            _grid = New("Test_ActionGrid").AddComponent<ActionGridUI>();
            _hotkeys = new TextMeshProUGUI[12]; _titles = new TextMeshProUGUI[12]; _costs = new TextMeshProUGUI[12];
            for (int i = 0; i < 12; i++)
            {
                var slot = New("Slot_" + i);
                var bg = slot.AddComponent<Image>();
                var btn = slot.AddComponent<Button>();
                _hotkeys[i] = New("Hk" + i).AddComponent<TextMeshProUGUI>();
                _titles[i] = New("Title" + i).AddComponent<TextMeshProUGUI>();
                _costs[i] = New("Cost" + i).AddComponent<TextMeshProUGUI>();
                _grid.BindSlot(i, btn, bg, _hotkeys[i], _titles[i], _costs[i]);
            }
            _grid.BindTabs(New("Tabs"), New("Eco").AddComponent<Button>(), New("Mil").AddComponent<Button>(),
                New("TabTitle").AddComponent<TextMeshProUGUI>());

            var worker = New("Test_Worker");
            var sel = worker.AddComponent<Emberfront.Gameplay.Selectable>();
            worker.AddComponent<Unit>().Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 4.5f, PlayerSlot.P1);
            sm.SelectUnit(sel);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
            typeof(SelectionManager).GetField("_instance", PrivStatic).SetValue(null, _prevSel);
            typeof(BuildingPlacementManager).GetProperty("Instance").SetValue(null, _prevBpm);
            GameAuthority.LocalSlot = _prevLocal;
        }

        int SlotOf(string title)
        {
            for (int i = 0; i < 12; i++) if (_titles[i].text == title) return i;
            return -1;
        }

        [Test]
        public void EconomyTab_ShowsFarm_OnC_WithJsonCost()
        {
            _grid.SetWorkerTab(0);
            int i = SlotOf("Çiftlik");
            Assert.GreaterOrEqual(i, 0, "Farm (Çiftlik) missing from the Ekonomi page");
            Assert.AreEqual("[C]", _hotkeys[i].text);
            StringAssert.Contains("60 Odun", _costs[i].text);
        }

        [Test]
        public void MilitaryTab_ShowsStable_OnS_WithJsonCost()
        {
            _grid.SetWorkerTab(1);
            int i = SlotOf("Ahır");
            Assert.GreaterOrEqual(i, 0, "Stable (Ahır) missing from the Askeri page");
            Assert.AreEqual("[S]", _hotkeys[i].text);
            StringAssert.Contains("175 Odun", _costs[i].text);
        }

        ActionSlotData StableSlot()
        {
            _grid.SetWorkerTab(1);
            int i = SlotOf("Ahır");
            Assert.GreaterOrEqual(i, 0);
            var slotData = (object[])typeof(ActionGridUI).GetField("_slotData", Priv).GetValue(_grid);
            return (ActionSlotData)slotData[i];
        }

        [Test]
        public void StableSlot_BlockedWithoutBarracksAndAge2_EnabledOnceBarracksAndAge2Exist()
        {
            // rich player so only the prerequisites (buildings.json: stable requires Age 2 + barracks) decide
            var ps = New("Test_PlayerState_P1").AddComponent<PlayerState>();
            ps.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), 0, 50);

            var data = StableSlot();
            Assert.IsFalse(data.IsEnabled, "stable needs Age 2 and a completed barracks");
            Assert.AreEqual("S", data.HotkeyText);

            var unfinished = New("Test_Barracks_Site").AddComponent<Building>();
            unfinished.Initialize("barracks", "Barracks", 1200, new Vector2Int(5, 5));
            unfinished.SetOwner(PlayerSlot.P1);
            typeof(Building).GetField("isConstructed", Priv).SetValue(unfinished, false);
            ps.SetAge(2);
            Assert.IsFalse(StableSlot().IsEnabled, "a barracks under construction does not unlock the stable");

            typeof(Building).GetField("isConstructed", Priv).SetValue(unfinished, true);
            data = StableSlot();
            Assert.IsTrue(data.IsEnabled, "stable is clickable once player is Age 2 and a barracks is finished");
            Assert.AreEqual("S", data.HotkeyText);
        }

        [Test]
        public void SceneCatalog_EachPageFitsTheTwelveSlotGrid_FarmEconomy_StableMilitary()
        {
            string scene = File.ReadAllText(MainScene);
            var counts = new Dictionary<string, int>();
            string farmCat = null, stableCat = null;
            foreach (Match m in Regex.Matches(scene, @"- buildingId: (\S+)[\s\S]*?category: (\S+)"))
            {
                string id = m.Groups[1].Value, cat = m.Groups[2].Value;
                counts[cat] = counts.TryGetValue(cat, out var c) ? c + 1 : 1;
                if (id == "farm") farmCat = cat;
                if (id == "stable") stableCat = cat;
            }
            Assert.AreEqual("Economy", farmCat);
            Assert.AreEqual("Military", stableCat);
            foreach (var kv in counts)
                Assert.LessOrEqual(kv.Value, 12, $"{kv.Key} page has {kv.Value} entries; ActionGridUI shows only 12");
        }
    }
}
