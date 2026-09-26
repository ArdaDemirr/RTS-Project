using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class SelectionTests
    {
        private GameObject _managerGo;
        private SelectionManager _manager;
        private List<GameObject> _unitObjects;

        [SetUp]
        public void SetUp()
        {
            _managerGo = new GameObject("Test_SelectionManager");
            _manager = _managerGo.AddComponent<SelectionManager>();
            _unitObjects = new List<GameObject>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _unitObjects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _unitObjects.Clear();

            if (_managerGo != null)
            {
                Object.DestroyImmediate(_managerGo);
            }
        }

        private Selectable CreateTestUnit(string name = "TestUnit")
        {
            var go = new GameObject(name);
            var selectable = go.AddComponent<Selectable>();
            _unitObjects.Add(go);
            return selectable;
        }

        [Test]
        public void Selectable_InitialState_IsNotSelected()
        {
            var unit = CreateTestUnit();
            Assert.IsFalse(unit.IsSelected);
        }

        [Test]
        public void Selectable_Select_SetsIsSelectedAndFiresEvent()
        {
            var unit = CreateTestUnit();
            bool eventFired = false;
            bool eventValue = false;

            unit.OnSelectionChanged += val =>
            {
                eventFired = true;
                eventValue = val;
            };

            unit.Select();

            Assert.IsTrue(unit.IsSelected);
            Assert.IsTrue(eventFired);
            Assert.IsTrue(eventValue);
        }

        [Test]
        public void Selectable_Deselect_SetsIsSelectedFalse()
        {
            var unit = CreateTestUnit();
            unit.Select();

            bool eventFired = false;
            bool eventValue = true;

            unit.OnSelectionChanged += val =>
            {
                eventFired = true;
                eventValue = val;
            };

            unit.Deselect();

            Assert.IsFalse(unit.IsSelected);
            Assert.IsTrue(eventFired);
            Assert.IsFalse(eventValue);
        }

        [Test]
        public void SelectionManager_SelectUnit_AddsToSelectedUnits()
        {
            var unit1 = CreateTestUnit("Unit1");
            var unit2 = CreateTestUnit("Unit2");

            _manager.SelectUnit(unit1);
            Assert.AreEqual(1, _manager.SelectedCount);
            Assert.IsTrue(unit1.IsSelected);

            _manager.SelectUnit(unit2);
            Assert.AreEqual(2, _manager.SelectedCount);
            Assert.IsTrue(unit2.IsSelected);
        }

        [Test]
        public void SelectionManager_DeselectAll_ClearsAllSelection()
        {
            var unit1 = CreateTestUnit("Unit1");
            var unit2 = CreateTestUnit("Unit2");

            _manager.SelectUnit(unit1);
            _manager.SelectUnit(unit2);

            _manager.DeselectAll();

            Assert.AreEqual(0, _manager.SelectedCount);
            Assert.IsFalse(unit1.IsSelected);
            Assert.IsFalse(unit2.IsSelected);
        }

        [Test]
        public void SelectionManager_DeselectUnit_RemovesOnlyTargetUnit()
        {
            var unit1 = CreateTestUnit("Unit1");
            var unit2 = CreateTestUnit("Unit2");

            _manager.SelectUnit(unit1);
            _manager.SelectUnit(unit2);

            _manager.DeselectUnit(unit1);

            Assert.AreEqual(1, _manager.SelectedCount);
            Assert.IsFalse(unit1.IsSelected);
            Assert.IsTrue(unit2.IsSelected);
        }
    }
}
