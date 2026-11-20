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
        [Networked] public float Speed { get; set; }
        [Networked] public int AttackCount { get; set; }     // attack swings so far; clients replay new ones
        [Networked] public byte Activity { get; set; }       // UnitAnimator.ActivityCode: chop/mine/forage/build/work
        [Networked] public byte Stance { get; set; }         // UnitStance chosen via SetStanceCommand (host applies it)
        [Networked] public NetworkBool Ready { get; set; }   // false until the host wrote the first state

        Unit _unit;
        UnitCombat _combat;

        public override void Spawned()
        {
            _unit = GetComponent<Unit>();
            _combat = GetComponent<UnitCombat>();
            // NetworkId is the same on every peer, so commands can name this unit across machines
            EntityRegistry.Assign(_unit, new Emberfront.Core.EntityId(EntityRegistry.NetworkIdBase + (int)Object.Id.Raw));
            if (HasStateAuthority) WriteState();
            else StopLocalSimulation();
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority) WriteState();
        }

        void WriteState()
        {
            Owner = _unit.Owner;
            Hp = _unit.CurrentHp;
            var agent = _unit.Agent;
            // measured ground travel, not agent.velocity (crowd avoidance reports velocity for units that never move)
            Speed = _unit.Animator != null ? _unit.Animator.LocomotionSpeed
                  : agent != null && agent.isActiveAndEnabled && !agent.isStopped ? agent.velocity.magnitude : 0f;
            if (_unit.Animator != null)
            {
                AttackCount = _unit.Animator.AttackCount;
                Activity = _unit.Animator.ActivityCode;
            }
            if (_combat != null) Stance = (byte)_combat.Stance;
            Ready = true;
        }

        public override void Render()
        {
            if (HasStateAuthority || !Ready) return;
            if (_unit.Owner != Owner) _unit.SetOwner(Owner);
            // go through the normal damage/heal path so hit/death animations and health bars react
            if (Hp < _unit.CurrentHp) _unit.TakeDamage(_unit.CurrentHp - Hp);
            else if (Hp > _unit.CurrentHp) _unit.Heal(Hp - _unit.CurrentHp);
            if (_combat != null) _combat.ApplyNetworkStance((UnitStance)Stance);   // stance buttons show the host's value
            if (_unit.Animator != null)
            {
                _unit.Animator.RemoteSpeed = Speed;
                _unit.Animator.ApplyRemoteState(AttackCount, Activity);
            }
        }

        // Client: the host decides where units go, whom they fight and what they gather
        void StopLocalSimulation()
        {
            if (_unit.Agent != null) _unit.Agent.enabled = false;
            foreach (var b in GetComponents<MonoBehaviour>())
                if (b is UnitCombat || b is Gatherer || b is WorkerBuilder || b is AnimalAI) b.enabled = false;
        }
    }
}
