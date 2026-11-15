using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class FogAndMatchTests
    {
        static FogGrid NewGrid() => new FogGrid(Vector2.zero, new Vector2(100f, 100f), 2f);   // 50x50 cells

        [Test]
        public void FogGrid_StartsUnexplored()
        {
            var g = NewGrid();
            Assert.AreEqual(50, g.Width);
            Assert.AreEqual(FogCell.Unexplored, g.Get(new Vector3(10f, 0f, 10f)));
        }

        [Test]
        public void FogGrid_Reveal_MarksOnlyCellsInsideRadius()
        {
            var g = NewGrid();
            g.Reveal(new Vector3(50f, 0f, 50f), 10f);
            Assert.AreEqual(FogCell.Visible, g.Get(new Vector3(50f, 0f, 50f)));
            Assert.AreEqual(FogCell.Visible, g.Get(new Vector3(57f, 0f, 50f)));
            Assert.AreEqual(FogCell.Unexplored, g.Get(new Vector3(63f, 0f, 50f)), "outside the radius stays hidden");
            Assert.AreEqual(FogCell.Unexplored, g.Get(new Vector3(58f, 0f, 58f)), "the corner of the square is outside the circle");
        }

        [Test]
        public void FogGrid_VisibleBecomesExplored_WhenSourceLeaves()
        {
            var g = NewGrid();
            g.Reveal(new Vector3(20f, 0f, 20f), 6f);
            g.BeginRefresh();
            g.Reveal(new Vector3(80f, 0f, 80f), 6f);   // the unit walked away
            Assert.AreEqual(FogCell.Explored, g.Get(new Vector3(20f, 0f, 20f)));
            Assert.AreEqual(FogCell.Visible, g.Get(new Vector3(80f, 0f, 80f)));
        }

        [Test]
        public void FogGrid_OutsideMapAndEdgeReveal_DoNotThrow()
        {
            var g = NewGrid();
            Assert.DoesNotThrow(() => g.Reveal(new Vector3(-5f, 0f, 99f), 12f));
            Assert.AreEqual(FogCell.Unexplored, g.Get(new Vector3(-50f, 0f, -50f)));
            Assert.AreEqual(FogCell.Visible, g.Get(new Vector3(1f, 0f, 99f)));
        }

        [Test]
        public void FogGrid_AnyCellAtLeast_SeesBigFootprintWhoseCentreIsOutsideVision()
        {
            var g = NewGrid();
            g.BeginRefresh();
            g.Reveal(new Vector3(20f, 0f, 20f), 8f);   // visible up to x ~28
            var centre = new Vector3(33f, 0f, 20f);    // 13 m from the source: centre in the dark
            Assert.AreEqual(FogCell.Unexplored, g.Get(centre));
            Assert.IsFalse(g.AnyCellAtLeast(centre, 2f, 2f, FogCell.Visible), "small footprint stays out of vision");
            Assert.IsTrue(g.AnyCellAtLeast(centre, 6f, 6f, FogCell.Visible), "12 m wide footprint reaches into vision");
            Assert.IsFalse(g.AnyCellAtLeast(new Vector3(90f, 0f, 90f), 3f, 3f, FogCell.Explored), "far away stays unexplored");
            g.BeginRefresh();   // Visible -> Explored
            Assert.IsTrue(g.AnyCellAtLeast(centre, 6f, 6f, FogCell.Explored));
            Assert.IsFalse(g.AnyCellAtLeast(centre, 6f, 6f, FogCell.Visible));
        }

        [Test]
        public void MatchRules_LosingTownCenter_LosesTheMatch()
        {
            Assert.IsFalse(MatchRules.IsOver(true, true));
            Assert.AreEqual(PlayerSlot.None, MatchRules.Winner(true, true));
            Assert.AreEqual(PlayerSlot.P1, MatchRules.Winner(true, false));
            Assert.AreEqual(PlayerSlot.P2, MatchRules.Winner(false, true));
            Assert.IsTrue(MatchRules.IsOver(false, false));
            Assert.AreEqual(PlayerSlot.None, MatchRules.Winner(false, false), "both destroyed: draw");
        }

        [Test]
        public void MatchRules_Opponent()
        {
            Assert.AreEqual(PlayerSlot.P2, MatchRules.Opponent(PlayerSlot.P1));
            Assert.AreEqual(PlayerSlot.P1, MatchRules.Opponent(PlayerSlot.P2));
            Assert.AreEqual(PlayerSlot.None, MatchRules.Opponent(PlayerSlot.None));
        }

        [Test]
        public void FogOverlay_Shader_LoadsSuccessfullyAndHasRequiredProperties()
        {
            var shader = Resources.Load<Shader>("Shaders/FogOverlay");
            Assert.IsNotNull(shader, "FogOverlay shader must exist in Resources/Shaders");
            Assert.IsTrue(shader.isSupported, "FogOverlay shader must be supported by the current graphics device");
            Assert.AreEqual("Emberfront/FogOverlay", shader.name);
        }

        [Test]
        public void VisibilityService_FowSnapshot_AnimalRevealedAndRemainsShownInExploredFog()
        {
            var go = new GameObject("TestVisibilityService_Snapshot");
            var service = go.AddComponent<VisibilityService>();
            service.InitializeForTest(Vector2.zero, new Vector2(384f, 384f), 2f);

            var animalGo = new GameObject("TestAnimal");
            var unit = animalGo.AddComponent<Unit>();
            unit.Initialize("animal", "Animal", UnitRole.Animal, 50, 0, 3f, PlayerSlot.None);
            animalGo.transform.position = new Vector3(50f, 0f, 50f);

            // 1. Initial: animal in unexplored fog -> hidden
            service.Refresh();
            Assert.IsTrue(VisibilityService.IsHiddenFromLocal(unit), "Animal in unexplored fog must be hidden");

            // 2. Friendly scout visits: reveals area -> animal becomes Visible
            var scoutGo = new GameObject("TestScout");
            var scout = scoutGo.AddComponent<Unit>();
            scout.Initialize("scout", "Scout", UnitRole.Cavalry, 100, 5, 5f, PlayerSlot.P1);
            scoutGo.transform.position = new Vector3(50f, 0f, 50f);

            service.Refresh();
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(unit), "Animal in visible vision must be shown");

            // 3. Scout leaves: area becomes Explored
            scoutGo.transform.position = new Vector3(200f, 0f, 200f);
            service.Refresh();
            // FOW Snapshot requirement: discovered animal must REMAIN SHOWN under explored fog!
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(unit), "Explored animal must remain shown as a FOW Snapshot");

            Object.DestroyImmediate(scoutGo);
            Object.DestroyImmediate(animalGo);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void VisibilityService_ResourceNodeInExploredFog_RemainsShown()
        {
            var go = new GameObject("TestVisibilityService_Resource");
            var service = go.AddComponent<VisibilityService>();
            service.InitializeForTest(Vector2.zero, new Vector2(384f, 384f), 2f);

            var nodeGo = new GameObject("TestNode");
            var node = nodeGo.AddComponent<ResourceNode>();
            node.Initialize("gold_mine", ResourceType.Gold, 800, 1.5f, false);
            nodeGo.transform.position = new Vector3(60f, 0f, 60f);

            // 1. Initial: unexplored fog -> hidden
            service.Refresh();
            Assert.IsTrue(VisibilityService.IsHiddenFromLocal(node), "Node in unexplored fog must be hidden");

            // 2. Scout visits -> visible
            var scoutGo = new GameObject("TestScoutNode");
            var scout = scoutGo.AddComponent<Unit>();
            scout.Initialize("scout", "Scout", UnitRole.Cavalry, 100, 5, 5f, PlayerSlot.P1);
            scoutGo.transform.position = new Vector3(60f, 0f, 60f);

            service.Refresh();
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(node), "Node in visible vision must be shown");

            // 3. Scout moves away -> cell becomes Explored -> remains shown
            scoutGo.transform.position = new Vector3(200f, 0f, 200f);
            service.Refresh();
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(node), "Node in explored fog must remain shown");

            Object.DestroyImmediate(scoutGo);
            Object.DestroyImmediate(nodeGo);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void VisibilityService_EnemyBuildingInUnexploredFog_IsHidden()
        {
            var go = new GameObject("TestVisibilityService_Building");
            var service = go.AddComponent<VisibilityService>();
            service.InitializeForTest(Vector2.zero, new Vector2(384f, 384f), 2f);

            var bGo = new GameObject("TestEnemyBuilding");
            var b = bGo.AddComponent<Building>();
            b.Initialize("barracks", "Barracks", 500, new Vector2Int(2, 2));
            b.SetOwner(PlayerSlot.P2);
            bGo.transform.position = new Vector3(60f, 0f, 60f);

            // 1. Initial: unexplored fog -> hidden
            service.Refresh();
            Assert.IsTrue(VisibilityService.IsHiddenFromLocal(b), "Enemy building in unexplored fog must be hidden");

            // 2. Scout reveals -> visible
            var scoutGo = new GameObject("TestScoutBuilding");
            var scout = scoutGo.AddComponent<Unit>();
            scout.Initialize("scout", "Scout", UnitRole.Cavalry, 100, 5, 5f, PlayerSlot.P1);
            scoutGo.transform.position = new Vector3(60f, 0f, 60f);

            service.Refresh();
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(b), "Enemy building in direct vision must be shown");

            // 3. Scout leaves -> cell becomes Explored -> FOW snapshot remains shown
            scoutGo.transform.position = new Vector3(200f, 0f, 200f);
            service.Refresh();
            Assert.IsFalse(VisibilityService.IsHiddenFromLocal(b), "Discovered enemy building remains shown in explored fog");

            Object.DestroyImmediate(scoutGo);
            Object.DestroyImmediate(bGo);
            Object.DestroyImmediate(go);
        }
    }
}
