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
    }
}
