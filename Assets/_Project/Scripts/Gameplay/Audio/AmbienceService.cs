using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Age of Empires style continuous dynamic Ambience Service.
    /// Implements:
    /// 1. Persistent Outdoor Air Bed: Never drops to dead silence; maintains a baseline
    ///    with slow organic breeze undulation (breathing swell) and altitude zoom scaling.
    /// 2. Continuous Biome Crossfading: Smooth, soft-knee quadratic blending between
    ///    open meadow (subtle cicada warmth) and woodland (forest birds & foliage rustle).
    /// 3. Soft-Knee Tree Weighting: An isolated tree has negligible weight (~0.01);
    ///    full forest ambience only develops around genuine tree clusters (4-8 trees).
    /// 4. Zero Abrupt Cuts: All nature beds loop continuously without robotic on/off timer clipping.
    /// 5. 3D Positional Fire SFX references for burning buildings and ruins.
    /// </summary>
    [DisallowMultipleComponent]
    public class AmbienceService : MonoBehaviour
    {
        private static AmbienceService _instance;
        public static AmbienceService Instance => _instance;

        [Header("Master Settings")]
        [Range(0f, 1f)]
        [SerializeField] private float masterVolume = 0.85f;
        [SerializeField] private bool ambienceEnabled = true;

        [Header("Blending & Smoothing")]
        [Tooltip("Crossfade interpolation speed for seamless, organic volume transitions (AoE standard: ~0.8)")]
        [SerializeField] private float volumeFadeSpeed = 0.85f;

        [Header("Tree Sampling & Soft-Knee Threshold")]
        [Tooltip("Radius around camera ground focal point to scan for trees (ResourceNode.ResourceType == Wood)")]
        [SerializeField] private float treeScanRadius = 32.0f;
        [Tooltip("Tree count within scan radius that corresponds to 100% full dense forest")]
        [SerializeField] private int maxTreesForFullDensity = 8;
        [Tooltip("Seconds between tree density recalculations for optimal performance")]
        [SerializeField] private float treeScanInterval = 0.35f;

        [Header("Continuous Wind Bed Tuning")]
        [Tooltip("Minimum baseline calm wind volume (never drops to dead silence)")]
        [SerializeField] private float baseWindFloor = 0.18f;
        [Tooltip("Gentle atmospheric breeze swell amplitude")]
        [SerializeField] private float breezeSwellAmount = 0.10f;
        [Tooltip("Cycle duration in seconds of the natural atmospheric wind undulation")]
        [SerializeField] private float breezeCyclePeriod = 22.0f;

        // Audio sources
        private AudioSource _srcWindCalm;
        private AudioSource _srcWindForest;
        private AudioSource _srcForestBirds;
        private AudioSource _srcCicadas;
        private AudioSource _srcForestAmbient;
        private AudioSource _srcForestDay;
        private AudioSource _srcForestNight;
        private AudioSource _srcBattleLoop;
        private AudioSource _srcBattleCrowd;

        // Combat Ambience Tracking
        private float _lastLocalCombatTime = -999f;
        private Vector3 _lastLocalCombatPos = Vector3.zero;
        private float _combatIntensity = 0f;
        [SerializeField] private float combatDecayDuration = 3.0f;

        // State
        private float _currentZoom01 = 0.5f;
        private float _targetTreeDensity = 0.0f;
        private float _currentTreeDensity = 0.0f;
        private float _nextTreeScanTime = 0.0f;
        private Vector3 _currentFocalPoint = Vector3.zero;

        private float _breezePhase = 0.0f;
        private RTSCameraController _cameraController;
        private Camera _mainCamera;

        // Public inspection properties for testing and UI
        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool AmbienceEnabled { get => ambienceEnabled; set => ambienceEnabled = value; }
        public float CurrentZoom01 => _currentZoom01;
        public float CurrentTreeDensity => _currentTreeDensity;
        public float TargetTreeDensity => _targetTreeDensity;
        public Vector3 CurrentFocalPoint => _currentFocalPoint;

        public float WindCalmVolume => _srcWindCalm != null ? _srcWindCalm.volume : 0f;
        public float WindForestVolume => _srcWindForest != null ? _srcWindForest.volume : 0f;
        public float ForestBirdsVolume => _srcForestBirds != null ? _srcForestBirds.volume : 0f;
        public float CicadasVolume => _srcCicadas != null ? _srcCicadas.volume : 0f;
        public float ForestAmbientVolume => _srcForestAmbient != null ? _srcForestAmbient.volume : 0f;
        public float ForestDayVolume => _srcForestDay != null ? _srcForestDay.volume : 0f;
        public float ForestNightVolume => _srcForestNight != null ? _srcForestNight.volume : 0f;
        public float BattleLoopVolume => _srcBattleLoop != null ? _srcBattleLoop.volume : 0f;
        public float BattleCrowdVolume => _srcBattleCrowd != null ? _srcBattleCrowd.volume : 0f;
        public float CombatIntensity => _combatIntensity;

        public static AudioClip FireMediumClip => AmbienceCatalog.Instance != null ? AmbienceCatalog.Instance.fireMedium : null;
        public static AudioClip FireBigClip => AmbienceCatalog.Instance != null ? AmbienceCatalog.Instance.fireBig : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (_instance == null)
            {
                var existing = FindAnyObjectByType<AmbienceService>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var go = new GameObject("[AmbienceService]");
                    _instance = go.AddComponent<AmbienceService>();
                    DontDestroyOnLoad(go);
                }
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            InitializeAudioSources();
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitDamaged += HandleAnyUnitDamaged;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleAnyUnitDamaged;
        }

        private void HandleAnyUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (victim == null) return;
            // Only trigger battle ambience if combat is taking place within earshot of the camera viewport!
            if (SoundEffectCatalog.IsWithinEarshot(victim.transform.position))
            {
                _lastLocalCombatTime = Time.time;
                _lastLocalCombatPos = victim.transform.position;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        public void InitializeAudioSources()
        {
            var catalog = AmbienceCatalog.Instance;
            if (catalog == null) return;

            _srcWindCalm      = EnsureAudioSource(ref _srcWindCalm, "Src_WindCalm", catalog.windCalm);
            _srcWindForest    = EnsureAudioSource(ref _srcWindForest, "Src_WindForest", catalog.windForest);
            _srcForestBirds   = EnsureAudioSource(ref _srcForestBirds, "Src_ForestBirds", catalog.forestBirds);
            _srcCicadas       = EnsureAudioSource(ref _srcCicadas, "Src_Cicadas", catalog.cicadas);
            _srcForestAmbient = EnsureAudioSource(ref _srcForestAmbient, "Src_ForestAmbient", catalog.forestAmbient);
            _srcForestDay     = EnsureAudioSource(ref _srcForestDay, "Src_ForestDay", catalog.forestDay);
            _srcForestNight   = EnsureAudioSource(ref _srcForestNight, "Src_ForestNight", catalog.forestNight);
            _srcBattleLoop    = EnsureAudioSource(ref _srcBattleLoop, "Src_BattleLoop", catalog.battleLoop);
            _srcBattleCrowd   = EnsureAudioSource(ref _srcBattleCrowd, "Src_BattleCrowd", catalog.battleCrowd);
        }

        private AudioSource EnsureAudioSource(ref AudioSource src, string childName, AudioClip clip)
        {
            if (src == null)
            {
                var child = transform.Find(childName);
                if (child == null)
                {
                    var go = new GameObject(childName);
                    go.transform.SetParent(transform, false);
                    src = go.AddComponent<AudioSource>();
                }
                else
                {
                    src = child.GetComponent<AudioSource>();
                    if (src == null) src = child.gameObject.AddComponent<AudioSource>();
                }
            }

            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0.0f; // 2D Stereo Continuous Ambience
            src.volume = 0.0f;

            if (clip != null)
            {
                src.clip = clip;
                if (!src.isPlaying && Application.isPlaying)
                {
                    src.Play();
                }
            }

            return src;
        }

        private void Update()
        {
            UpdateCameraAndFocalPoint();

            // 1. Periodic Tree Cluster Density Sampling with soft-knee response
            if (Time.time >= _nextTreeScanTime)
            {
                _nextTreeScanTime = Time.time + treeScanInterval;
                _targetTreeDensity = SampleTreeDensityAtPoint(_currentFocalPoint, treeScanRadius, maxTreesForFullDensity);
            }

            // Smooth continuous crossfading
            _currentTreeDensity = Mathf.MoveTowards(_currentTreeDensity, _targetTreeDensity, Time.deltaTime * volumeFadeSpeed);

            // 2. Slow natural atmospheric wind breathing (undulation)
            _breezePhase += Time.deltaTime * (2f * Mathf.PI / Mathf.Max(breezeCyclePeriod, 5.0f));
            if (_breezePhase > 2f * Mathf.PI) _breezePhase -= 2f * Mathf.PI;
            // Normalized swell from 0.0 to 1.0
            float breezeSwell = (Mathf.Sin(_breezePhase) * 0.5f) + 0.5f;

            // 3. Compute continuous layer volumes
            ComputeTargetVolumes(
                _currentZoom01,
                _currentTreeDensity,
                breezeSwell,
                baseWindFloor,
                breezeSwellAmount,
                out float targetWindCalm,
                out float targetWindForest,
                out float targetForestBirds,
                out float targetCicadas
            );

            float effectiveMaster = ambienceEnabled ? masterVolume : 0.0f;

            // 4. Dynamic Combat & Battle Ambience
            // Swords clashing (battleLoop) & battle crowd screams MUST ONLY be audible
            // when combat is actively taking place within earshot of the camera viewport!
            bool hasLocalCombat = (Time.time - _lastLocalCombatTime < combatDecayDuration) &&
                                  SoundEffectCatalog.IsWithinEarshot(_lastLocalCombatPos, 42.0f);

            float targetCombat = hasLocalCombat ? 1.0f : 0.0f;
            // Fade out rapidly when panning camera away from the battle
            float combatFadeSpeed = hasLocalCombat ? volumeFadeSpeed : volumeFadeSpeed * 4.0f;
            _combatIntensity = Mathf.MoveTowards(_combatIntensity, targetCombat, Time.deltaTime * combatFadeSpeed);

            float targetBattleLoop = _combatIntensity * 0.28f;
            float targetBattleCrowd = _combatIntensity * 0.22f;

            // 5. Forest ambient loops:
            // NOTE: Forest ambient (loop).wav (Medieval Action FX Pack) is 86% 4-8.5kHz (6.2kHz peak) loud crickets/insects
            // and 18x louder than the other beds — silenced per user request. Keep gentle windForest + forestBirds + forestDay.
            float targetForestDay = _currentTreeDensity * 0.24f * (1.0f - (_combatIntensity * 0.5f));

            ApplySmoothVolume(_srcWindCalm, targetWindCalm * effectiveMaster);
            ApplySmoothVolume(_srcWindForest, targetWindForest * effectiveMaster);
            ApplySmoothVolume(_srcForestBirds, targetForestBirds * effectiveMaster);
            ApplySmoothVolume(_srcCicadas, 0.0f); // Crickets/cicadas silenced per user request
            ApplySmoothVolume(_srcForestAmbient, 0.0f); // Loud 6.2kHz cricket loop silenced per user request
            ApplySmoothVolume(_srcForestDay, targetForestDay * effectiveMaster);
            ApplySmoothVolume(_srcForestNight, 0.0f); // Night insect loop silenced per user request
            ApplySmoothVolume(_srcBattleLoop, targetBattleLoop * effectiveMaster);
            ApplySmoothVolume(_srcBattleCrowd, targetBattleCrowd * effectiveMaster);
        }

        private void UpdateCameraAndFocalPoint()
        {
            if (_cameraController == null)
            {
                _cameraController = FindAnyObjectByType<RTSCameraController>();
            }

            if (_cameraController != null)
            {
                _currentFocalPoint = _cameraController.transform.position;

                float currentHeight = _cameraController.IsRigMode && _cameraController.TargetCamera != null
                    ? _cameraController.TargetCamera.transform.localPosition.y
                    : _cameraController.transform.position.y;

                float minH = _cameraController.MinHeight;
                float maxH = _cameraController.MaxHeight;
                _currentZoom01 = Mathf.Approximately(maxH, minH)
                    ? 0.5f
                    : Mathf.Clamp01((currentHeight - minH) / (maxH - minH));
                return;
            }

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }

            if (_mainCamera != null)
            {
                Ray ray = new Ray(_mainCamera.transform.position, _mainCamera.transform.forward);
                Plane ground = new Plane(Vector3.up, Vector3.zero);
                if (ground.Raycast(ray, out float enter))
                {
                    _currentFocalPoint = ray.GetPoint(enter);
                }
                else
                {
                    _currentFocalPoint = _mainCamera.transform.position;
                }

                _currentZoom01 = Mathf.Clamp01((_mainCamera.transform.position.y - 10f) / 20f);
            }
        }

        /// <summary>
        /// Calculates tree density using a soft-knee exponential response:
        /// 1 lonely tree has negligible influence (~0.02, imperceptible);
        /// 4 trees give gentle grove warmth (~0.30);
        /// 8+ trees produce full 1.0 dense forest ambience.
        /// </summary>
        public static float SampleTreeDensityAtPoint(Vector3 point, float radius, int maxTrees)
        {
            if (maxTrees <= 0) return 0f;
            var nodes = ResourceNode.AllNodes;
            if (nodes == null || nodes.Count == 0) return 0f;

            float radiusSqr = radius * radius;
            int treeCount = 0;

            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (node == null || node.ResourceType != Core.ResourceType.Wood) continue;

                Vector3 diff = node.transform.position - point;
                diff.y = 0f; // 2D ground distance
                if (diff.sqrMagnitude <= radiusSqr)
                {
                    treeCount++;
                    if (treeCount >= maxTrees) break;
                }
            }

            if (treeCount <= 0) return 0f;

            // Soft-knee curve: suppresses isolated trees while ramping smoothly on actual groves
            float linearRatio = Mathf.Clamp01((float)treeCount / maxTrees);
            return Mathf.Pow(linearRatio, 1.75f);
        }

        /// <summary>
        /// Continuous AoE ambient volume calculation.
        /// - Wind never drops to zero: keeps continuous air baseline floor.
        /// - Breeze swell naturally modulates wind by +/- 10-15%.
        /// - Meadow cicadas are a subtle, warm background texture (max ~0.15), not an overpowering buzz.
        /// - Forest birds are gentle and clear near groves, softening at high zoom.
        /// </summary>
        public static void ComputeTargetVolumes(
            float zoom01,
            float treeDensity,
            float breezeSwell,
            float baseFloor,
            float swellAmount,
            out float windCalm,
            out float windForest,
            out float forestBirds,
            out float cicadas)
        {
            zoom01 = Mathf.Clamp01(zoom01);
            treeDensity = Mathf.Clamp01(treeDensity);
            breezeSwell = Mathf.Clamp01(breezeSwell);
            baseFloor = Mathf.Max(0.12f, baseFloor);

            // 1. Calm Wind: Persistent continuous outdoor air bed.
            // Never zero: baseFloor (0.18) + breezeSwell (0..0.10) + zoom-out altitude wind (up to 0.20)
            float altitudeWind = Mathf.Lerp(0.0f, 0.20f, zoom01);
            windCalm = (baseFloor + (breezeSwell * swellAmount) + altitudeWind) * Mathf.Lerp(1.0f, 0.70f, treeDensity);

            // 2. Forest Wind: Foliage & canopy rustle, naturally breathing with the breeze swell
            windForest = treeDensity * (0.16f + (breezeSwell * 0.12f)) * Mathf.Lerp(0.85f, 1.25f, zoom01);

            // 3. Forest Birds: Pleasant woodland birds near tree clusters, clearest at zoom-in
            forestBirds = treeDensity * Mathf.Lerp(0.34f, 0.08f, zoom01);

            // 4. Meadow Cicadas: Subtle, warm summer grass texture in open fields (balanced, low-key)
            cicadas = (1.0f - treeDensity) * Mathf.Lerp(0.14f, 0.02f, zoom01);
        }

        /// <summary>
        /// Backward-compatible overload with standard breeze defaults.
        /// </summary>
        public static void ComputeTargetVolumes(
            float zoom01,
            float treeDensity,
            out float windCalm,
            out float windForest,
            out float forestBirds,
            out float cicadas)
        {
            ComputeTargetVolumes(zoom01, treeDensity, 0.5f, 0.18f, 0.10f, out windCalm, out windForest, out forestBirds, out cicadas);
        }

        private void ApplySmoothVolume(AudioSource src, float targetVolume)
        {
            if (src == null) return;

            if (src.clip == null)
            {
                src.volume = 0f;
                return;
            }

            if (!src.isPlaying && targetVolume > 0.001f && Application.isPlaying)
            {
                src.Play();
            }

            src.volume = Mathf.MoveTowards(src.volume, targetVolume, volumeFadeSpeed * Time.deltaTime);
        }
    }
}
