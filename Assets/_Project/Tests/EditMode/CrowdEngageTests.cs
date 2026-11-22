using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Melee crowd engage: ring slots around a target (MeleeSlots math).</summary>
    public class CrowdEngageTests
    {
        [Test]
        public void SlotRing_IsInsideMeleeReach()
        {
            // swordsman vs swordsman: radius 0.38, range 1.6
            float r = 0.38f;
            float ring = MeleeSlots.RingRadius(r, r);
            float edgeGapAtSlot = ring - r;                       // our centre to the target's surface
            Assert.Less(edgeGapAtSlot, UnitCombat.MeleeReach(1.6f, r), "standing on the slot must be in reach");
            Assert.Greater(ring - 2f * r, 0.3f, "visible body gap at the slot");
        }

        [Test]
        public void SlotCount_ScalesWithRingAndBodySize()
        {
            int small = MeleeSlots.SlotCount(MeleeSlots.RingRadius(0.38f, 0.38f), 0.38f);
            int bigTarget = MeleeSlots.SlotCount(MeleeSlots.RingRadius(1.0f, 0.38f), 0.38f);
            int bigAttacker = MeleeSlots.SlotCount(MeleeSlots.RingRadius(0.38f, 0.7f), 0.7f);
            Assert.GreaterOrEqual(small, 6, "a normal unit can be surrounded by about 6-8 swordsmen");
            Assert.Greater(bigTarget, small);
            Assert.Less(bigAttacker, small + 1);
            Assert.GreaterOrEqual(MeleeSlots.SlotCount(0.1f, 2f), 3);
            Assert.LessOrEqual(MeleeSlots.SlotCount(50f, 0.1f), 16);
        }

        [Test]
        public void NeighbouringSlots_DoNotOverlap()
        {
            float r = 0.38f;
            float ring = MeleeSlots.RingRadius(r, r);
            int n = MeleeSlots.SlotCount(ring, r);
            Vector3 a = MeleeSlots.Point(Vector3.zero, MeleeSlots.CandidateAngle(0f, 0, n), ring);
            Vector3 b = MeleeSlots.Point(Vector3.zero, MeleeSlots.CandidateAngle(0f, 1, n), ring);
            Assert.IsFalse(MeleeSlots.Overlaps(a, b, r, r));
        }

        [Test]
        public void CandidateAngles_StartOnOurSideAndAlternate()
        {
            int n = 8;
            float step = 2f * Mathf.PI / n;
            Assert.AreEqual(1f, MeleeSlots.CandidateAngle(1f, 0, n), 1e-5f);
            Assert.AreEqual(1f + step, MeleeSlots.CandidateAngle(1f, 1, n), 1e-5f);
            Assert.AreEqual(1f - step, MeleeSlots.CandidateAngle(1f, 2, n), 1e-5f);
            Assert.AreEqual(1f + 2f * step, MeleeSlots.CandidateAngle(1f, 3, n), 1e-5f);
        }

        [Test]
        public void Point_And_AngleOf_RoundTrip()
        {
            Vector3 c = new Vector3(3f, 1f, -2f);
            Vector3 p = MeleeSlots.Point(c, 0.7f, 1.5f);
            Assert.AreEqual(1.5f, CombatReach.HorizontalDistance(c, p), 1e-4f);
            Assert.AreEqual(0.7f, MeleeSlots.AngleOf(c, p), 1e-4f);
            Assert.AreEqual(c.y, p.y);
            Assert.AreEqual(Mathf.PI, MeleeSlots.AngleDelta(0f, Mathf.PI), 1e-4f);
            Assert.AreEqual(0.2f, MeleeSlots.AngleDelta(-Mathf.PI + 0.1f, Mathf.PI - 0.1f), 1e-4f);
        }

        [Test]
        public void OuterLane_ClearsAttackersStandingAtFullReach()
        {
            float r = 0.38f;
            float ring = MeleeSlots.RingRadius(r, r);
            float outer = MeleeSlots.OuterRadius(ring, r);
            float farthestAttacker = r + UnitCombat.MeleeReach(1.6f, r);   // centre of an attacker hitting at max reach
            Assert.GreaterOrEqual(outer - farthestAttacker, 2f * r - 0.05f, "circling lane must pass outside the striking crowd");
        }
    }
}
