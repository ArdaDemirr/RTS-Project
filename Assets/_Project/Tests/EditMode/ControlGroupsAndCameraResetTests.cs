using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class ControlGroupsAndCameraResetTests
    {
        private GameObject _cameraGo;
        private Camera _camera;
        private RTSCameraController _cameraController;

        private GameObject _managerGo;
        private SelectionManager _selectionManager;
        private List<GameObject> _spawnedObjects;

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects = new List<GameObject>();

            _cameraGo = new GameObject("TestCameraRig");
            _cameraController = _cameraGo.AddComponent<RTSCameraController>();
            var camChild = new GameObject("CameraChild");
            camChild.transform.SetParent(_cameraGo.transform, false);
            camChild.transform.localPosition = new Vector3(0f, 25f, -25f);
            camChild.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            _camera = camChild.AddComponent<Camera>();
            _cameraGo.transform.position = new Vector3(100f, 0f, 100f);
            _cameraGo.transform.rotation = Quaternion.Euler(0f, 45f, 0f);

            // Reflection / internal setup for rig mode
            var rigCamField = typeof(RTSCameraController).GetField("targetCamera", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (rigCamField != null) rigCamField.SetValue(_cameraController, _camera);

            // Re-invoke Awake to cache initial values
            var awakeMethod = typeof(RTSCameraController).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            awakeMethod?.Invoke(_cameraController, null);

            _managerGo = new GameObject("Test_SelectionManager");
            _selectionManager = _managerGo.AddComponent<SelectionManager>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawnedObjects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _spawnedObjects.Clear();

            if (_managerGo != null) Object.DestroyImmediate(_managerGo);
            if (_cameraGo != null) Object.DestroyImmediate(_cameraGo);
        }

        private Building CreateTestBuilding(string name, PlayerSlot owner)
        {
            var go = new GameObject(name);
            var sel = go.AddComponent<Selectable>();
            var bld = go.AddComponent<Building>();
            bld.Initialize("town_center", "Town Center", 1500, new Vector2Int(6, 6));
            bld.SetOwner(owner);
            _spawnedObjects.Add(go);
            return bld;
        }

        private Selectable CreateTestUnit(string name, PlayerSlot owner, UnitRole role = UnitRole.Melee)
        {
            var go = new GameObject(name);
            var sel = go.AddComponent<Selectable>();
            var unit = go.AddComponent<Unit>();
            unit.Initialize(name, name, role, 100, 10, 4f, owner);
            _spawnedObjects.Add(go);
            return sel;
        }

        [Test]
        public void CameraController_ResetCameraView_RestoresInitialRotationAndZoom()
        {
            float initRot = _cameraController.InitialRotationY;
            Vector3 initCamPos = _cameraController.InitialCameraLocalPos;

            // Rotate camera by 1 step (45 deg clockwise)
            _cameraController.RotateStep(1f);
            Assert.AreNotEqual(initRot, _cameraController.TargetRotationY, "Target rotation should have changed");

            // Reset camera
            _cameraController.ResetCameraView();
            Assert.AreEqual(initRot, _cameraController.TargetRotationY, 0.01f, "Rotation should be restored to initial");
            Assert.AreEqual(initCamPos, _cameraController.TargetCameraLocalPos, "Local pos (zoom) should be restored");
        }

        [Test]
        public void CameraController_FocusOn_PositionsCameraFocalPointAtTarget()
        {
            Vector3 target = new Vector3(150f, 0f, 200f);
            _cameraController.FocusOn(target, smooth: false);

            Assert.AreEqual(target.x, _cameraController.TargetPosition.x, 0.01f);
            Assert.AreEqual(target.z, _cameraController.TargetPosition.z, 0.01f);
        }

        [Test]
        public void SelectionManager_AssignAndSelectControlGroup()
        {
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            var u2 = CreateTestUnit("Unit2", PlayerSlot.P1);
            var u3 = CreateTestUnit("Unit3", PlayerSlot.P1);

            _selectionManager.SelectMultiple(new List<Selectable> { u1, u2, u3 });
            Assert.AreEqual(3, _selectionManager.SelectedCount);

            // Assign group 4
            _selectionManager.AssignControlGroup(4, _selectionManager.SelectedUnits);
            Assert.AreEqual(3, _selectionManager.GetControlGroupCount(4));

            // Deselect all
            _selectionManager.DeselectAll();
            Assert.AreEqual(0, _selectionManager.SelectedCount);

            // Select group 4
            _selectionManager.SelectControlGroup(4);
            Assert.AreEqual(3, _selectionManager.SelectedCount);
            Assert.IsTrue(u1.IsSelected);
            Assert.IsTrue(u2.IsSelected);
            Assert.IsTrue(u3.IsSelected);
        }

        [Test]
        public void SelectionManager_AddToControlGroup_AppendsNewUnits()
        {
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            var u2 = CreateTestUnit("Unit2", PlayerSlot.P1);
            var u3 = CreateTestUnit("Unit3", PlayerSlot.P1);

            _selectionManager.AssignControlGroup(5, new List<Selectable> { u1, u2 });
            Assert.AreEqual(2, _selectionManager.GetControlGroupCount(5));

            _selectionManager.AddToControlGroup(5, new List<Selectable> { u3 });
            Assert.AreEqual(3, _selectionManager.GetControlGroupCount(5));
        }

        [Test]
        public void SelectionManager_ControlGroup_FiltersDeadAndEnemyUnits()
        {
            var friendly = CreateTestUnit("Friendly", PlayerSlot.P1);
            var enemy = CreateTestUnit("Enemy", PlayerSlot.P2);

            _selectionManager.AssignControlGroup(6, new List<Selectable> { friendly, enemy });
            Assert.AreEqual(1, _selectionManager.GetControlGroupCount(6), "Enemy units should not be added to control group");
        }

        [Test]
        public void SelectionManager_IdleWorkers_DetectionAndCycling()
        {
            var w1 = CreateTestUnit("Worker1", PlayerSlot.P1, UnitRole.Worker);
            w1.gameObject.AddComponent<Gatherer>(); // Defaults to Idle

            var w2 = CreateTestUnit("Worker2", PlayerSlot.P1, UnitRole.Worker);
            w2.gameObject.AddComponent<Gatherer>(); // Defaults to Idle

            Assert.AreEqual(2, _selectionManager.GetIdleWorkerCount());

            // Select next idle worker
            _selectionManager.SelectNextIdleWorker();
            Assert.AreEqual(1, _selectionManager.SelectedCount);
            Assert.IsTrue(w1.IsSelected || w2.IsSelected);

            // Select all idle workers
            _selectionManager.SelectAllIdleWorkers();
            Assert.AreEqual(2, _selectionManager.SelectedCount);
            Assert.IsTrue(w1.IsSelected && w2.IsSelected);
        }

        [Test]
        public void TopBarBannersUI_RefreshesGroupVisibilityAndCounts()
        {
            var uiGo = new GameObject("TestBannersUI");
            _spawnedObjects.Add(uiGo);
            var bannersUI = uiGo.AddComponent<TopBarBannersUI>();
            bannersUI.Initialize(null, null);

            // Idle Worker Banner should be present and show hotkey [0]
            Assert.IsNotNull(bannersUI.WorkerBanner);
            Assert.IsTrue(bannersUI.WorkerBanner.activeSelf);
            var subText = bannersUI.WorkerBanner.transform.Find("Content/SubText")?.GetComponent<TMPro.TextMeshProUGUI>();
            Assert.IsNotNull(subText);
            Assert.AreEqual("Boşta [0]", subText.text);

            // Group 4 should initially be hidden
            var g4Banner = bannersUI.GetGroupBanner(4);
            Assert.IsNotNull(g4Banner);
            Assert.IsFalse(g4Banner.activeSelf, "Group 4 banner should be hidden when empty");

            // Assign units to group 4
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            _selectionManager.AssignControlGroup(4, new List<Selectable> { u1 });

            // Refresh UI
            bannersUI.RefreshAll();
            Assert.IsTrue(g4Banner.activeSelf, "Group 4 banner should become visible when units are assigned");

            // Clear group 4
            _selectionManager.AssignControlGroup(4, new List<Selectable>());
            bannersUI.RefreshAll();
            Assert.IsFalse(g4Banner.activeSelf, "Group 4 banner should hide when group is empty");
        }

        [Test]
        public void SelectionManager_ClearControlGroup_EmptiesGroup()
        {
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            _selectionManager.AssignControlGroup(4, new List<Selectable> { u1 });
            Assert.AreEqual(1, _selectionManager.GetControlGroupCount(4));

            _selectionManager.ClearControlGroup(4);
            Assert.AreEqual(0, _selectionManager.GetControlGroupCount(4));
            Assert.AreEqual(-1, _selectionManager.GetActiveSelectedGroupNumber());
        }

        [Test]
        public void SelectionManager_SelectNextIdleWorker_CyclesInOrderAndDeselectsPrevious()
        {
            var w1 = CreateTestUnit("Worker1", PlayerSlot.P1, UnitRole.Worker);
            w1.gameObject.AddComponent<Gatherer>();
            var w2 = CreateTestUnit("Worker2", PlayerSlot.P1, UnitRole.Worker);
            w2.gameObject.AddComponent<Gatherer>();
            var w3 = CreateTestUnit("Worker3", PlayerSlot.P1, UnitRole.Worker);
            w3.gameObject.AddComponent<Gatherer>();

            // First press: exactly 1 worker selected
            _selectionManager.SelectNextIdleWorker();
            Assert.AreEqual(1, _selectionManager.SelectedCount);
            var first = _selectionManager.SelectedUnits[0];

            // Second press: exactly 1 worker selected, different from first
            _selectionManager.SelectNextIdleWorker();
            Assert.AreEqual(1, _selectionManager.SelectedCount);
            var second = _selectionManager.SelectedUnits[0];
            Assert.AreNotSame(first, second);

            // Third press: exactly 1 worker selected, different from second
            _selectionManager.SelectNextIdleWorker();
            Assert.AreEqual(1, _selectionManager.SelectedCount);
            var third = _selectionManager.SelectedUnits[0];
            Assert.AreNotSame(second, third);

            // Fourth press: cycles back to first!
            _selectionManager.SelectNextIdleWorker();
            Assert.AreEqual(1, _selectionManager.SelectedCount);
            Assert.AreSame(first, _selectionManager.SelectedUnits[0]);
        }

        [Test]
        public void SelectionManager_AddToControlGroup_IncludesBuildings()
        {
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            var b1 = CreateTestBuilding("TC1", PlayerSlot.P1);

            _selectionManager.AssignControlGroup(6, new List<Selectable> { u1 });
            Assert.AreEqual(1, _selectionManager.GetControlGroupCount(6));

            var b1Sel = b1.GetComponent<Selectable>();
            _selectionManager.AddToControlGroup(6, new List<Selectable> { b1Sel });
            Assert.AreEqual(2, _selectionManager.GetControlGroupCount(6), "Buildings should be addable to control groups");
        }

        [Test]
        public void SelectionManager_GetActiveSelectedGroupNumber_MatchesCurrentlySelectedGroup()
        {
            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            var u2 = CreateTestUnit("Unit2", PlayerSlot.P1);

            _selectionManager.AssignControlGroup(7, new List<Selectable> { u1, u2 });

            // Select only u1: does not match entire group 7
            _selectionManager.SelectMultiple(new List<Selectable> { u1 });
            Assert.AreEqual(-1, _selectionManager.GetActiveSelectedGroupNumber());

            // Select group 7
            _selectionManager.SelectControlGroup(7);
            Assert.AreEqual(7, _selectionManager.GetActiveSelectedGroupNumber());

            // Clear control group 7
            _selectionManager.ClearControlGroup(7);
            Assert.AreEqual(-1, _selectionManager.GetActiveSelectedGroupNumber());
        }

        [Test]
        public void TopBarBannersUI_RightClick_ClearsControlGroup()
        {
            var uiGo = new GameObject("TestBannersUI_RightClick");
            _spawnedObjects.Add(uiGo);
            var bannersUI = uiGo.AddComponent<TopBarBannersUI>();
            bannersUI.Initialize(null, null);

            var u1 = CreateTestUnit("Unit1", PlayerSlot.P1);
            _selectionManager.AssignControlGroup(4, new List<Selectable> { u1 });
            bannersUI.RefreshAll();

            var g4Banner = bannersUI.GetGroupBanner(4);
            Assert.IsTrue(g4Banner.activeSelf);

            var ptr = g4Banner.GetComponent<BannerSlotPointerHandler>();
            Assert.IsNotNull(ptr, "BannerSlotPointerHandler must be attached");

            // Simulate right click event
            var eventData = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Right
            };
            ptr.OnPointerClick(eventData);

            bannersUI.RefreshAll();
            Assert.AreEqual(0, _selectionManager.GetControlGroupCount(4), "Group 4 should be cleared after right click");
            Assert.IsFalse(g4Banner.activeSelf, "Group 4 banner should be hidden after right click");
        }
    }
}
