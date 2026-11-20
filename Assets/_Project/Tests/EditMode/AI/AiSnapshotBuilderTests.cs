using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Emberfront.AI.Snapshot;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class AiSnapshotBuilderTests
    {
        // Map 0..90 on both axes -> every zone is 30 x 30 m
        static readonly Vector3 SouthWest = new Vector3(10f, 0f, 10f);
        static readonly Vector3 North = new Vector3(45f, 0f, 80f);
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

        Unit SpawnUnit(string id, PlayerSlot owner, Vector3 pos, int hp = 40)
        {
            var go = new GameObject("TestUnit_" + id);
            _spawned.Add(go);
            go.transform.position = pos;
            var u = go.AddComponent<Unit>();
            u.Initialize(id, id, id == "worker" ? UnitRole.Worker : UnitRole.Melee, hp, 5, 3f, owner);
            return u;
        }

        Building SpawnBuilding(string id, PlayerSlot owner, Vector3 pos, bool constructed = true)
        {
            var go = new GameObject("TestBuilding_" + id);
            _spawned.Add(go);
            go.transform.position = pos;
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 500, new Vector2Int(3, 3));
            b.SetOwner(owner);
            if (!constructed)
                typeof(Building).GetField("isConstructed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(b, false);
            return b;
        }

        // ── ZoneMap ────────────────────────────────────────────────────────

        [Test]
        public void ZoneMap_CornersAndCenter_MapToExpectedZones()
        {
            ZoneMap.SetBoundsOverride(new Vector2(100f, 200f), new Vector2(300f, 300f));
            Assert.AreEqual("south_west", ZoneMap.ZoneOf(new Vector3(101f, 0f, 201f)));
            Assert.AreEqual("south_east", ZoneMap.ZoneOf(new Vector3(399f, 0f, 201f)));
            Assert.AreEqual("north_west", ZoneMap.ZoneOf(new Vector3(101f, 0f, 499f)));
            Assert.AreEqual("north_east", ZoneMap.ZoneOf(new Vector3(399f, 0f, 499f)));
            Assert.AreEqual("center", ZoneMap.ZoneOf(new Vector3(250f, 0f, 350f)));
            Assert.AreEqual("south", ZoneMap.ZoneOf(new Vector3(250f, 0f, 210f)));
            Assert.AreEqual("north", ZoneMap.ZoneOf(new Vector3(250f, 0f, 490f)));
            Assert.AreEqual("west", ZoneMap.ZoneOf(new Vector3(110f, 0f, 350f)));
            Assert.AreEqual("east", ZoneMap.ZoneOf(new Vector3(390f, 0f, 350f)));
            Assert.AreEqual("north_east", ZoneMap.ZoneOf(new Vector3(9999f, 0f, 9999f)), "outside clamps to the edge zone");
            Assert.AreEqual("south_west", ZoneMap.ZoneOf(new Vector3(-50f, 0f, -50f)));
        }

        [Test]
        public void ZoneMap_Ids_AreTheNineContractZones_AndCentersRoundTrip()
        {
            CollectionAssert.AreEquivalent(
                new[] { "south_west", "south", "south_east", "west", "center", "east", "north_west", "north", "north_east" },
                ZoneMap.Ids);
            foreach (var id in ZoneMap.Ids)
            {
                Assert.IsTrue(ZoneMap.TryGetCenter(id, out var c), id);
                Assert.AreEqual(id, ZoneMap.ZoneOf(c), id);
            }
            Assert.IsFalse(ZoneMap.TryGetCenter("nowhere", out _));
            ZoneMap.TryGetCenter("south_west", out var sw);
            Assert.AreEqual(15f, sw.x, 0.01f);
            Assert.AreEqual(15f, sw.z, 0.01f);
        }

        [Test]
        public void VisibilityService_ZoneOf_UsesZoneMap()
        {
            var go = new GameObject("TestVisibilityService");
            _spawned.Add(go);
            var svc = go.AddComponent<VisibilityService>();   // Awake does not run in EditMode: only ZoneOf is used
            Assert.AreEqual("north", svc.ZoneOf(North));
        }

        // ── Fog filtering ──────────────────────────────────────────────────

        [Test]
        public void HiddenEnemy_NeverAppears()
        {
            SpawnUnit("cavalry", PlayerSlot.P2, SouthWest);
            SpawnBuilding("barracks", PlayerSlot.P2, East);
            _vis.Visible = _ => false;

            var snap = AiSnapshotBuilder.Build(PlayerSlot.P1, "m1");
            Assert.IsEmpty(snap.visible_enemies);
            StringAssert.DoesNotContain("cavalry", AiSnapshotBuilder.BuildJson(PlayerSlot.P1, "m1"));
        }

        [Test]
        public void VisibleEnemy_AppearsWithZoneDefIdAndCount_OthersStayHidden()
        {
            SpawnUnit("cavalry", PlayerSlot.P2, North);
            SpawnUnit("cavalry", PlayerSlot.P2, new Vector3(50f, 0f, 85f));
            SpawnUnit("archer", PlayerSlot.P2, SouthWest);          // hidden
            SpawnBuilding("barracks", PlayerSlot.P2, East);         // visible building
            SpawnUnit("deer", PlayerSlot.None, North);              // neutral: never listed
            _vis.Visible = p => p.z > 40f || p.x > 70f;

            var enemies = AiSnapshotBuilder.Build(PlayerSlot.P1, "m1").visible_enemies;

            Assert.AreEqual(2, enemies.Count);
            var cav = enemies.Single(e => e.kind == "unit");
            Assert.AreEqual("cavalry", cav.def_id);
            Assert.AreEqual(2, cav.count);
            Assert.AreEqual("north", cav.zone);
            var bld = enemies.Single(e => e.kind == "building");
            Assert.AreEqual("barracks", bld.def_id);
            Assert.AreEqual(1, bld.count);
            Assert.AreEqual("east", bld.zone);
        }

        [Test]
        public void OwnUnits_AreNotListedAsEnemies()
        {
            SpawnUnit("worker", PlayerSlot.P1, SouthWest);
            _vis.Visible = _ => true;
            Assert.IsEmpty(AiSnapshotBuilder.Build(PlayerSlot.P1, "m1").visible_enemies);
        }

        // ── Own data ───────────────────────────────────────────────────────

        [Test]
        public void OwnArmy_GroupsByUnitId_WithCountsAvgHpAndZones()
        {
            SpawnUnit("worker", PlayerSlot.P1, SouthWest);
            SpawnUnit("worker", PlayerSlot.P1, SouthWest);
            var hurt = SpawnUnit("archer", PlayerSlot.P1, SouthWest, hp: 100);
            var other = SpawnUnit("archer", PlayerSlot.P1, East, hp: 100);
            hurt.TakeDamage(50);   // 50 %
            var dead = SpawnUnit("archer", PlayerSlot.P1, East, hp: 100);
            dead.TakeDamage(100);  // dead units are not counted
            SpawnUnit("worker", PlayerSlot.P2, North);   // the enemy's own data never enters

            var army = AiSnapshotBuilder.Build(PlayerSlot.P1, "m1").own_army;

            Assert.AreEqual(2, army.Count);
            var workers = army.Single(a => a.unit_id == "worker");
            Assert.AreEqual(2, workers.count);
            Assert.AreEqual(100, workers.avg_hp_pct);
            CollectionAssert.AreEqual(new[] { "south_west" }, workers.zones);
            var archers = army.Single(a => a.unit_id == "archer");
            Assert.AreEqual(2, archers.count);
            Assert.AreEqual(75, archers.avg_hp_pct);
            CollectionAssert.AreEquivalent(new[] { "south_west", "east" }, archers.zones);
        }

        [Test]
        public void OwnArmy_ReportsStanceCountsPerUnitType()
        {
            var a = SpawnUnit("archer", PlayerSlot.P1, SouthWest);
            var b = SpawnUnit("archer", PlayerSlot.P1, SouthWest);
            var c = SpawnUnit("archer", PlayerSlot.P1, SouthWest);
            var s = SpawnUnit("spearman", PlayerSlot.P1, SouthWest);
            a.GetComponent<UnitCombat>().SetStance(UnitStance.Passive);
            b.GetComponent<UnitCombat>().SetStance(UnitStance.Passive);
            c.GetComponent<UnitCombat>().SetStance(UnitStance.StandGround);
            s.GetComponent<UnitCombat>().SetStance(UnitStance.Defensive);

            var army = AiSnapshotBuilder.Build(PlayerSlot.P1, "m1").own_army;

            var archers = army.Single(g => g.unit_id == "archer");
            Assert.AreEqual(2, archers.stances["passive"]);
            Assert.AreEqual(1, archers.stances["stand_ground"]);
            Assert.IsFalse(archers.stances.ContainsKey("aggressive"));
            Assert.AreEqual(1, army.Single(g => g.unit_id == "spearman").stances["defensive"]);

            var json = JObject.Parse(AiSnapshotBuilder.BuildJson(PlayerSlot.P1, "m1"));
            var jArcher = json["own_army"].Single(g => (string)g["unit_id"] == "archer");
            Assert.AreEqual(2, (int)jArcher["stances"]["passive"]);
        }

        [Test]
        public void ResourcesPopulationTechAndBuildings_AreReadFromTheOwnPlayer()
        {
            PlayerState.Get(PlayerSlot.P1).AddTech("wheelbarrow");
            SpawnBuilding("house", PlayerSlot.P1, SouthWest);
            SpawnBuilding("house", PlayerSlot.P1, SouthWest, constructed: false);
            SpawnBuilding("barracks", PlayerSlot.P2, North);   // enemy building is not ours

            var snap = AiSnapshotBuilder.Build(PlayerSlot.P1, "RoomA-P1");

            Assert.AreEqual(0, snap.slot);
            Assert.AreEqual("RoomA-P1", snap.match_id);
            Assert.AreEqual(120, snap.resources.wood);
            Assert.AreEqual(340, snap.resources.food);
            Assert.AreEqual(50, snap.resources.gold);
            Assert.AreEqual(30, snap.resources.stone);
            Assert.AreEqual(7, snap.population.current);
            Assert.AreEqual(20, snap.population.cap);
            Assert.AreEqual(1, snap.tech.age);
            CollectionAssert.Contains(snap.tech.researched, "wheelbarrow");
            Assert.AreEqual(1, snap.buildings.Count);
            Assert.AreEqual("house", snap.buildings[0].def_id);
            Assert.AreEqual(2, snap.buildings[0].count);
            Assert.AreEqual(1, snap.buildings[0].under_construction);
        }

        [Test]
        public void Build_RejectsNeutralSlot()
        {
            Assert.Throws<ArgumentException>(() => AiSnapshotBuilder.Build(PlayerSlot.None, "m"));
        }

        // ── Events ─────────────────────────────────────────────────────────

        [Test]
        public void Events_UnitLostTrainingCompletedAndEnemySpotted_AreRecordedForTheLocalPlayer()
        {
            var worker = SpawnUnit("worker", PlayerSlot.P1, SouthWest, hp: 20);
            AiSnapshotBuilder.Build(PlayerSlot.P1, "m");        // baseline poll

            _clock += 5f;
            SpawnUnit("spearman", PlayerSlot.P1, SouthWest);    // appears -> training_completed
            SpawnUnit("cavalry", PlayerSlot.P2, East);
            _vis.Visible = p => p.x > 70f;                      // enemy comes into view -> enemy_spotted
            worker.TakeDamage(20);                              // dies -> unit_lost (+ under_attack)
            AiEventRecorder.PollNow();                          // events are stamped when the change is noticed
            _clock += 3f;

            var events = AiSnapshotBuilder.Build(PlayerSlot.P1, "m").recent_events;

            var lost = events.Single(e => e.type == "unit_lost");
            Assert.AreEqual("worker", lost.def_id);
            Assert.AreEqual("south_west", lost.zone);
            Assert.AreEqual(3.0, lost.seconds_ago, 0.11);
            Assert.AreEqual("spearman", events.Single(e => e.type == "training_completed").def_id);
            var spotted = events.Single(e => e.type == "enemy_spotted");
            Assert.AreEqual("cavalry", spotted.def_id);
            Assert.AreEqual("east", spotted.zone);
            Assert.IsTrue(events.Any(e => e.type == "under_attack"));
            CollectionAssert.IsOrdered(events.Select(e => e.seconds_ago).ToList(), "newest first");
        }

        [Test]
        public void Events_OlderThan120Seconds_AreDropped()
        {
            var worker = SpawnUnit("worker", PlayerSlot.P1, SouthWest, hp: 10);
            AiSnapshotBuilder.Build(PlayerSlot.P1, "m");
            _clock += 1f;
            worker.TakeDamage(10);
            Assert.IsTrue(AiSnapshotBuilder.Build(PlayerSlot.P1, "m").recent_events.Any(e => e.type == "unit_lost"));

            _clock += 121f;
            Assert.IsEmpty(AiSnapshotBuilder.Build(PlayerSlot.P1, "m").recent_events);
        }

        [Test]
        public void Events_AreOnlyKeptForTheLocalPlayer()
        {
            var worker = SpawnUnit("worker", PlayerSlot.P2, SouthWest, hp: 10);
            AiSnapshotBuilder.Build(PlayerSlot.P1, "m");
            _clock += 1f;
            worker.TakeDamage(10);
            Assert.IsEmpty(AiSnapshotBuilder.Build(PlayerSlot.P1, "m").recent_events, "an enemy loss is not our event");
            Assert.IsEmpty(AiSnapshotBuilder.Build(PlayerSlot.P2, "m").recent_events, "P2 is not the local slot on this peer");
            var p2 = PlayerState.Get(PlayerSlot.P2);   // created on demand by the code above: clean it up
            if (p2 != null) _spawned.Add(p2.gameObject);
        }

        // ── Schema ─────────────────────────────────────────────────────────

        static readonly string[] TopKeys =
            { "match_id", "slot", "game_time", "resources", "population", "own_army", "visible_enemies", "tech", "buildings", "recent_events" };

        [Test]
        public void Json_HasOnlySchemaKeys()
        {
            var worker = SpawnUnit("worker", PlayerSlot.P1, SouthWest, hp: 10);
            SpawnBuilding("barracks", PlayerSlot.P1, SouthWest);
            SpawnUnit("cavalry", PlayerSlot.P2, East);
            _vis.Visible = _ => true;
            AiSnapshotBuilder.Build(PlayerSlot.P1, "m");
            _clock += 1f;
            worker.TakeDamage(10);   // gives recent_events content

            var root = JObject.Parse(AiSnapshotBuilder.BuildJson(PlayerSlot.P1, "m"));

            CollectionAssert.AreEquivalent(TopKeys, root.Properties().Select(p => p.Name).ToList());
            AssertKeys(root["resources"], "wood", "food", "gold", "stone");
            AssertKeys(root["population"], "current", "cap");
            AssertKeys(root["tech"], "age", "researched", "researching");
            AssertKeys(root["visible_enemies"][0], "kind", "def_id", "count", "zone");
            AssertKeys(root["buildings"][0], "def_id", "count", "hp_pct", "under_construction", "training");
            Assert.IsTrue(root["recent_events"].Any());
            foreach (var e in root["recent_events"])
                Assert.IsTrue(e.Children<JProperty>().All(p => new[] { "type", "zone", "def_id", "seconds_ago" }.Contains(p.Name)));

            // also validate against the contract file itself when it is reachable
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ai", "contracts", "snapshot.schema.json"));
            if (File.Exists(path)) ValidateAgainstSchema(root, JObject.Parse(File.ReadAllText(path)), "$");
        }

        static void AssertKeys(JToken token, params string[] expected)
        {
            Assert.IsNotNull(token);
            CollectionAssert.AreEquivalent(expected, ((JObject)token).Properties().Select(p => p.Name).ToList());
        }

        // Minimal checker: additionalProperties false + required + recursion into properties/items
        static void ValidateAgainstSchema(JToken value, JToken schema, string where)
        {
            if (value is JObject obj && schema["properties"] is JObject props)
            {
                foreach (var p in obj.Properties())
                {
                    Assert.IsTrue(props.ContainsKey(p.Name), $"{where}.{p.Name} is not in the schema");
                    ValidateAgainstSchema(p.Value, props[p.Name], where + "." + p.Name);
                }
                if (schema["required"] is JArray req)
                    foreach (var r in req) Assert.IsTrue(obj.ContainsKey((string)r), $"{where} misses required {r}");
            }
            else if (value is JArray arr && schema["items"] != null)
            {
                for (int i = 0; i < arr.Count; i++) ValidateAgainstSchema(arr[i], schema["items"], $"{where}[{i}]");
                if (schema["maxItems"] != null) Assert.LessOrEqual(arr.Count, (int)schema["maxItems"], where);
            }
            else if (schema["enum"] is JArray allowed)
            {
                Assert.IsTrue(allowed.Any(a => JToken.DeepEquals(a, value)), $"{where} = {value} not in enum");
            }
        }
    }
}
