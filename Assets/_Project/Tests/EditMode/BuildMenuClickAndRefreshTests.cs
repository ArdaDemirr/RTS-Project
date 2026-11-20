using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>U2: HUD clicks must not reach the map. U5: build/train buttons refresh affordability live.</summary>
    public class BuildMenuClickAndRefreshTests
    {
        const BuildingPlacementManager.PlacementClickAction None = BuildingPlacementManager.PlacementClickAction.None;

        [Test]
        public void LeftClickOverUi_NeverPlaces()
            => Assert.AreEqual(None, BuildingPlacementManager.DecideClick(true, true, false, true));

        [Test]
        public void RightClickOverUi_DoesNotCancel()
            => Assert.AreEqual(None, BuildingPlacementManager.DecideClick(true, false, true, true));

        [Test]
        public void LeftClickOnMap_ValidSpot_Places()
            => Assert.AreEqual(BuildingPlacementManager.PlacementClickAction.Place, BuildingPlacementManager.DecideClick(false, true, false, true));

        [Test]
        public void LeftClickOnMap_InvalidSpot_DoesNothing()
            => Assert.AreEqual(None, BuildingPlacementManager.DecideClick(false, true, false, false));

        [Test]
        public void RightClickOnMap_Cancels()
            => Assert.AreEqual(BuildingPlacementManager.PlacementClickAction.Cancel, BuildingPlacementManager.DecideClick(false, false, true, false));

        [Test]
        public void ShouldRefresh_WhenDirty_Immediately()
            => Assert.IsTrue(ActionGridUI.ShouldRefresh(true, 10.01f, 10f, 0.25f));

        [Test]
        public void ShouldRefresh_PollsAfterInterval_NotBefore()
        {
            Assert.IsFalse(ActionGridUI.ShouldRefresh(false, 10.1f, 10f, 0.25f));
            Assert.IsTrue(ActionGridUI.ShouldRefresh(false, 10.26f, 10f, 0.25f));
        }

        [Test]
        public void ResourceEvent_MakesSlotEnabled_WithoutReopening()
        {
            if (!Emberfront.Data.GameDatabase.IsLoaded) Emberfront.Data.GameDatabase.LoadAll();
            var prev = GameAuthority.LocalSlot;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            var go = new GameObject("Test_ActionGrid_Live");
            try
            {
                var grid = go.AddComponent<ActionGridUI>(); // OnEnable subscribes to PlayerState events
                // OnEnable is not run by AddComponent in EditMode
                typeof(ActionGridUI).GetMethod("OnEnable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(grid, null);
                var dirty = typeof(ActionGridUI).GetField("_dirty", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.IsFalse((bool)dirty.GetValue(grid));
                var ps = PlayerState.Local;
                if (ps == null) { Assert.Inconclusive("no local PlayerState in EditMode"); return; }
                ps.AddResources(new ResourceBag { Wood = 1 });
                Assert.IsTrue((bool)dirty.GetValue(grid), "resource change must mark the grid for refresh");
            }
            finally { typeof(ActionGridUI).GetMethod("OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(go.GetComponent<ActionGridUI>(), null); GameAuthority.LocalSlot = prev; Object.DestroyImmediate(go); }
        }
    }
}
