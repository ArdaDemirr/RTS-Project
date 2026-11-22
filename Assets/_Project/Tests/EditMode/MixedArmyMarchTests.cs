using System.Collections.Generic;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>TASKS 7.10: role-ordered formation slots and the common march speed of a mixed army.</summary>
    public class MixedArmyMarchTests
    {
        static readonly Vector3 Fwd = Vector3.forward;

        [Test]
        public void RoleRank_CavalryFront_InfantryMiddle_RangedBack()
        {
            Assert.AreEqual(0, FormationMath.RoleRank(UnitRole.Cavalry));
            Assert.AreEqual(1, FormationMath.RoleRank(UnitRole.Melee));
            Assert.AreEqual(2, FormationMath.RoleRank(UnitRole.Ranged));
            Assert.AreEqual(2, FormationMath.RoleRank(UnitRole.Mage));
        }

        [Test]
        public void IsMixed_OnlyWhenRolesDiffer()
        {
            Assert.IsFalse(FormationMath.IsMixed(new[] { 1, 1, 1 }));
            Assert.IsTrue(FormationMath.IsMixed(new[] { 0, 1 }));
        }

        [Test]
        public void AssignByRole_PutsCavalryInFrontRanks_ArchersInBack()
        {
            // 12 units in a Line wrap into ranks of 6: 4 archers listed first, then 4 infantry, then 4 cavalry
            var ranks = new List<int>();
            for (int i = 0; i < 4; i++) ranks.Add(2);
            for (int i = 0; i < 4; i++) ranks.Add(1);
            for (int i = 0; i < 4; i++) ranks.Add(0);
            var slots = FormationMath.Slots(12, Vector3.zero, Fwd, FormationMath.DefaultSpacing, MilitaryFormation.Box);
            var positions = new List<Vector3>();
            for (int i = 0; i < 12; i++) positions.Add(new Vector3(i, 0, -10));

            int[] slotOf = FormationMath.AssignByRole(positions, ranks, slots, Fwd);

            var used = new HashSet<int>();
            float cavMinZ = float.MaxValue, infMaxZ = float.MinValue, infMinZ = float.MaxValue, arcMaxZ = float.MinValue;
            for (int i = 0; i < 12; i++)
            {
                Assert.GreaterOrEqual(slotOf[i], 0);
                Assert.IsTrue(used.Add(slotOf[i]), "slots are distinct");
                float z = slots[slotOf[i]].z;
                if (ranks[i] == 0) cavMinZ = Mathf.Min(cavMinZ, z);
                if (ranks[i] == 1) { infMaxZ = Mathf.Max(infMaxZ, z); infMinZ = Mathf.Min(infMinZ, z); }
                if (ranks[i] == 2) arcMaxZ = Mathf.Max(arcMaxZ, z);
            }
            Assert.GreaterOrEqual(cavMinZ, infMaxZ - 0.01f, "cavalry in front of infantry");
            Assert.GreaterOrEqual(infMinZ, arcMaxZ - 0.01f, "infantry in front of archers");
        }

        [Test]
        public void AssignByRole_FewerSlotsThanUnits_LeavesBackRankUnassigned()
        {
            var slots = FormationMath.Slots(2, Vector3.zero, Fwd, FormationMath.DefaultSpacing, MilitaryFormation.Line);
            var ranks = new[] { 2, 0, 1 };
            var positions = new List<Vector3> { Vector3.zero, Vector3.zero, Vector3.zero };
            int[] slotOf = FormationMath.AssignByRole(positions, ranks, slots, Fwd);
            Assert.GreaterOrEqual(slotOf[1], 0);
            Assert.GreaterOrEqual(slotOf[2], 0);
            Assert.AreEqual(-1, slotOf[0]);
        }

        [Test]
        public void CommonSpeed_IsTheSlowestMember()
        {
            Assert.AreEqual(4.8f, FormationMath.CommonSpeed(new[] { 8.25f, 4.8f, 5.1f }), 1e-4f);
            Assert.AreEqual(0f, FormationMath.CommonSpeed(new float[0]));
        }

        static UnitMovement NewMover(string name)
        {
            var go = new GameObject(name);
            var m = go.AddComponent<UnitMovement>();   // RequireComponent adds the NavMeshAgent
            // Awake does not run in EditMode: run it so the agent reference is set
            typeof(UnitMovement).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(m, null);
            return m;
        }

        [Test]
        public void MarchGroup_SetsCommonSpeed_AndReleaseRestores()
        {
            var a = NewMover("a"); var b = NewMover("b");
            try
            {
                a.Agent.speed = 8.25f; b.Agent.speed = 4.8f;
                var g = MarchGroup.Form(new[] { a, b });
                Assert.IsTrue(a.IsMarching && b.IsMarching);
                Assert.AreEqual(4.8f, g.Speed, 1e-4f);

                a.ReleaseMarchGroup();   // attack order / combat
                Assert.IsFalse(a.IsMarching || b.IsMarching);
                Assert.AreEqual(8.25f, a.Agent.speed, 1e-4f);
                Assert.AreEqual(4.8f, b.Agent.speed, 1e-4f);
            }
            finally { Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); }
        }

        [Test]
        public void MarchGroup_NewOrderLeavesGroup_AndSlowestLeavingSpeedsOthersUp()
        {
            var a = NewMover("a"); var b = NewMover("b"); var c = NewMover("c");
            try
            {
                a.Agent.speed = 8.25f; b.Agent.speed = 4.8f; c.Agent.speed = 5.1f;
                var g = MarchGroup.Form(new[] { a, b, c });
                Assert.AreEqual(4.8f, g.Speed, 1e-4f);

                b.Stop();   // slowest leaves (stop / new order / arrival share this path)
                Assert.IsFalse(b.IsMarching);
                Assert.AreEqual(4.8f, b.Agent.speed, 1e-4f);
                Assert.AreEqual(5.1f, g.Speed, 1e-4f);

                a.Stop();   // only one member left: no sync needed, everyone back to own speed
                Assert.IsFalse(c.IsMarching);
                Assert.AreEqual(5.1f, c.Agent.speed, 1e-4f);
                Assert.AreEqual(8.25f, a.Agent.speed, 1e-4f);
            }
            finally { Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); Object.DestroyImmediate(c.gameObject); }
        }
    }
}
