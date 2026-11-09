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
        private static readonly int IsWalkingParam = Animator.StringToHash("IsWalking");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int DieTrigger = Animator.StringToHash("Die");
        private static readonly int HitTrigger = Animator.StringToHash("Hit");
        private static readonly int WorkBool = Animator.StringToHash("Work");
        private static readonly int GatheringBool = Animator.StringToHash("Gathering");

        private bool _hasSpeedParam;
        private bool _hasIsMovingParam;
        private bool _hasIsWalkingBool;
        private bool _hasIsWalkingFloat;
        private bool _hasAttackParam;
        private bool _hasDieParam;
        private bool _hasHitParam;
        private bool _hasWorkParam;
        private bool _hasGatheringParam;

        public Animator Animator => animator;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            // Off-screen units skip bone updates (state machine still runs); ~100 animated units otherwise skin every frame.
            if (animator != null) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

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
                else if (param.nameHash == IsWalkingParam)
                {
                    if (param.type == AnimatorControllerParameterType.Bool) _hasIsWalkingBool = true;
                    else if (param.type == AnimatorControllerParameterType.Float) _hasIsWalkingFloat = true;
                }
                else if (param.nameHash == AttackTrigger) _hasAttackParam = true;
                else if (param.nameHash == DieTrigger) _hasDieParam = true;
                else if (param.nameHash == HitTrigger) _hasHitParam = true;
                else if (param.nameHash == WorkBool) _hasWorkParam = true;
                else if (param.nameHash == GatheringBool) _hasGatheringParam = true;
            }
        }

        private void Start()
        {
            if (!_hasSpeedParam && !_hasIsMovingParam && !_hasIsWalkingBool)
            {
                CacheParameterPresence();
            }
        }

        private void EnsureAnimator()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
                CacheParameterPresence();
            }
            else if (!_hasSpeedParam && !_hasIsMovingParam && !_hasWorkParam)
            {
                CacheParameterPresence();
            }
        }

        /// <summary>Speed sent by the host; set on clients, whose NavMeshAgent is off. Negative = not used.</summary>
        public float RemoteSpeed { get; set; } = -1f;

        private void Update()
        {
            EnsureAnimator();
            if (animator == null) return;

            float currentSpeed = 0f;
            bool isMoving = false;

            if (RemoteSpeed >= 0f)
            {
                currentSpeed = RemoteSpeed;
                isMoving = RemoteSpeed > movingThreshold;
            }
            else if (_agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
            {
                currentSpeed = _agent.velocity.magnitude;
                isMoving = currentSpeed > movingThreshold || (_agent.hasPath && !_agent.isStopped && _agent.remainingDistance > _agent.stoppingDistance);
            }
            else if (_movement != null)
            {
                isMoving = _movement.IsMoving;
                if (isMoving && _agent != null)
                {
                    currentSpeed = _agent.speed;
                }
            }

            if (_hasSpeedParam)
            {
                animator.SetFloat(SpeedParam, currentSpeed, speedDampTime, Time.deltaTime);
            }

            if (_hasIsMovingParam)
            {
                animator.SetBool(IsMovingParam, isMoving);
            }

            if (_hasIsWalkingBool)
            {
                animator.SetBool(IsWalkingParam, isMoving);
            }
            else if (_hasIsWalkingFloat)
            {
                animator.SetFloat(IsWalkingParam, isMoving ? (currentSpeed > 0.05f ? currentSpeed : 1f) : 0f, speedDampTime, Time.deltaTime);
            }
        }

        /// <summary>
        /// Triggers combat attack animation.
        /// </summary>
        public void PlayAttack()
        {
            EnsureAnimator();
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
            EnsureAnimator();
            if (animator != null)
            {
                if (_hasWorkParam)
                {
                    animator.SetBool(WorkBool, isWorking);
                }
                if (_hasGatheringParam)
                {
                    animator.SetBool(GatheringBool, isWorking);
                }
            }
        }

        /// <summary>
        /// Triggers hit reaction animation.
        /// </summary>
        public void PlayHit()
        {
            EnsureAnimator();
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
            EnsureAnimator();
            if (animator != null && _hasDieParam)
            {
                animator.SetTrigger(DieTrigger);
            }
        }
    }
}
