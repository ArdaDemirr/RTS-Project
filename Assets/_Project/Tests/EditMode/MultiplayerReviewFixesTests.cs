using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Review fixes for the 2-PC demo: Cami heal range + client replay/cooldown, host-authoritative HP on client
    /// proxies (no false hits after age-up / HP techs), gate ruins id match, allocation-free minimap route key.
    /// </summary>
    [TestFixture]
    public class MultiplayerReviewFixesTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private PlayerState _p1;
        private MosqueHealService _healSvc;
        private int _damageEvents;

        [SetUp]
        public void SetUp()
        {
            GameDatabase.LoadAll();
            GameAuthority.Reset();
            PlayerState.ResetAll();
            CommandExecutor.ResetForTests();

            _p1 = Track(new GameObject("TestPlayer_P1")).AddComponent<PlayerState>();
            _p1.ResetForTest(new ResourceBag(2000, 2000, 2000, 2000), initialPop: 0, initialCap: 50);

            _healSvc = MosqueHealService.EnsureExists();
            Track(_healSvc.gameObject);
            _healSvc.ResetForTest();

            _damageEvents = 0;
            Unit.OnAnyUnitDamaged += CountDamage;
        }

        [TearDown]
        public void TearDown()
        {
            Unit.OnAnyUnitDamaged -= CountDamage;
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null) Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
            PlayerState.ResetAll();
            CommandExecutor.ResetForTests();
            GameAuthority.Reset();
        }

        private void CountDamage(Unit u, int dmg, Unit attacker) => _damageEvents++;

        private GameObject Track(GameObject go)
        {
            if (go != null && !_spawned.Contains(go)) _spawned.Add(go);
            return go;
        }

        private Building SpawnMosque(Vector3 pos)
        {
            var go = Track(new GameObject("TestMosque"));
            go.transform.position = pos;
            var b = go.AddComponent<Building>();
            b.SetOwner(PlayerSlot.P1);
            b.Initialize("church", "Church", 1800, new Vector2Int(5, 5));
            b.SetConstructionProgress(1f);
            return b;
        }

        private Unit SpawnUnit(Vector3 pos, PlayerSlot owner = PlayerSlot.P1, int hp = 100)
        {
            var go = Track(new GameObject("TestUnit"));
            go.transform.position = pos;
            var u = go.AddComponent<Unit>();
            u.Initialize("swordsman", "Swordsman", UnitRole.Melee, hp, 10, 5f, owner);
            return u;
        }

        // ── 2. Heal range ───────────────────────────────────────────────

        [Test]
        public void IsInCastRange_UsesFlatDistanceFromMosque()
        {
            Vector3 m = new Vector3(10f, 0f, 10f);
            float r = MosqueHealService.MaxCastRangeMeters;
            Assert.IsTrue(MosqueHealService.IsInCastRange(m, m));
            Assert.IsTrue(MosqueHealService.IsInCastRange(m, m + new Vector3(r - 0.5f, 0f, 0f)));
            Assert.IsTrue(MosqueHealService.IsInCastRange(m, m + new Vector3(0f, 50f, r - 0.5f)), "height is ignored");
            Assert.IsFalse(MosqueHealService.IsInCastRange(m, m + new Vector3(r + 0.5f, 0f, 0f)));
            Assert.IsFalse(MosqueHealService.IsInCastRange(m, m + new Vector3(r, 0f, r)));
        }

        [Test]
        public void TryCastAreaHeal_OutOfRange_IsRefusedWithoutGoldOrCooldown()
        {
            var mosque = SpawnMosque(Vector3.zero);
            int goldBefore = _p1.Gold;
            Vector3 far = new Vector3(MosqueHealService.MaxCastRangeMeters + 5f, 0f, 0f);

            Assert.IsFalse(_healSvc.TryCastAreaHeal(PlayerSlot.P1, mosque, far, out string reason));
            Assert.AreEqual(MosqueHealService.OutOfRangeReason, reason);
            Assert.AreEqual(goldBefore, _p1.Gold, "no gold spent");
            Assert.IsTrue(_healSvc.IsReady(PlayerSlot.P1), "no cooldown started");
            Assert.AreEqual(0, _healSvc.GetCastCount(PlayerSlot.P1));
            Assert.AreEqual(0, _healSvc.ActiveZoneCount);

            var res = CommandExecutor.Execute(new CastAreaHealCommand { Issuer = PlayerSlot.P1, Building = EntityRegistry.IdOf(mosque), Center = far });
            Assert.IsFalse(res.Ok, "host executor refuses an out-of-range cast too");
        }

        // ── 1. Heal on the client: replicated cast counter + cooldown ─────

        [Test]
        public void TryCastAreaHeal_InRange_CountsCastAndRemembersCenter()
        {
            var mosque = SpawnMosque(Vector3.zero);
            Vector3 c = new Vector3(8f, 0f, 6f);
            Assert.IsTrue(_healSvc.TryCastAreaHeal(PlayerSlot.P1, mosque, c, out _));
            Assert.AreEqual(1, _healSvc.GetCastCount(PlayerSlot.P1));
            Assert.AreEqual(c, _healSvc.GetLastCastCenter(PlayerSlot.P1));
            Assert.AreEqual(0, _healSvc.GetCastCount(PlayerSlot.P2));
        }

        [Test]
        public void PlayRemoteCast_IsVisualOnly_AndDoesNotHeal()
        {
            GameAuthority.IsAuthority = false;
            GameAuthority.LocalSlot = PlayerSlot.P2;   // client watching P1's cast (no fog service in EditMode -> shown)
            var u = SpawnUnit(new Vector3(1f, 0f, 1f));
            u.TakeDamage(60);
            int hpBefore = u.CurrentHp;

            Assert.IsTrue(_healSvc.PlayRemoteCast(PlayerSlot.P1, Vector3.zero));
            Assert.AreEqual(1, _healSvc.ActiveZoneCount);
            _healSvc.Tick(1f);
            _healSvc.Tick(1.1f);

            Assert.AreEqual(hpBefore, u.CurrentHp, "the host heals; the client replay must not change HP");
            Assert.AreEqual(0, _healSvc.ActiveZoneCount, "replay zone ends after the cast duration");
        }

        [Test]
        public void ApplyNetworkCooldown_DrivesRemainingCooldownForTheQSlot()
        {
            _healSvc.ApplyNetworkCooldown(PlayerSlot.P2, 20f);
            Assert.AreEqual(20f, _healSvc.GetRemainingCooldown(PlayerSlot.P2), 0.01f);
            Assert.IsFalse(_healSvc.IsReady(PlayerSlot.P2));
            Assert.IsTrue(_healSvc.IsReady(PlayerSlot.P1), "other player unaffected");

            _healSvc.Tick(5f);
            Assert.AreEqual(15f, _healSvc.GetRemainingCooldown(PlayerSlot.P2), 0.01f);

            _healSvc.ApplyNetworkCooldown(PlayerSlot.P2, 0f);
            Assert.IsTrue(_healSvc.IsReady(PlayerSlot.P2));
        }

        // ── 3. HP is host-authoritative on client proxies ─────────────────

        [Test]
        public void ApplyMaxHpBonus_OnClient_DoesNotTouchHp_OnHostRaisesIt()
        {
            var u = SpawnUnit(Vector3.zero, hp: 100);
            u.TakeDamage(40);

            GameAuthority.IsAuthority = false;
            u.ApplyMaxHpBonus(50);
            Assert.AreEqual(100, u.MaxHp, "client waits for the host's MaxHp");
            Assert.AreEqual(60, u.CurrentHp);

            GameAuthority.IsAuthority = true;
            u.ApplyMaxHpBonus(50);
            Assert.AreEqual(150, u.MaxHp, "host behaviour unchanged");
            Assert.AreEqual(110, u.CurrentHp);
        }

        [Test]
        public void IsSilentReplicatedHpChange_Rule()
        {
            Assert.IsTrue(Unit.IsSilentReplicatedHpChange(firstSync: true, maxHpChanged: false, replicatedHp: 50));
            Assert.IsTrue(Unit.IsSilentReplicatedHpChange(firstSync: false, maxHpChanged: true, replicatedHp: 150));
            Assert.IsFalse(Unit.IsSilentReplicatedHpChange(firstSync: false, maxHpChanged: false, replicatedHp: 50), "plain drop = real hit");
            Assert.IsFalse(Unit.IsSilentReplicatedHpChange(firstSync: false, maxHpChanged: true, replicatedHp: 0), "death keeps the damage path");
        }

        [Test]
        public void ApplyReplicatedHp_SetsMaxAndCurrent_WithoutDamageEvent()
        {
            GameAuthority.IsAuthority = false;
            var u = SpawnUnit(Vector3.zero, hp: 100);
            u.ApplyReplicatedHp(150, 140);
            Assert.AreEqual(150, u.MaxHp);
            Assert.AreEqual(140, u.CurrentHp);

            // max drops back (e.g. replicated lower value) with a lower HP: still silent
            u.ApplyReplicatedHp(120, 120);
            Assert.AreEqual(120, u.CurrentHp);
            Assert.AreEqual(0, _damageEvents, "no hit animation / under-attack event");
        }

        [Test]
        public void Building_ApplyReplicatedMaxHp_ThenHigherHp_IsNotAHit()
        {
            GameAuthority.IsAuthority = false;
            var b = SpawnMosque(Vector3.zero);
            b.ApplyReplicatedHp(1800, firstSync: true);
            int buildingHits = 0;
            System.Action<Building, int> onHit = (bb, d) => buildingHits++;
            Building.OnAnyBuildingDamaged += onHit;
            try
            {
                b.ApplyReplicatedMaxHp(2100);
                Assert.AreEqual(2100, b.MaxHp);
                b.ApplyReplicatedHp(2100, firstSync: false);
                Assert.AreEqual(2100, b.CurrentHp, "host raise is applied up to the new max, not clamped to the old one");
                Assert.AreEqual(0, buildingHits);

                b.ApplyAgeAndTechStats(explicitAge: 1);
                Assert.AreEqual(2100, b.CurrentHp, "client age/tech recompute never moves current HP");
            }
            finally
            {
                Building.OnAnyBuildingDamaged -= onHit;
            }
        }

        // ── 4. Gate ruins id ──────────────────────────────────────────────

        [Test]
        public void IsWallId_MatchesWallAndRealGateId()
        {
            Assert.IsTrue(BuildingDamageFX.IsWallId("wall"));
            Assert.IsTrue(BuildingDamageFX.IsWallId("wall_door"), "buildings.json gate id");
            Assert.IsTrue(BuildingDamageFX.IsWallId("Wall_Door"));
            Assert.IsTrue(BuildingDamageFX.IsWallId("walldoor"));
            Assert.IsTrue(BuildingDamageFX.IsWallId("gate"));
            Assert.IsFalse(BuildingDamageFX.IsWallId("farm"));
            Assert.IsFalse(BuildingDamageFX.IsWallId("watch_tower"));
            Assert.IsFalse(BuildingDamageFX.IsWallId("church"));
            Assert.IsFalse(BuildingDamageFX.IsWallId(null));
            Assert.IsFalse(BuildingDamageFX.IsWallId(""));
        }

        // ── 6. Minimap route key ──────────────────────────────────────────

        [Test]
        public void RouteGroupKey_SameRouteSameKey_DifferentRouteDifferentKey()
        {
            var a = new List<Vector3> { new Vector3(1f, 0f, 2f), new Vector3(10f, 0f, 20f) };
            var b = new List<Vector3> { new Vector3(1.01f, 3f, 2.02f), new Vector3(10f, 0f, 20f) };
            var c = new List<Vector3> { new Vector3(1f, 0f, 2f), new Vector3(10f, 0f, 25f) };
            var d = new List<Vector3> { new Vector3(1f, 0f, 2f), new Vector3(5f, 0f, 5f), new Vector3(10f, 0f, 20f) };

            Assert.AreEqual(MinimapUI.RouteGroupKey(a), MinimapUI.RouteGroupKey(b), "0.1 m grid groups near-identical routes");
            Assert.AreNotEqual(MinimapUI.RouteGroupKey(a), MinimapUI.RouteGroupKey(c));
            Assert.AreNotEqual(MinimapUI.RouteGroupKey(a), MinimapUI.RouteGroupKey(d), "point count is part of the key");
        }
    }
}
