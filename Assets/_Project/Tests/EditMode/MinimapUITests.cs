using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class MinimapUITests
    {
        private GameObject _canvasGo;
        private MinimapUI _minimap;
        private List<GameObject> _createdObjects;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
            GameAuthority.LocalSlot = PlayerSlot.P1;

            _canvasGo = new GameObject("TestCanvas", typeof(Canvas));
            _createdObjects.Add(_canvasGo);

            var minimapGo = new GameObject("MinimapPanel", typeof(RectTransform), typeof(MinimapUI));
            minimapGo.transform.SetParent(_canvasGo.transform, false);
            _createdObjects.Add(minimapGo);

            var mapDisplayGo = new GameObject("MapDisplay", typeof(RectTransform), typeof(RawImage));
            mapDisplayGo.transform.SetParent(minimapGo.transform, false);

            _minimap = minimapGo.GetComponent<MinimapUI>();
            var fi = typeof(MinimapUI).GetField("mapDisplay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (fi != null) fi.SetValue(_minimap, mapDisplayGo.GetComponent<RawImage>());

            _minimap.EnsureMinimapContainers();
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
            GameAuthority.LocalSlot = PlayerSlot.P1;
        }

        [Test]
        public void MinimapUI_GetPlayerColor_ReturnsCorrectTeamColorsForSlots()
        {
            Color p1 = _minimap.GetPlayerColor(PlayerSlot.P1);
            Color p2 = _minimap.GetPlayerColor(PlayerSlot.P2);

            Assert.AreEqual(_minimap.P1Color, p1);
            Assert.AreEqual(_minimap.P2Color, p2);
            Assert.Greater(p1.b, p1.r, "P1 should be predominantly blue");
            Assert.Greater(p2.r, p2.b, "P2 should be predominantly red");
        }

        [Test]
        public void MinimapUI_UpdateBlips_FriendlyAndEnemyColorsMatchPlayerSlots()
        {
            // Friendly P1 unit & building
            var friendlyGo = new GameObject("FriendlyWorker", typeof(Unit), typeof(Selectable));
            _createdObjects.Add(friendlyGo);
            var uFriendly = friendlyGo.GetComponent<Unit>();
            uFriendly.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 3f, PlayerSlot.P1);

            var friendlyBldGo = new GameObject("FriendlyHouse", typeof(Building), typeof(Selectable));
            _createdObjects.Add(friendlyBldGo);
            var bFriendly = friendlyBldGo.GetComponent<Building>();
            bFriendly.Initialize("house", "House", 300, new Vector2Int(3, 3));
            bFriendly.SetOwner(PlayerSlot.P1);

            // Enemy P2 unit & building
            var enemyGo = new GameObject("EnemySoldier", typeof(Unit), typeof(Selectable));
            _createdObjects.Add(enemyGo);
            var uEnemy = enemyGo.GetComponent<Unit>();
            uEnemy.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 3f, PlayerSlot.P2);

            var enemyBldGo = new GameObject("EnemyBarracks", typeof(Building), typeof(Selectable));
            _createdObjects.Add(enemyBldGo);
            var bEnemy = enemyBldGo.GetComponent<Building>();
            bEnemy.Initialize("barracks", "Barracks", 500, new Vector2Int(4, 4));
            bEnemy.SetOwner(PlayerSlot.P2);

            // Invoke UpdateBlips via reflection
            var mi = typeof(MinimapUI).GetMethod("UpdateBlips", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(mi);
            mi.Invoke(_minimap, null);

            var blipPoolField = typeof(MinimapUI).GetField("_blipPool", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var blipPool = (List<Image>)blipPoolField.GetValue(_minimap);
            Assert.GreaterOrEqual(blipPool.Count, 4);

            // Verify both P1 (blue) and P2 (red) colors exist in the rendered blips
            bool hasP1Color = false;
            bool hasP2Color = false;

            for (int i = 0; i < blipPool.Count; i++)
            {
                if (blipPool[i].gameObject.activeSelf)
                {
                    if (blipPool[i].color == _minimap.P1Color) hasP1Color = true;
                    if (blipPool[i].color == _minimap.P2Color) hasP2Color = true;
                }
            }

            Assert.IsTrue(hasP1Color, "Minimap should contain P1 team color blips for friendly entities");
            Assert.IsTrue(hasP2Color, "Minimap should contain P2 team color blips for enemy entities");
        }

        [Test]
        public void MinimapUI_UpdateBlips_SelectedUnitAndBuilding_RenderWhite()
        {
            var unitGo = new GameObject("SelectedUnit", typeof(Unit), typeof(Selectable));
            _createdObjects.Add(unitGo);
            var unit = unitGo.GetComponent<Unit>();
            unit.Initialize("knight", "Knight", UnitRole.Melee, 120, 15, 4f, PlayerSlot.P1);
            var sel = unitGo.GetComponent<Selectable>();
            sel.Select();

            var bldGo = new GameObject("SelectedBuilding", typeof(Building), typeof(Selectable));
            _createdObjects.Add(bldGo);
            var bld = bldGo.GetComponent<Building>();
            bld.Initialize("town_center", "Town Center", 1500, new Vector2Int(6, 6));
            bld.SetOwner(PlayerSlot.P1);
            var bldSel = bldGo.GetComponent<Selectable>();
            bldSel.Select();

            var mi = typeof(MinimapUI).GetMethod("UpdateBlips", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            mi.Invoke(_minimap, null);

            var blipPoolField = typeof(MinimapUI).GetField("_blipPool", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var blipPool = (List<Image>)blipPoolField.GetValue(_minimap);

            int whiteBlips = 0;
            for (int i = 0; i < blipPool.Count; i++)
            {
                if (blipPool[i].gameObject.activeSelf && blipPool[i].color == Color.white)
                {
                    whiteBlips++;
                }
            }

            Assert.GreaterOrEqual(whiteBlips, 2, "Both selected unit and selected building should render with pure white blips");
        }

        [Test]
        public void MinimapUI_UpdateBlips_GoldAndWoodNodes_RenderYellowAndDarkGreen()
        {
            var goldGo = new GameObject("GoldNode", typeof(ResourceNode), typeof(Selectable));
            _createdObjects.Add(goldGo);
            var goldNode = goldGo.GetComponent<ResourceNode>();
            goldNode.Initialize("gold_mine", ResourceType.Gold, 800, 1.0f);

            var treeGo = new GameObject("TreeNode", typeof(ResourceNode), typeof(Selectable));
            _createdObjects.Add(treeGo);
            var treeNode = treeGo.GetComponent<ResourceNode>();
            treeNode.Initialize("tree", ResourceType.Wood, 100, 1.0f);

            var mi = typeof(MinimapUI).GetMethod("UpdateBlips", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            mi.Invoke(_minimap, null);

            var blipPoolField = typeof(MinimapUI).GetField("_blipPool", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var blipPool = (List<Image>)blipPoolField.GetValue(_minimap);

            bool hasGoldYellow = false;
            bool hasWoodGreen = false;

            for (int i = 0; i < blipPool.Count; i++)
            {
                if (blipPool[i].gameObject.activeSelf)
                {
                    if (blipPool[i].color == _minimap.GoldColor) hasGoldYellow = true;
                    if (blipPool[i].color == _minimap.WoodColor) hasWoodGreen = true;
                }
            }

            Assert.IsTrue(hasGoldYellow, "Minimap should render gold node in yellow");
            Assert.IsTrue(hasWoodGreen, "Minimap should render tree node in dark green");
        }

        [Test]
        public void MinimapUI_UpdateBlips_AnimalUnits_RenderDarkBrown()
        {
            var animalGo = new GameObject("Deer", typeof(Unit), typeof(Selectable), typeof(AnimalAI));
            _createdObjects.Add(animalGo);
            var unit = animalGo.GetComponent<Unit>();
            unit.Initialize("deer", "Deer", UnitRole.Animal, 60, 0, 3.5f, PlayerSlot.None);

            var mi = typeof(MinimapUI).GetMethod("UpdateBlips", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            mi.Invoke(_minimap, null);

            var blipPoolField = typeof(MinimapUI).GetField("_blipPool", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var blipPool = (List<Image>)blipPoolField.GetValue(_minimap);

            bool hasAnimalBrown = false;
            for (int i = 0; i < blipPool.Count; i++)
            {
                if (blipPool[i].gameObject.activeSelf && blipPool[i].color == _minimap.AnimalColor)
                {
                    hasAnimalBrown = true;
                }
            }

            Assert.IsTrue(hasAnimalBrown, "Minimap should render animal herds in dark brown");
        }

        [Test]
        public void MinimapUI_CullingMask_ExcludesDefaultLayer_EliminatesRoomAndTable()
        {
            _minimap.EnsureMinimapCamera();
            var camField = typeof(MinimapUI).GetField("_minimapCamera", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var cam = (Camera)camField.GetValue(_minimap);
            Assert.IsNotNull(cam);

            int mask = cam.cullingMask;
            int defaultBit = 1 << 0; // Layer 0: Default
            int groundBit = 1 << LayerMask.NameToLayer("Ground");

            Assert.AreEqual(0, mask & defaultBit, "Minimap camera cullingMask must NOT include Layer 0 (Default) to eliminate table frame and room floor");
            Assert.AreNotEqual(0, mask & groundBit, "Minimap camera cullingMask must include Ground layer for terrain and fog overlay");
        }

        // ── 3.3 remembered enemy buildings ────────────────────────────────

        private int CountRememberedBlips(Color expected)
        {
            var blipPool = (List<Image>)typeof(MinimapUI).GetField("_blipPool", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_minimap);
            int n = 0;
            for (int i = 0; i < blipPool.Count; i++)
                if (blipPool[i].gameObject.activeSelf && Mathf.Approximately(blipPool[i].color.a, 0.75f)) n++;
            return n;
        }

        private void RunUpdateBlips()
        {
            typeof(MinimapUI).GetMethod("UpdateBlips", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(_minimap, null);
        }

        [Test]
        public void MinimapUI_EnemyBuilding_RememberedGreyedAfterLeavingVision_ForgottenWhenSeenDestroyed()
        {
            var svcGo = new GameObject("TestVisSvc_Minimap", typeof(VisibilityService));
            _createdObjects.Add(svcGo);
            var svc = svcGo.GetComponent<VisibilityService>();
            svc.InitializeForTest(Vector2.zero, new Vector2(384f, 384f), 2f);
            var grid = svc.GridOf(PlayerSlot.P1);

            var bGo = new GameObject("EnemyBarracks", typeof(Building));
            _createdObjects.Add(bGo);
            var b = bGo.GetComponent<Building>();
            b.Initialize("barracks", "Barracks", 500, new Vector2Int(2, 2));
            b.SetOwner(PlayerSlot.P2);
            bGo.transform.position = new Vector3(60f, 0f, 60f);

            // unseen: nothing remembered
            RunUpdateBlips();
            Assert.AreEqual(0, _minimap.RememberedBuildingCount);

            // seen: remembered, drawn in player colour (not greyed)
            grid.BeginRefresh();
            grid.Reveal(new Vector3(60f, 0f, 60f), 10f);
            RunUpdateBlips();
            Assert.AreEqual(1, _minimap.RememberedBuildingCount);
            Assert.AreEqual(0, CountRememberedBlips(Color.grey));

            // leaves vision (Explored): still remembered and drawn greyed
            grid.BeginRefresh();
            RunUpdateBlips();
            Assert.AreEqual(1, _minimap.RememberedBuildingCount);
            Assert.AreEqual(1, CountRememberedBlips(Color.grey), "last-known enemy building must stay on the minimap in explored fog");

            // destroyed while out of sight: still remembered (player does not know)
            Object.DestroyImmediate(bGo);
            RunUpdateBlips();
            Assert.AreEqual(1, _minimap.RememberedBuildingCount);
            Assert.AreEqual(1, CountRememberedBlips(Color.grey));

            // seeing the empty spot: forgotten
            grid.BeginRefresh();
            grid.Reveal(new Vector3(60f, 0f, 60f), 10f);
            RunUpdateBlips();
            Assert.AreEqual(0, _minimap.RememberedBuildingCount);
            Assert.AreEqual(0, CountRememberedBlips(Color.grey));
        }

        [Test]
        public void MinimapUI_EnemyBuilding_DestroyedInFullView_IsForgottenImmediately()
        {
            var svcGo = new GameObject("TestVisSvc_Minimap2", typeof(VisibilityService));
            _createdObjects.Add(svcGo);
            var svc = svcGo.GetComponent<VisibilityService>();
            svc.InitializeForTest(Vector2.zero, new Vector2(384f, 384f), 2f);
            var grid = svc.GridOf(PlayerSlot.P1);

            var bGo = new GameObject("EnemyHouse", typeof(Building));
            _createdObjects.Add(bGo);
            var b = bGo.GetComponent<Building>();
            b.Initialize("house", "House", 200, new Vector2Int(2, 2));
            b.SetOwner(PlayerSlot.P2);
            bGo.transform.position = new Vector3(100f, 0f, 100f);

            grid.BeginRefresh();
            grid.Reveal(new Vector3(100f, 0f, 100f), 10f);
            RunUpdateBlips();
            Assert.AreEqual(1, _minimap.RememberedBuildingCount);

            Object.DestroyImmediate(bGo);
            RunUpdateBlips();
            Assert.AreEqual(0, _minimap.RememberedBuildingCount);
        }

        [Test]
        public void TacticalHUDController_TargetWithoutActions_DocksInfoPanelToBottomLeft()
        {
            var hudGo = new GameObject("HUD", typeof(TacticalHUDController));
            _createdObjects.Add(hudGo);
            var hud = hudGo.GetComponent<TacticalHUDController>();

            var actionGridGo = new GameObject("ActionGrid", typeof(RectTransform), typeof(ActionGridUI));
            actionGridGo.transform.SetParent(hudGo.transform);
            var actionGrid = actionGridGo.GetComponent<ActionGridUI>();

            var unitInfoGo = new GameObject("UnitInfo", typeof(RectTransform), typeof(UnitInfoUI));
            unitInfoGo.transform.SetParent(hudGo.transform);
            var unitInfo = unitInfoGo.GetComponent<UnitInfoUI>();
            var infoRt = unitInfoGo.GetComponent<RectTransform>();
            infoRt.anchoredPosition = new Vector2(512, 0);

            hud.BindAll(null, actionGrid, null, unitInfo, _minimap, null, null);

            var selMgrGo = new GameObject("SelectionManager", typeof(SelectionManager));
            _createdObjects.Add(selMgrGo);
            var selMgr = selMgrGo.GetComponent<SelectionManager>();

            // 1. Select animal (Cow) -> No actions -> Info bar docked at (0, 0)
            var cowGo = new GameObject("Cow", typeof(Unit), typeof(Selectable), typeof(AnimalAI));
            _createdObjects.Add(cowGo);
            var cowUnit = cowGo.GetComponent<Unit>();
            cowUnit.Initialize("cow", "Cow", UnitRole.Animal, 80, 0, 3.5f, PlayerSlot.None);
            var cowSel = cowGo.GetComponent<Selectable>();
            selMgr.SelectUnit(cowSel);

            hud.RefreshHUD();

            Assert.IsFalse(actionGrid.gameObject.activeSelf, "Action grid should be hidden for animals");
            Assert.AreEqual(Vector2.zero, infoRt.anchoredPosition, "Info bar must dock to bottom-left (0, 0) when selected unit has no actions");

            // 2. Select friendly worker -> Has actions -> Info bar docked at (512, 0)
            var workerGo = new GameObject("Worker", typeof(Unit), typeof(Selectable));
            _createdObjects.Add(workerGo);
            var workerUnit = workerGo.GetComponent<Unit>();
            workerUnit.Initialize("worker", "Worker", UnitRole.Worker, 40, 3, 3f, PlayerSlot.P1);
            var workerSel = workerGo.GetComponent<Selectable>();

            selMgr.DeselectAll();
            selMgr.SelectUnit(workerSel);

            hud.RefreshHUD();

            Assert.IsTrue(actionGrid.gameObject.activeSelf, "Action grid should be visible for friendly worker");
            Assert.AreEqual(new Vector2(512, 0), infoRt.anchoredPosition, "Info bar must be positioned next to Action Grid (512, 0) when actions exist");
        }
    }
}
