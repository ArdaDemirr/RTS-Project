using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Upgrades a building's look when its owner advances an Age (Age I -> Age II -> Age III).
    /// Only buildings whose prefab carries this component with an age prefab assigned change their look;
    /// Building.Awake adds an empty one to every other building, which then keeps its Age I model.
    /// The age model is cloned from the assigned prefab's "Visual" child (or its root) with the transform
    /// authored in that prefab, and is parented under this building's own "Visual" so the construction site
    /// (which hides/shows "Visual") and fog of war keep working. Works in builds (no AssetDatabase).
    /// Pure Gameplay layer - does NOT depend on Fusion.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class BuildingAgeVisuals : MonoBehaviour
    {
        public const string AgeVisualPrefix = "Visual_Age_";

        [Header("Explicit Age Visual GameObjects (Optional)")]
        [SerializeField] private GameObject age1Visual;
        [SerializeField] private GameObject age2Visual;
        [SerializeField] private GameObject age3Visual;
        [SerializeField] private GameObject age4Visual;

        [Header("Age model prefabs (their \"Visual\" child is cloned)")]
        [SerializeField] private GameObject age2Prefab;
        [SerializeField] private GameObject age3Prefab;
        [SerializeField] private GameObject age4Prefab;

        private Building _building;
        private int _currentAppliedAge = 1;
        private GameObject _dynamicVisualInstance;
        private Renderer[] _baseRenderers;
        private bool _subscribed;

        public GameObject Age2Prefab => age2Prefab;
        public int CurrentAppliedAge => _currentAppliedAge;
        public GameObject DynamicVisualInstance => _dynamicVisualInstance;

        public void SetAgePrefabs(GameObject age2, GameObject age3 = null)
        {
            age2Prefab = age2;
            age3Prefab = age3;
        }

        private void Awake()
        {
            // Do not run on nested visual children
            if (transform.parent != null && transform.parent.GetComponentInParent<Building>() != null)
            {
                enabled = false;
                return;
            }

            _building = GetComponent<Building>();
            Subscribe();
        }

        private void Start()
        {
            Subscribe();
            RefreshVisualForCurrentAge();
        }

        private void OnEnable()
        {
            if (transform.parent != null && transform.parent.GetComponentInParent<Building>() != null) return;
            if (_building == null) _building = GetComponent<Building>();
            Subscribe();
        }

        private void OnDestroy()
        {
            if (_subscribed)
            {
                TechManager.OnAgeAdvanced -= HandleAgeAdvanced;
                PlayerState.OnAgeChanged -= HandleAgeAdvanced;
                TechManager.OnTechResearched -= HandleTechResearched;
                PlayerState.OnTechResearched -= HandleTechResearched;
            }
            _subscribed = false;
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            TechManager.OnAgeAdvanced += HandleAgeAdvanced;
            PlayerState.OnAgeChanged += HandleAgeAdvanced;
            TechManager.OnTechResearched += HandleTechResearched;
            PlayerState.OnTechResearched += HandleTechResearched;
            _subscribed = true;
        }

        public bool IsWallOrGate
        {
            get
            {
                if (_building == null) _building = GetComponent<Building>();
                if (_building == null) return false;
                string id = _building.CanonicalBuildingId;
                return WallLineLayout.IsWallId(id) || WallGate.IsGateId(id)
                    || WallLineLayout.IsWallId(_building.BuildingId) || WallGate.IsGateId(_building.BuildingId);
            }
        }

        private bool HasFortifiedWallUpgrade()
        {
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null) return false;
            var player = PlayerState.Get(_building.Owner);
            if (player != null && player.HasTech("fortified_wall")) return true;
            return TechManager.Instance != null && TechManager.Instance.GetEffects(_building.Owner).HasTech("fortified_wall");
        }

        public void RefreshVisualForCurrentAge()
        {
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null) return;
            Subscribe();

            if (IsWallOrGate)
            {
                int wallTarget = HasFortifiedWallUpgrade() ? 2 : 1;
                if (wallTarget != _currentAppliedAge && wallTarget >= 2)
                {
                    ApplyAgeVisual(wallTarget, playEffects: false);
                }
                else if (wallTarget == 1)
                {
                    _currentAppliedAge = 1;
                }
                return;
            }

            var player = PlayerState.Get(_building.Owner) ?? PlayerState.Local;
            int playerAge = player != null ? player.Age : 1;

            if (playerAge != _currentAppliedAge && playerAge >= 2)
            {
                ApplyAgeVisual(playerAge, playEffects: false);
            }
            else
            {
                _currentAppliedAge = playerAge;
            }
        }

        private void HandleAgeAdvanced(PlayerSlot slot, int newAge)
        {
            if (this == null) return;
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null || _building.Owner != slot) return;

            // Walls and Gates keep their wooden Palisade visual until "fortified_wall" (Tahkimli Sur) is researched
            if (IsWallOrGate) return;

            if (newAge > _currentAppliedAge)
            {
                ApplyAgeVisual(newAge, playEffects: true);
            }
        }

        private void HandleTechResearched(PlayerSlot slot, string techId)
        {
            if (this == null) return;
            if (!string.Equals(techId, "fortified_wall", System.StringComparison.OrdinalIgnoreCase)) return;
            if (_building == null) _building = GetComponent<Building>();
            if (_building != null && _building.Owner == slot && IsWallOrGate && _currentAppliedAge < 2)
            {
                ApplyAgeVisual(2, playEffects: true);
            }
        }

        public void ApplyAgeVisual(int age, bool playEffects = true)
        {
            _currentAppliedAge = age;
            bool changed = false;

            // 1. Explicit GameObjects assigned in the inspector
            if (age1Visual != null || age2Visual != null || age3Visual != null || age4Visual != null)
            {
                if (age1Visual != null) age1Visual.SetActive(age == 1);
                if (age2Visual != null) age2Visual.SetActive(age == 2);
                if (age3Visual != null) age3Visual.SetActive(age == 3 || (age >= 4 && age4Visual == null));
                if (age4Visual != null) age4Visual.SetActive(age >= 4);
                changed = true;
            }
            // 2. Otherwise clone the age prefab's visual (gracefully falls back if higher-age mesh is absent)
            else if (age >= 2)
            {
                GameObject source = null;
                if (age >= 4 && age4Prefab != null) source = age4Prefab;
                else if (age >= 3 && age3Prefab != null) source = age3Prefab;
                else source = age2Prefab;
                if (source != null) changed = SwapToAgeModel(source);
            }

            if (changed && playEffects && Application.isPlaying && _building != null && _building.IsConstructed)
            {
                // Play celebratory transformation puff & dust
                RTSVfxUtility.SpawnPlacementDust(transform.position, 2.5f);
                RTSVfxUtility.SpawnCombatImpactFX(transform.position + Vector3.up * 2f, new Color(1f, 0.85f, 0.2f), 1.5f);
            }
        }

        private bool SwapToAgeModel(GameObject source)
        {
            Transform visualRoot = transform.Find("Visual");
            if (visualRoot == null) return false;

            Transform sourceVisual = source.transform.Find("Visual");
            GameObject sourceToInstantiate = sourceVisual != null ? sourceVisual.gameObject : source;

            if (_baseRenderers == null)
            {
                _baseRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
            }

            bool hiddenByFog = false;
            for (int i = 0; i < _baseRenderers.Length; i++)
            {
                if (_baseRenderers[i] == null) continue;
                hiddenByFog |= _baseRenderers[i].forceRenderingOff;
            }

            if (_dynamicVisualInstance != null)
            {
                DestroySafe(_dynamicVisualInstance);
                _dynamicVisualInstance = null;
            }

            // Keep the transform authored in the source prefab (rotation fixes Z-up imports, scale fits the footprint),
            // then move it under our Visual so ConstructionSite's hide/show of "Visual" also covers it.
            var inst = Instantiate(sourceToInstantiate);
            inst.name = AgeVisualPrefix + _currentAppliedAge;
            inst.transform.SetParent(transform, false);
            inst.transform.localPosition = sourceToInstantiate.transform.localPosition;
            inst.transform.localRotation = sourceToInstantiate.transform.localRotation;
            inst.transform.localScale = sourceToInstantiate.transform.localScale;
            // A wall/gate site keeps "Visual" sunk below ground while it rises: attach against its finished (rest) pose,
            // or the new model keeps today's world height and floats by the sink depth once the wall is done.
            var site = GetComponent<ConstructionSite>();
            AttachUnderVisual(inst.transform, visualRoot, site != null ? site.RestVisualLocalPosition : visualRoot.localPosition);
            inst.layer = visualRoot.gameObject.layer;
            inst.SetActive(true);

            StripNonVisualComponents(inst);

            for (int i = 0; i < _baseRenderers.Length; i++)
            {
                if (_baseRenderers[i] != null) _baseRenderers[i].enabled = false;
            }
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                r.forceRenderingOff = hiddenByFog;
            }

            _dynamicVisualInstance = inst;
            return true;
        }

        /// <summary>Parents model under visualRoot as if visualRoot stood at restLocalPos (its current offset is kept).</summary>
        public static void AttachUnderVisual(Transform model, Transform visualRoot, Vector3 restLocalPos)
        {
            Vector3 current = visualRoot.localPosition;
            visualRoot.localPosition = restLocalPos;
            model.SetParent(visualRoot, true);
            visualRoot.localPosition = current;
        }

        private static void StripNonVisualComponents(GameObject root)
        {
            var components = root.GetComponentsInChildren<Component>(true);
            // Destroy MonoBehaviours first (they may [RequireComponent] other parts), then the rest.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < components.Length; i++)
                {
                    var comp = components[i];
                    if (comp == null) continue;
                    if (comp is Transform || comp is MeshFilter || comp is Renderer || comp is Animation || comp is Animator) continue;
                    if (pass == 0 && !(comp is MonoBehaviour)) continue;
                    DestroySafe(comp);
                }
            }
        }

        private static void DestroySafe(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
