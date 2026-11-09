using System;
using Emberfront.Core;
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

        public static string NormalizeBuildingId(string rawId)
        {
            if (string.IsNullOrEmpty(rawId)) return string.Empty;
            string lower = rawId.ToLowerInvariant();
            if (lower.Contains("town_center") || lower.Contains("towncenter") || lower == "uf_tc_age2" || lower.Contains("_tc") || lower.Contains("home tower") || lower.Contains("home_tower") || lower.Contains("bell_tower")) return "town_center";
            if (lower.Contains("barrack")) return "barracks";
            if (lower.Contains("archery")) return "archery_range";
            if (lower.Contains("stable")) return "stable";
            if (lower.Contains("house") || lower.Contains("home")) return "house";
            if (lower.Contains("farm")) return "farm";
            if (lower.Contains("lumber")) return "lumber_camp";
            if (lower.Contains("mining") || lower.Contains("mine")) return "mining_camp";
            if (lower.Contains("watch_tower") || lower.Contains("watchtower") || lower.Contains("tower")) return "watch_tower";
            if (lower.Contains("market")) return "market";
            if (lower.Contains("blacksmith")) return "blacksmith";
            if (lower.Contains("windmill") || lower.Contains("mill") || lower.Contains("degirmen")) return "windmill";
            if (lower.Contains("church")) return "church";
            if (lower.Contains("castle")) return "castle";
            if (lower.Contains("wonder")) return "wonder";
            if (lower.Contains("walldoor") || lower.Contains("wall_door") || lower.Contains("door") || lower.Contains("gate")) return "wall_door";
            if (lower.Contains("wall")) return "wall";
            return lower;
        }

        public string CanonicalBuildingId => NormalizeBuildingId(buildingId);

        public event Action<Building> OnBuildingDestroyed;

        // Enabled buildings only (fog + win check iterate this instead of scanning the scene).
        private static readonly System.Collections.Generic.List<Building> _active = new System.Collections.Generic.List<Building>();
        public static System.Collections.Generic.IReadOnlyList<Building> Active => _active;
        private void OnEnable() { _active.Add(this); }
        private void OnDisable() { _active.Remove(this); }
        public event Action<int, int> OnHpChanged;
        public event Action<float> OnConstructionProgressChanged;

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
        }

        private void Start()
        {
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

            string bId = CanonicalBuildingId;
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

            if (GetComponent<UnitHealthBar>() == null)
            {
                gameObject.AddComponent<UnitHealthBar>();
            }

            // Awake adds this too, but Awake does not run for objects created in EditMode tests
            if (GetComponent<BuildingAgeVisuals>() == null)
            {
                gameObject.AddComponent<BuildingAgeVisuals>();
            }
        }

        public void TakeDamage(int damage)
        {
            if (currentHp <= 0) return;

            currentHp = Mathf.Max(0, currentHp - damage);
            OnHpChanged?.Invoke(currentHp, maxHp);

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
            currentHp = 0;
            OnHpChanged?.Invoke(0, maxHp);
            Die();
        }

        public ConstructionSite Site => GetComponent<ConstructionSite>();

        public void SetCurrentHp(int hp)
        {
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
            constructionProgress = Mathf.Clamp01(progress);
            isConstructed = constructionProgress >= 1f;
            OnConstructionProgressChanged?.Invoke(constructionProgress);

            if (obstacle != null)
            {
                obstacle.enabled = true;
            }
        }

        private void Die()
        {
            OnBuildingDestroyed?.Invoke(this);

            if (obstacle != null)
            {
                obstacle.enabled = false;
            }

            if (boxCollider != null)
            {
                boxCollider.enabled = false;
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
