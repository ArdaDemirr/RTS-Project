using System;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Represents a building entity in the RTS world (Town Center, Barracks, House, Farm, etc.).
    /// Handles building HP, construction status, NavMesh obstacle carving, and selection.
    /// Does NOT depend on Fusion (strictly Core/Gameplay separation).
    /// </summary>
    [SelectionBase]
    [DisallowMultipleComponent]
    public class Building : MonoBehaviour
    {
        [Header("Building Definition")]
        [Tooltip("Matches id in GameData/buildings.json (e.g., 'barracks', 'town_center')")]
        [SerializeField] private string buildingId = "barracks";
        [SerializeField] private string buildingName = "Barracks";
        [SerializeField] private Vector2Int sizeInTiles = new Vector2Int(5, 5);
        [SerializeField] private PlayerSlot owner = PlayerSlot.P1;
        [SerializeField] private int armor = 2;

        [Header("Health & Construction")]
        [SerializeField] private int maxHp = 700;
        [SerializeField] private int currentHp = 700;
        [SerializeField] private bool isConstructed = true;
        [SerializeField] private float constructionProgress = 1f;

        [Header("Components")]
        [SerializeField] private NavMeshObstacle obstacle;
        [SerializeField] private Selectable selectable;
        [SerializeField] private BoxCollider boxCollider;

        [Header("Vision & Fog")]
        [Tooltip("Custom base vision override. If <= 0, reads vision from GameDatabase/buildings.json.")]
        [SerializeField] private float customVision = -1f;

        public string BuildingId => buildingId;
        public string BuildingName => buildingName;
        public Vector2Int SizeInTiles => sizeInTiles;
        public PlayerSlot Owner => owner;
        public void SetOwner(PlayerSlot newOwner) => owner = newOwner;
        public int Armor => armor;
        public int MaxHp => maxHp;
        public int CurrentHp => currentHp;
        public bool IsConstructed => isConstructed;
        public bool IsDead => currentHp <= 0;
        public float ConstructionProgress => constructionProgress;
        public Selectable Selectable => selectable;
        public NavMeshObstacle Obstacle => obstacle;

        public static string NormalizeBuildingId(string rawId) => BuildingDef.NormalizeId(rawId);

        public string CanonicalBuildingId => NormalizeBuildingId(buildingId);

        public float BaseVision
        {
            get
            {
                if (customVision > 0f) return customVision;
                if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
                if (GameDatabase.TryGetBuilding(CanonicalBuildingId, out var def) && def.vision > 0f)
                {
                    return def.vision;
                }
                return 8f;
            }
        }

        /// <summary>
        /// Dynamic Line of Sight (LOS) in meters (Age of Empires standard).
        /// - Destroyed/dead buildings lose all vision immediately (0f).
        /// - Unbuilt foundations start with minimal vision covering their footprint.
        /// - As workers construct the building (0% to 100%), vision dynamically expands outward.
        /// - Upon completion, grants full building vision plus any player technology bonuses.
        /// </summary>
        public float CurrentVision
        {
            get
            {
                if (IsDead) return 0f;

                float maxVision = BaseVision;

                // Apply player technology bonuses (e.g. Town Center Age II +2, Town Watch/Patrol)
                var pState = PlayerState.Get(owner);
                if (pState != null && pState.TechEffects != null)
                {
                    maxVision += pState.TechEffects.GetBuildingVisionBonus(CanonicalBuildingId);
                }

                // Under construction: starts at minimal foundation vision (covers footprint)
                // and dynamically expands to full sight as construction progress advances!
                if (!isConstructed)
                {
                    float foundationRadius = Mathf.Max(2f, Mathf.Max(sizeInTiles.x, sizeInTiles.y) * 0.5f + 1f);
                    return Mathf.Lerp(foundationRadius, maxVision, Mathf.Clamp01(constructionProgress));
                }

                return maxVision;
            }
        }

        /// <summary>
        /// Half-extent of the building's physical footprint in tiles/meters.
        /// </summary>
        public float FootprintRadius => Mathf.Max(sizeInTiles.x, sizeInTiles.y) * 0.5f;

        /// <summary>
        /// Effective sight radius from building center, in meters.
        /// Matches the AoE balance hierarchy defined in GameDatabase/buildings.json.
        /// </summary>
        public float EffectiveVisionRadius => CurrentVision;

        public event Action<Building> OnBuildingDestroyed;

        // Enabled buildings only (fog + win check iterate this instead of scanning the scene).
        private static readonly System.Collections.Generic.List<Building> _active = new System.Collections.Generic.List<Building>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _active.Clear();
        }

        public static System.Collections.Generic.IReadOnlyList<Building> Active
        {
            get
            {
                _active.RemoveAll(b => b == null);
                if (_active.Count == 0 && Application.isPlaying)
                {
                    var found = UnityEngine.Object.FindObjectsByType<Building>(FindObjectsInactive.Exclude);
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

        private bool _ageSubscribed;

        private void EnsureAgeSubscription()
        {
            if (_ageSubscribed) return;
            PlayerState.OnAgeChanged += HandleOwnerAgeChanged;
            TechManager.OnAgeAdvanced += HandleOwnerAgeChanged;
            _ageSubscribed = true;
        }

        private void ReleaseAgeSubscription()
        {
            if (!_ageSubscribed) return;
            PlayerState.OnAgeChanged -= HandleOwnerAgeChanged;
            TechManager.OnAgeAdvanced -= HandleOwnerAgeChanged;
            _ageSubscribed = false;
        }

        private void OnEnable()
        {
            if (!_active.Contains(this)) _active.Add(this);
            EnsureAgeSubscription();
        }

        private void OnDisable()
        {
            _active.Remove(this);
            ReleaseAgeSubscription();
        }

        private void OnDestroy()
        {
            _active.Remove(this);
            ReleaseAgeSubscription();
        }

        private void HandleOwnerAgeChanged(PlayerSlot changedSlot, int newAge)
        {
            if (this == null || IsDead || changedSlot != owner) return;
            ApplyAgeAndTechStats(newAge);
        }
        public event Action<int, int> OnHpChanged;
        public event Action<float> OnConstructionProgressChanged;
        public static event Action<Building, int> OnAnyBuildingDamaged;

        private void Awake()
        {
            // If this building is a child of another building (e.g. nested in a visual model), do NOT initialize!
            if (transform.parent != null && transform.parent.GetComponentInParent<Building>() != null)
            {
                enabled = false;
                return;
            }

            if (boxCollider == null) boxCollider = GetComponent<BoxCollider>();
            if (obstacle == null) obstacle = GetComponent<NavMeshObstacle>();
            if (selectable == null) selectable = GetComponent<Selectable>();

            ConfigureObstacle();

            if (GetComponent<UnitHealthBar>() == null)
            {
                gameObject.AddComponent<UnitHealthBar>();
            }

            string bId = CanonicalBuildingId;
            if (bId == "town_center" || bId == "lumber_camp" || bId == "mining_camp" || bId == "windmill")
            {
                if (GetComponent<DropoffPoint>() == null)
                {
                    gameObject.AddComponent<DropoffPoint>();
                }
            }

            if (bId == "town_center" || bId == "barracks" || bId == "archery_range" || bId == "stable")
            {
                var queue = GetComponent<ProductionQueue>() ?? gameObject.AddComponent<ProductionQueue>();
                queue.SetOwner(owner);
                queue.ConfigureTrainableUnits();

                if (GetComponent<RallyPoint>() == null)
                {
                    gameObject.AddComponent<RallyPoint>();
                }
            }

            if (GetComponent<BuildingDamageFX>() == null)
            {
                gameObject.AddComponent<BuildingDamageFX>();
            }

            if (GetComponent<BuildingAgeVisuals>() == null)
            {
                gameObject.AddComponent<BuildingAgeVisuals>();
            }

            // buildings.json is the single source of truth for HP (prefabs carry stale values, e.g. tower 500 vs 1020).
            // Play mode only: EditMode tests build buildings with their own HP numbers.
            if (Application.isPlaying) ApplyDefinitionStats();

            EnsureDefense();
            EnsureGarrison();
            EnsureProductionQueue();
        }

        /// <summary>
        /// Sets max HP and armor from buildings.json scaled to the owner's current Age and researched building
        /// technologies (Masonry, Architecture, Fortified Wall, Guard Tower, Star Fort, etc.).
        /// Constructed buildings receive any positive HP delta directly so aging up does not leave them damaged.
        /// </summary>
        public bool ApplyDefinitionStats() => ApplyAgeAndTechStats(null, preserveDamageRatio: true);

        public bool ApplyAgeAndTechStats(int? explicitAge = null, bool preserveDamageRatio = false)
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            if (!GameDatabase.TryGetBuilding(CanonicalBuildingId, out var def) || def.hp <= 0)
            {
                Debug.LogWarning($"[DATA] Building '{buildingId}' has no hp in buildings.json; keeping prefab HP {maxHp}.");
                return false;
            }

            var pState = PlayerState.Get(owner);
            int effectiveAge = explicitAge ?? (pState != null ? pState.Age : 1);
            int ageBaseHp = def.GetHpForAge(effectiveAge);
            int ageBaseArmor = def.GetArmorForAge(effectiveAge);

            int techHpBonus = 0;
            int techArmorBonus = 0;
            if (pState != null && pState.TechEffects != null)
            {
                techHpBonus = pState.TechEffects.GetBuildingHpBonus(CanonicalBuildingId, ageBaseHp);
                techArmorBonus = pState.TechEffects.GetBuildingArmorBonus(CanonicalBuildingId);
            }

            int targetMaxHp = Mathf.Max(1, ageBaseHp + techHpBonus);
            int targetArmor = Mathf.Max(0, ageBaseArmor + techArmorBonus);

            bool changed = (maxHp != targetMaxHp) || (armor != targetArmor);
            if (!changed) return false;

            armor = targetArmor;

            // online client: max and current HP come from the host (BuildingNetSync); a local raise made the next sync look like damage
            if (maxHp != targetMaxHp && Unit.OwnsHpLocally)
            {
                int oldMaxHp = maxHp;
                float ratio = oldMaxHp > 0 ? Mathf.Clamp01((float)currentHp / oldMaxHp) : 1f;
                bool wasFull = currentHp >= oldMaxHp;
                int delta = targetMaxHp - oldMaxHp;
                maxHp = targetMaxHp;

                if (!isConstructed || preserveDamageRatio)
                {
                    currentHp = wasFull ? maxHp : Mathf.Clamp(Mathf.RoundToInt(ratio * maxHp), 0, maxHp);
                }
                else if (wasFull)
                {
                    currentHp = maxHp;
                }
                else if (delta > 0)
                {
                    currentHp = Mathf.Clamp(currentHp + delta, 1, maxHp);
                }
                else
                {
                    currentHp = Mathf.Clamp(Mathf.RoundToInt(ratio * maxHp), 1, maxHp);
                }

                OnHpChanged?.Invoke(currentHp, maxHp);
            }

            return true;
        }

        /// <summary>Adds BuildingDefense when buildings.json gives this building an "attack" block (runtime, no prefab edit).</summary>
        public void EnsureDefense()
        {
            if (GetComponent<BuildingDefense>() != null) return;
            if (GameDatabase.TryGetBuilding(CanonicalBuildingId, out var def) && def.HasAttack)
            {
                gameObject.AddComponent<BuildingDefense>();
            }
        }

        /// <summary>Adds BuildingGarrison for Town Center, Watch Tower, Castle.</summary>
        public void EnsureGarrison()
        {
            if (GetComponent<BuildingGarrison>() != null) return;
            int cap = BuildingGarrison.GetCapacityFor(CanonicalBuildingId);
            if (cap > 0)
            {
                var g = gameObject.AddComponent<BuildingGarrison>();
                g.SetCapacity(cap);
            }
        }

        /// <summary>Adds and configures ProductionQueue if the building trains units or researches technologies.</summary>
        public void EnsureProductionQueue()
        {
            string bId = CanonicalBuildingId;
            bool needsQueue = bId == "town_center" || bId == "barracks" || bId == "archery_range" || bId == "stable" || bId == "market" || bId == "blacksmith";
            if (!needsQueue && GameDatabase.TryGetBuilding(bId, out var def))
            {
                needsQueue = (def.trains != null && def.trains.Length > 0) || (def.researches != null && def.researches.Length > 0);
            }

            if (needsQueue)
            {
                var queue = GetComponent<ProductionQueue>() ?? gameObject.AddComponent<ProductionQueue>();
                queue.SetOwner(owner);
                queue.ConfigureTrainableUnits();

                if (GetComponent<RallyPoint>() == null)
                {
                    gameObject.AddComponent<RallyPoint>();
                }
            }
        }

        private void Start()
        {
            EnsureProductionQueue();

            // Set layer to Building if not already set
            int buildingLayer = LayerMask.NameToLayer("Building");
            if (buildingLayer != -1 && gameObject.layer != buildingLayer)
            {
                gameObject.layer = buildingLayer;
            }

            if (isConstructed)
            {
                var player = PlayerState.Get(owner) ?? PlayerState.Local;
                if (player != null)
                {
                    player.RegisterBuildingCompleted(CanonicalBuildingId);
                }
            }
        }

        private void ConfigureObstacle()
        {
            if (obstacle != null)
            {
                obstacle.carving = true;
                obstacle.carveOnlyStationary = false;
                obstacle.shape = NavMeshObstacleShape.Box;

                if (boxCollider != null)
                {
                    obstacle.center = boxCollider.center;
                    obstacle.size = boxCollider.size;
                }
            }
        }

        public void Initialize(string id, string bName, int hp, Vector2Int size)
        {
            buildingId = id;
            buildingName = bName;
            maxHp = hp;
            currentHp = hp;
            sizeInTiles = size;
            if (Application.isPlaying) ApplyDefinitionStats();   // callers pass prefab/catalog HP; the JSON wins

            string bId = CanonicalBuildingId;
            EnsureProductionQueue();

            if (GetComponent<UnitHealthBar>() == null)
            {
                gameObject.AddComponent<UnitHealthBar>();
            }

            // Awake adds this too, but Awake does not run for objects created in EditMode tests
            if (GetComponent<BuildingAgeVisuals>() == null)
            {
                gameObject.AddComponent<BuildingAgeVisuals>();
            }

            if (bId == "town_center" || bId == "lumber_camp" || bId == "mining_camp" || bId == "windmill")
            {
                var dropoff = GetComponent<DropoffPoint>() ?? gameObject.AddComponent<DropoffPoint>();
                dropoff.ConfigureFromBuildingDef();
            }

            EnsureDefense();
            EnsureGarrison();
            EnsureAgeSubscription();

            if (!_active.Contains(this)) _active.Add(this);
        }

        /// <summary>
        /// Owner slot of whoever dealt the latest damage (None = demolish / no attack). Set before OnAnyBuildingDamaged
        /// fires and replicated by BuildingNetSync, so clients can tell a killing blow from a demolish and SFX can tell
        /// "my unit hit an enemy building".
        /// </summary>
        public PlayerSlot LastAttackerSlot { get; private set; } = PlayerSlot.None;

        /// <summary>
        /// Attacker of a building hit when the caller does not say: buildings are only attacked by enemy players' units
        /// (1v1, animals never attack buildings), so it is the owner's opponent. A neutral building has no known attacker.
        /// </summary>
        public static PlayerSlot InferAttackerSlot(PlayerSlot owner) =>
            owner == PlayerSlot.P1 ? PlayerSlot.P2 : owner == PlayerSlot.P2 ? PlayerSlot.P1 : PlayerSlot.None;

        public void TakeDamage(int damage)
        {
            TakeDamage(damage, InferAttackerSlot(owner));
        }

        public void TakeDamage(int damage, PlayerSlot attackerSlot)
        {
            if (currentHp <= 0) return;

            LastAttackerSlot = attackerSlot;
            currentHp = Mathf.Max(0, currentHp - damage);
            OnHpChanged?.Invoke(currentHp, maxHp);
            OnAnyBuildingDamaged?.Invoke(this, damage);

            if (currentHp <= 0)
            {
                Die();
            }
        }

        public void Repair(int amount)
        {
            if (currentHp >= maxHp) return;

            currentHp = Mathf.Min(maxHp, currentHp + amount);
            OnHpChanged?.Invoke(currentHp, maxHp);
        }

        /// <summary>
        /// Immediately reduces building HP to 0 and triggers destruction/collapse.
        /// </summary>
        public void Demolish()
        {
            if (currentHp <= 0) return;
            LastAttackerSlot = PlayerSlot.None;   // not an attack: clients collapse it without an under-attack alert
            currentHp = 0;
            OnHpChanged?.Invoke(0, maxHp);
            Die();
        }

        /// <summary>
        /// Cleanly removes this wall/building when being upgraded (e.g. wall replaced by gate)
        /// without triggering destruction rubble, collapse delays or death VFX.
        /// </summary>
        public void RemoveForUpgrade()
        {
            if (selectable != null && SelectionManager.Instance != null)
            {
                SelectionManager.Instance.DeselectUnit(selectable);
            }
            if (obstacle != null) obstacle.enabled = false;
            // the destroy lands at the end of the frame: take every collider out of picking and placement now
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            if (VisibilityService.Instance != null) VisibilityService.Instance.Refresh();
            if (Application.isPlaying) EntitySpawner.Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        public ConstructionSite Site => GetComponent<ConstructionSite>();

        /// <summary>Client: the host's max HP (age-up / HP techs), set silently before the replicated current HP.</summary>
        public void ApplyReplicatedMaxHp(int newMaxHp)
        {
            if (newMaxHp <= 0 || newMaxHp == maxHp) return;
            maxHp = newMaxHp;
            if (currentHp > maxHp) currentHp = maxHp;
            OnHpChanged?.Invoke(currentHp, maxHp);
        }

        /// <summary>
        /// Client side: apply the HP the host replicated. A drop that leaves the building standing is attack damage
        /// (raises OnAnyBuildingDamaged for under-attack alerts, like the host's TakeDamage). A drop to 0 is a killing
        /// blow when the host reports an attacker (<paramref name="attackerSlot"/> != None), else the owner's demolish,
        /// which the host applies without the event, so it is set silently (the building collapses either way).
        /// Increases (construction, repair) and the first sync never count as damage.
        /// </summary>
        public void ApplyReplicatedHp(int hp, bool firstSync, PlayerSlot attackerSlot = PlayerSlot.None)
        {
            if (hp == currentHp) return;
            if (IsReplicatedHit(currentHp, hp, firstSync, attackerSlot)) TakeDamage(currentHp - hp, attackerSlot);
            else SetCurrentHp(hp);
        }

        /// <summary>Pure rule of <see cref="ApplyReplicatedHp"/>: does this replicated HP change count as an attack hit?</summary>
        public static bool IsReplicatedHit(int currentHp, int newHp, bool firstSync, PlayerSlot attackerSlot) =>
            !firstSync && newHp < currentHp && (newHp > 0 || attackerSlot != PlayerSlot.None);

        public void SetCurrentHp(int hp)
        {
            if (hp <= 0) LastAttackerSlot = PlayerSlot.None;   // a non-attack drop to 0 (demolish, cancel): not a killing blow
            currentHp = Mathf.Clamp(hp, 0, maxHp);
            OnHpChanged?.Invoke(currentHp, maxHp);

            if (currentHp <= 0)
            {
                Die();
            }
        }

        public ConstructionSite StartConstruction(float customBuildTime = -1f)
        {
            isConstructed = false;
            constructionProgress = 0f;
            OnConstructionProgressChanged?.Invoke(0f);

            var site = GetComponent<ConstructionSite>();
            if (site == null)
            {
                site = gameObject.AddComponent<ConstructionSite>();
            }
            site.Initialize(this, customBuildTime);
            return site;
        }

        public void SetConstructionProgress(float progress)
        {
            bool wasConstructed = isConstructed;
            constructionProgress = Mathf.Clamp01(progress);
            isConstructed = constructionProgress >= 1f;
            OnConstructionProgressChanged?.Invoke(constructionProgress);

            if (obstacle != null)
            {
                obstacle.enabled = true;
            }

            // AoE standard: as building reaches completion (100%), full vision immediately opens up
            if (!wasConstructed && isConstructed && VisibilityService.Instance != null)
            {
                VisibilityService.Instance.Refresh();
            }
        }

        private void Die()
        {
            OnBuildingDestroyed?.Invoke(this);

            if (TryGetComponent<BuildingGarrison>(out var garrison))
            {
                garrison.Ungarrison(false);
            }

            if (obstacle != null)
            {
                obstacle.enabled = false;
            }

            if (boxCollider != null)
            {
                boxCollider.enabled = false;
            }

            // Immediately clear sight so fog of war rolls back
            if (VisibilityService.Instance != null)
            {
                VisibilityService.Instance.Refresh();
            }

            if (GetComponent<BuildingDamageFX>() == null)
            {
                if (Application.isPlaying)
                {
                    Invoke(nameof(RemoveBody), 0.1f);
                }
            }
        }

        // online the host despawns the networked building instead of destroying it locally
        private void RemoveBody() => EntitySpawner.Destroy(gameObject);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.1f, new Vector3(sizeInTiles.x, 0.2f, sizeInTiles.y));
        }
    }
}
