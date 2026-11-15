using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class SubGroupSlidingWindowTests
    {
        private GameObject _canvasGo;
        private GameObject _selMgrGo;
        private SelectionManager _selMgr;
        private UnitInfoUI _unitInfoUI;
        private List<GameObject> _createdObjects;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
            GameAuthority.LocalSlot = PlayerSlot.P1;

            _selMgrGo = new GameObject("SelectionManager", typeof(SelectionManager));
            _selMgr = _selMgrGo.GetComponent<SelectionManager>();
            _createdObjects.Add(_selMgrGo);

            _canvasGo = new GameObject("TestCanvas", typeof(Canvas));
            _createdObjects.Add(_canvasGo);

            var unitInfoGo = new GameObject("UnitInfoPanel", typeof(RectTransform), typeof(UnitInfoUI));
            unitInfoGo.transform.SetParent(_canvasGo.transform, false);
            _unitInfoUI = unitInfoGo.GetComponent<UnitInfoUI>();
            _createdObjects.Add(unitInfoGo);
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

        private Selectable CreateUnit(string unitId, string name, UnitRole role)
        {
            var go = new GameObject($"Unit_{unitId}_{name}");
            var sel = go.AddComponent<Selectable>();
            var u = go.AddComponent<Unit>();
            u.Initialize(unitId, name, role, 100, 10, 4f, PlayerSlot.P1);
            _createdObjects.Add(go);
            return sel;
        }

        [Test]
        public void SubGroupBar_SingleUnitSelected_RemainsInactive()
        {
            var u1 = CreateUnit("worker", "İşçi", UnitRole.Worker);
            _selMgr.SelectUnit(u1);
            _unitInfoUI.BindTarget(u1);

            Assert.IsFalse(_unitInfoUI.SubGroupBar != null && _unitInfoUI.SubGroupBar.activeSelf,
                "SubGroupBar should be inactive when only 1 unit is selected.");
        }

        [Test]
        public void SubGroupBar_MultipleSameTypeUnitsSelected_RemainsInactive()
        {
            var u1 = CreateUnit("worker", "İşçi", UnitRole.Worker);
            var u2 = CreateUnit("worker", "İşçi", UnitRole.Worker);
            var u3 = CreateUnit("worker", "İşçi", UnitRole.Worker);

            _selMgr.SelectUnit(u1);
            _selMgr.SelectUnit(u2);
            _selMgr.SelectUnit(u3);
            _unitInfoUI.BindTarget(u1);

            Assert.IsFalse(_unitInfoUI.SubGroupBar != null && _unitInfoUI.SubGroupBar.activeSelf,
                "SubGroupBar should be inactive when all selected units belong to the same type.");
        }

        [Test]
        public void SubGroupBar_TwoDistinctTypesSelected_DisplaysTwoTabs()
        {
            var u1 = CreateUnit("worker", "İşçi", UnitRole.Worker);
            var u2 = CreateUnit("archer", "Okçu", UnitRole.Ranged);

            _selMgr.SelectUnit(u1);
            _selMgr.SelectUnit(u2);
            _unitInfoUI.BindTarget(u1);

            Assert.IsTrue(_unitInfoUI.SubGroupBar != null && _unitInfoUI.SubGroupBar.activeSelf,
                "SubGroupBar should be active when 2 distinct types are selected.");
            Assert.AreEqual(2, _unitInfoUI.VisibleTabCount,
                "Exactly 2 tabs should be created when 2 distinct unit types are selected.");
        }

        [Test]
        public void SubGroupBar_FiveDistinctTypesSelected_ClampsToMaxThreeVisibleTabs()
        {
            var u1 = CreateUnit("cavalry", "Süvari", UnitRole.Cavalry);
            var u2 = CreateUnit("swordsman", "Piyade", UnitRole.Melee);
            var u3 = CreateUnit("archer", "Okçu", UnitRole.Ranged);
            var u4 = CreateUnit("spearman", "Mızrakçı", UnitRole.Melee);
            var u5 = CreateUnit("worker", "İşçi", UnitRole.Worker);

            _selMgr.SelectUnit(u1);
            _selMgr.SelectUnit(u2);
            _selMgr.SelectUnit(u3);
            _selMgr.SelectUnit(u4);
            _selMgr.SelectUnit(u5);

            _unitInfoUI.BindTarget(u1);

            Assert.IsTrue(_unitInfoUI.SubGroupBar != null && _unitInfoUI.SubGroupBar.activeSelf);
            Assert.AreEqual(3, _unitInfoUI.VisibleTabCount,
                "Sliding window must clamp visible tabs to 3 regardless of having 5 unit types selected.");
            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex,
                "Window start index should initially be 0.");
        }

        [Test]
        public void SubGroupBar_SlideWindowRightAndLeft_AdvancesAndClampsProperly()
        {
            var u1 = CreateUnit("cavalry", "Süvari", UnitRole.Cavalry);
            var u2 = CreateUnit("swordsman", "Piyade", UnitRole.Melee);
            var u3 = CreateUnit("archer", "Okçu", UnitRole.Ranged);
            var u4 = CreateUnit("spearman", "Mızrakçı", UnitRole.Melee);
            var u5 = CreateUnit("worker", "İşçi", UnitRole.Worker);

            _selMgr.SelectUnit(u1);
            _selMgr.SelectUnit(u2);
            _selMgr.SelectUnit(u3);
            _selMgr.SelectUnit(u4);
            _selMgr.SelectUnit(u5);

            _unitInfoUI.BindTarget(u1);

            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex);

            // Slide right by 1
            _unitInfoUI.SlideWindowRight();
            Assert.AreEqual(1, _unitInfoUI.WindowStartIndex, "Window should shift right to index 1.");
            Assert.AreEqual(3, _unitInfoUI.VisibleTabCount);

            // Slide right again (maxStart = 5 - 3 = 2)
            _unitInfoUI.SlideWindowRight();
            Assert.AreEqual(2, _unitInfoUI.WindowStartIndex, "Window should shift right to max index 2.");
            Assert.AreEqual(3, _unitInfoUI.VisibleTabCount);

            // Slide right once more (should clamp at 2)
            _unitInfoUI.SlideWindowRight();
            Assert.AreEqual(2, _unitInfoUI.WindowStartIndex, "Window should clamp at maxStart (2).");

            // Slide left by 1
            _unitInfoUI.SlideWindowLeft();
            Assert.AreEqual(1, _unitInfoUI.WindowStartIndex, "Window should shift left to index 1.");

            // Slide left to 0
            _unitInfoUI.SlideWindowLeft();
            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex, "Window should shift left to index 0.");

            // Slide left once more (should clamp at 0)
            _unitInfoUI.SlideWindowLeft();
            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex, "Window should clamp at 0.");
        }

        [Test]
        public void SubGroupBar_ActiveSubGroupChangedExternally_AutomaticallyFollowsWindow()
        {
            var u1 = CreateUnit("cavalry", "Süvari", UnitRole.Cavalry);
            var u2 = CreateUnit("swordsman", "Piyade", UnitRole.Melee);
            var u3 = CreateUnit("archer", "Okçu", UnitRole.Ranged);
            var u4 = CreateUnit("spearman", "Mızrakçı", UnitRole.Melee);
            var u5 = CreateUnit("worker", "İşçi", UnitRole.Worker);

            _selMgr.SelectUnit(u1);
            _selMgr.SelectUnit(u2);
            _selMgr.SelectUnit(u3);
            _selMgr.SelectUnit(u4);
            _selMgr.SelectUnit(u5);

            _unitInfoUI.BindTarget(u1);
            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex);

            // Switch active sub-group to the last unit (index 4: worker)
            _selMgr.SetActiveSubGroup("worker");
            _unitInfoUI.RefreshAll();

            // Window should automatically slide forward so worker is in view (max visible is 3, so index 4 - 3 + 1 = 2)
            Assert.AreEqual(2, _unitInfoUI.WindowStartIndex,
                "Window should auto-slide to include the newly active sub-group at the end.");

            // Switch back to index 0: cavalry
            _selMgr.SetActiveSubGroup("cavalry");
            _unitInfoUI.RefreshAll();

            Assert.AreEqual(0, _unitInfoUI.WindowStartIndex,
                "Window should auto-slide back to index 0 when cavalry is focused.");
        }
    }
}
