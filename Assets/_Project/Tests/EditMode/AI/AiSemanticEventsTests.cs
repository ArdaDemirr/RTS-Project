using System;
using System.Collections.Generic;
using System.Linq;
using Emberfront.AI.Snapshot;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>enemy_town_center block and enemy_unit_killed / enemy_army_destroyed / age_up events.</summary>
    public class AiSemanticEventsTests
    {
        static readonly Vector3 SouthWest = new Vector3(10f, 0f, 10f);
        static readonly Vector3 East = new Vector3(80f, 0f, 45f);

        sealed class FakeVisibility : IVisibilityService
        {
            public Func<Vector3, bool> Visible = _ => false;
            public bool IsVisibleTo(PlayerSlot viewer, Vector3 worldPos) => Visible(worldPos);
            public bool IsEntityVisibleTo(PlayerSlot viewer, IEntityView entity) => false;
            public IReadOnlyList<IEntityView> GetVisibleEnemies(PlayerSlot viewer) => new IEntityView[0];
            public string ZoneOf(Vector3 worldPos) => ZoneMap.ZoneOf(worldPos);
        }

        readonly List<GameObject> _spawned = new List<GameObject>();
        FakeVisibility _vis;
        IVisibilityService _prevVis;
        float _clock;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            GameAuthority.Reset();
            ZoneMap.SetBoundsOverride(Vector2.zero, new Vector2(90f, 90f));
            _prevVis = GameServices.Visibility;
            _vis = new FakeVisibility();
            GameServices.Visibility = _vis;
            _clock = 100f;
            AiEventRecorder.Reset();
            AiEventRecorder.TimeSource = () => _clock;
            var psGo = new GameObject("TestPlayerState");
            _spawned.Add(psGo);
            psGo.AddComponent<PlayerState>().ResetForTest(new ResourceBag(120, 340, 50, 30), initialPop: 7, initialCap: 20);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _spawned.Clear();
            GameServices.Visibility = _prevVis;
            ZoneMap.ClearOverride();
            AiEventRecorder.Reset();
            AiEventRecorder.TimeSource = null;
            GameAuthority.Reset();
        }

        Unit SpawnUnit(string id, UnitRole role, PlayerSlot owner, Vector3 pos, int hp = 40)
        {
            var go = new GameObject("TestUnit_" + id);
            _spawned.Add(go);
            go.transform.position = pos;
            var u = go.AddComponent<Unit>();
            u.Initialize(id, id, role, hp, 5, 3f, owner);
            return u;
        }

        Building SpawnTc(PlayerSlot owner, Vector3 pos)
        {
            var go = new GameObject("TestBuilding_tc");
            _spawned.Add(go);
            go.transform.position = pos;
            var b = go.AddComponent<Building>();
            b.Initialize("town_center", "town_center", 500, new Vector2Int(3, 3));
            b.SetOwner(owner);
            return b;
        }

        List<RecentEventDto> Events() => AiSnapshotBuilder.Build(PlayerSlot.P1, "m").recent_events;

        [Test]
        public void EnemyTownCenter_NullWhenNeverSeen_VisibleWhenSeen_LastSeenWhenFogged()
        {
            var tc = SpawnTc(PlayerSlot.P2, East);
            Assert.IsNull(AiSnapshotBuilder.Build(PlayerSlot.P1, "m").enemy_town_center);
            Assert.IsFalse(JObject.Parse(AiSnapshotBuilder.BuildJson(PlayerSlot.P1, "m")).ContainsKey("enemy_town_center"));

            _vis.Visible = _ => true;
            tc.TakeDamage(250);
            var seen = AiSnapshotBuilder.Build(PlayerSlot.P1, "m").enemy_town_center;
            Assert.IsTrue(seen.visible);
            Assert.AreEqual(50, seen.hp_pct);
            Assert.AreEqual("east", seen.zone);

            _vis.Visible = _ => false;
            tc.TakeDamage(100);   // damage taken in the fog must not leak
            var last = AiSnapshotBuilder.Build(PlayerSlot.P1, "m").enemy_town_center;
            Assert.IsFalse(last.visible);
            Assert.AreEqual(50, last.hp_pct);
        }

        [Test]
        public void EnemyTownCenter_IgnoresOwnTownCenter()
        {
            SpawnTc(PlayerSlot.P1, SouthWest);
            _vis.Visible = _ => true;
            Assert.IsNull(AiSnapshotBuilder.Build(PlayerSlot.P1, "m").enemy_town_center);
        }

        [Test]
        public void EnemyUnitKilled_OnlyWhenDiedWhileVisible_NotWhenWalkingIntoFog()
        {
            var a = SpawnUnit("spearman", UnitRole.Melee, PlayerSlot.P2, East);
            var b = SpawnUnit("archer", UnitRole.Ranged, PlayerSlot.P2, SouthWest);
            _vis.Visible = p => p.x > 70f || p.x < 20f;
            Events();                                   // baseline: both visible

            _clock += 1f;
            b.transform.position = new Vector3(45f, 0f, 45f);   // walks into fog, alive
            a.TakeDamage(40);                                   // dies in view
            var ev = Events();

            var kill = ev.Single(e => e.type == "enemy_unit_killed");
            Assert.AreEqual("spearman", kill.def_id);
            Assert.AreEqual("east", kill.zone);
        }

        [Test]
        public void EnemyArmyDestroyed_FiresWhenLastVisibleMilitaryDies_ButNotForWorkers()
        {
            var s1 = SpawnUnit("spearman", UnitRole.Melee, PlayerSlot.P2, East);
            var s2 = SpawnUnit("archer", UnitRole.Ranged, PlayerSlot.P2, East);
            var w = SpawnUnit("worker", UnitRole.Worker, PlayerSlot.P2, East);
            _vis.Visible = _ => true;
            Events();

            _clock += 5f;
            s1.TakeDamage(40);
            Assert.IsFalse(Events().Any(e => e.type == "enemy_army_destroyed"), "one soldier still alive");

            _clock += 5f;
            s2.TakeDamage(40);
            var ev = Events();
            Assert.AreEqual(1, ev.Count(e => e.type == "enemy_army_destroyed"));
            Assert.AreEqual(2, ev.Count(e => e.type == "enemy_unit_killed" && e.def_id != "worker"));

            _clock += 5f;
            w.TakeDamage(40);
            Assert.AreEqual(1, Events().Count(e => e.type == "enemy_army_destroyed"), "worker death adds nothing");
        }

        [Test]
        public void EnemyArmyDestroyed_NotFiredWhenArmyJustLeavesSight()
        {
            var s1 = SpawnUnit("spearman", UnitRole.Melee, PlayerSlot.P2, East);
            _vis.Visible = _ => true;
            Events();
            _clock += 2f;
            _vis.Visible = _ => false;
            Assert.IsEmpty(Events().Where(e => e.type == "enemy_army_destroyed" || e.type == "enemy_unit_killed").ToList());
            Assert.IsFalse(s1.IsDead);
        }

        [Test]
        public void AgeUp_RecordedWhenTechAgeIncreases()
        {
            var ps = PlayerState.Get(PlayerSlot.P1);
            Events();   // baseline
            _clock += 3f;
            ps.SetAge(ps.Age + 1);
            var age = Events().Single(e => e.type == "age_up");
            Assert.AreEqual("age_" + ps.Age, age.def_id);
        }
    }
}
