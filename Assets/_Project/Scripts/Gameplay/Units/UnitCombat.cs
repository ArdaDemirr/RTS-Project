using System.Collections;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles combat targeting, chasing, and attacking for units (Soldiers, Hunters, Workers).
    /// Supports Age of Empires hunting: Workers killing huntable wildlife automatically
    /// transition to harvesting the food carcass.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class UnitCombat : MonoBehaviour
    {
        [Header("State")]
        [SerializeField] private Unit targetUnit;
        [SerializeField] private bool isAttacking;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;
        private float _attackCooldownTimer;
        private float _repathTimer;

        public Unit TargetUnit => targetUnit;
        public bool IsAttacking => isAttacking;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();
        }

        private void Update()
        {
            if (!isAttacking) return;

            if (targetUnit == null || targetUnit.IsDead)
            {
                HandleTargetDefeated();
                return;
            }

            _attackCooldownTimer -= Time.deltaTime;

            float range = _unit != null ? _unit.AttackRange : 1.5f;
            var targetCol = targetUnit.Collider != null ? targetUnit.Collider : targetUnit.GetComponent<Collider>();
            float dist = targetCol != null 
                ? Vector3.Distance(transform.position, targetCol.ClosestPoint(transform.position))
                : Vector3.Distance(transform.position, targetUnit.transform.position);

            if (dist <= range + 0.6f)
            {
                // In attack range
                if (_movement != null)
                {
                    _movement.Stop();
                }

                FaceTarget(targetUnit.transform.position);

                if (_attackCooldownTimer <= 0f)
                {
                    PerformAttack();
                }
            }
            else
            {
                // Chase target
                _repathTimer += Time.deltaTime;
                if (_repathTimer >= 0.25f)
                {
                    _repathTimer = 0f;
                    if (_movement != null)
                    {
                        Vector3 dest = targetCol != null ? targetCol.ClosestPoint(transform.position) : targetUnit.transform.position;
                        _movement.MoveTo(dest);
                    }
                }
            }
        }

        public void CommandAttack(Unit target)
        {
            if (target == null || target.IsDead || target == _unit) return;

            // Cancel any gathering/building tasks
            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null) gatherer.CancelGathering();

            var builder = GetComponent<WorkerBuilder>();
            if (builder != null) builder.CancelTask();

            targetUnit = target;
            isAttacking = true;
            _repathTimer = 0f;

            if (_movement != null)
            {
                var col = target.Collider != null ? target.Collider : target.GetComponent<Collider>();
                Vector3 dest = col != null ? col.ClosestPoint(transform.position) : target.transform.position;
                _movement.MoveTo(dest);
            }
        }

        public void CancelAttack()
        {
            targetUnit = null;
            isAttacking = false;
        }

        private void PerformAttack()
        {
            if (targetUnit == null || targetUnit.IsDead) return;

            if (_animator != null)
            {
                _animator.PlayAttack();
            }

            int dmg = _unit != null ? _unit.AttackDamage : 10;
            // Workers deal specialized hunting damage against wildlife
            if (_unit != null && _unit.Role == UnitRole.Worker && 
                (targetUnit.Role == UnitRole.Animal || targetUnit.GetComponent<AnimalAI>() != null))
            {
                dmg = Mathf.Max(12, dmg);
            }

            targetUnit.TakeDamage(dmg, _unit);

            float cooldown = _unit != null ? _unit.AttackCooldown : 1.2f;
            _attackCooldownTimer = Mathf.Max(0.5f, cooldown);
        }

        private void HandleTargetDefeated()
        {
            var defeated = targetUnit;
            CancelAttack();

            if (_movement != null)
            {
                _movement.Stop();
            }

            // Age of Empires hunting mechanic: If this is a worker and the defeated target was an animal, harvest meat!
            if (_unit != null && _unit.Role == UnitRole.Worker && defeated != null)
            {
                var animalAi = defeated.GetComponent<AnimalAI>();
                if (animalAi != null && animalAi.IsHuntable)
                {
                    StartCoroutine(TransitionToHarvestCarcass(defeated.gameObject));
                }
            }
        }

        private IEnumerator TransitionToHarvestCarcass(GameObject carcassGo)
        {
            yield return new WaitForSeconds(0.2f);

            if (carcassGo != null)
            {
                var node = carcassGo.GetComponent<ResourceNode>();
                if (node != null && !node.IsDepleted)
                {
                    var gatherer = GetComponent<Gatherer>() ?? gameObject.AddComponent<Gatherer>();
                    gatherer.CommandGather(node);
                }
            }
        }

        private void FaceTarget(Vector3 worldTarget)
        {
            Vector3 toTarget = worldTarget - transform.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 12f);
            }
        }
    }
}
