using System.Collections;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    public enum AnimalState
    {
        Idle,
        Wandering,
        Fleeing,
        DeadCarcass
    }

    /// <summary>
    /// AI controller for neutral wildlife (Cows, Bulls, Deer, Stags, Alpacas, Horses, etc.).
    /// Implements natural wandering with staggered intervals (preventing frame hitches),
    /// threat reaction / fleeing when attacked, and realistic death (anim or tilt onto terrain)
    /// into a harvestable meat carcass that cleanly despawns when empty.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]   // Awake before the NavMeshAgent OnEnable so the gate can hold it back
    [RequireComponent(typeof(Unit))]
    public class AnimalAI : MonoBehaviour
    {
        private static int _nextInstanceIndex = 0;

        [Header("Animal Properties")]
        [Tooltip("If true, turns into a harvestable meat carcass on death (Cows, Bulls, Deer, Stags, Alpacas).")]
        [SerializeField] private bool isHuntable = true;
        [SerializeField] private int meatAmount = 350;
        [SerializeField] private float wanderRadius = 6.0f;
        [SerializeField] private float wanderSpeed = 1.8f;
        [SerializeField] private float fleeSpeed = 5.5f;
        [SerializeField] private float fleeDistance = 12.0f;

        [Header("State")]
        [SerializeField] private AnimalState currentState = AnimalState.Idle;

        private Unit _unit;
        private NavMeshAgent _agent;
        private UnitMovement _movement;
        private UnitAnimator _animator;

        private float _stateTimer;
        private Vector3 _fleeDirection;
        private bool _isCarcass;
        private int _instanceIndex;

        public bool IsHuntable => isHuntable;
        public int MeatAmount => meatAmount;
        public bool IsCarcass => _isCarcass;
        public AnimalState CurrentState => currentState;

        public void InitializeForTest()
        {
            Awake();
        }

        private void Awake()
        {
            _instanceIndex = _nextInstanceIndex++;
            NavMeshAgentGate.Attach(gameObject);   // avoids "not close enough to the NavMesh" when the surface registers later
            _unit = GetComponent<Unit>();
            _agent = GetComponent<NavMeshAgent>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();

            // Neutral animals belong to no player slot
            if (_unit != null)
            {
                _unit.SetOwner(PlayerSlot.None);
                _unit.OnDamaged += HandleDamaged;
                _unit.OnUnitDestroyed += HandleDeath;
            }
        }

        private void Start()
        {
            // Stagger initial idle time across animals so they never all wander simultaneously
            float initialStagger = (_instanceIndex % 6) * 1.5f;
            EnterIdleState(Random.Range(2.5f, 6.0f) + initialStagger);
        }

        private void OnDestroy()
        {
            if (_unit != null)
            {
                _unit.OnDamaged -= HandleDamaged;
                _unit.OnUnitDestroyed -= HandleDeath;
            }
        }

        private void Update()
        {
            if (_isCarcass || _unit == null || _unit.IsDead) return;

            switch (currentState)
            {
                case AnimalState.Idle:
                    UpdateIdle();
                    break;
                case AnimalState.Wandering:
                    UpdateWandering();
                    break;
                case AnimalState.Fleeing:
                    UpdateFleeing();
                    break;
            }
        }

        private void UpdateIdle()
        {
            _stateTimer -= Time.deltaTime;
            // Time-slice wandering check across frames to eliminate frame drops
            if (_stateTimer <= 0f && (Time.frameCount + _instanceIndex) % 4 == 0)
            {
                TryStartWandering();
            }
        }

        private void UpdateWandering()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f || (_agent != null && _agent.hasPath && !_agent.pathPending && _agent.remainingDistance <= 0.4f))
            {
                EnterIdleState(Random.Range(4.0f, 10.0f));
            }
        }

        private void UpdateFleeing()
        {
            _stateTimer -= Time.deltaTime;
            bool reachedDestination = _agent != null && _agent.hasPath && !_agent.pathPending && _agent.remainingDistance <= 0.45f;
            if (_stateTimer <= 0f || reachedDestination)
            {
                // Calm down after fleeing
                EnterIdleState(Random.Range(2.0f, 4.0f));
            }
        }

        private void EnterIdleState(float duration)
        {
            currentState = AnimalState.Idle;
            _stateTimer = duration;

            if (_movement != null)
            {
                _movement.Stop();
            }
        }

        private void TryStartWandering()
        {
            Vector3 randomDirection = Random.insideUnitSphere * wanderRadius;
            randomDirection += transform.position;
            randomDirection.y = transform.position.y;

            if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
            {
                currentState = AnimalState.Wandering;
                _stateTimer = Random.Range(4.0f, 9.0f);

                if (_agent != null)
                {
                    _agent.speed = wanderSpeed;
                }

                if (_movement != null)
                {
                    _movement.MoveTo(hit.position);
                }
            }
            else
            {
                // Failed NavMesh sample, wait comfortably before trying again
                EnterIdleState(Random.Range(3.0f, 7.0f));
            }
        }

        public void HandleDamaged(int damage, Unit attacker)
        {
            if (_isCarcass || _unit == null || _unit.IsDead) return;

            // Flee away from attacker or random opposite direction
            Vector3 threatPos = attacker != null ? attacker.transform.position : transform.position - transform.forward;
            Vector3 fleeDir = (transform.position - threatPos);
            fleeDir.y = 0f;

            if (fleeDir.sqrMagnitude < 0.1f)
            {
                fleeDir = Random.insideUnitSphere;
                fleeDir.y = 0f;
            }

            fleeDir.Normalize();
            _fleeDirection = fleeDir;

            // Moderate flee distance and speed so workers and hunters can pursue without animals bolting to the edge of the world
            float actualFleeDist = Mathf.Min(fleeDistance, 6.0f);
            Vector3 fleeTarget = transform.position + _fleeDirection * actualFleeDist;
            if (NavMesh.SamplePosition(fleeTarget, out NavMeshHit hit, actualFleeDist, NavMesh.AllAreas))
            {
                fleeTarget = hit.position;
            }

            currentState = AnimalState.Fleeing;
            _stateTimer = 2.5f;

            if (_agent != null)
            {
                // Herd animals flee at a responsive yet catchable speed (approx 3.4m/s)
                _agent.speed = Mathf.Min(fleeSpeed, 3.4f);
            }

            if (_movement != null)
            {
                _movement.MoveTo(fleeTarget);
            }
        }

        private void HandleDeath(Unit unit)
        {
            if (!isHuntable) return;

            _isCarcass = true;
            currentState = AnimalState.DeadCarcass;

            // Stop movement and disable agent
            if (_movement != null) _movement.Stop();
            if (_agent != null) _agent.enabled = false;

            // Play death animation if available, or smoothly tilt onto terrain
            bool playedAnim = TryPlayDeathAnimation();
            if (!playedAnim && Application.isPlaying)
            {
                StartCoroutine(TiltToSideCarcassRoutine());
            }

            // Convert into a harvestable meat ResourceNode aligned with resources.json ("food_carcass")
            float carcassRate = 0.78f;
            int carcassAmount = meatAmount;
            if (Emberfront.Data.GameDatabase.TryGetResourceNode("food_carcass", out var carcassDef) && carcassDef != null)
            {
                if (carcassDef.gather_rate > 0f) carcassRate = carcassDef.gather_rate;
                // Ensure older serialized prefabs with legacy 120-200 meat scale up to the balanced world standard
                if (carcassAmount < 250) carcassAmount = carcassDef.amount;
            }
            var node = gameObject.GetComponent<ResourceNode>() ?? gameObject.AddComponent<ResourceNode>();
            node.Initialize("food_carcass", ResourceType.Food, carcassAmount, carcassRate, false);

            // Subscribe to node depletion so the carcass despawns once all meat is collected
            node.OnDepleted += HandleCarcassDepleted;

            // Ensure collider covers the fallen carcass at ground level for easy raycast/selection
            var col = GetComponent<Collider>();
            if (col is CapsuleCollider cap)
            {
                cap.enabled = true;
                cap.direction = 2; // Z-axis horizontal along the animal's length
                cap.center = new Vector3(0f, 0.35f, 0f);
                cap.radius = 0.85f;
                cap.height = 2.2f;
            }
            else if (col != null)
            {
                col.enabled = true;
            }
            else
            {
                var sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = 1.2f;
                sphere.center = new Vector3(0, 0.4f, 0);
            }

            // Disable NavMeshObstacle carving so workers can path right up to the carcass without getting blocked
            var obs = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obs != null)
            {
                obs.carving = false;
                obs.enabled = false;
            }

            // Update layer to ResourceNode for gathering interaction
            int resLayer = LayerMask.NameToLayer("ResourceNode");
            if (resLayer == -1) resLayer = LayerMask.NameToLayer("Resource");
            if (resLayer != -1)
            {
                gameObject.layer = resLayer;
                foreach (Transform child in transform) child.gameObject.layer = resLayer;
            }
        }

        private bool TryPlayDeathAnimation()
        {
            var anim = GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                foreach (var p in anim.parameters)
                {
                    if (p.name == "Die" || p.name == "Death" || p.name == "Dead")
                    {
                        if (p.type == AnimatorControllerParameterType.Trigger)
                        {
                            anim.SetTrigger(p.name);
                            return true;
                        }
                        if (p.type == AnimatorControllerParameterType.Bool)
                        {
                            anim.SetBool(p.name, true);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private IEnumerator TiltToSideCarcassRoutine()
        {
            Transform visual = transform.Find("Visual") ?? transform.GetChild(0);
            if (visual == null) visual = transform;

            Quaternion startRot = visual.localRotation;
            Vector3 startPos = visual.localPosition;

            // Tilt 85 degrees sideways onto the terrain
            Quaternion targetRot = startRot * Quaternion.Euler(0, 0, 85f);
            Vector3 targetPos = startPos - Vector3.up * 0.25f;

            float duration = 0.6f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                visual.localRotation = Quaternion.Slerp(startRot, targetRot, t);
                visual.localPosition = Vector3.Lerp(startPos, targetPos, t);
                yield return null;
            }
        }

        private void HandleCarcassDepleted(ResourceNode node)
        {
            if (Application.isPlaying)
            {
                StartCoroutine(CarcassDespawnRoutine());
            }
            else
            {
                EntitySpawner.Destroy(gameObject);
            }
        }

        private IEnumerator CarcassDespawnRoutine()
        {
            // Allow 1.5 seconds for final harvest animation
            yield return new WaitForSeconds(1.5f);

            // Sink into ground
            float duration = 2.0f;
            float elapsed = 0f;
            Vector3 startPos = transform.position;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.position = startPos - Vector3.up * (t * 1.5f);
                yield return null;
            }

            // online the host despawns the networked object; clients wait for that
            EntitySpawner.Destroy(gameObject);
        }
    }
}
