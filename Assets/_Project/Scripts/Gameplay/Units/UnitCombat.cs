using System;
using System.Collections;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// One-byte projectile shot code for replication: low 6 bits = shot counter (wraps at 64), high 2 bits =
    /// ProjectileType (Arrow, Fireball, MagicOrb, Bullet). A changed code means a new shot.
    /// </summary>
    public static class ShotCodec
    {
        public static byte Encode(int shotCount, ProjectileType type)
            => (byte)((shotCount & 0x3F) | (((int)type & 0x3) << 6));

        public static int DecodeCount(byte code) => code & 0x3F;

        public static ProjectileType DecodeType(byte code) => (ProjectileType)((code >> 6) & 0x3);

        public static bool IsNewShot(byte previous, byte current) => DecodeCount(previous) != DecodeCount(current);
    }

    /// <summary>
    /// Pure reach / chase rules used by <see cref="UnitCombat"/> (TASKS 3.7). Distances are horizontal (XZ) and measured
    /// from the attacker's centre to the target's surface, so big units and buildings are judged by their edge.
    /// </summary>
    public static class CombatReach
    {
        public const float HysteresisBuffer = 0.35f;        // stay in "attack" while the swing cools down
        public const float BuildingStallReachSlack = 1.0f;  // NavMesh carving keeps melee a little off a building's wall
        public const float ChaseStallSeconds = 1.0f;        // no progress for this long = blocked
        public const float ChaseProgressEpsilon = 0.15f;    // metres closer that count as progress
        public const float ChaseMoveEpsilon = 0.6f;         // metres walked that count as progress (kiting targets)
        public const int FlankAttemptsBeforeGiveUp = 3;     // auto targets are dropped after this many blocked flanks
        public const float IgnoreDroppedTargetSeconds = 5f;

        public static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>Edge distance when the target has no usable collider: centre distance minus its body radius.</summary>
        public static float EdgeDistanceFromCenter(Vector3 attacker, Vector3 targetCenter, float targetRadius)
            => Mathf.Max(0f, HorizontalDistance(attacker, targetCenter) - Mathf.Max(0f, targetRadius));

        public static bool IsInAttackRange(float edgeDist, float range, bool cooldownActive, bool stalledAtBuilding)
        {
            if (edgeDist <= range) return true;
            if (cooldownActive && edgeDist <= range + HysteresisBuffer) return true;
            return stalledAtBuilding && edgeDist <= range + BuildingStallReachSlack;
        }

        /// <summary>Flank angle for a blocked attacker: 0, +60, -60, +120, -120, 180, then the cycle repeats.</summary>
        public static float FlankAngle(int attempt)
        {
            if (attempt <= 0) return 0f;
            int a = (attempt - 1) % 5 + 1;
            int step = (a + 1) / 2;
            float sign = a % 2 == 1 ? 1f : -1f;
            return step >= 3 ? 180f : step * 60f * sign;
        }

        /// <summary>
        /// Where a melee attacker should walk: a point on the ring of radius <paramref name="ringRadius"/> around the target,
        /// on the side given by <paramref name="baseDir"/> (target -> attacker) rotated by <see cref="FlankAngle"/>.
        /// A reachable spot next to the target instead of a point inside it that every attacker fights over.
        /// </summary>
        public static Vector3 ApproachPoint(Vector3 targetCenter, Vector3 baseDir, float ringRadius, int attempt, float groundY)
        {
            baseDir.y = 0f;
            if (baseDir.sqrMagnitude < 1e-4f) baseDir = Vector3.forward;
            baseDir.Normalize();
            Vector3 dir = Quaternion.AngleAxis(FlankAngle(attempt), Vector3.up) * baseDir;
            Vector3 p = targetCenter + dir * Mathf.Max(0f, ringRadius);
            p.y = groundY;
            return p;
        }
    }

    /// <summary>Detects a chasing unit that neither gets closer nor walks anywhere (blocked by friends / unreachable).</summary>
    public struct ChaseProgress
    {
        private bool _init;
        private float _bestDist;
        private Vector3 _anchor;
        private float _timer;

        public float StalledFor => _timer;

        public void Reset() { _init = false; _timer = 0f; }

        /// <summary>Returns true once the chase has made no progress for <see cref="CombatReach.ChaseStallSeconds"/>.</summary>
        public bool Tick(float edgeDist, Vector3 selfPos, float dt)
        {
            if (!_init || edgeDist < _bestDist - CombatReach.ChaseProgressEpsilon
                       || CombatReach.HorizontalDistance(selfPos, _anchor) > CombatReach.ChaseMoveEpsilon)
            {
                _init = true;
                _bestDist = edgeDist;
                _anchor = selfPos;
                _timer = 0f;
                return false;
            }
            _timer += dt;
            return _timer >= CombatReach.ChaseStallSeconds;
        }
    }

    public enum UnitStance : byte
    {
        Aggressive = 0,   // Saldırgan (Atak): Gördüğü an saldırır, kaçarsa harita boyunca peşinden gider
        Defensive = 1,    // Bölgeni Koru (Savunma): Koruma alanına girene saldırır, dışına kaçarsa geri döner
        StandGround = 2,  // Yerini Koru: Yerinden kıpırdamaz, menzilindekilere saldırır
        Passive = 3       // Pasif (Hiçbir Şey Yapma): Saldırıya uğrasa bile saldırmaz
    }

    /// <summary>
    /// Handles combat targeting, chasing, range detection, specialized attacks (Melee slash,
    /// Ranged ballistic arrow, Magic fireball), rock-paper-scissors counter calculations,
    /// building assault, auto-aggro, Age of Empires hunting transitions, and tactical stances.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class UnitCombat : MonoBehaviour
    {
        [Header("Combat State")]
        [SerializeField] private Unit targetUnit;
        [SerializeField] private Building targetBuilding;
        [SerializeField] private bool isAttacking;

        [Header("Tactical Stance & AI Tuning")]
        [SerializeField] private UnitStance stance = UnitStance.Aggressive;
        [SerializeField] private float aggroRange = 10f;
        [SerializeField] private float guardRadius = 10f;
        [SerializeField] private float guardLeashDistance = 14f;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;
        private Gatherer _gatherer;
        private WorkerBuilder _builder;
        private float _attackCooldownTimer;
        private float _attackLockTimer;
        private float _repathTimer;
        private float _aggroScanTimer;
        private Vector3 _leashOriginPos;
        private Vector3 _guardOriginPos;
        private bool _isPlayerCommanded;

        // TASKS 3.7: blocked-chase recovery (flank around the target, then drop an unreachable auto target)
        private ChaseProgress _chase;
        private int _flankAttempt;
        private Vector3 _flankBaseDir;
        private Component _ignoredTarget;
        private float _ignoredUntil;
        private bool _buildingReach;   // attacking a building from the edge of the carved NavMesh (stall slack)
        private const float RepathInterval = 0.25f;

        public Unit TargetUnit => targetUnit;
        public Building TargetBuilding => targetBuilding;
        public bool IsAttacking => isAttacking;
        public bool IsAttackLocked => _attackLockTimer > 0f;
        public UnitStance Stance { get => stance; set => SetStance(value); }
        public Vector3 GuardOriginPos => _guardOriginPos;

        public float GetEffectiveAttackRange()
        {
            EnsureReferences();
            float baseAttackRange = _unit != null ? _unit.AttackRange : 1.6f;
            float techRangeBonus = 0f;
            if (_unit != null && TechManager.Instance != null)
            {
                var effects = TechManager.Instance.GetEffects(_unit.Owner);
                techRangeBonus = effects.GetRangeBonus(_unit.UnitId, _unit.Role);
            }
            float attackRange = baseAttackRange + techRangeBonus;
            if (_unit != null && (_unit.Role == UnitRole.Ranged || _unit.Role == UnitRole.Mage))
            {
                return attackRange;
            }

            // Melee units: add body clearance buffer (attacker's own collider radius + safety margin).
            // This ensures second-line units, spearmen (1.6m), and cavalry (1.8m) with reach can attack cleanly
            // without getting blocked by friendly colliders or building NavMesh obstacle carves.
            float bodyBuffer = 0.55f;
            Collider col = _unit != null && _unit.Collider != null ? _unit.Collider : GetComponent<Collider>();
            if (col is CapsuleCollider cap)
            {
                bodyBuffer = Mathf.Max(0.5f, cap.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z));
            }
            return Mathf.Max(attackRange, 1.6f) + bodyBuffer;
        }

        // ---- reach geometry (TASKS 3.7): every range check uses the target's edge, never centre-to-centre ----

        private static Collider Usable(Collider c)
            => c != null && c.enabled && c.gameObject.activeInHierarchy ? c : null;

        /// <summary>Body radius of a unit from its NavMeshAgent (same as its capsule in our prefabs), scaled.</summary>
        public static float BodyRadius(Unit u)
        {
            if (u == null) return 0.4f;
            var agent = u.Agent != null ? u.Agent : u.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent == null) return 0.4f;
            Vector3 s = u.transform.lossyScale;
            return agent.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
        }

        /// <summary>Horizontal distance from this unit's centre to the collider's surface (fallback: centre minus radius).</summary>
        private float SurfaceDistance(Collider col, Vector3 fallbackCenter, float fallbackRadius, out Vector3 center, out Vector3 surface)
        {
            col = Usable(col);
            Vector3 self = transform.position;
            if (col != null)
            {
                center = col.bounds.center;
                Vector3 probe = new Vector3(self.x, center.y, self.z);   // same height: no vertical error on slopes / tall colliders
                // ClosestPoint only supports primitive and convex mesh colliders; a concave mesh returns the probe itself (dist 0)
                surface = col is MeshCollider mc && !mc.convex ? col.bounds.ClosestPoint(probe) : col.ClosestPoint(probe);
                return CombatReach.HorizontalDistance(self, surface);
            }
            center = fallbackCenter;
            Vector3 d = self - fallbackCenter; d.y = 0f;
            surface = d.sqrMagnitude > 1e-6f ? fallbackCenter + d.normalized * fallbackRadius : fallbackCenter;
            return CombatReach.EdgeDistanceFromCenter(self, fallbackCenter, fallbackRadius);
        }

        private float EdgeDistanceTo(Unit target, out Vector3 center, out Vector3 surface)
        {
            var col = target.Collider != null ? target.Collider : target.GetComponent<Collider>();
            return SurfaceDistance(col, target.transform.position, BodyRadius(target), out center, out surface);
        }

        private float EdgeDistanceTo(Building target, out Vector3 center, out Vector3 surface)
            => SurfaceDistance(target.GetComponent<Collider>(), target.transform.position, target.FootprintRadius, out center, out surface);

        private float EdgeDistanceTo(Unit target) => EdgeDistanceTo(target, out _, out _);
        private float EdgeDistanceTo(Building target) => EdgeDistanceTo(target, out _, out _);

        private bool IsIgnored(Component c) => c != null && c == _ignoredTarget && Time.time < _ignoredUntil;

        public void SetStance(UnitStance newStance)
        {
            stance = newStance;
            _guardOriginPos = transform.position;

            if (stance == UnitStance.Passive)
            {
                CancelAttack();
                if (_movement != null && _movement.IsMoving) _movement.Stop();
            }
            else if (stance == UnitStance.StandGround)
            {
                float range = GetEffectiveAttackRange();
                if (targetUnit != null && EdgeDistanceTo(targetUnit) > range)
                {
                    CancelAttack();
                    if (_movement != null && _movement.IsMoving) _movement.Stop();
                }
                else if (targetBuilding != null && EdgeDistanceTo(targetBuilding) > range)
                {
                    CancelAttack();
                    if (_movement != null && _movement.IsMoving) _movement.Stop();
                }
            }
        }

        /// <summary>Raised when a client receives a stance from the host (UI refresh); the local SetStance path
        /// is driven by SelectionManager, which raises its own events.</summary>
        public static event Action<UnitCombat> OnNetworkStanceApplied;

        /// <summary>Client side: mirror the host's stance for the UI only. No attack/move side effects here,
        /// the host already ran them in SetStance.</summary>
        public void ApplyNetworkStance(UnitStance networkStance)
        {
            if (stance == networkStance) return;
            stance = networkStance;
            OnNetworkStanceApplied?.Invoke(this);
        }

        // ---- projectile replication (host records, UnitNetSync sends ShotCode + LastShotTarget, clients replay) ----
        private int _shotCount;
        private byte _remoteShotCode;
        private bool _remoteShotInit;

        /// <summary>Host: shot counter + projectile type packed in one byte (see <see cref="ShotCodec"/>).</summary>
        public byte ShotCode { get; private set; }
        /// <summary>Host: where the last projectile was aimed.</summary>
        public Vector3 LastShotTarget { get; private set; }

        private void RecordShot(ProjectileType type, Vector3 target)
        {
            _shotCount++;
            ShotCode = ShotCodec.Encode(_shotCount, type);
            LastShotTarget = target;
        }

        /// <summary>
        /// Client: a new shot code from the host means this unit fired; show a visual-only projectile (no target,
        /// zero damage) from the same muzzle the host used. HP still comes only from replicated state.
        /// </summary>
        public void ApplyRemoteShot(byte shotCode, Vector3 target)
        {
            if (!_remoteShotInit) { _remoteShotInit = true; _remoteShotCode = shotCode; return; }
            if (!ShotCodec.IsNewShot(_remoteShotCode, shotCode)) return;
            _remoteShotCode = shotCode;
            var type = ShotCodec.DecodeType(shotCode);
            Vector3 muzzle = type == ProjectileType.Bullet
                ? transform.position + Vector3.up * 1.3f + transform.forward * 0.9f
                : transform.position + Vector3.up * 1.1f + transform.forward * 0.4f;
            Projectile.Spawn(type, muzzle, null, null, target, 0, null);
        }

        /// <summary>
        /// Authority: an enemy building (tower/castle/town center) shot this unit. Idle military units that are not
        /// walking somewhere go and attack it through the normal attack path; workers and passive units ignore it.
        /// </summary>
        public bool HandleAttackedByBuilding(Building attacker)
        {
            if (!GameAuthority.IsAuthority) return false;
            EnsureReferences();
            if (attacker == null || attacker.IsDead || _unit == null || _unit.IsDead) return false;
            if (attacker.Owner == _unit.Owner || attacker.Owner == PlayerSlot.None) return false;

            float dist = EdgeDistanceTo(attacker);
            bool hasLiveTarget = (targetUnit != null && !targetUnit.IsDead && !targetUnit.IsGarrisoned) || (targetBuilding != null && !targetBuilding.IsDead);
            bool moving = _movement != null && _movement.IsMoving;

            if (!ShouldRetaliateAgainstBuilding(_unit.Role, stance, isAttacking, hasLiveTarget, moving, dist, GetEffectiveAttackRange()))
                return false;
            CommandAttack(attacker, false);
            return isAttacking && targetBuilding == attacker;
        }

        /// <summary>Pure decision for <see cref="HandleAttackedByBuilding"/>.</summary>
        public static bool ShouldRetaliateAgainstBuilding(UnitRole role, UnitStance stance, bool isAttacking, bool hasLiveTarget,
            bool isMoving, float distToBuilding, float attackRange)
        {
            if (role == UnitRole.Worker || role == UnitRole.Animal || role == UnitRole.Beast) return false;
            if (stance == UnitStance.Passive) return false;
            if (isAttacking && hasLiveTarget) return false;      // already fighting something
            if (isMoving) return false;                          // on a move order: keep walking
            if (stance == UnitStance.StandGround && distToBuilding > attackRange) return false;
            return true;
        }

        public void SetGuardOrigin(Vector3 origin)
        {
            _guardOriginPos = origin;
            _leashOriginPos = origin;
        }

        private void EnsureReferences()
        {
            if (_unit == null)
            {
                _unit = GetComponent<Unit>();
                if (_unit != null)
                {
                    _unit.OnDamaged -= HandleDamaged;
                    _unit.OnDamaged += HandleDamaged;
                }
            }
            if (_movement == null) _movement = GetComponent<UnitMovement>();
            if (_animator == null) _animator = GetComponent<UnitAnimator>();
            if (_gatherer == null) _gatherer = GetComponent<Gatherer>();
            if (_builder == null) _builder = GetComponent<WorkerBuilder>();
        }

        private void Awake()
        {
            EnsureReferences();
            _leashOriginPos = transform.position;
            _guardOriginPos = transform.position;
            _aggroScanTimer = UnityEngine.Random.value * 0.45f; // stagger: units spawned together must not all scan in the same frame

            ConfigureAggroRange();
        }

        private void OnEnable()
        {
            EnsureReferences();
        }

        private void OnDisable()
        {
            if (_unit != null)
            {
                _unit.OnDamaged -= HandleDamaged;
            }
        }

        private void OnDestroy()
        {
            if (_unit != null)
            {
                _unit.OnDamaged -= HandleDamaged;
            }
        }

        private void HandleDamaged(int damage, Unit attacker)
        {
            // targeting decisions belong to the authority (host/offline); a client only shows replicated HP
            if (!GameAuthority.IsAuthority) return;
            EnsureReferences();
            if (attacker == null || attacker.IsDead || _unit == null || _unit.IsDead) return;
            if (attacker.Owner == _unit.Owner || attacker.Owner == PlayerSlot.None) return;

            // Passive units never retaliate
            if (stance == UnitStance.Passive) return;

            // StandGround units only retaliate if attacker is within effective attack range
            if (stance == UnitStance.StandGround)
            {
                if (EdgeDistanceTo(attacker) > GetEffectiveAttackRange()) return;
            }

            // Defensive units only retaliate if attacker and unit are within guard leash distance
            if (stance == UnitStance.Defensive)
            {
                float distToOrigin = Vector3.Distance(transform.position, _guardOriginPos);
                float attackerDistToOrigin = Vector3.Distance(attacker.transform.position, _guardOriginPos);
                if (distToOrigin > guardLeashDistance || attackerDistToOrigin > guardLeashDistance) return;
            }

            // Retaliate if idle or if current target is dead or no target
            if (!isAttacking || targetUnit == null || targetUnit.IsDead)
            {
                CommandAttack(attacker, false);
                return;
            }

            // 3.7: an auto-acquired target we cannot reach while someone closer is hitting us -> fight the one in front
            if (!_isPlayerCommanded && targetUnit != attacker)
            {
                float range = GetEffectiveAttackRange();
                float currentDist = EdgeDistanceTo(targetUnit);
                float attackerDist = EdgeDistanceTo(attacker);
                if (currentDist > range && attackerDist + 0.5f < currentDist)
                {
                    CommandAttack(attacker, false);
                }
            }
        }

        public void ConfigureAggroRange()
        {
            EnsureReferences();
            if (_unit == null) return;

            float vision = VisibilityService.VisionOf(_unit);

            if (_unit.Role == UnitRole.Animal)
            {
                aggroRange = 0f; // Peaceful wildlife do not auto-seek combat
                stance = UnitStance.Passive;
            }
            else if (_unit.Role == UnitRole.Worker)
            {
                aggroRange = vision; // Workers auto-defend within their vision radius (16m)
                guardRadius = vision;
                guardLeashDistance = vision + 4f; // 20m
                stance = UnitStance.Defensive;
            }
            else if (_unit.Role == UnitRole.Ranged || _unit.Role == UnitRole.Mage)
            {
                aggroRange = Mathf.Max(vision, 14f); // Ranged engage anything in line of sight (22-25m)
                guardRadius = aggroRange;
                guardLeashDistance = guardRadius + 6f; // 28-31m
                stance = UnitStance.Aggressive;
            }
            else
            {
                aggroRange = Mathf.Max(vision, 12f); // Melee engage anything in sight (18-28m)
                guardRadius = aggroRange;
                guardLeashDistance = guardRadius + 6f; // 24-34m
                stance = UnitStance.Aggressive;
            }
        }

        private void Update()
        {
            // only the authority (host/offline) picks targets and deals damage; clients replay attacks via UnitNetSync
            if (!GameAuthority.IsAuthority) return;

            // 7.9: a dead unit never chases, turns toward or swings at anything again
            EnsureReferences();
            if (_unit != null && _unit.IsDead)
            {
                if (isAttacking) CancelAttack();
                return;
            }

            if (!isAttacking)
            {
                HandleAutoAggroScan();
                return;
            }

            // Check if current target is invalid or dead
            if (targetUnit != null && (targetUnit.IsDead || targetUnit.IsGarrisoned))
            {
                HandleTargetDefeated();
                return;
            }
            if (targetBuilding != null && targetBuilding.IsDead)
            {
                HandleBuildingDefeated();
                return;
            }
            if (targetUnit == null && targetBuilding == null)
            {
                CancelAttack();
                return;
            }

            _attackCooldownTimer -= Time.deltaTime;

            // Attack Lock-in: while committed to an attack swing or projectile release,
            // hold position and complete the attack animation before resuming chase.
            // Completely prevents "moonwalking" (sliding on ground while swinging).
            if (_attackLockTimer > 0f)
            {
                _attackLockTimer -= Time.deltaTime;
                if (_movement != null && _movement.IsMoving)
                {
                    _movement.Stop();
                }

                Vector3 targetFacePos = targetUnit != null
                    ? (targetUnit.Collider != null ? targetUnit.Collider.bounds.center : targetUnit.transform.position)
                    : (targetBuilding != null ? targetBuilding.transform.position : transform.position + transform.forward);
                FaceTarget(targetFacePos);
                return;
            }

            // Edge distance to target (horizontal, attacker centre -> target surface; 3.7: one rule for every check)
            Vector3 targetCenter;
            Vector3 targetSurface;
            float dist = targetUnit != null
                ? EdgeDistanceTo(targetUnit, out targetCenter, out targetSurface)
                : EdgeDistanceTo(targetBuilding, out targetCenter, out targetSurface);

            float effectiveRange = GetEffectiveAttackRange();
            if (targetBuilding != null)
            {
                // Buildings have NavMeshObstacle carving extending past their collider; add building clearance margin
                effectiveRange += 0.5f;
            }

            // Tactical Stance constraints during combat
            bool isHuntingAnimal = targetUnit != null && (targetUnit.Role == UnitRole.Animal || targetUnit.GetComponent<AnimalAI>() != null);
            if (stance == UnitStance.Passive && !isHuntingAnimal)
            {
                CancelAttack();
                return;
            }
            if (stance == UnitStance.StandGround)
            {
                if (dist > effectiveRange)
                {
                    CancelAttack();
                    if (_movement != null && _movement.IsMoving)
                    {
                        _movement.Stop();
                    }
                    return;
                }
            }
            else if (stance == UnitStance.Defensive && !_isPlayerCommanded && !isHuntingAnimal)
            {
                float distToOrigin = Vector3.Distance(transform.position, _guardOriginPos);
                float targetDistToOrigin = Vector3.Distance(targetCenter, _guardOriginPos);
                if (distToOrigin > guardLeashDistance || targetDistToOrigin > guardLeashDistance)
                {
                    CancelAttack();
                    if (_movement != null)
                    {
                        _movement.MoveTo(_guardOriginPos);
                    }
                    return;
                }
            }

            // Hysteresis buffer prevents jitter on the boundary between attack and chase. A chase that makes no progress
            // ("stalled") next to a building counts as in reach: NavMesh carving keeps melee slightly off its wall.
            bool cooling = _attackCooldownTimer > 0f;
            bool stalled = false;
            if (stance != UnitStance.StandGround && !CombatReach.IsInAttackRange(dist, effectiveRange, cooling, targetUnit == null && _buildingReach))
            {
                stalled = _chase.Tick(dist, transform.position, Time.deltaTime);
            }
            bool buildingSlack = targetUnit == null && (stalled || _buildingReach);

            if (CombatReach.IsInAttackRange(dist, effectiveRange, cooling, buildingSlack))
            {
                // In Attack Range
                _buildingReach = buildingSlack;   // keep hitting the wall from here, no 1 s stall wait per swing
                _chase.Reset();
                _flankAttempt = 0;
                if (_movement != null && (_movement.IsMoving || _movement.HasActiveLeg))
                {
                    _movement.Stop();
                }

                FaceTarget(targetCenter);

                if (_attackCooldownTimer <= 0f)
                {
                    PerformAttack();
                }
            }
            else
            {
                _buildingReach = false;
                // Chase Target (StandGround units never chase)
                if (stance == UnitStance.StandGround)
                {
                    CancelAttack();
                    if (_movement != null && _movement.IsMoving)
                    {
                        _movement.Stop();
                    }
                    return;
                }

                if (stalled && HandleChaseStall()) return;

                _repathTimer += Time.deltaTime;
                if (_repathTimer >= RepathInterval || (_movement != null && !_movement.IsMoving))
                {
                    _repathTimer = 0f;
                    if (_movement != null)
                    {
                        _movement.MoveTo(ChaseDestination(targetCenter, targetSurface));
                    }
                }
            }
        }

        /// <summary>
        /// Unit target: a free spot on the ring just outside the target's body (flanked after a blocked attempt), not the
        /// point on its surface every attacker pushes into. Building: the closest point on its wall (NavMesh clamps it).
        /// </summary>
        private Vector3 ChaseDestination(Vector3 targetCenter, Vector3 targetSurface)
        {
            if (targetUnit == null) return targetSurface;
            Vector3 targetPos = targetUnit.transform.position;
            float ring = BodyRadius(targetUnit) + BodyRadius(_unit) + 0.1f;
            Vector3 baseDir = _flankAttempt > 0 ? _flankBaseDir : transform.position - targetPos;
            return CombatReach.ApproachPoint(targetPos, baseDir, ring, _flankAttempt, targetPos.y);
        }

        /// <summary>
        /// 3.7 root fix: a chase that has not got closer nor moved for a second is blocked (friends around the target,
        /// unreachable spot). Try the next flank around the target; an auto-acquired target is dropped after a few
        /// failed flanks so the unit picks another enemy instead of standing frozen. Returns true when it retargeted.
        /// </summary>
        private bool HandleChaseStall()
        {
            _chase.Reset();
            if (_flankAttempt == 0 && targetUnit != null)
            {
                _flankBaseDir = transform.position - targetUnit.transform.position;
            }
            _flankAttempt++;
            _repathTimer = RepathInterval;   // repath at once toward the new flank

            if (_isPlayerCommanded || _flankAttempt <= CombatReach.FlankAttemptsBeforeGiveUp) return false;

            _ignoredTarget = targetUnit != null ? (Component)targetUnit : targetBuilding;
            _ignoredUntil = Time.time + CombatReach.IgnoreDroppedTargetSeconds;
            CancelAttack();
            if (_movement != null) _movement.Stop();
            ScanAndEngageNextEnemy();
            return true;
        }

        public void CommandAttack(Unit target, bool isPlayerCommand = true)
        {
            EnsureReferences();
            if (target == null || target.IsDead || target.IsGarrisoned || target == _unit) return;
            if (_unit != null && _unit.IsDead) return;

            // Passive units cannot attack unless explicitly player commanded
            if (stance == UnitStance.Passive && !isPlayerCommand) return;

            // StandGround units cannot auto-engage targets beyond effective attack range (edge distance, like Update)
            if (stance == UnitStance.StandGround && EdgeDistanceTo(target) > GetEffectiveAttackRange()) return;

            if (target != targetUnit) ResetChaseState();

            // Cancel competing worker tasks
            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null) gatherer.CancelGathering();

            var builder = GetComponent<WorkerBuilder>();
            if (builder != null) builder.CancelTask();

            targetUnit = target;
            targetBuilding = null;
            isAttacking = true;
            _isPlayerCommanded = isPlayerCommand;
            _leashOriginPos = transform.position;
            _repathTimer = 0f;
            _attackLockTimer = 0f;

            // 7.10: an attack order / combat releases the march speed sync of the whole group
            if (_movement != null) _movement.ReleaseMarchGroup();
            if (_movement != null && stance != UnitStance.StandGround)
            {
                _movement.MoveTo(ChaseDestination(target.transform.position, target.transform.position));
            }
        }

        public void CommandAttack(Building target, bool isPlayerCommand = true)
        {
            EnsureReferences();
            if (target == null || target.IsDead) return;
            if (_unit != null && _unit.IsDead) return;

            if (stance == UnitStance.Passive && !isPlayerCommand) return;

            if (stance == UnitStance.StandGround && EdgeDistanceTo(target) > GetEffectiveAttackRange()) return;

            if (target != targetBuilding) ResetChaseState();

            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null) gatherer.CancelGathering();

            var builder = GetComponent<WorkerBuilder>();
            if (builder != null) builder.CancelTask();

            targetBuilding = target;
            targetUnit = null;
            isAttacking = true;
            _isPlayerCommanded = isPlayerCommand;
            _leashOriginPos = transform.position;
            _repathTimer = 0f;
            _attackLockTimer = 0f;

            if (_movement != null) _movement.ReleaseMarchGroup();
            if (_movement != null && stance != UnitStance.StandGround)
            {
                EdgeDistanceTo(target, out _, out Vector3 surface);
                _movement.MoveTo(surface);
            }
        }

        private void ResetChaseState()
        {
            _chase.Reset();
            _flankAttempt = 0;
            _buildingReach = false;
        }

        public void CancelAttack()
        {
            targetUnit = null;
            targetBuilding = null;
            isAttacking = false;
            _isPlayerCommanded = false;
            _attackLockTimer = 0f;
            ResetChaseState();
        }

        private void PerformAttack()
        {
            if (_unit == null || _unit.IsDead) return;

            // Lock unit in place for attack swing duration (prevents sliding/moonwalking)
            float lockDuration = (_unit != null && (_unit.Role == UnitRole.Ranged || _unit.Role == UnitRole.Mage)) ? 0.38f : 0.48f;
            _attackLockTimer = lockDuration;

            if (_movement != null)
            {
                _movement.Stop();
            }

            // Trigger animation
            if (_animator != null)
            {
                _animator.PlayAttack();
            }

            // Calculate damage with Rock-Paper-Scissors counters and armor reduction
            int finalDamage = CalculateDamageAgainstTarget();

            Vector3 spawnPoint = transform.position + Vector3.up * 1.1f + transform.forward * 0.4f;

            if (_unit.Role == UnitRole.Ranged)
            {
                // Determine projectile: Rifleman uses fast tracer Bullet, Archer uses ballistic Arrow
                bool isRifleman = _unit.UnitId == "rifleman" || _unit.UnitId == "horse_rifleman";
                ProjectileType pType = isRifleman ? ProjectileType.Bullet : ProjectileType.Arrow;
                Vector3 targetPos = targetUnit != null ? targetUnit.transform.position : targetBuilding.transform.position;

                if (isRifleman)
                {
                    // Gunshot SFX
                    SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomGunFire(), transform.position, 0.8f);

                    // Muzzle flash at barrel tip
                    Vector3 muzzlePos = transform.position + Vector3.up * 1.3f + transform.forward * 0.9f;
                    RTSVfxUtility.SpawnCombatImpactFX(muzzlePos, new Color(1.0f, 0.9f, 0.4f), 0.45f);
                    Projectile.Spawn(pType, muzzlePos, targetUnit, targetBuilding, targetPos, finalDamage, _unit);
                }
                else
                {
                    // Bow release SFX (Medieval Action Bow + TomMusic Bow Attacks)
                    SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomBowShoot(), transform.position, 0.75f);

                    Projectile.Spawn(pType, spawnPoint, targetUnit, targetBuilding, targetPos, finalDamage, _unit);
                }
                RecordShot(pType, targetPos);
            }
            else if (_unit.Role == UnitRole.Mage)
            {
                // Magic Spell Attack -> Launch Fireball
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSpellCast(), transform.position, 0.8f);
                Vector3 targetPos = targetUnit != null ? targetUnit.transform.position : targetBuilding.transform.position;
                Projectile.Spawn(ProjectileType.Fireball, spawnPoint, targetUnit, targetBuilding, targetPos, finalDamage, _unit);
                RecordShot(ProjectileType.Fireball, targetPos);
            }
            else
            {
                // Melee Strike -> Slash VFX + direct damage + Sword SFX
                RTSVfxUtility.SpawnSlashFX(transform.position, transform.forward, 0.9f);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSwordSwing(), transform.position, 0.65f);

                if (targetUnit != null && !targetUnit.IsDead)
                {
                    targetUnit.TakeDamage(finalDamage, _unit);
                    SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSwordHit(), targetUnit.transform.position, 0.75f);
                    RTSVfxUtility.SpawnCombatImpactFX(targetUnit.transform.position + Vector3.up * 0.9f, new Color(1f, 0.9f, 0.4f), 0.75f);
                }
                else if (targetBuilding != null && !targetBuilding.IsDead)
                {
                    targetBuilding.TakeDamage(finalDamage);
                    SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSwordHit(), targetBuilding.transform.position, 0.75f);
                    RTSVfxUtility.SpawnCombatImpactFX(targetBuilding.transform.position + Vector3.up * 1.5f, new Color(1f, 0.8f, 0.2f), 1.0f);
                }
            }

            float cooldown = _unit != null ? _unit.AttackCooldown : 1.2f;
            _attackCooldownTimer = Mathf.Max(0.4f, cooldown);
        }

        private int CalculateDamageAgainstTarget()
        {
            int baseDamage = _unit != null ? _unit.AttackDamage : 10;
            string attackerId = _unit != null ? _unit.UnitId : "infantry";

            int techDamageBonus = 0;
            if (_unit != null && TechManager.Instance != null)
            {
                var effects = TechManager.Instance.GetEffects(_unit.Owner);
                techDamageBonus = effects.GetDamageBonus(_unit.UnitId, _unit.Role);
            }

            if (targetUnit != null)
            {
                ArmorClass targetClass = targetUnit.ArmorClass;
                float multiplier = GameDatabase.Multiplier(attackerId, targetClass);
                int targetArmor = targetUnit.Armor;

                int calculated = GameRules.CalculateDamage(baseDamage, multiplier, techDamageBonus, targetArmor, 0);

                // Age of Empires hunting mechanic: Workers deal specialized hunting bonus against wild animals
                if (_unit != null && _unit.Role == UnitRole.Worker &&
                    (targetUnit.Role == UnitRole.Animal || targetUnit.GetComponent<AnimalAI>() != null))
                {
                    calculated = Mathf.Max(12, calculated);
                }

                return calculated;
            }

            if (targetBuilding != null)
            {
                float multiplier = GameDatabase.Multiplier(attackerId, ArmorClass.Building);
                int targetArmor = targetBuilding.Armor;
                return GameRules.CalculateDamage(baseDamage, multiplier, techDamageBonus, targetArmor, 0);
            }

            return baseDamage + techDamageBonus;
        }

        private void HandleTargetDefeated()
        {
            var defeated = targetUnit;
            CancelAttack();

            if (_movement != null)
            {
                _movement.Stop();
            }

            // Age of Empires hunting mechanic: If worker defeated an animal, harvest meat!
            if (_unit != null && _unit.Role == UnitRole.Worker && defeated != null)
            {
                var animalAi = defeated.GetComponent<AnimalAI>();
                if (animalAi != null && animalAi.IsHuntable)
                {
                    StartCoroutine(TransitionToHarvestCarcass(defeated.gameObject));
                    return;
                }
            }

            // Auto acquire next nearby enemy
            ScanAndEngageNextEnemy();
        }

        private void HandleBuildingDefeated()
        {
            CancelAttack();
            if (_movement != null)
            {
                _movement.Stop();
            }
            ScanAndEngageNextEnemy();
        }

        private void HandleAutoAggroScan()
        {
            EnsureReferences();
            if (_unit == null || _unit.IsDead) return;

            // Passive units and peaceful wildlife do not auto-acquire targets
            if (stance == UnitStance.Passive || _unit.Role == UnitRole.Animal) return;

            // Workers actively performing economic tasks (gathering, building, repairing) do not run combat scans
            if ((_gatherer != null && _gatherer.State != GatherState.Idle) ||
                (_builder != null && _builder.State != WorkerBuildState.Idle))
            {
                return;
            }

            // Only scan if not currently moving
            if (_movement != null && _movement.IsMoving) return;

            _aggroScanTimer += Time.deltaTime;
            if (_aggroScanTimer < 0.45f) return;
            _aggroScanTimer = 0f;

            ScanAndEngageNextEnemy();
        }

        private void ScanAndEngageNextEnemy()
        {
            EnsureReferences();
            if (_unit == null || _unit.IsDead) return;
            if (stance == UnitStance.Passive || _unit.Role == UnitRole.Animal) return;

            float scanRange = aggroRange;
            Vector3 scanOrigin = transform.position;

            if (stance == UnitStance.Aggressive)
            {
                float vision = VisibilityService.VisionOf(_unit);
                scanRange = Mathf.Max(aggroRange, vision);
            }
            else if (stance == UnitStance.StandGround)
            {
                scanRange = GetEffectiveAttackRange();
                scanOrigin = transform.position;
            }
            else if (stance == UnitStance.Defensive)
            {
                scanRange = guardRadius;
                scanOrigin = _guardOriginPos;
            }

            Unit closestEnemy = null;
            // StandGround filters by edge distance below; widen the centre pre-filter so big bodies are not cut off first
            float preFilter = stance == UnitStance.StandGround ? scanRange + 2.5f : scanRange;
            float closestDistSqr = preFilter * preFilter;

            // 1. Find closest hostile unit in scene
            var units = Unit.Active;
            for (int i = 0; i < units.Count; i++)
            {
                var candidate = units[i];
                if (candidate == null || candidate == _unit || candidate.IsDead || candidate.IsGarrisoned) continue;

                // Hostility condition: belongs to enemy slot, or is hostile animal
                bool isHostile = (candidate.Owner != _unit.Owner && candidate.Owner != PlayerSlot.None)
                              || (candidate.Role == UnitRole.Beast);

                if (!isHostile || IsIgnored(candidate)) continue;

                float distSqr = (candidate.transform.position - scanOrigin).sqrMagnitude;
                if (distSqr <= closestDistSqr)
                {
                    // StandGround: only what it can hit from where it stands (edge distance, same rule as CommandAttack)
                    if (stance == UnitStance.StandGround && EdgeDistanceTo(candidate) > scanRange)
                        continue;

                    closestDistSqr = distSqr;
                    closestEnemy = candidate;
                }
            }

            if (closestEnemy != null)
            {
                CommandAttack(closestEnemy, false);
                return;
            }

            // 2. If no enemy units in range, military units can auto-target enemy buildings
            if (_unit.Role != UnitRole.Worker && _unit.Role != UnitRole.Animal && stance != UnitStance.StandGround)
            {
                Building closestBuilding = null;
                float closestBldDistSqr = scanRange * scanRange;
                var buildings = Building.Active;
                for (int i = 0; i < buildings.Count; i++)
                {
                    var b = buildings[i];
                    if (b == null || b.IsDead || b.Owner == _unit.Owner || b.Owner == PlayerSlot.None || IsIgnored(b)) continue;

                    float dSqr = (b.transform.position - scanOrigin).sqrMagnitude;
                    if (dSqr <= closestBldDistSqr)
                    {
                        closestBldDistSqr = dSqr;
                        closestBuilding = b;
                    }
                }

                if (closestBuilding != null)
                {
                    CommandAttack(closestBuilding, false);
                    return;
                }
            }

            // 3. For Defensive stance: if away from guard origin and found no enemies, return to guard origin!
            // Workers never auto-retreat to guard origin while on economic tasks or idle
            if (_unit.Role != UnitRole.Worker && stance == UnitStance.Defensive && Vector3.Distance(transform.position, _guardOriginPos) > 1.0f)
            {
                if (_movement != null && !_movement.IsMoving)
                {
                    _movement.MoveTo(_guardOriginPos);
                }
            }
        }

        private IEnumerator TransitionToHarvestCarcass(GameObject carcassGo)
        {
            yield return new WaitForSeconds(0.25f);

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
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 14f);
            }
        }
    }
}
