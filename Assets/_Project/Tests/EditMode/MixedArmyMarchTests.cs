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

        static Unit NewUnit(string id, UnitRole role, float range)
        {
            var go = new GameObject("Unit_" + id);
            var u = go.AddComponent<Unit>();
            u.Initialize(id, id, role, 100, 10, 5f, Emberfront.Core.PlayerSlot.P1, range);
            return u;
        }

        [Test]
        public void FormationTier_OrdersFiveTiers_FrontToBack()
        {
            var cav = NewUnit("cavalry", UnitRole.Cavalry, 1.8f);
            var knight = NewUnit("knight", UnitRole.Cavalry, 1.8f);
            var horseArcher = NewUnit("horse_archer", UnitRole.Cavalry, 8.0f);
            var dragoon = NewUnit("horse_rifleman", UnitRole.Cavalry, 10.0f);
            var spear = NewUnit("spearman", UnitRole.Melee, 1.6f);
            var sword = NewUnit("swordsman", UnitRole.Melee, 1.6f);
            var archer = NewUnit("archer", UnitRole.Ranged, 9.0f);
            var rifle = NewUnit("rifleman", UnitRole.Ranged, 11.0f);
            var worker = NewUnit("worker", UnitRole.Worker, 1.5f);
            try
            {
                Assert.AreEqual(0, FormationMath.FormationTier(cav), "melee cavalry = tier 0");
                Assert.AreEqual(0, FormationMath.FormationTier(knight), "knight = tier 0");
                Assert.AreEqual(1, FormationMath.FormationTier(horseArcher), "horse archer = tier 1");
                Assert.AreEqual(1, FormationMath.FormationTier(dragoon), "horse rifleman = tier 1");
                Assert.AreEqual(2, FormationMath.FormationTier(spear), "spearman = tier 2");
                Assert.AreEqual(2, FormationMath.FormationTier(sword), "swordsman = tier 2");
                Assert.AreEqual(3, FormationMath.FormationTier(archer), "archer = tier 3");
                Assert.AreEqual(3, FormationMath.FormationTier(rifle), "rifleman = tier 3");
                Assert.AreEqual(4, FormationMath.FormationTier(worker), "worker = tier 4");
            }
            finally
            {
                foreach (var u in new[] { cav, knight, horseArcher, dragoon, spear, sword, archer, rifle, worker })
                    Object.DestroyImmediate(u.gameObject);
            }
        }

        [Test]
        public void DefaultTierSlots_OrdersAllFiveTiers_WithZeroSelectionRingOverlap()
        {
            // 3 melee cav (0), 3 ranged cav (1), 4 melee inf (2), 4 ranged inf (3), 2 workers (4)
            var tiers = new List<int> { 4, 3, 2, 1, 0, 3, 2, 0, 1, 3, 2, 4, 0, 1, 3, 2 };
            var slots = FormationMath.DefaultTierSlots(tiers, Vector3.zero, Fwd,
                FormationMath.DefaultSpacing, FormationMath.MountedUnitSpacing, out int[] slotTiers);

            Assert.AreEqual(tiers.Count, slots.Count);

            var positions = new List<Vector3>();
            for (int i = 0; i < tiers.Count; i++) positions.Add(new Vector3(i * 0.5f, 0f, -20f));
            int[] assign = FormationMath.AssignByTier(positions, tiers, slots, slotTiers);

            var minZ = new float[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue };
            var maxZ = new float[] { float.MinValue, float.MinValue, float.MinValue, float.MinValue, float.MinValue };
            var used = new HashSet<int>();

            for (int i = 0; i < tiers.Count; i++)
            {
                Assert.GreaterOrEqual(assign[i], 0);
                Assert.IsTrue(used.Add(assign[i]), "all slots must be unique");
                int t = tiers[i];
                Assert.AreEqual(t, slotTiers[assign[i]], "unit must land in its own tier");
                float z = slots[assign[i]].z;
                minZ[t] = Mathf.Min(minZ[t], z);
                maxZ[t] = Mathf.Max(maxZ[t], z);
            }

            for (int t = 0; t < 4; t++)
                Assert.Greater(minZ[t], maxZ[t + 1] + 0.5f, $"tier {t} must be cleanly in front of tier {t + 1}");

            // Check pairwise separation: no two selection rings overlap
            for (int i = 0; i < slots.Count; i++)
            {
                float ri = (slotTiers[i] <= 1) ? 1.18f : 0.72f;
                for (int j = i + 1; j < slots.Count; j++)
                {
                    float rj = (slotTiers[j] <= 1) ? 1.18f : 0.72f;
                    float dist = (slots[i] - slots[j]).magnitude;
                    Assert.Greater(dist, ri + rj + 0.1f, $"slots {i} (t{slotTiers[i]}) and {j} (t{slotTiers[j]}) rings overlap");
                }
            }
        }

        [Test]
        public void WorkersOnly_DefaultFormation_SpacedCleanlyWithNoOverlap()
        {
            var tiers = new[] { 4, 4, 4, 4, 4, 4, 4, 4 };
            var slots = FormationMath.DefaultTierSlots(tiers, Vector3.zero, Fwd,
                FormationMath.DefaultSpacing, FormationMath.MountedUnitSpacing, out _);

            Assert.AreEqual(8, slots.Count);
            for (int i = 0; i < slots.Count; i++)
                for (int j = i + 1; j < slots.Count; j++)
                    Assert.GreaterOrEqual((slots[i] - slots[j]).magnitude, FormationMath.DefaultSpacing - 0.01f);
        }

        [Test]
        public void SelectionManager_ToggleFormation_SwitchesToAndFromDefault()
        {
            var go = new GameObject("TestSelMgr");
            var mgr = go.AddComponent<SelectionManager>();
            try
            {
                Assert.AreEqual(MilitaryFormation.Default, mgr.CurrentFormation);
                mgr.ToggleFormation(MilitaryFormation.Line);
                Assert.AreEqual(MilitaryFormation.Line, mgr.CurrentFormation);
                mgr.ToggleFormation(MilitaryFormation.Line);
                Assert.AreEqual(MilitaryFormation.Default, mgr.CurrentFormation, "clicking active formation returns to Default");
                mgr.ToggleFormation(MilitaryFormation.Staggered);
                Assert.AreEqual(MilitaryFormation.Staggered, mgr.CurrentFormation);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MarchGroup_SpeedFor_CavalryCatchesUpOnReverseTurn_ThenLocksToCommonSpeed()
        {
            var cav = NewMover("cav"); var inf = NewMover("inf");
            try
            {
                cav.Agent.speed = 8.25f; inf.Agent.speed = 4.8f;
                // Army was facing +Z (cav at z=+5, inf at z=0), now turns 180 deg to -Z (target around z=-30):
                // cav's new front slot is z=-33 (38m away), inf's new back slot is z=-30 (30m away).
                cav.transform.position = new Vector3(0, 0, 5f);
                inf.transform.position = new Vector3(0, 0, 0f);
                cav.MoveTo(new Vector3(0, 0, -33f));
                inf.MoveTo(new Vector3(0, 0, -30f));

                var g = MarchGroup.Form(new[] { cav, inf });
                Assert.AreEqual(4.8f, g.Speed, 1e-4f);
                Assert.Greater(g.SpeedFor(cav), 8.0f, "trailing cavalry accelerates to OwnSpeed to overtake into front");

                // Once cavalry overtakes into its front position (same remaining distance as infantry):
                cav.transform.position = new Vector3(0, 0, -13f); // 20m left
                inf.transform.position = new Vector3(0, 0, -10f); // 20m left
                Assert.AreEqual(4.8f, g.SpeedFor(cav), 1e-4f, "cavalry in position locks smoothly to CommonSpeed");
                Assert.AreEqual(4.8f, g.SpeedFor(inf), 1e-4f);
            }
            finally { Object.DestroyImmediate(cav.gameObject); Object.DestroyImmediate(inf.gameObject); }
        }
    }
}
