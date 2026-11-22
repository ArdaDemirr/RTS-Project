using System.Collections.Generic;
using System.Reflection;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    /// <summary>TASKS 5.2 wall -> gate conversion / gate snapped onto a wall line, TASKS 5.3 friendly-only gate door.</summary>
    public class WallGateConversionTests
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        readonly List<GameObject> _destroyed = new List<GameObject>();
        PlayerState _p1;
        ICommandTransport _previousTransport;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            GameAuthority.Reset();
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
            _previousTransport = GameServices.Commands;
            GameServices.Commands = null;
            EntitySpawner.Instantiate = (prefab, pos, rot) => { var g = Object.Instantiate(prefab, pos, rot); _spawned.Add(g); return g; };
            EntitySpawner.Destroy = go => _destroyed.Add(go);

            var psGo = new GameObject("TestPlayerState_P1");
            _spawned.Add(psGo);
            _p1 = psGo.AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(5000, 5000, 5000, 5000), initialPop: 0, initialCap: 50);
        }

        [TearDown]
        public void TearDown()
        {
            typeof(BuildingPlacementManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).SetValue(null, null);
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
            _destroyed.Clear();
            EntitySpawner.ResetToDefaults();
            GameServices.Commands = _previousTransport;
            GameAuthority.Reset();
        }

        // ── 5.2 snap onto a wall segment (pure) ─────────────────────────────

        [Test]
        public void SnapToWall_CatchesThePointOnTheSegment_ClosestAcrossWins()
        {
            var centers = new List<Vector3> { Vector3.zero, new Vector3(0, 0, 1.5f) };
            var yaws = new List<float> { 0f, 0f };
            const float len = 6.76f;

            Assert.AreEqual(0, WallLineLayout.SnapToWall(new Vector3(2f, 0, 0.3f), centers, yaws, len, 2f));
            Assert.AreEqual(1, WallLineLayout.SnapToWall(new Vector3(-2f, 0, 1.2f), centers, yaws, len, 2f), "closest across wins");
            Assert.AreEqual(-1, WallLineLayout.SnapToWall(new Vector3(4f, 0, 0f), centers, yaws, len, 2f), "past the segment's end");
            Assert.AreEqual(-1, WallLineLayout.SnapToWall(new Vector3(0f, 0, -3f), centers, yaws, len, 2f), "too far across");
            Assert.AreEqual(-1, WallLineLayout.SnapToWall(Vector3.zero, new List<Vector3>(), new List<float>(), len, 2f), "no walls");
        }

        [Test]
        public void SnapToWall_FollowsTheWallYaw()
        {
            // yaw -90: the wall's long axis (+X local) points along world +Z
            var centers = new List<Vector3> { new Vector3(10, 0, 10) };
            var yaws = new List<float> { -90f };
            Assert.AreEqual(0, WallLineLayout.SnapToWall(new Vector3(10.5f, 0, 13f), centers, yaws, 6.76f, 2f));
            Assert.AreEqual(-1, WallLineLayout.SnapToWall(new Vector3(13f, 0, 10f), centers, yaws, 6.76f, 2f));
        }

        [Test]
        public void GateOnWall_PrereqIsMetByTheWall_OtherProblemsStillRefuse()
        {
            Assert.IsTrue(WallLineLayout.GateAllowedOnWall(null, null));
            Assert.IsTrue(WallLineLayout.GateAllowedOnWall(ErrorCodes.MissingPrerequisite, "wall"), "the first wall line may get a gate");
            Assert.IsFalse(WallLineLayout.GateAllowedOnWall(ErrorCodes.MissingPrerequisite, "barracks"));
            Assert.IsFalse(WallLineLayout.GateAllowedOnWall(ErrorCodes.AgeTooLow, "age_2"));

            // the real gate def: no finished wall yet, still allowed on a wall but not on its own
            Assert.IsTrue(BuildingPlacementManager.PrereqMissing(_p1, "wall_door", out _, out _), "standalone gate needs a finished wall");
            Assert.IsFalse(BuildingPlacementManager.GatePrereqMissingOnWall(_p1, "wall_door", out var missing, out var code));
            Assert.IsNull(missing);
            Assert.IsNull(code);
        }

        // ── 5.2 command path ────────────────────────────────────────────────

        [Test]
        public void ConvertToGateCommand_RoundTripsOverTheWire()
        {
            var cmd = new ConvertToGateCommand
            {
                Issuer = PlayerSlot.P2,
                ClientSeq = 42,
                Wall = new EntityId(1234567),
                Workers = new[] { new EntityId(7), new EntityId(9) },
                Queue = true
            };
            var back = CommandCodec.Decode(CommandCodec.Encode(cmd)) as ConvertToGateCommand;
            Assert.IsNotNull(back);
            Assert.AreEqual(CommandType.ConvertToGate, back.Type);
            Assert.AreEqual(PlayerSlot.P2, back.Issuer);
            Assert.AreEqual(42u, back.ClientSeq);
            Assert.AreEqual(1234567, back.Wall.Value);
            CollectionAssert.AreEqual(new[] { 7, 9 }, new[] { back.Workers[0].Value, back.Workers[1].Value });
            Assert.IsTrue(back.Queue);

            var empty = (ConvertToGateCommand)CommandCodec.Decode(CommandCodec.Encode(new ConvertToGateCommand { Wall = new EntityId(5) }));
            Assert.AreEqual(0, empty.Workers.Length);
            Assert.IsFalse(empty.Queue);
        }

        Building NewBuilding(string id, PlayerSlot owner, Vector3 pos, float yaw)
        {
            var go = new GameObject("TestBuilding_" + id);
            _spawned.Add(go);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 900, new Vector2Int(6, 2));
            b.SetOwner(owner);
            return b;
        }

        BuildingPlacementManager NewBpmWithGate()
        {
            var go = new GameObject("TestBPM");
            _spawned.Add(go);
            var bpm = go.AddComponent<BuildingPlacementManager>();
            var prefab = new GameObject("TestGatePrefab");
            _spawned.Add(prefab);
            prefab.AddComponent<BoxCollider>();
            prefab.AddComponent<Building>();
            bpm.RegisterBuilding(new BuildingPlacementEntry { buildingId = "walldoor", displayName = "Sur Kapısı", size = new Vector2Int(8, 3), prefab = prefab });
            typeof(BuildingPlacementManager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).SetValue(null, bpm);
            return bpm;
        }

        [Test]
        public void Host_ConvertToGate_ReplacesTheWallInPlace_AndChargesTheGate()
        {
            NewBpmWithGate();
            var wall = NewBuilding("wall", PlayerSlot.P1, new Vector3(12, 0, 7), 30f);
            var stoneBefore = _p1.Resources.Stone;
            int spawnedBefore = _spawned.Count;
            var wallGo = wall.gameObject;

            var r = CommandExecutor.Execute(new ConvertToGateCommand { Issuer = PlayerSlot.P1, Wall = EntityRegistry.IdOf(wall) });

            Assert.IsTrue(r.Ok, r.Code + " " + r.Message);
            // Building.RemoveForUpgrade: EntitySpawner.Destroy in play mode, DestroyImmediate in edit mode
            Assert.IsTrue(wallGo == null || _destroyed.Contains(wallGo), "the wall segment is removed");
            Assert.AreEqual(spawnedBefore + 1, _spawned.Count, "one gate site");
            var gate = _spawned[_spawned.Count - 1];
            Assert.AreEqual(new Vector3(12, 0, 7), gate.transform.position, "gate sits where the wall was");
            Assert.AreEqual(30f, gate.transform.eulerAngles.y, 0.01f, "and keeps the wall's direction");
            Assert.IsTrue(WallGate.IsGateId(gate.GetComponent<Building>().BuildingId));
            Assert.IsNotNull(gate.GetComponent<WallGate>());
            Assert.AreEqual(stoneBefore - 30, _p1.Resources.Stone, "charged the gate price (buildings.json)");
        }

        [Test]
        public void Host_ConvertToGate_RefusesForeignBrokeAndNonWall()
        {
            NewBpmWithGate();
            var enemyWall = NewBuilding("wall", PlayerSlot.P2, Vector3.zero, 0f);
            Assert.AreEqual(ErrorCodes.NotOwner, CommandExecutor.Execute(new ConvertToGateCommand { Issuer = PlayerSlot.P1, Wall = EntityRegistry.IdOf(enemyWall) }).Code);

            var house = NewBuilding("house", PlayerSlot.P1, new Vector3(30, 0, 0), 0f);
            Assert.AreEqual(ErrorCodes.InvalidTarget, CommandExecutor.Execute(new ConvertToGateCommand { Issuer = PlayerSlot.P1, Wall = EntityRegistry.IdOf(house) }).Code);

            Assert.AreEqual(ErrorCodes.EntityNotFound, CommandExecutor.Execute(new ConvertToGateCommand { Issuer = PlayerSlot.P1, Wall = new EntityId(987654) }).Code);

            _p1.ResetForTest(new ResourceBag(0, 0, 0, 10), initialPop: 0, initialCap: 50);
            var wall = NewBuilding("wall", PlayerSlot.P1, new Vector3(60, 0, 0), 0f);
            Assert.AreEqual(ErrorCodes.InsufficientResources, CommandExecutor.Execute(new ConvertToGateCommand { Issuer = PlayerSlot.P1, Wall = EntityRegistry.IdOf(wall) }).Code);
            Assert.AreEqual(0, _destroyed.Count, "nothing removed on a refusal");
        }

        // ── 5.3 friendly-only door ──────────────────────────────────────────

        [Test]
        public void GateDoor_OpensForFriendsOnly()
        {
            float r = WallGate.OpenRadius;
            Assert.IsTrue(WallGate.OpensFor(PlayerSlot.P1, PlayerSlot.P1, false, 4f, r), "friendly unit near");
            Assert.IsFalse(WallGate.OpensFor(PlayerSlot.P1, PlayerSlot.P2, false, 4f, r), "enemy never opens it");
            Assert.IsFalse(WallGate.OpensFor(PlayerSlot.P1, PlayerSlot.None, false, 4f, r), "animals never open it");
            Assert.IsFalse(WallGate.OpensFor(PlayerSlot.P1, PlayerSlot.P1, true, 4f, r), "dead friend");
            Assert.IsFalse(WallGate.OpensFor(PlayerSlot.P1, PlayerSlot.P1, false, (r + 0.1f) * (r + 0.1f), r), "friend too far");
            Assert.IsFalse(WallGate.OpensFor(PlayerSlot.None, PlayerSlot.None, false, 0f, r), "neutral gate");
        }

        [Test]
        public void GateDoor_StaysOpenBriefly_ThenCloses_NeverWhileUnfinished()
        {
            float d = WallGate.CloseDelay;
            Assert.IsTrue(WallGate.ShouldOpen(true, 10f, 10f, d), "friend near right now");
            Assert.IsTrue(WallGate.ShouldOpen(true, 10f + d * 0.5f, 10f, d), "friend just left: still open");
            Assert.IsFalse(WallGate.ShouldOpen(true, 10f + d + 0.01f, 10f, d), "closes after the delay");
            Assert.IsFalse(WallGate.ShouldOpen(true, 10f, float.NegativeInfinity, d), "nobody ever came");
            Assert.IsFalse(WallGate.ShouldOpen(false, 10f, 10f, d), "a site never opens");
        }
    }
}
