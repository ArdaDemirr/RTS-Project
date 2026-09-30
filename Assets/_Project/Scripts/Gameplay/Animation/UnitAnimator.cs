using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Synchronizes RTS unit movement and actions with the Animator component.
    /// Drives locomotion parameters (Speed, IsMoving) and exposes triggers
    /// for Attack, Die, Work/Build, and Hit reactions.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitAnimator : MonoBehaviour
    {
        [Header("Animator Reference")]
        [Tooltip("The Animator component on this unit or in its Visual hierarchy. Auto-resolved if null.")]
        [SerializeField] private Animator animator;

        [Header("Locomotion Tuning")]
        [Tooltip("Damping time applied to Speed parameter transitions for smooth blending.")]
        [SerializeField] private float speedDampTime = 0.1f;

        [Tooltip("Speed threshold above which unit is considered moving.")]
        [SerializeField] private float movingThreshold = 0.05f;

        private NavMeshAgent _agent;
        private UnitMovement _movement;

        // Cached Animator Parameter Hashes
        private static readonly int SpeedParam = Animator.StringToHash("Speed");
        private static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int DieTrigger = Animator.StringToHash("Die");
        private static readonly int HitTrigger = Animator.StringToHash("Hit");
        private static readonly int WorkBool = Animator.StringToHash("Work");

        private bool _hasSpeedParam;
        private bool _hasIsMovingParam;
        private bool _hasAttackParam;
        private bool _hasDieParam;
        private bool _hasHitParam;
        private bool _hasWorkParam;

        public Animator Animator => animator;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            _agent = GetComponent<NavMeshAgent>();
            _movement = GetComponent<UnitMovement>();

            CacheParameterPresence();
        }

        private void CacheParameterPresence()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;

            foreach (var param in animator.parameters)
            {
                if (param.nameHash == SpeedParam) _hasSpeedParam = true;
                else if (param.nameHash == IsMovingParam) _hasIsMovingParam = true;
                else if (param.nameHash == AttackTrigger) _hasAttackParam = true;
                else if (param.nameHash == DieTrigger) _hasDieParam = true;
                else if (param.nameHash == HitTrigger) _hasHitParam = true;
                else if (param.nameHash == WorkBool) _hasWorkParam = true;
            }
        }

        private void Start()
        {
            if (!_hasSpeedParam && !_hasIsMovingParam)
            {
                CacheParameterPresence();
            }
        }

        private void Update()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
                if (animator == null) return;
                CacheParameterPresence();
            }

            float currentSpeed = 0f;
            bool isMoving = false;

            if (_agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
            {
                currentSpeed = _agent.velocity.magnitude;
                isMoving = currentSpeed > movingThreshold || (_agent.hasPath && !_agent.isStopped && _agent.remainingDistance > _agent.stoppingDistance);
            }

            if (_hasSpeedParam)
            {
                animator.SetFloat(SpeedParam, currentSpeed, speedDampTime, Time.deltaTime);
            }

            if (_hasIsMovingParam)
            {
                animator.SetBool(IsMovingParam, isMoving);
            }
        }

        /// <summary>
        /// Triggers combat attack animation.
        /// </summary>
        public void PlayAttack()
        {
            if (animator != null && _hasAttackParam)
            {
                animator.SetTrigger(AttackTrigger);
            }
        }

        /// <summary>
        /// Sets working / building state (e.g. hammer / sawing animation).
        /// </summary>
        public void SetWorking(bool isWorking)
        {
            if (animator != null && _hasWorkParam)
            {
                animator.SetBool(WorkBool, isWorking);
            }
        }

        /// <summary>
        /// Triggers hit reaction animation.
        /// </summary>
        public void PlayHit()
        {
            if (animator != null && _hasHitParam)
            {
                animator.SetTrigger(HitTrigger);
            }
        }

        /// <summary>
        /// Triggers death animation.
        /// </summary>
        public void PlayDeath()
        {
            if (animator != null && _hasDieParam)
            {
                animator.SetTrigger(DieTrigger);
            }
        }
    }
}
