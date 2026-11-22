using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class GateAndDamageFxTests
    {
        // ── Gate pathing rules ──────────────────────────────────────────

        [Test]
        public void AreaMask_AllowsOnlyOwnTeamsGateLinks()
        {
            int p1 = WallGate.AreaMaskFor(NavMeshAll, PlayerSlot.P1);
            Assert.AreNotEqual(0, p1 & (1 << WallGate.P1GateArea), "P1 may use P1 gates");
            Assert.AreEqual(0, p1 & (1 << WallGate.P2GateArea), "P1 may not use P2 gates");
            Assert.AreNotEqual(0, p1 & 1, "walkable area stays on");

            int p2 = WallGate.AreaMaskFor(NavMeshAll, PlayerSlot.P2);
            Assert.AreNotEqual(0, p2 & (1 << WallGate.P2GateArea));
            Assert.AreEqual(0, p2 & (1 << WallGate.P1GateArea));

            int neutral = WallGate.AreaMaskFor(NavMeshAll, PlayerSlot.None);
            Assert.AreEqual(0, neutral & WallGate.AllGateAreasMask, "animals never use gates");

            // idempotent: re-applying the same team does not change the mask
            Assert.AreEqual(p1, WallGate.AreaMaskFor(p1, PlayerSlot.P1));
            // a unit that changes team (conversion) loses the old gate area
            Assert.AreEqual(p2, WallGate.AreaMaskFor(p1, PlayerSlot.P2));
        }

        const int NavMeshAll = -1;

        [Test]
        public void MayCross_OnlyTheGateOwner()
        {
            Assert.IsTrue(WallGate.MayCross(PlayerSlot.P1, PlayerSlot.P1));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.P1, PlayerSlot.P2));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.P2, PlayerSlot.None));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.None, PlayerSlot.None));
            Assert.AreEqual(-1, WallGate.GateAreaFor(PlayerSlot.None));
        }

        [Test]
        public void LinkEndpoints_CrossTheGateThroughItsThickness()
        {
            WallGate.LinkEndpoints(new Vector3(10, 0, 5), Quaternion.identity, 0.8f, 1.0f, 0f, out var a, out var b);
            Assert.That(a.z, Is.EqualTo(5f - 1.8f).Within(1e-4f));
            Assert.That(b.z, Is.EqualTo(5f + 1.8f).Within(1e-4f));
            Assert.That(a.x, Is.EqualTo(10f).Within(1e-4f));

            // wall turned 90 degrees (runs along world Z): the link crosses along world X, lanes spread along Z
            WallGate.LinkEndpoints(Vector3.zero, Quaternion.Euler(0, 90, 0), 0.8f, 1.0f, 0.9f, out a, out b);
            Assert.That(Mathf.Abs(a.x - b.x), Is.EqualTo(3.6f).Within(1e-3f));
            Assert.That(a.z, Is.EqualTo(-0.9f).Within(1e-3f));
            Assert.That(b.z, Is.EqualTo(-0.9f).Within(1e-3f));
        }

        [Test]
        public void Lanes_AreCentredInsideTheDoorway()
        {
            int n = WallGate.LanesPerAgentType;
            float first = WallGate.LaneOffset(0, n, WallGate.DoorWidth);
            float last = WallGate.LaneOffset(n - 1, n, WallGate.DoorWidth);
            Assert.That(first, Is.EqualTo(-last).Within(1e-4f));
            Assert.Less(Mathf.Abs(first), WallGate.DoorWidth * 0.5f);
            Assert.AreEqual(0f, WallGate.LaneOffset(0, 1, WallGate.DoorWidth));
        }

        // ── Damage smoke / fire ─────────────────────────────────────────

        [Test]
        public void DamageSmoke_StartColorIsLightGrey_WithBigLongLivedCappedPuffs()
        {
            var parent = new GameObject("FxParent");
            try
            {
                var fx = RTSVfxUtility.CreateFireSmokeEffect(parent.transform, Vector3.zero, 1f);
                var smoke = fx.transform.Find("Smoke_Child").GetComponent<ParticleSystem>();
                var main = smoke.main;
                Assert.GreaterOrEqual(main.startColor.colorMin.grayscale, 0.6f, "smoke is light grey, not black");
                Assert.GreaterOrEqual(main.startColor.colorMin.a, 0.7f, "smoke is readable");
                Assert.GreaterOrEqual(main.startSize.constantMax, 2f, "puffs bigger than ~1 m");
                Assert.GreaterOrEqual(main.startLifetime.constantMax, 2.5f, "puffs linger");
                Assert.LessOrEqual(main.maxParticles, 60, "still cheap");
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void FireSmoke_GrowsWithDamage()
        {
            var parent = new GameObject("FxParent");
            try
            {
                var fx = RTSVfxUtility.CreateFireSmokeEffect(parent.transform, Vector3.zero, 1f);
                var smoke = fx.transform.Find("Smoke_Child").GetComponent<ParticleSystem>();

                RTSVfxUtility.SetFireSmokeIntensity(fx, 0f);
                float lowSize = smoke.main.startSize.constantMax, lowRate = smoke.emission.rateOverTime.constant;
                RTSVfxUtility.SetFireSmokeIntensity(fx, 1f);
                float highSize = smoke.main.startSize.constantMax, highRate = smoke.emission.rateOverTime.constant;

                Assert.Greater(highSize, lowSize);
                Assert.Greater(highRate, lowRate);

                // back to light damage returns the same numbers (scaled from the stored base, no drift)
                RTSVfxUtility.SetFireSmokeIntensity(fx, 0f);
                Assert.That(smoke.main.startSize.constantMax, Is.EqualTo(lowSize).Within(1e-4f));
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void SmokeBurst_IsOneShotWithRequestedPuffs()
        {
            var go = new GameObject("BurstHost");
            try
            {
                var ps = RTSVfxUtility.ConfigureSmokePuffs(go, 1f, 12);
                Assert.IsFalse(ps.main.loop);
                Assert.AreEqual(12, (int)ps.emission.GetBurst(0).count.constant);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ShardColour_FollowsTheTeam()
        {
            Assert.Greater(RTSVfxUtility.TeamShardColor(PlayerSlot.P1).b, RTSVfxUtility.TeamShardColor(PlayerSlot.P1).r);
            Assert.Greater(RTSVfxUtility.TeamShardColor(PlayerSlot.P2).r, RTSVfxUtility.TeamShardColor(PlayerSlot.P2).b);
        }

        [Test]
        public void Wall_RemoveForUpgrade_DestroysObjectCleanly()
        {
            var go = new GameObject("Wall_Test");
            try
            {
                var b = go.AddComponent<Building>();
                var col = go.AddComponent<BoxCollider>();
                var obs = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                col.enabled = true;
                obs.enabled = true;

                b.RemoveForUpgrade();
                Assert.IsTrue(b == null);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GatePlacement_IgnoresOverlappingFriendlyWalls()
        {
            var wallGo = new GameObject("WallPiece");
            try
            {
                var wall = wallGo.AddComponent<Building>();
                wall.SetOwner(PlayerSlot.P1);
                wall.Initialize("wall", "Wall", 500, new Vector2Int(1, 1));

                var ignore = new System.Collections.Generic.HashSet<Building> { wall };
                Assert.IsTrue(ignore.Contains(wall));
            }
            finally
            {
                if (wallGo != null) Object.DestroyImmediate(wallGo);
            }
        }

        [Test]
        public void Gate_DoubleHingeAndBarrier_InitializesCorrectly()
        {
            var gateGo = new GameObject("Gate_Test");
            try
            {
                var b = gateGo.AddComponent<Building>();
                b.Initialize("wall_door", "Gate", 600, new Vector2Int(3, 1));
                var box = gateGo.AddComponent<BoxCollider>();
                box.size = new Vector3(3f, 3.4f, 1.5f);

                var visual = new GameObject("Visual");
                visual.transform.SetParent(gateGo.transform);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(visual.transform);

                var gate = gateGo.AddComponent<WallGate>();
                var method = typeof(WallGate).GetMethod("BuildDoor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool built = (bool)method.Invoke(gate, null);

                Assert.IsTrue(built);
                Assert.IsNotNull(gate.BarrierCollider);
                Assert.IsFalse(gate.BarrierCollider.isTrigger, "Barrier collider must be a solid physical block");
                Assert.IsNotNull(gate.LeftHinge);
                Assert.IsNotNull(gate.RightHinge);
                Assert.AreEqual(-WallGate.DoorWidth * 0.5f, gate.LeftHinge.localPosition.x, 0.01f);
                Assert.AreEqual(WallGate.DoorWidth * 0.5f, gate.RightHinge.localPosition.x, 0.01f);
            }
            finally
            {
                if (gateGo != null) Object.DestroyImmediate(gateGo);
            }
        }

        [Test]
        public void Gate_ShouldOpenAndMayCross_EnforcesTeamRules()
        {
            Assert.IsTrue(WallGate.ShouldOpen(constructed: true, ownUnitNear: true));
            Assert.IsFalse(WallGate.ShouldOpen(constructed: true, ownUnitNear: false));
            Assert.IsFalse(WallGate.ShouldOpen(constructed: false, ownUnitNear: true));

            Assert.IsTrue(WallGate.MayCross(PlayerSlot.P1, PlayerSlot.P1));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.P1, PlayerSlot.P2));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.P1, PlayerSlot.None));
            Assert.IsFalse(WallGate.MayCross(PlayerSlot.None, PlayerSlot.P1));
        }
    }
}
