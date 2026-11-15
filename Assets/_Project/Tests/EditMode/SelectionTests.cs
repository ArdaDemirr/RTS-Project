using Emberfront.Core;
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

        private Selectable CreateTestUnit(string name = "TestUnit", string unitId = null)
        {
            var go = new GameObject(name);
            var selectable = go.AddComponent<Selectable>();
            if (!string.IsNullOrEmpty(unitId))
            {
                var unit = go.AddComponent<Unit>();
                unit.Initialize(unitId, name, UnitRole.Melee, 100, 10, 4f, PlayerSlot.P1);
            }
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

        [Test]
        public void SelectionManager_FilterSelectionToType_RetainsOnlyMatchingUnitTypes()
        {
            var worker1 = CreateTestUnit("Worker1", "worker");
            var worker2 = CreateTestUnit("Worker2", "worker");
            var archer1 = CreateTestUnit("Archer1", "archer");
            var archer2 = CreateTestUnit("Archer2", "archer");

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(worker2);
            _manager.SelectUnit(archer1);
            _manager.SelectUnit(archer2);

            Assert.AreEqual(4, _manager.SelectedCount);

            _manager.FilterSelectionToType("worker");

            Assert.AreEqual(2, _manager.SelectedCount);
            Assert.IsTrue(worker1.IsSelected);
            Assert.IsTrue(worker2.IsSelected);
            Assert.IsFalse(archer1.IsSelected);
            Assert.IsFalse(archer2.IsSelected);
        }

        [Test]
        public void SelectionManager_FilterSelectionToType_IgnoresDeadUnits()
        {
            var worker1 = CreateTestUnit("Worker1", "worker");
            var worker2 = CreateTestUnit("Worker2", "worker");

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(worker2);

            var u2 = worker2.GetComponent<Unit>();
            u2.TakeDamage(200);

            _manager.FilterSelectionToType("worker");

            Assert.AreEqual(1, _manager.SelectedCount);
            Assert.IsTrue(worker1.IsSelected);
            Assert.IsFalse(worker2.IsSelected);
        }

        [Test]
        public void SelectionManager_FilterSelectionToType_NonExistentType_LeavesSelectionUnchanged()
        {
            var worker1 = CreateTestUnit("Worker1", "worker");
            var worker2 = CreateTestUnit("Worker2", "worker");

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(worker2);

            _manager.FilterSelectionToType("cavalry");

            Assert.AreEqual(2, _manager.SelectedCount);
            Assert.IsTrue(worker1.IsSelected);
            Assert.IsTrue(worker2.IsSelected);
        }

        private Selectable CreateTestUnitWithRole(string name, string unitId, UnitRole role)
        {
            var go = new GameObject(name);
            var selectable = go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize(unitId, name, role, 100, 10, 4f, PlayerSlot.P1);
            _unitObjects.Add(go);
            return selectable;
        }

        [Test]
        public void SelectionManager_MultiSelection_AutoSetsActiveSubGroupToFirstUnitType()
        {
            var worker1 = CreateTestUnitWithRole("Worker1", "worker", UnitRole.Worker);
            var archer1 = CreateTestUnitWithRole("Archer1", "archer", UnitRole.Ranged);

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(archer1);

            Assert.AreEqual(2, _manager.SelectedCount);
            Assert.AreEqual("worker", _manager.ActiveUnitTypeId);
            Assert.IsTrue(_manager.IsActiveUnitWorker);
            Assert.IsFalse(_manager.IsActiveUnitMilitary);
            Assert.AreEqual(worker1, _manager.ActiveSelectedUnit);
        }

        [Test]
        public void SelectionManager_CycleActiveSubGroup_CyclesThroughDistinctTypes()
        {
            var worker1 = CreateTestUnitWithRole("Worker1", "worker", UnitRole.Worker);
            var archer1 = CreateTestUnitWithRole("Archer1", "archer", UnitRole.Ranged);

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(archer1);

            Assert.AreEqual("worker", _manager.ActiveUnitTypeId);

            _manager.CycleActiveSubGroup(1);
            Assert.AreEqual("archer", _manager.ActiveUnitTypeId);
            Assert.IsTrue(_manager.IsActiveUnitMilitary);
            Assert.IsFalse(_manager.IsActiveUnitWorker);
            Assert.AreEqual(archer1, _manager.ActiveSelectedUnit);

            _manager.CycleActiveSubGroup(1);
            Assert.AreEqual("worker", _manager.ActiveUnitTypeId);
            Assert.IsTrue(_manager.IsActiveUnitWorker);
            Assert.AreEqual(worker1, _manager.ActiveSelectedUnit);
        }

        [Test]
        public void SelectionManager_SetActiveSubGroup_UpdatesActiveSelectedUnit()
        {
            var worker1 = CreateTestUnitWithRole("Worker1", "worker", UnitRole.Worker);
            var worker2 = CreateTestUnitWithRole("Worker2", "worker", UnitRole.Worker);
            var archer1 = CreateTestUnitWithRole("Archer1", "archer", UnitRole.Ranged);

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(worker2);
            _manager.SelectUnit(archer1);

            _manager.SetActiveSubGroup("archer");
            Assert.AreEqual("archer", _manager.ActiveUnitTypeId);
            Assert.AreEqual(archer1, _manager.ActiveSelectedUnit);

            _manager.SetActiveSubGroup("worker");
            Assert.AreEqual("worker", _manager.ActiveUnitTypeId);
            Assert.AreEqual(worker1, _manager.ActiveSelectedUnit);
        }

        [Test]
        public void SelectionManager_GetDistinctSelectedUnitTypes_ReturnsCorrectCounts()
        {
            var worker1 = CreateTestUnitWithRole("Worker1", "worker", UnitRole.Worker);
            var worker2 = CreateTestUnitWithRole("Worker2", "worker", UnitRole.Worker);
            var worker3 = CreateTestUnitWithRole("Worker3", "worker", UnitRole.Worker);
            var archer1 = CreateTestUnitWithRole("Archer1", "archer", UnitRole.Ranged);
            var archer2 = CreateTestUnitWithRole("Archer2", "archer", UnitRole.Ranged);

            _manager.SelectUnit(worker1);
            _manager.SelectUnit(worker2);
            _manager.SelectUnit(worker3);
            _manager.SelectUnit(archer1);
            _manager.SelectUnit(archer2);

            var groups = _manager.GetDistinctSelectedUnitTypes();
            Assert.AreEqual(2, groups.Count);
            Assert.AreEqual("worker", groups[0].UnitId);
            Assert.AreEqual(3, groups[0].Count);
            Assert.AreEqual("archer", groups[1].UnitId);
            Assert.AreEqual(2, groups[1].Count);
        }

        [Test]
        public void SelectionManager_DeselectAll_ClearsActiveSubGroup()
        {
            var worker1 = CreateTestUnitWithRole("Worker1", "worker", UnitRole.Worker);
            _manager.SelectUnit(worker1);

            Assert.AreEqual("worker", _manager.ActiveUnitTypeId);
            Assert.IsNotNull(_manager.ActiveSelectedUnit);

            _manager.DeselectAll();

            Assert.IsNull(_manager.ActiveUnitTypeId);
            Assert.IsNull(_manager.ActiveSelectedUnit);
        }
    }
}
