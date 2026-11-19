using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    public class UnitStanceTests
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        ICommandTransport _previousTransport;
        PlayerSlot _previousLocal;
        bool _previousAuthority;

        [SetUp]
        public void SetUp()
        {
            if (!GameDatabase.IsLoaded)
            {
                GameDatabase.LoadAll();
            }
            _previousTransport = GameServices.Commands;
            _previousLocal = GameAuthority.LocalSlot;
            _previousAuthority = GameAuthority.IsAuthority;
            GameAuthority.IsAuthority = true;
            GameAuthority.LocalSlot = PlayerSlot.P1;
            GameServices.Commands = new LocalCommandTransport();
            CommandBus.ResetForTests();
            CommandExecutor.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Commands = _previousTransport;
            GameAuthority.LocalSlot = _previousLocal;
            GameAuthority.IsAuthority = _previousAuthority;
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        // Unit.Initialize already adds a UnitCombat to every non-animal unit and UnitCombat is
        // [DisallowMultipleComponent], so a second AddComponent returns null: reuse the existing one.
        static UnitCombat CombatOf(GameObject go) => go.GetComponent<UnitCombat>() ?? go.AddComponent<UnitCombat>();
        static Selectable SelectableOf(GameObject go) => go.GetComponent<Selectable>() ?? go.AddComponent<Selectable>();   // Unit requires one

        Unit NewUnit(string name, UnitRole role, PlayerSlot owner, Vector3 pos = default, float range = -1f)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            go.transform.position = pos;
            var unit = go.AddComponent<Unit>();
            unit.Initialize(name.ToLowerInvariant(), name, role, 100, 10, 3.5f, owner, range: range);
            return unit;
        }

        [Test]
        public void UnitStance_DefaultConfiguration_FollowsRoleDefaults()
        {
            var milCombat = CombatOf(NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1).gameObject);
            milCombat.ConfigureAggroRange();
            var workerCombat = CombatOf(NewUnit("Worker", UnitRole.Worker, PlayerSlot.P1).gameObject);
            workerCombat.ConfigureAggroRange();
            var animalCombat = CombatOf(NewUnit("Deer", UnitRole.Animal, PlayerSlot.None).gameObject);
            animalCombat.ConfigureAggroRange();

            Assert.AreEqual(UnitStance.Aggressive, milCombat.Stance, "Military units must default to Aggressive stance.");
            Assert.AreEqual(UnitStance.Defensive, workerCombat.Stance, "Workers must default to Defensive stance.");
            Assert.AreEqual(UnitStance.Passive, animalCombat.Stance, "Peaceful animals must default to Passive stance.");
        }

        [Test]
        public void UnitStance_Passive_CancelsActiveAttack()
        {
            var combat = CombatOf(NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1).gameObject);
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2);

            combat.CommandAttack(enemy, false);
            Assert.IsTrue(combat.IsAttacking);
            Assert.AreEqual(enemy, combat.TargetUnit);

            combat.SetStance(UnitStance.Passive);
            Assert.IsFalse(combat.IsAttacking, "Setting stance to Passive must immediately cancel attack.");
            Assert.IsNull(combat.TargetUnit);
        }

        [Test]
        public void UnitStance_StandGround_OutOfRange_CancelsAttack()
        {
            var combat = CombatOf(NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, Vector3.zero, range: 1.5f).gameObject);
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2, new Vector3(10f, 0f, 0f));   // out of melee range

            combat.SetStance(UnitStance.StandGround);
            combat.CommandAttack(enemy, false);

            Assert.IsFalse(combat.IsAttacking, "StandGround unit must not engage enemy outside attack range.");
        }

        [Test]
        public void UnitStance_Defensive_GuardOriginUpdatedByMove()
        {
            var combat = CombatOf(NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1, Vector3.zero).gameObject);

            combat.SetStance(UnitStance.Defensive);
            Assert.AreEqual(Vector3.zero, combat.GuardOriginPos);

            Vector3 newPost = new Vector3(25f, 0f, 15f);
            combat.SetGuardOrigin(newPost);
            Assert.AreEqual(newPost, combat.GuardOriginPos, "Guard origin position must update to commanded move position.");
        }

        [Test]
        public void UnitStance_Hotkeys_DisabledForWorkers_EnabledForSoldiers()
        {
            var selMgrGo = new GameObject("SelectionManager");
            _spawned.Add(selMgrGo);
            var selMgr = selMgrGo.AddComponent<SelectionManager>();

            var worker = NewUnit("Worker", UnitRole.Worker, PlayerSlot.P1);
            var soldier = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1);

            selMgr.SelectMultiple(new[] { SelectableOf(worker.gameObject) });
            Assert.IsFalse(selMgr.StanceHotkeysEnabled, "Build menu owns Z/X/C/V while a worker is active");

            selMgr.SelectMultiple(new[] { SelectableOf(soldier.gameObject) });
            Assert.IsTrue(selMgr.StanceHotkeysEnabled);
        }

        [Test]
        public void UnitStance_SelectionManager_AppliesStanceToAllSelectedUnits()
        {
            var selMgrGo = new GameObject("SelectionManager");
            _spawned.Add(selMgrGo);
            var selMgr = selMgrGo.AddComponent<SelectionManager>();

            var u1 = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1);
            var u2 = NewUnit("Archer", UnitRole.Ranged, PlayerSlot.P1, range: 8f);
            var c1 = CombatOf(u1.gameObject);
            var c2 = CombatOf(u2.gameObject);
            var s1 = SelectableOf(u1.gameObject);
            var s2 = SelectableOf(u2.gameObject);
            selMgr.SelectMultiple(new[] { s1, s2 });

            bool eventFired = false;
            System.Action onChanged = () => eventFired = true;
            SelectionManager.OnStanceChangedStatic += onChanged;
            try
            {
                // offline: SelectionManager -> CommandBus -> LocalCommandTransport -> CommandExecutor applies it
                selMgr.SetSelectedUnitsStance(UnitStance.StandGround);
            }
            finally
            {
                SelectionManager.OnStanceChangedStatic -= onChanged;
            }

            Assert.IsTrue(eventFired, "OnStanceChanged event must fire when stance changes.");
            Assert.AreEqual(UnitStance.StandGround, c1.Stance, "Unit 1 must have StandGround stance.");
            Assert.AreEqual(UnitStance.StandGround, c2.Stance, "Unit 2 must have StandGround stance.");
            Assert.AreEqual(UnitStance.StandGround, selMgr.GetSelectedUnitsPrimaryStance(), "Primary stance must reflect StandGround.");
        }

        [Test]
        public void UnitStance_SelectionManager_SendsSetStanceCommand()
        {
            var sent = new List<GameCommand>();
            GameServices.Commands = new RecordingTransport(sent);
            var selMgrGo = new GameObject("SelectionManager");
            _spawned.Add(selMgrGo);
            var selMgr = selMgrGo.AddComponent<SelectionManager>();
            var u1 = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1);
            var s1 = SelectableOf(u1.gameObject);
            selMgr.SelectMultiple(new[] { s1 });

            selMgr.SetSelectedUnitsStance(UnitStance.Passive);

            Assert.AreEqual(1, sent.Count);
            var cmd = (SetStanceCommand)sent[0];
            Assert.AreEqual((byte)UnitStance.Passive, cmd.Stance);
            Assert.AreEqual(EntityRegistry.IdOf(u1), cmd.Units[0]);
            Assert.AreEqual(UnitStance.Aggressive, CombatOf(u1.gameObject).Stance, "a client must not change the stance locally; the host does");
        }

        [Test]
        public void SetStanceCommand_RoundTripsAndRejectsForeignUnits()
        {
            var own = NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P2);
            var foreign = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P1);

            var cmd = (SetStanceCommand)CommandCodec.Decode(CommandCodec.Encode(new SetStanceCommand
            {
                Units = new[] { EntityRegistry.IdOf(own) }, Stance = (byte)UnitStance.Defensive, Issuer = PlayerSlot.P2
            }));
            Assert.AreEqual(CommandType.SetStance, cmd.Type);
            Assert.IsTrue(CommandExecutor.Execute(cmd).Ok);
            Assert.AreEqual(UnitStance.Defensive, CombatOf(own.gameObject).Stance);

            var bad = new SetStanceCommand { Units = new[] { EntityRegistry.IdOf(foreign) }, Stance = (byte)UnitStance.Passive, Issuer = PlayerSlot.P2 };
            Assert.AreEqual(ErrorCodes.NotOwner, CommandExecutor.Execute(bad).Code);
            Assert.AreEqual(UnitStance.Aggressive, CombatOf(foreign.gameObject).Stance);

            var invalid = new SetStanceCommand { Units = new[] { EntityRegistry.IdOf(own) }, Stance = 9, Issuer = PlayerSlot.P2 };
            Assert.IsFalse(CommandExecutor.Execute(invalid).Ok);
        }

        [Test]
        public void Retaliation_RunsOnlyOnAuthority()
        {
            var worker = NewUnit("Worker", UnitRole.Worker, PlayerSlot.P1, Vector3.zero);
            var combat = CombatOf(worker.gameObject);
            combat.ConfigureAggroRange();
            var attacker = NewUnit("Raider", UnitRole.Melee, PlayerSlot.P2, new Vector3(1f, 0f, 0f));

            GameAuthority.IsAuthority = false;   // online client: replicated damage must not start a local attack
            worker.TakeDamage(5, attacker);
            Assert.IsFalse(combat.IsAttacking, "a client must not decide retaliation");

            GameAuthority.IsAuthority = true;
            worker.TakeDamage(5, attacker);
            Assert.IsTrue(combat.IsAttacking, "the authority retaliates");
            Assert.AreEqual(attacker, combat.TargetUnit);
        }

        [Test]
        public void ApplyNetworkStance_ChangesStanceWithoutSideEffects()
        {
            var combat = CombatOf(NewUnit("Swordsman", UnitRole.Melee, PlayerSlot.P1).gameObject);
            var enemy = NewUnit("Enemy", UnitRole.Melee, PlayerSlot.P2);
            combat.CommandAttack(enemy, false);

            UnitCombat raised = null;
            System.Action<UnitCombat> onApplied = c => raised = c;
            UnitCombat.OnNetworkStanceApplied += onApplied;
            try { combat.ApplyNetworkStance(UnitStance.Passive); }
            finally { UnitCombat.OnNetworkStanceApplied -= onApplied; }

            Assert.AreEqual(UnitStance.Passive, combat.Stance);
            Assert.AreEqual(combat, raised);
            Assert.IsTrue(combat.IsAttacking, "the mirror only shows the stance; the host cancels the attack");
        }

        class RecordingTransport : ICommandTransport
        {
            readonly List<GameCommand> _sent;
            public RecordingTransport(List<GameCommand> sent) { _sent = sent; }
            public void Send(GameCommand cmd) => _sent.Add(cmd);
        }
    }

    /// <summary>Client HP mirror (BuildingNetSync -> Building.ApplyReplicatedHp): only attack damage raises the alert event.</summary>
    public class BuildingReplicatedHpTests
    {
        [Test]
        public void ApplyReplicatedHp_RaisesDamageEventOnlyForAttackDrops()
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            var go = new GameObject("ReplicatedBuilding");
            go.AddComponent<BoxCollider>();
            var building = go.AddComponent<Building>();
            building.Initialize("barracks", "Barracks", 500, new Vector2Int(2, 2));

            int events = 0;
            System.Action<Building, int> onDamaged = (b, d) => { if (b == building) events++; };
            Building.OnAnyBuildingDamaged += onDamaged;
            try
            {
                building.ApplyReplicatedHp(400, firstSync: true);    // first state from the host: not an attack
                Assert.AreEqual(400, building.CurrentHp);
                Assert.AreEqual(0, events);

                building.ApplyReplicatedHp(300, firstSync: false);   // real hit
                Assert.AreEqual(300, building.CurrentHp);
                Assert.AreEqual(1, events);

                building.ApplyReplicatedHp(450, firstSync: false);   // repair
                Assert.AreEqual(1, events);

                building.ApplyReplicatedHp(0, firstSync: false);     // demolish (host sets 0 without the event)
                Assert.AreEqual(0, building.CurrentHp);
                Assert.AreEqual(1, events, "own demolish must not raise an under-attack alert on the client");
            }
            finally
            {
                Building.OnAnyBuildingDamaged -= onDamaged;
                Object.DestroyImmediate(go);
            }
        }
    }
}
