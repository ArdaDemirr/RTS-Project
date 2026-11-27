using System;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    public enum UnitRole
    {
        Worker,
        Melee,
        Ranged,
        Mage,
        Cavalry,
        Beast,
        Animal
    }

    /// <summary>
    /// Represents a dynamic unit entity in the RTS world (Soldiers, Workers, Animals, Skeletons).
    /// Handles unit stats (HP, Attack, Speed), selection integration, and death lifecycle.
    /// Strictly Core/Gameplay separation (zero Fusion dependency).
    /// </summary>
    [SelectionBase]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(UnitMovement))]
    [RequireComponent(typeof(Selectable))]
    public class Unit : MonoBehaviour
    {
        [Header("Unit Definition")]
        [Tooltip("Matches id in GameData/units.json (e.g., 'knight', 'peasant', 'wolf')")]
        [SerializeField] private string unitId = "knight";
        [SerializeField] private string unitName = "Knight";
        [SerializeField] private UnitRole role = UnitRole.Melee;
        [SerializeField] private PlayerSlot owner = PlayerSlot.P1;

        [Header("Stats")]
        [SerializeField] private int maxHp = 100;
        [SerializeField] private int currentHp = 100;
        [SerializeField] private int attackDamage = 10;
        [SerializeField] private float attackRange = 1.5f;
        [SerializeField] private float attackCooldown = 1.2f;
        [SerializeField] private int armor = 0;
        [SerializeField] private ArmorClass armorClass = ArmorClass.Infantry;
        [SerializeField] private float moveSpeed = 4.5f;

        [Header("Components")]
        [SerializeField] private Selectable selectable;
        [SerializeField] private UnitMovement movement;
        [SerializeField] private UnitAnimator unitAnimator;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private Collider unitCollider;

        public string UnitId => unitId;
        public string UnitDefId => unitId;
        public string UnitName => unitName;
        public UnitRole Role => role;
        public PlayerSlot Owner => owner;
        private bool _clientAnnounced;

        public void SetOwner(PlayerSlot newOwner)
        {
            owner = newOwner;
            // client: the first replicated owner of a unit that appeared after match start = a unit the host produced
            if (!_clientAnnounced && Application.isPlaying && !GameAuthority.IsAuthority)
            {
                _clientAnnounced = true;
                ProductionQueue.ReportClientUnitAppeared(this);
            }
            if (TryGetComponent(out TeamColor teamColor)) teamColor.Refresh();
        }
        public int MaxHp => maxHp;
        public int CurrentHp => currentHp;
        public int AttackDamage => attackDamage;
        public float AttackRange => attackRange;
        public float AttackCooldown => attackCooldown;
        public int Armor => armor;
        public int EffectiveArmor
        {
            get
            {
                int bonus = 0;
                if (TechManager.Instance != null)
                {
                    bonus = TechManager.Instance.GetEffects(owner).GetArmorBonus(unitId, role, armorClass);
                }
                return Mathf.Max(0, armor + bonus);
            }
        }
        public ArmorClass ArmorClass => armorClass;
        public float MoveSpeed => moveSpeed;
        public float CurrentMoveSpeed
        {
            get
            {
                float mult = 1.0f;
                if (TechManager.Instance != null)
                {
                    mult = TechManager.Instance.GetEffects(owner).GetSpeedMultiplier(unitId, role, armorClass);
                }
                return moveSpeed * mult;
            }
        }

        public Selectable Selectable => selectable;
        public UnitMovement Movement => movement;
        public UnitAnimator Animator => unitAnimator;
        public NavMeshAgent Agent => agent;
        public Collider Collider => unitCollider;
        public bool IsDead => currentHp <= 0;
        public bool IsGarrisoned { get; private set; }

        /// <summary>Authority path (host / offline): hides the unit inside a building and parks its NavMeshAgent.</summary>
        public void SetGarrisoned(bool garrisoned) => ApplyGarrisonState(garrisoned, touchAgent: true);

        /// <summary>
        /// Client replication path (BuildingNetSync): same hide/show as SetGarrisoned but the NavMeshAgent stays off,
        /// because on a client the host moves the unit and the NetworkTransform places it. No-op when unchanged.
        /// </summary>
        public void ApplyNetworkGarrisoned(bool garrisoned)
        {
            if (IsGarrisoned == garrisoned) return;
            ApplyGarrisonState(garrisoned, touchAgent: false);
        }

        private void ApplyGarrisonState(bool garrisoned, bool touchAgent)
        {
            IsGarrisoned = garrisoned;
            if (unitCollider != null) unitCollider.enabled = !garrisoned;
            else if (TryGetComponent<Collider>(out var col)) col.enabled = !garrisoned;

            if (touchAgent && agent != null)
            {
                if (agent.isActiveAndEnabled && agent.isOnNavMesh) agent.isStopped = garrisoned;
                agent.enabled = !garrisoned;
            }
            if (TryGetComponent<Selectable>(out var sel))
            {
                if (garrisoned && sel.IsSelected) sel.Deselect();
                sel.enabled = !garrisoned;
            }
            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].enabled = !garrisoned;
            }
            if (TryGetComponent<UnitHealthBar>(out var hb))
            {
                hb.gameObject.SetActive(!garrisoned);
            }
        }

        public event Action<Unit> OnUnitDestroyed;
        public event Action<int, int> OnHpChanged;
        public event Action<int, Unit> OnDamaged;
        public static event Action<Unit, int, Unit> OnAnyUnitDamaged;
        public event Action<Unit> OnKilledBy;

        // Enabled units only: lets per-unit scans skip the ~1000 trees/rocks in SelectionManager.AllSelectables.
        private static readonly System.Collections.Generic.List<Unit> _active = new System.Collections.Generic.List<Unit>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _active.Clear();
        }

        public static System.Collections.Generic.IReadOnlyList<Unit> Active
        {
            get
            {
                _active.RemoveAll(u => u == null);
                if (_active.Count == 0 && Application.isPlaying)
                {
                    var found = UnityEngine.Object.FindObjectsByType<Unit>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < found.Length; i++)
                    {
                        if (found[i] != null && found[i].isActiveAndEnabled && !_active.Contains(found[i]))
                        {
                            _active.Add(found[i]);
                        }
                    }
                }
                return _active;
            }
        }

        public static void RegisterActive(Unit u) { if (u != null && !_active.Contains(u)) _active.Add(u); }
        public static void UnregisterActive(Unit u) { if (u != null) _active.Remove(u); }
        private bool _ageSubscribed;
        private void OnEnable()
        {
            if (!_active.Contains(this)) _active.Add(this);
            EnsureAgeAndTechSubscription();
        }
        private void OnDisable()
        {
            _active.Remove(this);
            UnsubscribeAgeAndTech();
        }

        private void EnsureAgeAndTechSubscription()
        {
            if (_ageSubscribed) return;
            TechManager.OnTechResearched += HandleTechResearched;
            TechManager.OnAgeAdvanced += HandleAgeAdvanced;
            PlayerState.OnAgeChanged += HandleAgeAdvanced;
            _ageSubscribed = true;
        }

        private void UnsubscribeAgeAndTech()
        {
            if (!_ageSubscribed) return;
            TechManager.OnTechResearched -= HandleTechResearched;
            TechManager.OnAgeAdvanced -= HandleAgeAdvanced;
            PlayerState.OnAgeChanged -= HandleAgeAdvanced;
            _ageSubscribed = false;
        }

        private void Awake()
        {
            if (selectable == null) selectable = GetComponent<Selectable>();
            if (movement == null) movement = GetComponent<UnitMovement>();
            if (unitAnimator == null) unitAnimator = GetComponent<UnitAnimator>();
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (unitCollider == null) unitCollider = GetComponent<Collider>();

            if (agent != null)
            {
                agent.speed = moveSpeed;
            }

            if (role == UnitRole.Worker)
            {
                if (GetComponent<WorkerBuilder>() == null) gameObject.AddComponent<WorkerBuilder>();
                if (GetComponent<Gatherer>() == null) gameObject.AddComponent<Gatherer>();
            }

            if (role != UnitRole.Animal && GetComponent<UnitCombat>() == null)
            {
                gameObject.AddComponent<UnitCombat>();
            }

            if (role != UnitRole.Animal && GetComponent<UnitFootstepAudio>() == null)
            {
                gameObject.AddComponent<UnitFootstepAudio>();
            }

            if (GetComponent<UnitHealthBar>() == null)
            {
                gameObject.AddComponent<UnitHealthBar>();
            }

            if (GetComponent<TeamColor>() == null)
            {
                var tc = gameObject.AddComponent<TeamColor>();
                tc.Refresh();
            }
        }

        private void Start()
        {
            int unitLayer = LayerMask.NameToLayer("Unit");
            if (unitLayer != -1 && gameObject.layer != unitLayer)
            {
                gameObject.layer = unitLayer;
            }

            EnsureAgeAndTechSubscription();
            SyncWithGameData();
        }

        private void OnDestroy()
        {
            _active.Remove(this);
            UnsubscribeAgeAndTech();
        }

        private void HandleTechResearched(PlayerSlot techOwner, string techId)
        {
            if (techOwner == owner && agent != null)
            {
                agent.speed = CurrentMoveSpeed;
            }
        }

        private void HandleAgeAdvanced(PlayerSlot ageOwner, int newAge)
        {
            if (this == null || IsDead || role == UnitRole.Animal || role == UnitRole.Beast) return;
            if (ageOwner == owner)
            {
                ApplyAgeAndTechStats();
            }
        }

        public void ApplyAgeAndTechStats()
        {
            if (IsDead || role == UnitRole.Animal || role == UnitRole.Beast) return;
            if (!GameDatabase.TryGetUnit(unitId, out var def)) return;

            var ps = PlayerState.Get(owner);
            int currentAge = ps != null ? ps.Age : (TechManager.Instance != null ? TechManager.Instance.GetEffects(owner).CurrentAge : 1);

            int ageHp = def.GetHpForAge(currentAge);
            int techHp = TechManager.Instance != null
                ? TechManager.Instance.GetEffects(owner).GetUnitHpBonus(unitId, role, armorClass, ageHp)
                : 0;
            int targetMax = ageHp + techHp;
            // online client: max and current HP come from the host (UnitNetSync); raising them here made the next sync look like a hit
            if (OwnsHpLocally)
            {
                int delta = targetMax - maxHp;
                maxHp = targetMax;
                if (delta > 0)
                {
                    currentHp = Mathf.Min(maxHp, currentHp + delta);
                }
                else
                {
                    currentHp = Mathf.Clamp(currentHp, 1, maxHp);
                }
                OnHpChanged?.Invoke(currentHp, maxHp);
            }

            attackDamage = def.GetDamageForAge(currentAge);
            armor = def.GetArmorForAge(currentAge);
            if (agent != null) agent.speed = CurrentMoveSpeed;
        }

        public void SyncWithGameData()
        {
            if (GameDatabase.TryGetUnit(unitId, out var def))
            {
                if (System.Enum.TryParse<ArmorClass>(def.armor_class, true, out var ac))
                {
                    armorClass = ac;
                }
                var ps = PlayerState.Get(owner);
                int currentAge = ps != null ? ps.Age : (TechManager.Instance != null ? TechManager.Instance.GetEffects(owner).CurrentAge : 1);
                int ageHp = def.GetHpForAge(currentAge);
                int techHp = TechManager.Instance != null
                    ? TechManager.Instance.GetEffects(owner).GetUnitHpBonus(unitId, role, armorClass, ageHp)
                    : 0;
                int targetMax = ageHp + techHp;
                bool wasFullHp = currentHp >= maxHp || currentHp <= 0;
                maxHp = targetMax;
                currentHp = wasFullHp ? maxHp : Mathf.Clamp(currentHp, 1, maxHp);
                OnHpChanged?.Invoke(currentHp, maxHp);
                attackDamage = def.GetDamageForAge(currentAge);
                attackRange = def.range;
                attackCooldown = def.attack_interval;
                armor = def.GetArmorForAge(currentAge);
                moveSpeed = def.speed;
                if (agent != null) agent.speed = CurrentMoveSpeed;
            }
            else
            {
                if (role == UnitRole.Worker) armorClass = ArmorClass.Worker;
                else if (role == UnitRole.Ranged || role == UnitRole.Mage) armorClass = ArmorClass.Ranged;
                else if (role == UnitRole.Cavalry) armorClass = ArmorClass.Cavalry;
                else armorClass = ArmorClass.Infantry;
            }
        }

        public void Initialize(
            string id,
            string name,
            UnitRole unitRole,
            int hp,
            int damage,
            float speed,
            PlayerSlot unitOwner = PlayerSlot.P1,
            float range = -1f,
            float cooldown = -1f,
            int unitArmor = -1,
            ArmorClass? aClass = null)
        {
            unitId = id;
            unitName = name;
            role = unitRole;
            ArmorClass resolvedClass = aClass ?? (unitRole == UnitRole.Worker ? ArmorClass.Worker
                : (unitRole == UnitRole.Ranged || unitRole == UnitRole.Mage) ? ArmorClass.Ranged
                : unitRole == UnitRole.Cavalry ? ArmorClass.Cavalry : ArmorClass.Infantry);
            armorClass = resolvedClass;
            maxHp = hp;
            currentHp = hp;
            if (unitRole != UnitRole.Animal && unitRole != UnitRole.Beast && TechManager.Instance != null)
            {
                int hpBonus = TechManager.Instance.GetEffects(unitOwner).GetUnitHpBonus(id, unitRole, resolvedClass, hp);
                maxHp += hpBonus;
                currentHp += hpBonus;
            }
            _corpsePinned = false;
            attackDamage = damage;
            moveSpeed = speed;
            owner = unitOwner;
            EnsureAgeAndTechSubscription();
            if (!_active.Contains(this)) _active.Add(this);
            if (TryGetComponent(out TeamColor teamColor)) teamColor.Refresh();

            if (range > 0f) attackRange = range;
            if (cooldown > 0f) attackCooldown = cooldown;
            if (unitArmor >= 0) armor = unitArmor;
            if (aClass.HasValue) armorClass = aClass.Value;

            if (agent != null)
            {
                agent.speed = moveSpeed;
            }

            if (role == UnitRole.Worker)
            {
                if (GetComponent<WorkerBuilder>() == null) gameObject.AddComponent<WorkerBuilder>();
                if (GetComponent<Gatherer>() == null) gameObject.AddComponent<Gatherer>();
            }

            if (role != UnitRole.Animal)
            {
                if (GetComponent<UnitCombat>() == null) gameObject.AddComponent<UnitCombat>();
                if (GetComponent<UnitFootstepAudio>() == null) gameObject.AddComponent<UnitFootstepAudio>();
            }

            if (GetComponent<UnitHealthBar>() == null)
            {
                gameObject.AddComponent<UnitHealthBar>();
            }
        }

        public void TakeDamage(int damage)
        {
            TakeDamage(damage, null);
        }

        /// <summary>
        /// Owner slot of whoever dealt the latest damage (None = unknown or no player). Set before the damage events fire,
        /// so listeners can use it when the attacker Unit is not available (clients get it from UnitNetSync).
        /// </summary>
        public PlayerSlot LastAttackerSlot { get; private set; } = PlayerSlot.None;

        /// <summary>Attacker slot of a damage event: the attacker's owner when known, else the victim's replicated LastAttackerSlot.</summary>
        public static PlayerSlot AttackerSlotOf(Unit victim, Unit attacker) =>
            attacker != null ? attacker.Owner : victim != null ? victim.LastAttackerSlot : PlayerSlot.None;

        public void TakeDamage(int damage, Unit attacker)
        {
            TakeDamage(damage, attacker, attacker != null ? attacker.Owner : PlayerSlot.None);
        }

        /// <summary>Client replication path: damage whose attacker is only known by owner slot (UnitNetSync).</summary>
        public void TakeDamage(int damage, PlayerSlot attackerSlot)
        {
            TakeDamage(damage, null, attackerSlot);
        }

        private void TakeDamage(int damage, Unit attacker, PlayerSlot attackerSlot)
        {
            if (IsDead || IsGarrisoned) return;

            LastAttackerSlot = attackerSlot;
            currentHp = Mathf.Max(0, currentHp - damage);
            OnHpChanged?.Invoke(currentHp, maxHp);
            OnDamaged?.Invoke(damage, attacker);
            OnAnyUnitDamaged?.Invoke(this, damage, attacker);

            if (unitAnimator != null)
            {
                if (currentHp > 0)
                {
                    unitAnimator.PlayHit();
                }
                else
                {
                    Die(attacker);
                }
            }
            else if (currentHp <= 0)
            {
                Die(attacker);
            }
        }

        /// <summary>
        /// True on the host / offline. An online client never changes unit HP for age-ups or HP techs: the host's max and
        /// current HP arrive through UnitNetSync (a local raise made the next sync look like damage: hit anim + alert).
        /// </summary>
        public static bool OwnsHpLocally => GameAuthority.IsAuthority;

        /// <summary>
        /// Client rule (UnitNetSync): a replicated HP change is applied silently (no hit / heal reaction) on the first sync
        /// or when the host's max HP changed in the same snapshot (age-up / HP tech), unless it is a death.
        /// </summary>
        public static bool IsSilentReplicatedHpChange(bool firstSync, bool maxHpChanged, int replicatedHp) =>
            replicatedHp > 0 && (firstSync || maxHpChanged);

        /// <summary>Client replication path: set the host's max and current HP without damage/heal events or animations.</summary>
        public void ApplyReplicatedHp(int newMaxHp, int newHp)
        {
            if (IsDead) return;
            if (newMaxHp > 0) maxHp = newMaxHp;
            currentHp = Mathf.Clamp(newHp, 0, maxHp);
            OnHpChanged?.Invoke(currentHp, maxHp);
        }

        public void Heal(int amount)
        {
            if (IsDead) return;
            currentHp = Mathf.Min(maxHp, currentHp + amount);
            OnHpChanged?.Invoke(currentHp, maxHp);
        }

        public void ApplyMaxHpBonus(int bonus)
        {
            if (IsDead || bonus <= 0 || !OwnsHpLocally) return;   // client: host replicates the new max/current HP
            maxHp += bonus;
            currentHp = Mathf.Min(maxHp, currentHp + bonus);
            OnHpChanged?.Invoke(currentHp, maxHp);
        }

        // online the host despawns the networked object instead of destroying it locally
        private void RemoveBody() => EntitySpawner.Destroy(gameObject);

        private void Die(Unit killer = null)
        {
            var builder = GetComponent<WorkerBuilder>();
            if (builder != null)
            {
                builder.CancelTask();
            }

            var gatherer = GetComponent<Gatherer>();
            if (gatherer != null)
            {
                gatherer.CancelGathering();
            }

            // 7.9: movement and rotation end on the death frame. The agent leaves the crowd (living units no longer
            // steer around corpses), combat stops facing/chasing, and the root is pinned for the corpse's lifetime
            // (also on clients, where the NetworkTransform would otherwise keep interpolating toward the host's state).
            if (movement != null) movement.Stop();
            var deadAgent = agent != null ? agent : GetComponent<NavMeshAgent>();
            if (deadAgent != null && deadAgent.enabled)
            {
                if (deadAgent.isActiveAndEnabled && deadAgent.isOnNavMesh)
                {
                    deadAgent.isStopped = true;
                    deadAgent.velocity = Vector3.zero;
                }
                deadAgent.enabled = false;
            }
            var combat = GetComponent<UnitCombat>();
            if (combat != null) combat.CancelAttack();
            PinCorpse();
            if (unitCollider != null) unitCollider.enabled = false;
            if (unitAnimator != null) unitAnimator.PlayDeath();

            OnUnitDestroyed?.Invoke(this);
            if (killer != null)
            {
                OnKilledBy?.Invoke(killer);
            }

            var player = PlayerState.Get(owner);
            if (player != null)
            {
                int popCost = GameDatabase.TryGetUnit(unitId, out var uDef) ? uDef.pop : 1;
                player.AddPopulation(-popCost);
            }

            // Deselect immediately
            if (selectable != null && selectable.IsSelected)
            {
                selectable.Deselect();
            }

            // Destroy body after delay unless converted into a carcass by AnimalAI
            var animalAi = GetComponent<AnimalAI>();
            if (animalAi == null || !animalAi.IsHuntable)
            {
                if (Application.isPlaying)
                {
                    Invoke(nameof(RemoveBody), CorpseLingerSeconds);
                }
            }
        }

        /// <summary>How long a fallen unit stays on the ground before it despawns (7.9: was 3.5 s).</summary>
        public const float CorpseLingerSeconds = 7f;

        private bool _corpsePinned;
        private Vector3 _corpsePos;
        private Quaternion _corpseRot;

        /// <summary>True while the corpse pose is held (dead unit).</summary>
        public bool IsCorpsePinned => _corpsePinned && IsDead;

        private void PinCorpse()
        {
            _corpsePinned = true;
            _corpsePos = transform.position;
            _corpseRot = transform.rotation;
        }

        /// <summary>Pinned corpse position: horizontal spot of death, current height (a carcass may still sink).</summary>
        public static Vector3 PinnedCorpsePosition(Vector3 pinned, Vector3 current)
            => new Vector3(pinned.x, current.y, pinned.z);

        /// <summary>Holds a dead unit where and how it fell. Runs every LateUpdate; public for tests.</summary>
        public void HoldCorpsePose()
        {
            if (!_corpsePinned) return;
            if (!IsDead) { _corpsePinned = false; return; }   // revived / reused object
            transform.SetPositionAndRotation(PinnedCorpsePosition(_corpsePos, transform.position), _corpseRot);
        }

        private void LateUpdate()
        {
            if (_corpsePinned) HoldCorpsePose();
        }
    }
}

