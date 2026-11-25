using Emberfront.Core;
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

        [Tooltip("Optional mount animator (such as horse) that synchronizes locomotion, attack, hit, death with rider.")]
        [SerializeField] private Animator mountAnimator;

        [Header("Locomotion Tuning")]
        [Tooltip("Damping time applied to Speed parameter transitions for smooth blending.")]
        [SerializeField] private float speedDampTime = 0.1f;

        [Tooltip("Speed threshold above which unit is considered moving.")]
        [SerializeField] private float movingThreshold = 0.05f;

        // Locomotion follows real ground travel of the transform, not agent.velocity: crowd avoidance keeps reporting a
        // velocity (0.5-7 m/s) for stopped / blocked agents that never move, which played "walking in place" (U1).
        public const float LocomotionThreshold = 0.25f;     // m/s of measured travel below which the unit stands
        private const float LocomotionSmoothing = 0.08f;    // s
        private const float MaxPlausibleSpeed = 20f;        // clamp teleports / warps
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private float _measuredSpeed;

        /// <summary>Smoothed measured ground speed (m/s) of this unit's transform.</summary>
        public float LocomotionSpeed => _measuredSpeed;

        private NavMeshAgent _agent;
        private UnitMovement _movement;
        private UnitCombat _combat;
        private Gatherer _gatherer;
        private WorkerBuilder _builder;

        // Cached Animator Parameter Hashes
        private static readonly int SpeedParam = Animator.StringToHash("Speed");
        private static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
        private static readonly int IsWalkingParam = Animator.StringToHash("IsWalking");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int DieTrigger = Animator.StringToHash("Die");
        private static readonly int HitTrigger = Animator.StringToHash("Hit");
        private static readonly int WorkBool = Animator.StringToHash("Work");
        private static readonly int GatheringBool = Animator.StringToHash("Gathering");
        private static readonly int WorkTypeParam = Animator.StringToHash("WorkType");
        private static readonly int ChoppingBool = Animator.StringToHash("Chopping");
        private static readonly int MiningBool = Animator.StringToHash("Mining");
        private static readonly int BuildingBool = Animator.StringToHash("Building");

        private bool _hasSpeedParam;
        private bool _hasIsMovingParam;
        private bool _hasIsWalkingBool;
        private bool _hasIsWalkingFloat;
        private bool _hasAttackParam;
        private bool _hasDieParam;
        private bool _hasHitParam;
        private bool _hasWorkParam;
        private bool _hasGatheringParam;
        private bool _hasWorkTypeParam;
        private bool _hasChoppingParam;
        private bool _hasMiningParam;
        private bool _hasBuildingParam;
        private WorkerToolVisuals _toolVisuals;

        public Animator Animator => animator;

        /// <summary>What the unit is doing, for network sync: 0 none, 1 chop, 2 mine, 3 forage, 4 build, 5 other work.</summary>
        public byte ActivityCode { get; private set; }
        /// <summary>Counts every attack animation played; the online host sends it so clients replay the swings.</summary>
        public int AttackCount { get; private set; }

        private int _remoteAttackCount;
        private byte _remoteActivity;
        private bool _remoteInit;

        /// <summary>
        /// Online client: replay what the host's unit does. Called every frame with the host's values.
        /// The first call only adopts the values, so a freshly spawned unit does not swing once.
        /// </summary>
        public void ApplyRemoteState(int attackCount, byte activity)
        {
            if (!_remoteInit)
            {
                _remoteInit = true;
                _remoteAttackCount = attackCount;
                if (activity != 0) ApplyActivity(activity);
                _remoteActivity = activity;
                return;
            }
            if (attackCount != _remoteAttackCount)
            {
                _remoteAttackCount = attackCount;
                PlayAttack();
            }
            if (activity != _remoteActivity)
            {
                _remoteActivity = activity;
                ApplyActivity(activity);
            }
        }

        private void ApplyActivity(byte code)
        {
            switch (code)
            {
                case 1: SetGatheringActivity(ResourceType.Wood, true); break;
                case 2: SetGatheringActivity(ResourceType.Gold, true); break;
                case 3: SetGatheringActivity(ResourceType.Food, true); break;
                case 6: SetGatheringActivity(ResourceType.Stone, true); break;
                case 4: SetBuildingActivity(true); break;
                case 5: SetWorking(true); break;
                default: SetWorking(false); break;
            }
        }

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            // Off-screen units skip bone updates (state machine still runs); ~100 animated units otherwise skin every frame.
            // RTS units are fully driven by NavMeshAgent / UnitMovement; root motion must remain disabled to prevent rubberbanding.
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                // Toy horse clips drive only the Blender IK controls; solve leg IK at runtime (else spiky stretched legs).
                if (animator.GetComponent<MountLegIK>() == null && MountLegIK.HasIkRig(animator.transform))
                    animator.gameObject.AddComponent<MountLegIK>();
            }
            if (mountAnimator == null)
            {
                var allAnimators = GetComponentsInChildren<Animator>();
                foreach (var a in allAnimators)
                {
                    if (a != animator)
                    {
                        mountAnimator = a;
                        break;
                    }
                }
            }
            if (mountAnimator != null)
            {
                mountAnimator.applyRootMotion = false;
                mountAnimator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }

            _agent = GetComponent<NavMeshAgent>();
            _movement = GetComponent<UnitMovement>();
            _toolVisuals = GetComponent<WorkerToolVisuals>();
            _combat = GetComponent<UnitCombat>();
            _gatherer = GetComponent<Gatherer>();
            _builder = GetComponent<WorkerBuilder>();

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
                else if (param.nameHash == WorkTypeParam) _hasWorkTypeParam = true;
                else if (param.nameHash == ChoppingBool) _hasChoppingParam = true;
                else if (param.nameHash == MiningBool) _hasMiningParam = true;
                else if (param.nameHash == BuildingBool) _hasBuildingParam = true;
            }
        }

        private void Start()
        {
            if (!_hasSpeedParam && !_hasIsMovingParam && !_hasIsWalkingBool)
            {
                CacheParameterPresence();
            }
        }

        private bool _checkedMountAnimator;
        private bool _parametersChecked;

        private void EnsureAnimator()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.applyRootMotion = false;
                    CacheParameterPresence();
                    _parametersChecked = true;
                }
            }
            if (!_checkedMountAnimator)
            {
                _checkedMountAnimator = true;
                if (mountAnimator == null)
                {
                    var allAnimators = GetComponentsInChildren<Animator>();
                    for (int i = 0; i < allAnimators.Length; i++)
                    {
                        if (allAnimators[i] != animator)
                        {
                            mountAnimator = allAnimators[i];
                            break;
                        }
                    }
                }
            }
            if (!_parametersChecked && animator != null)
            {
                CacheParameterPresence();
                _parametersChecked = true;
            }
        }

        /// <summary>Exponentially smoothed ground (XZ) speed from one frame's displacement; teleports are clamped.</summary>
        public static float SmoothLocomotionSpeed(float previous, Vector3 displacement, float deltaTime)
        {
            if (deltaTime <= 0f) return previous;
            displacement.y = 0f;
            float raw = displacement.magnitude / deltaTime;
            if (raw > MaxPlausibleSpeed) return previous;   // warp / teleport, not walking
            float k = 1f - Mathf.Exp(-deltaTime / LocomotionSmoothing);
            return previous + (raw - previous) * k;
        }

        public static bool IsLocomoting(float measuredSpeed, float threshold)
        {
            return measuredSpeed > threshold;
        }

        /// <summary>Speed sent by the host; set on clients, whose NavMeshAgent is off. Negative = not used.</summary>
        public float RemoteSpeed { get; set; } = -1f;

        private void Update()
        {
            // measure every frame (even without an animator) so LocomotionSpeed stays fresh for other readers
            Vector3 pos = transform.position;
            if (_hasLastPosition)
            {
                _measuredSpeed = SmoothLocomotionSpeed(_measuredSpeed, pos - _lastPosition, Time.deltaTime);
            }
            _lastPosition = pos;
            _hasLastPosition = true;

            if (IsToppling) return;   // 7.9: a fallen unit keeps its frozen pose; no locomotion params on disabled animators

            EnsureAnimator();
            if (animator == null || animator.runtimeAnimatorController == null) return;

            float currentSpeed = 0f;
            bool isMoving = false;

            if (RemoteSpeed >= 0f)
            {
                // online client: agent is off; the host's replicated speed drives it
                currentSpeed = RemoteSpeed;
                isMoving = RemoteSpeed > Mathf.Max(movingThreshold, LocomotionThreshold);
            }
            else
            {
                // host / offline, with or without NavMeshAgent (soldiers, cavalry, animals, workers)
                currentSpeed = _measuredSpeed;
                isMoving = IsLocomoting(_measuredSpeed, Mathf.Max(movingThreshold, LocomotionThreshold));
                if (!isMoving) currentSpeed = 0f;
            }

            bool isActionCommitted = (_combat != null && _combat.IsAttackLocked) ||
                                     (_gatherer != null && _gatherer.State == GatherState.Harvesting) ||
                                     (_builder != null && (_builder.State == WorkerBuildState.Building || _builder.State == WorkerBuildState.Repairing));

            if (isActionCommitted)
            {
                currentSpeed = 0f;
                isMoving = false;
            }

            float damp = isActionCommitted ? 0f : speedDampTime;

            if (_hasSpeedParam)
            {
                animator.SetFloat(SpeedParam, currentSpeed, damp, Time.deltaTime);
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
                animator.SetFloat(IsWalkingParam, isMoving ? (currentSpeed > 0.05f ? currentSpeed : 1f) : 0f, damp, Time.deltaTime);
            }

            if (mountAnimator != null && mountAnimator.runtimeAnimatorController != null)
            {
                mountAnimator.SetFloat(SpeedParam, currentSpeed, damp, Time.deltaTime);
                mountAnimator.SetBool(IsMovingParam, isMoving);
            }
        }

        /// <summary>
        /// Triggers combat attack animation.
        /// </summary>
        public void PlayAttack()
        {
            AttackCount++;
            EnsureAnimator();
            if (animator != null && _hasAttackParam)
            {
                animator.SetTrigger(AttackTrigger);
            }
            if (mountAnimator != null)
            {
                mountAnimator.SetTrigger(AttackTrigger);
            }
        }

        /// <summary>
        /// Sets working / building state (e.g. hammer / sawing animation).
        /// </summary>
        /// <summary>
        /// Sets working / building state (e.g. hammer / sawing animation).
        /// </summary>
        public void SetWorking(bool isWorking)
        {
            ActivityCode = (byte)(isWorking ? 5 : 0);
            EnsureAnimator();
            if (animator != null)
            {
                if (_hasWorkParam) animator.SetBool(WorkBool, isWorking);
                if (_hasGatheringParam) animator.SetBool(GatheringBool, isWorking);
                if (!isWorking)
                {
                    if (_hasChoppingParam) animator.SetBool(ChoppingBool, false);
                    if (_hasMiningParam) animator.SetBool(MiningBool, false);
                    if (_hasBuildingParam) animator.SetBool(BuildingBool, false);
                }
            }
            if (!isWorking && _toolVisuals != null)
            {
                _toolVisuals.SetTool(WorkerTool.None);
            }
        }

        /// <summary>
        /// Specialized gathering activity: Wood -> Chopping (Axe), Gold/Stone -> Mining (Pickaxe), Food -> Gathering (Bare hands).
        /// </summary>
        public void SetGatheringActivity(ResourceType resType, bool isHarvesting)
        {
            EnsureAnimator();
            if (_toolVisuals == null) _toolVisuals = GetComponent<WorkerToolVisuals>();

            ActivityCode = 0;
            int workType = 0;
            if (resType == ResourceType.Wood) workType = 1;
            else if (resType == ResourceType.Gold) workType = 2;
            else if (resType == ResourceType.Stone) workType = 2;   // same pickaxe animation as gold
            else if (resType == ResourceType.Food) workType = 3;

            // Replicated code: 1 wood, 2 gold, 3 food, 6 stone (4 build, 5 generic work).
            if (isHarvesting) ActivityCode = (byte)(resType == ResourceType.Stone ? 6 : workType == 0 ? 5 : workType);

            if (animator != null)
            {
                if (isHarvesting)
                {
                    if (_hasSpeedParam) animator.SetFloat(SpeedParam, 0f);
                    if (_hasIsMovingParam) animator.SetBool(IsMovingParam, false);
                    if (_hasIsWalkingBool) animator.SetBool(IsWalkingParam, false);
                }
                if (_hasWorkTypeParam) animator.SetInteger(WorkTypeParam, workType);
                if (_hasWorkParam) animator.SetBool(WorkBool, isHarvesting);
                if (_hasGatheringParam) animator.SetBool(GatheringBool, isHarvesting && workType == 3);
                if (_hasChoppingParam) animator.SetBool(ChoppingBool, isHarvesting && workType == 1);
                if (_hasMiningParam) animator.SetBool(MiningBool, isHarvesting && workType == 2);
                if (_hasBuildingParam) animator.SetBool(BuildingBool, false);
            }

            if (_toolVisuals != null)
            {
                if (!isHarvesting) _toolVisuals.SetTool(WorkerTool.None);
                else if (workType == 1) _toolVisuals.SetTool(WorkerTool.Axe);
                else if (workType == 2) _toolVisuals.SetTool(WorkerTool.Pickaxe);
                else _toolVisuals.SetTool(WorkerTool.None);
            }
        }

        /// <summary>
        /// Specialized building activity: Activates Hammer and HammeringGround animation.
        /// </summary>
        public void SetBuildingActivity(bool isBuilding)
        {
            ActivityCode = (byte)(isBuilding ? 4 : 0);
            EnsureAnimator();
            if (_toolVisuals == null) _toolVisuals = GetComponent<WorkerToolVisuals>();

            if (animator != null)
            {
                if (isBuilding)
                {
                    if (_hasSpeedParam) animator.SetFloat(SpeedParam, 0f);
                    if (_hasIsMovingParam) animator.SetBool(IsMovingParam, false);
                    if (_hasIsWalkingBool) animator.SetBool(IsWalkingParam, false);
                }
                if (_hasWorkTypeParam) animator.SetInteger(WorkTypeParam, 0);
                if (_hasWorkParam) animator.SetBool(WorkBool, isBuilding);
                if (_hasBuildingParam) animator.SetBool(BuildingBool, isBuilding);
                if (_hasChoppingParam) animator.SetBool(ChoppingBool, false);
                if (_hasMiningParam) animator.SetBool(MiningBool, false);
                if (_hasGatheringParam) animator.SetBool(GatheringBool, false);
            }

            if (_toolVisuals != null)
            {
                _toolVisuals.SetTool(isBuilding ? WorkerTool.Hammer : WorkerTool.None);
            }
        }

        /// <summary>
        /// Triggers hit reaction animation.
        /// </summary>
        public void PlayHit()
        {
            EnsureAnimator();
            SpawnShards(8, 0.9f);
            if (animator != null && _hasHitParam)
            {
                animator.SetTrigger(HitTrigger);
            }
            if (mountAnimator != null)
            {
                mountAnimator.SetTrigger(HitTrigger);
            }
        }

        /// <summary>
        /// Triggers death animation.
        /// </summary>
        public void PlayDeath()
        {
            if (IsToppling) return;
            EnsureAnimator();
            SpawnShards(16, 1.3f);

            // Toy soldier falls over stiffly on its base. Only the visual child is rotated: the root is
            // driven by the NetworkTransform on clients, so rotating it there would be overwritten.
            Transform visual = animator != null && animator.transform != transform ? animator.transform : null;
            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
            if (visual == null) visual = transform;

            if (animator != null) animator.enabled = false;   // keep the pose frozen, no clip fights the topple
            if (mountAnimator != null) mountAnimator.enabled = false;

            var driver = visual.GetComponent<ToyToppleDriver>();
            if (driver == null) driver = visual.gameObject.AddComponent<ToyToppleDriver>();
            driver.Begin(transform);
            IsToppling = true;
        }

        /// <summary>True once the death topple has started.</summary>
        public bool IsToppling { get; private set; }

        private void SpawnShards(int count, float scale)
        {
            Color c = Color.white;
            var unit = GetComponent<Unit>();
            if (TryGetComponent(out TeamColor tc) && unit != null) c = tc.GetSilhouetteColor(unit.Owner);
            RTSVfxUtility.SpawnPlasticShards(transform.position + Vector3.up * 0.9f, c, count, scale);
        }
    }

    /// <summary>
    /// Tips a toy soldier over sideways by 90 degrees around the edge of its base, like a stiff plastic figure.
    /// Deterministic (always falls to the unit's right) so host and client show the same thing.
    /// </summary>
    public class ToyToppleDriver : MonoBehaviour
    {
        public const float FallAngle = 90f;
        public const float Duration = 0.45f;

        private Transform _root;
        private Vector3 _startPos;
        private Quaternion _startRot;
        private Vector3 _pivot;
        private Vector3 _axis;
        private float _t;
        private bool _active;

        public float Angle { get; private set; }
        public bool Finished => _active && _t >= Duration;

        public void Begin(Transform unitRoot)
        {
            _root = unitRoot != null ? unitRoot : transform;
            _startPos = transform.position;
            _startRot = transform.rotation;
            Vector3 side = Vector3.ProjectOnPlane(_root.right, Vector3.up).normalized;
            if (side.sqrMagnitude < 0.5f) side = Vector3.right;
            float baseRadius = 0.3f * Mathf.Max(0.01f, _root.lossyScale.x);
            _pivot = new Vector3(_startPos.x, _root.position.y, _startPos.z) + side * baseRadius;
            _axis = Vector3.Cross(Vector3.up, side);   // +rotation about this tips "up" toward side
            _t = 0f;
            Angle = 0f;
            _active = true;
        }

        private void Update() => Step(Time.deltaTime);

        /// <summary>Advances the fall; accelerates like gravity (ease-in) and stops at exactly FallAngle.</summary>
        public void Step(float dt)
        {
            if (!_active || _t >= Duration) return;
            _t = Mathf.Min(Duration, _t + dt);
            float k = _t / Duration;
            Angle = FallAngle * k * k;
            Quaternion q = Quaternion.AngleAxis(Angle, _axis);
            transform.SetPositionAndRotation(_pivot + q * (_startPos - _pivot), q * _startRot);
        }
    }
}
