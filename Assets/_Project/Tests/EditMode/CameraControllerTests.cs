using NUnit.Framework;
using UnityEngine;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class CameraControllerTests
    {
        private GameObject _cameraGo;
        private Camera _camera;
        private RTSCameraController _controller;

        [SetUp]
        public void SetUp()
        {
            _cameraGo = new GameObject("TestCamera");
            _camera = _cameraGo.AddComponent<Camera>();
            _cameraGo.transform.position = new Vector3(50f, 20f, 10f);
            _cameraGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            _controller = _cameraGo.AddComponent<RTSCameraController>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_cameraGo != null)
            {
                Object.DestroyImmediate(_cameraGo);
            }
        }

        [Test]
        public void CameraController_CanBeAttached_HasValidDefaults()
        {
            Assert.IsNotNull(_controller);
            Assert.Greater(_controller.PanSpeed, 0f, "PanSpeed should be positive");
            Assert.Greater(_controller.EdgeTolerance, 0f, "EdgeTolerance should be positive");
            Assert.Greater(_controller.CornerTolerance, _controller.EdgeTolerance,
                "CornerTolerance should be larger than EdgeTolerance for responsive diagonal scrolling");
            Assert.Less(_controller.MinHeight, _controller.MaxHeight, "MinHeight should be less than MaxHeight");
            Assert.IsTrue(_controller.AllowOffscreenEdgeScroll, "AllowOffscreenEdgeScroll should default to true");
        }

        [Test]
        public void CameraController_ClampsTargetHeight_OnInitialization()
        {
            // Set position far below minHeight
            _controller.SetPositionInstant(new Vector3(0f, 1f, 0f));
            Assert.GreaterOrEqual(_controller.TargetPosition.y, _controller.MinHeight,
                "Height should be clamped to at least minHeight");

            // Set position far above maxHeight
            _controller.SetPositionInstant(new Vector3(0f, 100f, 0f));
            Assert.LessOrEqual(_controller.TargetPosition.y, _controller.MaxHeight,
                "Height should be clamped to at most maxHeight");
        }

        [Test]
        public void CameraController_MaintainsHorizontalPlane_OnForwardVectorProject()
        {
            // Camera pitch is 45 degrees
            Vector3 forward = Vector3.ProjectOnPlane(_cameraGo.transform.forward, Vector3.up).normalized;

            Assert.AreEqual(0f, forward.y, 0.001f, "Horizontal forward projection must have 0 Y component");
            Assert.AreEqual(1f, forward.magnitude, 0.001f, "Horizontal forward projection must be normalized");
        }

        [Test]
        public void CameraController_OffscreenEdgeScroll_ProducesCorrectInput()
        {
            int screenW = 1920;
            int screenH = 1080;

            // Mouse moved below screen (negative Y into taskbar)
            Vector2 taskbarMouse = new Vector2(960f, -50f);
            Vector2 downInput = _controller.ReadEdgeScrollForPosition(taskbarMouse, screenW, screenH);
            Assert.AreEqual(new Vector2(0f, -1f), downInput, "Negative Y should scroll DOWN");

            // Mouse moved above screen (beyond top into titlebar)
            Vector2 titlebarMouse = new Vector2(960f, 1150f);
            Vector2 upInput = _controller.ReadEdgeScrollForPosition(titlebarMouse, screenW, screenH);
            Assert.AreEqual(new Vector2(0f, 1f), upInput, "Y above screen should scroll UP");

            // Mouse moved off-screen to the left
            Vector2 leftOffscreen = new Vector2(-20f, 540f);
            Vector2 leftInput = _controller.ReadEdgeScrollForPosition(leftOffscreen, screenW, screenH);
            Assert.AreEqual(new Vector2(-1f, 0f), leftInput, "Negative X should scroll LEFT");

            // Mouse moved off-screen to the right
            Vector2 rightOffscreen = new Vector2(2000f, 540f);
            Vector2 rightInput = _controller.ReadEdgeScrollForPosition(rightOffscreen, screenW, screenH);
            Assert.AreEqual(new Vector2(1f, 0f), rightInput, "X beyond screen width should scroll RIGHT");
        }

        [Test]
        public void CameraController_CornerScroll_TriggersDiagonalMovement()
        {
            int screenW = 1920;
            int screenH = 1080;

            // Top-Left corner (within cornerTolerance of 90px)
            Vector2 topLeft = new Vector2(50f, 1040f);
            Vector2 tlInput = _controller.ReadEdgeScrollForPosition(topLeft, screenW, screenH);
            Assert.AreEqual(new Vector2(-1f, 1f), tlInput, "Top-Left corner should produce diagonal (-1, 1)");

            // Bottom-Right corner (within cornerTolerance of 90px)
            Vector2 bottomRight = new Vector2(1880f, 40f);
            Vector2 brInput = _controller.ReadEdgeScrollForPosition(bottomRight, screenW, screenH);
            Assert.AreEqual(new Vector2(1f, -1f), brInput, "Bottom-Right corner should produce diagonal (1, -1)");
        }

        [Test]
        public void CameraController_RigMode_DetectsChildCamera_AndRotatesCorrectly()
        {
            var rigGo = new GameObject("TestCameraRig");
            var childCamGo = new GameObject("ChildCamera");
            childCamGo.transform.SetParent(rigGo.transform);
            childCamGo.transform.localPosition = new Vector3(0f, 20f, -20f);
            childCamGo.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            var childCam = childCamGo.AddComponent<Camera>();

            var rigController = rigGo.AddComponent<RTSCameraController>();

            try
            {
                Assert.IsTrue(rigController.IsRigMode, "Rig controller should detect child camera as Rig mode");
                Assert.AreEqual(childCam, rigController.TargetCamera, "TargetCamera should resolve to child camera");

                // Test rotation steps
                float initialRotation = rigController.TargetRotationY;
                rigController.RotateStep(1f); // Rotate right (+30 deg)
                Assert.AreEqual(initialRotation + rigController.RotationStepAngle, rigController.TargetRotationY,
                    "RotateStep(1) should increment target rotation by RotationStepAngle");

                rigController.RotateStep(-1f); // Rotate left (-30 deg)
                Assert.AreEqual(initialRotation, rigController.TargetRotationY,
                    "RotateStep(-1) should decrement target rotation back to initial");

                // Test instant rotation
                rigController.SetRotationInstant(90f);
                Assert.AreEqual(90f, rigController.TargetRotationY);
                Assert.AreEqual(90f, rigGo.transform.eulerAngles.y, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(rigGo);
            }
        }

        [Test]
        public void CameraController_AlignRigToCameraFocalPoint_ZeroesLateralOffset()
        {
            var rigGo = new GameObject("TestCameraRig");
            rigGo.transform.position = new Vector3(0f, 0f, 0f);
            var childCamGo = new GameObject("ChildCamera");
            childCamGo.transform.SetParent(rigGo.transform);
            childCamGo.transform.localPosition = new Vector3(200f, 25f, -25f);
            childCamGo.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            childCamGo.AddComponent<Camera>();

            var rigController = rigGo.AddComponent<RTSCameraController>();
            try
            {
                rigController.AlignRigToCameraFocalPoint();
                Assert.AreEqual(0f, rigController.TargetCamera.transform.localPosition.x, 0.001f,
                    "AlignRigToCameraFocalPoint should zero out lateral offset on child camera");
            }
            finally
            {
                Object.DestroyImmediate(rigGo);
            }
        }
    }
}
