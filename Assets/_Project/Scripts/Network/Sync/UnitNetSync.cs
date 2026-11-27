using Emberfront.Core;
using Emberfront.Gameplay;
using Fusion;
using UnityEngine;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Sync adapter for one unit (plan §6.5, Task N4). The host runs the normal gameplay and writes it into
    /// [Networked] fields; clients switch their local simulation off and only show what the host sends.
    /// Position/rotation travel through the NetworkTransform on the same object.
    /// </summary>
    [RequireComponent(typeof(Unit))]
    public class UnitNetSync : NetworkBehaviour
    {
        [Networked] public PlayerSlot Owner { get; set; }
        [Networked] public int Hp { get; set; }
        [Networked] public int MaxHp { get; set; }           // host max HP (age-up / HP techs); clients never raise HP themselves
        [Networked] public float Speed { get; set; }
        [Networked] public int AttackCount { get; set; }     // attack swings so far; clients replay new ones
        [Networked] public byte Activity { get; set; }       // UnitAnimator.ActivityCode: chop/mine/forage/build/work
        [Networked] public byte Stance { get; set; }         // UnitStance chosen via SetStanceCommand (host applies it)
        [Networked] public byte Job { get; set; }            // NetWorkerJob: the worker's order (gather type / build / repair)
        [Networked] public byte Shot { get; set; }           // ShotCodec: shot counter + projectile type; clients replay new shots
        [Networked] public Vector3 ShotTarget { get; set; }  // aim point of the last shot (changes only when a ranged unit fires)
        [Networked] public byte LastHitBy { get; set; }      // PlayerSlot of the latest attacker (None = unknown): client SFX "involves local" filter
        [Networked] public NetworkBool Ready { get; set; }   // false until the host wrote the first state

        Unit _unit;
        UnitCombat _combat;
        Gatherer _gatherer;
        WorkerBuilder _builder;
        WorkerJobReplica _jobReplica;
        ReplicatedWorkerBusy _busyReplica;   // idle-worker banner / hotkey on clients (SelectionManager reads it)
        bool _hpSynced;
        int _lastMaxHp;

        public override void Spawned()
        {
            _unit = GetComponent<Unit>();
            _combat = GetComponent<UnitCombat>();
            _gatherer = GetComponent<Gatherer>();
            _builder = GetComponent<WorkerBuilder>();
            // NetworkId is the same on every peer, so commands can name this unit across machines
            EntityRegistry.Assign(_unit, new Emberfront.Core.EntityId(EntityRegistry.NetworkIdBase + (int)Object.Id.Raw));
            if (HasStateAuthority) WriteState();
            else
            {
                StopLocalSimulation();
                // clients' Gatherer/WorkerBuilder are off: the worker counters read the host's job from here
                if (_gatherer != null || _builder != null)
                {
                    _jobReplica = TryGetComponent<WorkerJobReplica>(out var r) ? r : gameObject.AddComponent<WorkerJobReplica>();
                    _busyReplica = TryGetComponent<ReplicatedWorkerBusy>(out var b) ? b : gameObject.AddComponent<ReplicatedWorkerBusy>();
                }
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority) WriteState();
        }

        void WriteState()
        {
            Owner = _unit.Owner;
            Hp = _unit.CurrentHp;
            MaxHp = _unit.MaxHp;
            LastHitBy = (byte)_unit.LastAttackerSlot;
            var agent = _unit.Agent;
            // measured ground travel, not agent.velocity (crowd avoidance reports velocity for units that never move)
            Speed = _unit.Animator != null ? _unit.Animator.LocomotionSpeed
                  : agent != null && agent.isActiveAndEnabled && !agent.isStopped ? agent.velocity.magnitude : 0f;
            if (_unit.Animator != null)
            {
                AttackCount = _unit.Animator.AttackCount;
                Activity = _unit.Animator.ActivityCode;
            }
            if (_combat != null)
            {
                Stance = (byte)_combat.Stance;
                Shot = _combat.ShotCode;
                ShotTarget = _combat.LastShotTarget;
            }
            if (_gatherer != null || _builder != null) Job = (byte)WorkerJobCode.Of(_gatherer, _builder);
            Ready = true;
        }

        public override void Render()
        {
            if (HasStateAuthority || !Ready) return;
            // sheltered inside a building (BuildingNetSync drives this): hidden and untouchable, nothing to show
            if (_unit.IsGarrisoned) return;
            if (_unit.Owner != Owner) _unit.SetOwner(Owner);
            // first sync / host max HP change (age-up, HP tech): take the host's numbers silently, not as a hit or heal
            bool maxChanged = MaxHp != _lastMaxHp || (MaxHp > 0 && MaxHp != _unit.MaxHp);
            _lastMaxHp = MaxHp;
            bool firstSync = !_hpSynced;
            _hpSynced = true;
            if (Unit.IsSilentReplicatedHpChange(firstSync, maxChanged, Hp))
            {
                if (Hp != _unit.CurrentHp || MaxHp != _unit.MaxHp) _unit.ApplyReplicatedHp(MaxHp, Hp);
            }
            // otherwise the normal damage/heal path so hit/death animations and health bars react
            else if (Hp < _unit.CurrentHp) _unit.TakeDamage(_unit.CurrentHp - Hp, (PlayerSlot)LastHitBy);
            else if (Hp > _unit.CurrentHp) _unit.Heal(Hp - _unit.CurrentHp);
            if (_combat != null)
            {
                _combat.ApplyNetworkStance((UnitStance)Stance);   // stance buttons show the host's value
                _combat.ApplyRemoteShot(Shot, ShotTarget);        // visual-only arrow/bullet/fireball, no damage
            }
            if (_jobReplica != null) { _jobReplica.Job = (NetWorkerJob)Job; _jobReplica.HasValue = true; }
            if (_busyReplica != null) { _busyReplica.IsBusy = (NetWorkerJob)Job != NetWorkerJob.None; _busyReplica.HasValue = true; }
            if (_unit.Animator != null)
            {
                _unit.Animator.RemoteSpeed = Speed;
                _unit.Animator.ApplyRemoteState(AttackCount, Activity);
            }
        }

        // Client: the host decides where units go, whom they fight and what they gather
        void StopLocalSimulation()
        {
            // units spawned mid-match still have their NavMeshAgentGate here (its Start runs after Spawned): tell it so
            // it does not switch the agent back on, which froze trained units on clients
            NavMeshAgentGate.MarkNetworkProxy(gameObject);
            if (_unit.Agent != null) _unit.Agent.enabled = false;
            foreach (var b in GetComponents<MonoBehaviour>())
                if (b is UnitCombat || b is Gatherer || b is WorkerBuilder || b is AnimalAI) b.enabled = false;
        }
    }
}
