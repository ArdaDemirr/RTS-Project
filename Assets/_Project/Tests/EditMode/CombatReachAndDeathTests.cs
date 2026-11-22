using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Tests.EditMode
{
    /// <summary>TASKS 3.7 (attack reach / blocked chase) and 7.9 (death stops movement, longer corpse time).</summary>
    public class CombatReachAndDeathTests
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        bool _previousAuthority;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            _previousAuthority = GameAuthority.IsAuthority;
            GameAuthority.IsAuthority = true;
        }

        [TearDown]
        public void TearDown()
        {
            GameAuthority.IsAuthority = _previousAuthority;
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        Unit NewUnit(string name, UnitRole role, PlayerSlot owner, Vector3 pos, float range = -1f)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            go.transform.position = pos;
            var unit = go.AddComponent<Unit>();
            unit.Initialize(name.ToLowerInvariant(), name, role, 100, 10, 3.5f, owner, range: range);
            return unit;
        }

        static UnitCombat CombatOf(Unit u) => u.GetComponent<UnitCombat>() ?? u.gameObject.AddComponent<UnitCombat>();

        // ---------------- 3.7 pure reach rules ----------------

        [Test]
        public void IsInAttackRange_UsesHysteresisOnlyWhileCooling()
        {
            Assert.IsTrue(CombatReach.IsInAttackRange(1.5f, 1.55f, false, false));
            Assert.IsFalse(CombatReach.IsInAttackRange(1.8f, 1.55f, false, false));
            Assert.IsTrue(CombatReach.IsInAttackRange(1.8f, 1.55f, true, false), "inside the 0.35 m buffer while the swing cools down");
            Assert.IsFalse(CombatReach.IsInAttackRange(2.0f, 1.55f, true, false));
        }

        [Test]
        public void IsInAttackRange_StalledAtBuildingGetsCarvingSlack()
        {
            Assert.IsFalse(CombatReach.IsInAttackRange(2.3f, 1.55f, false, false));
            Assert.IsTrue(CombatReach.IsInAttackRange(2.3f, 1.55f, false, true), "melee blocked by the carved NavMesh edge still hits the wall");
            Assert.IsFalse(CombatReach.IsInAttackRange(3.0f, 1.55f, false, true), "slack is bounded");
        }

        [Test]
        public void EdgeDistanceFromCenter_SubtractsBodyRadiusAndIgnoresHeight()
        {
            float d = CombatReach.EdgeDistanceFromCenter(new Vector3(3f, 0f, 0f), new Vector3(0f, 1.2f, 0f), 1.5f);
            Assert.AreEqual(1.5f, d, 1e-4f);
            Assert.AreEqual(0f, CombatReach.EdgeDistanceFromCenter(Vector3.zero, new Vector3(0.2f, 0f, 0f), 1f), 1e-4f, "never negative");
        }

        [Test]
        public void FlankAngle_CyclesAroundTheTarget()
        {
            Assert.AreEqual(0f, CombatReach.FlankAngle(0));
            Assert.AreEqual(60f, CombatReach.FlankAngle(1));
            Assert.AreEqual(-60f, CombatReach.FlankAngle(2));
            Assert.AreEqual(120f, CombatReach.FlankAngle(3));
            Assert.AreEqual(-120f, CombatReach.FlankAngle(4));
            Assert.AreEqual(180f, CombatReach.FlankAngle(5));
            Assert.AreEqual(60f, CombatReach.FlankAngle(6), "cycle repeats for player-commanded attackers");
        }

        [Test]
        public void ApproachPoint_LiesOnRingOnTheChosenSide()
        {
            Vector3 target = new Vector3(10f, 0f, 0f);
            Vector3 fromAttacker = new Vector3(-1f, 0f, 0f);   // attacker west of the target

            Vector3 straight = CombatReach.ApproachPoint(target, fromAttacker, 1.2f, 0, 0f);
            Assert.AreEqual(8.8f, straight.x, 1e-4f);
            Assert.AreEqual(0f, straight.z, 1e-4f);

            Vector3 behind = CombatReach.ApproachPoint(target, fromAttacker, 1.2f, 5, 0f);
            Assert.AreEqual(11.2f, behind.x, 1e-4f, "attempt 5 walks round to the far side");

            Vector3 flank = CombatReach.ApproachPoint(target, fromAttacker, 1.2f, 1, 0.5f);
            Assert.AreEqual(1.2f, CombatReach.HorizontalDistance(flank, target), 1e-4f);
            Assert.AreEqual(0.5f, flank.y, 1e-4f);
        }

        [Test]
        public void ChaseProgress_StallsOnlyWhenNeitherCloserNorMoving()
        {
            var chase = new ChaseProgress();
            Assert.IsFalse(chase.Tick(5f, Vector3.zero, 0.1f));
            for (int i = 0; i < 9; i++) Assert.IsFalse(chase.Tick(5f, Vector3.zero, 0.1f));
            Assert.IsTrue(chase.Tick(5f, Vector3.zero, 0.2f), "1 s blocked behind friends");

            chase.Reset();
            Vector3 pos = Vector3.zero;
            for (int i = 0; i < 30; i++)
            {
                pos += new Vector3(0.3f, 0f, 0f);                  // kiting target: walking but distance unchanged
                Assert.IsFalse(chase.Tick(5f, pos, 0.1f));
            }

            chase.Reset();
            float d = 6f;
            for (int i = 0; i < 30; i++)
            {
                d -= 0.2f;                                         // closing in
                Assert.IsFalse(chase.Tick(d, Vector3.zero, 0.1f));
            }
        }

        // ---------------- 3.7 centre vs edge (big bodies) ----------------

        [Test]
        public void StandGround_AcceptsAdjacentBigTargetByEdgeDistance()
        {
            var me = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, Vector3.zero, range: 1.5f);
            var horse = NewUnit("Knight", UnitRole.Cavalry, PlayerSlot.P2, new Vector3(1.9f, 0f, 0f));
            horse.GetComponent<NavMeshAgent>().radius = 0.75f;   // centre 1.9 m away = 1.15 m from its flank, inside the 1.55 m melee reach

            var combat = CombatOf(me);
            combat.SetStance(UnitStance.StandGround);
            combat.CommandAttack(horse, false);

            Assert.IsTrue(combat.IsAttacking, "range is measured to the target's edge, not centre-to-centre");
            Assert.AreEqual(horse, combat.TargetUnit);
        }

        [Test]
        public void StandGround_StillRejectsFarTarget()
        {
            var me = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, Vector3.zero, range: 1.5f);
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2, new Vector3(6f, 0f, 0f));
            var combat = CombatOf(me);
            combat.SetStance(UnitStance.StandGround);
            combat.CommandAttack(enemy, false);
            Assert.IsFalse(combat.IsAttacking);
        }

        // ---------------- 7.9 death ----------------

        [Test]
        public void CorpseLingers_TwiceAsLongAsBefore()
        {
            Assert.GreaterOrEqual(Unit.CorpseLingerSeconds, 7f);
        }

        [Test]
        public void Death_StopsAgentCombatAndPinsCorpse()
        {
            var me = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, new Vector3(2f, 0f, 3f));
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2, new Vector3(8f, 0f, 3f));
            var combat = CombatOf(me);
            combat.CommandAttack(enemy, true);
            Assert.IsTrue(combat.IsAttacking);
            Quaternion fallRot = me.transform.rotation;

            me.TakeDamage(1000);

            Assert.IsTrue(me.IsDead);
            Assert.IsFalse(me.GetComponent<NavMeshAgent>().enabled, "the dead unit leaves the NavMesh crowd");
            Assert.IsFalse(combat.IsAttacking, "no chasing / facing after death");
            Assert.IsNull(combat.TargetUnit);
            Assert.IsTrue(me.IsCorpsePinned);

            // something (combat facing, NetworkTransform interpolation) nudges the root after death
            me.transform.SetPositionAndRotation(new Vector3(4f, -0.3f, 5f), Quaternion.Euler(0f, 70f, 0f));
            me.HoldCorpsePose();

            Assert.AreEqual(2f, me.transform.position.x, 1e-4f);
            Assert.AreEqual(3f, me.transform.position.z, 1e-4f);
            Assert.AreEqual(-0.3f, me.transform.position.y, 1e-4f, "height stays free (a carcass may sink)");
            Assert.Less(Quaternion.Angle(fallRot, me.transform.rotation), 0.01f, "no turning toward the old target");
        }

        [Test]
        public void DeadUnit_RefusesNewAttackOrders()
        {
            var me = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, Vector3.zero);
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2, new Vector3(1f, 0f, 0f));
            var combat = CombatOf(me);
            me.TakeDamage(1000);

            combat.CommandAttack(enemy, true);
            Assert.IsFalse(combat.IsAttacking);
        }

        [Test]
        public void PinnedCorpsePosition_KeepsSpotOfDeathAndCurrentHeight()
        {
            var p = Unit.PinnedCorpsePosition(new Vector3(1f, 0f, 2f), new Vector3(9f, -1f, 9f));
            Assert.AreEqual(new Vector3(1f, -1f, 2f), p);
        }
    }
}
