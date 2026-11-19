using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class ZoomPitchTests
    {
        private GameObject _rig;
        private RTSCameraController _ctrl;
        private Transform _cam;

        [SetUp]
        public void SetUp()
        {
            _rig = new GameObject("PitchRig");
            var child = new GameObject("Cam");
            child.transform.SetParent(_rig.transform, false);
            child.transform.localPosition = new Vector3(0f, 20f, -20f);
            child.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            child.AddComponent<Camera>();
            _cam = child.transform;
            _ctrl = _rig.AddComponent<RTSCameraController>();
        }

        [TearDown]
        public void TearDown() { if (_rig != null) Object.DestroyImmediate(_rig); }

        private void SetZoomHeight(float h)
        {
            var f = typeof(RTSCameraController).GetField("_targetCameraLocalPos", BindingFlags.NonPublic | BindingFlags.Instance);
            f.SetValue(_ctrl, new Vector3(0f, h, -h));
            _ctrl.ApplyCameraPose(-1f);
        }

        private float Pitch() => _cam.localEulerAngles.x;

        [Test]
        public void Pitch_IsFlatAtMinHeight_AndSteepAtMaxHeight()
        {
            SetZoomHeight(_ctrl.MinHeight);
            Assert.AreEqual(_ctrl.ZoomedInPitch, Pitch(), 0.05f);
            SetZoomHeight(_ctrl.MaxHeight);
            Assert.AreEqual(_ctrl.ZoomedOutPitch, Pitch(), 0.05f);
            Assert.Greater(_ctrl.ZoomedOutPitch, _ctrl.ZoomedInPitch);
        }

        [Test]
        public void Pitch_InterpolatesBetweenExtremes_AndKeepsFocalPointOnRig()
        {
            SetZoomHeight((_ctrl.MinHeight + _ctrl.MaxHeight) * 0.5f);
            Assert.Greater(Pitch(), _ctrl.ZoomedInPitch);
            Assert.Less(Pitch(), _ctrl.ZoomedOutPitch);

            var plane = new Plane(Vector3.up, _rig.transform.position);
            Assert.IsTrue(plane.Raycast(new Ray(_cam.position, _cam.forward), out float d));
            Vector3 hit = _cam.position + _cam.forward * d;
            Assert.AreEqual(0f, hit.x, 0.01f);
            Assert.AreEqual(0f, hit.z, 0.01f);
        }

        [Test]
        public void Reset_StillRestoresInitialZoom_AndPitchFollowsIt()
        {
            Vector3 init = _ctrl.InitialCameraLocalPos;
            SetZoomHeight(_ctrl.MaxHeight);
            _ctrl.ResetCameraView();
            _ctrl.ApplyCameraPose(-1f);
            Assert.AreEqual(init, _ctrl.TargetCameraLocalPos);
            Assert.AreEqual(init.y, _cam.localPosition.y, 0.01f);
            Assert.AreEqual(_ctrl.PitchForHeight(init.y), Pitch(), 0.05f);
        }

        [Test]
        public void Coupling_CanBeDisabled_KeepsExistingPitch()
        {
            _ctrl.CoupleZoomPitch = false;
            SetZoomHeight(_ctrl.MaxHeight);
            Assert.AreEqual(45f, Pitch(), 0.05f);
        }
    }

    [TestFixture]
    public class RallyBannerAndPingTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown() { if (_go != null) Object.DestroyImmediate(_go); }

        private RallyPoint MakeRally(PlayerSlot owner)
        {
            _go = new GameObject("RallyBuilding");
            var rally = _go.AddComponent<RallyPoint>();
            _go.GetComponent<Building>().SetOwner(owner);
            return rally;
        }

        private static void AssertColor(Color e, Color a)
        {
            Assert.AreEqual(e.r, a.r, 1e-4f); Assert.AreEqual(e.g, a.g, 1e-4f);
            Assert.AreEqual(e.b, a.b, 1e-4f); Assert.AreEqual(e.a, a.a, 1e-4f);
        }

        [Test]
        public void Banner_IsCreatedWithTeamColor_ForP1AndP2()
        {
            var rally = MakeRally(PlayerSlot.P1);
            rally.SetRallyPoint(new Vector3(10f, 0f, 0f));
            rally.RefreshFlag(true);
            Assert.IsNotNull(rally.FlagRoot);
            Assert.IsNotNull(rally.FlagRoot.transform.Find("Banner"));
            AssertColor(RallyPoint.ColorForOwner(PlayerSlot.P1), rally.FlagColor);

            _go.GetComponent<Building>().SetOwner(PlayerSlot.P2);
            rally.RefreshFlag(true);
            AssertColor(RallyPoint.ColorForOwner(PlayerSlot.P2), rally.FlagColor);
            Assert.AreNotEqual(RallyPoint.ColorForOwner(PlayerSlot.P1), RallyPoint.ColorForOwner(PlayerSlot.P2));
        }

        [Test]
        public void DashedLine_HasMultipleDashes_ScalingWithDistance_AndHidesWithBanner()
        {
            var rally = MakeRally(PlayerSlot.P1);
            rally.SetRallyPoint(new Vector3(0f, 0f, 5f));
            rally.RefreshFlag(true);
            int near = rally.ActiveDashCount;
            Assert.GreaterOrEqual(near, 2);

            rally.SetRallyPoint(new Vector3(0f, 0f, 20f));
            rally.RefreshFlag(true);
            Assert.Greater(rally.ActiveDashCount, near);

            rally.RefreshFlag(false);
            Assert.IsFalse(rally.FlagRoot.activeSelf);
        }

        [Test]
        public void MovePing_Spawns_WithLayeredRings()
        {
            var ping = GroundMarker.Spawn(new Vector3(3f, 0f, 3f));
            try { Assert.GreaterOrEqual(ping.RingCount, 2); }
            finally { Object.DestroyImmediate(ping.gameObject); }
        }
    }
}
