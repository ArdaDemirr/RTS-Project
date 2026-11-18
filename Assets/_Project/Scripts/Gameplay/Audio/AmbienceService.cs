using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Dynamic, camera-zoom-coupled and intermittent nature Ambience Service.
    /// Manages 4 stereo audio layers with natural breathing, intermittent bursts, and region clustering:
    /// - Calm Wind (continuous base layer with natural gust swells and calm lulls that dip to 0)
    /// - Forest Canopy Wind (swells with wind gusts when camera is over clusters of trees)
    /// - Forest Birds (occasional 2-5 second chirping bursts followed by woodland quiet)
    /// - Open Meadow Cicadas (occasional 2-4 second chirping bursts followed by peaceful pauses)
    /// 
    /// Solves constant droning by using stochastic intermittent burst/pause cycles.
    /// Solves sensitivity by requiring min 3-tree clusters before entering forest ambience.
    /// Exposes static references for 3D positional fire SFX on damaged buildings.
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

        [Header("Smoothing")]
        [Tooltip("Speed in units/second at which channel volumes smoothly interpolate")]
        [SerializeField] private float volumeFadeSpeed = 1.4f;

        [Header("Tree Sampling & Cluster Thresholds")]
        [Tooltip("Radius around camera ground focal point to scan for trees (ResourceNode.ResourceType == Wood)")]
        [SerializeField] private float treeScanRadius = 30.0f;
        [Tooltip("Minimum number of trees in cluster to consider this area a forest (single trees won't trigger forest mode)")]
        [SerializeField] private int minTreesForForest = 3;
        [Tooltip("Tree count within scan radius that corresponds to 100% forest density")]
        [SerializeField] private int maxTreesForFullDensity = 8;
        [Tooltip("Seconds between tree density recalculations for optimal performance")]
        [SerializeField] private float treeScanInterval = 0.40f;

        [Header("Wind Breathing Cycle (Gusts & Lulls)")]
        [SerializeField] private float windGustMinDuration = 6.0f;
        [SerializeField] private float windGustMaxDuration = 12.0f;
        [SerializeField] private float windLullMinDuration = 4.0f;
        [SerializeField] private float windLullMaxDuration = 8.0f;

        [Header("Cicada Bursts (Meadow / Open Plain)")]
        [SerializeField] private float cicadaBurstMinDuration = 2.0f;
        [SerializeField] private float cicadaBurstMaxDuration = 4.0f;
        [SerializeField] private float cicadaPauseMinDuration = 6.0f;
        [SerializeField] private float cicadaPauseMaxDuration = 15.0f;

        [Header("Bird Bursts (Forest / Woodland)")]
        [SerializeField] private float birdBurstMinDuration = 2.5f;
        [SerializeField] private float birdBurstMaxDuration = 5.0f;
        [SerializeField] private float birdPauseMinDuration = 8.0f;
        [SerializeField] private float birdPauseMaxDuration = 18.0f;

        // Audio sources
        private AudioSource _srcWindCalm;
        private AudioSource _srcWindForest;
        private AudioSource _srcForestBirds;
        private AudioSource _srcCicadas;

        // State
        private float _currentZoom01 = 0.5f;
        private float _targetTreeDensity = 0.0f;
        private float _currentTreeDensity = 0.0f;
        private float _nextTreeScanTime = 0.0f;
        private Vector3 _currentFocalPoint = Vector3.zero;

        // Dynamic Envelopes (0..1)
        private float _windEnvelope = 0.5f;
        private bool _isWindGusting = true;
        private float _windStateTimer = 8.0f;

        private float _cicadaEnvelope = 0.0f;
        private bool _isCicadaBursting = false;
        private float _cicadaStateTimer = 4.0f;

        private float _birdsEnvelope = 0.0f;
        private bool _isBirdsBursting = false;
        private float _birdsStateTimer = 6.0f;

        private RTSCameraController _cameraController;
        private Camera _mainCamera;

        // Public inspection properties for testing and UI
        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool AmbienceEnabled { get => ambienceEnabled; set => ambienceEnabled = value; }
        public float CurrentZoom01 => _currentZoom01;
        public float CurrentTreeDensity => _currentTreeDensity;
        public float TargetTreeDensity => _targetTreeDensity;
        public Vector3 CurrentFocalPoint => _currentFocalPoint;

        public float WindEnvelope => _windEnvelope;
        public float BirdsEnvelope => _birdsEnvelope;
        public float CicadaEnvelope => _cicadaEnvelope;
        public bool IsWindGusting => _isWindGusting;
        public bool IsCicadaBursting => _isCicadaBursting;
        public bool IsBirdsBursting => _isBirdsBursting;

        public float WindCalmVolume => _srcWindCalm != null ? _srcWindCalm.volume : 0f;
        public float WindForestVolume => _srcWindForest != null ? _srcWindForest.volume : 0f;
        public float ForestBirdsVolume => _srcForestBirds != null ? _srcForestBirds.volume : 0f;
        public float CicadasVolume => _srcCicadas != null ? _srcCicadas.volume : 0f;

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

            // Stagger initial burst timers so they don't fire at the same second
            _windStateTimer = UnityEngine.Random.Range(5.0f, 9.0f);
            _cicadaStateTimer = UnityEngine.Random.Range(3.0f, 6.0f);
            _birdsStateTimer = UnityEngine.Random.Range(4.0f, 8.0f);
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

            _srcWindCalm    = EnsureAudioSource(ref _srcWindCalm, "Src_WindCalm", catalog.windCalm);
            _srcWindForest  = EnsureAudioSource(ref _srcWindForest, "Src_WindForest", catalog.windForest);
            _srcForestBirds = EnsureAudioSource(ref _srcForestBirds, "Src_ForestBirds", catalog.forestBirds);
            _srcCicadas     = EnsureAudioSource(ref _srcCicadas, "Src_Cicadas", catalog.cicadas);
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
            src.spatialBlend = 0.0f; // 2D Stereo Ambience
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

            // 1. Periodic Tree Cluster Density Sampling
            if (Time.time >= _nextTreeScanTime)
            {
                _nextTreeScanTime = Time.time + treeScanInterval;
                _targetTreeDensity = SampleTreeDensityAtPoint(_currentFocalPoint, treeScanRadius, minTreesForForest, maxTreesForFullDensity);
            }

            // Smooth tree density transitions with gentle damping
            _currentTreeDensity = Mathf.MoveTowards(_currentTreeDensity, _targetTreeDensity, Time.deltaTime * 0.75f);

            // 2. Update Procedural Breathing Envelopes
            UpdateWindBreathingCycle();
            UpdateCicadaBurstCycle();
            UpdateBirdsBurstCycle();

            // 3. Compute Channel Target Volumes
            ComputeTargetVolumes(
                _currentZoom01,
                _currentTreeDensity,
                _windEnvelope,
                _birdsEnvelope,
                _cicadaEnvelope,
                out float targetWindCalm,
                out float targetWindForest,
                out float targetForestBirds,
                out float targetCicadas
            );

            float effectiveMaster = ambienceEnabled ? masterVolume : 0.0f;

            ApplySmoothVolume(_srcWindCalm, targetWindCalm * effectiveMaster);
            ApplySmoothVolume(_srcWindForest, targetWindForest * effectiveMaster);
            ApplySmoothVolume(_srcForestBirds, targetForestBirds * effectiveMaster);
            ApplySmoothVolume(_srcCicadas, targetCicadas * effectiveMaster);
        }

        private void UpdateWindBreathingCycle()
        {
            _windStateTimer -= Time.deltaTime;
            if (_windStateTimer <= 0f)
            {
                _isWindGusting = !_isWindGusting;
                _windStateTimer = _isWindGusting
                    ? UnityEngine.Random.Range(windGustMinDuration, windGustMaxDuration)
                    : UnityEngine.Random.Range(windLullMinDuration, windLullMaxDuration);
            }

            // In gust phase -> envelope moves to 1.0; in lull phase -> envelope dips to 0.0 (calm pause)
            float targetWind = _isWindGusting ? 1.0f : 0.0f;
            _windEnvelope = Mathf.MoveTowards(_windEnvelope, targetWind, Time.deltaTime * 0.35f);
        }

        private void UpdateCicadaBurstCycle()
        {
            // Only chirp when camera is looking at open ground/meadows (not inside a forest)
            bool canChirp = _currentTreeDensity < 0.25f;

            if (canChirp)
            {
                _cicadaStateTimer -= Time.deltaTime;
                if (_cicadaStateTimer <= 0f)
                {
                    _isCicadaBursting = !_isCicadaBursting;
                    _cicadaStateTimer = _isCicadaBursting
                        ? UnityEngine.Random.Range(cicadaBurstMinDuration, cicadaBurstMaxDuration)
                        : UnityEngine.Random.Range(cicadaPauseMinDuration, cicadaPauseMaxDuration);
                }
            }
            else
            {
                _isCicadaBursting = false;
            }

            float targetCicada = (canChirp && _isCicadaBursting) ? 1.0f : 0.0f;
            _cicadaEnvelope = Mathf.MoveTowards(_cicadaEnvelope, targetCicada, Time.deltaTime * 1.8f);
        }

        private void UpdateBirdsBurstCycle()
        {
            // Only sing when camera is near a cluster of trees
            bool canSing = _currentTreeDensity >= 0.25f;

            if (canSing)
            {
                _birdsStateTimer -= Time.deltaTime;
                if (_birdsStateTimer <= 0f)
                {
                    _isBirdsBursting = !_isBirdsBursting;
                    _birdsStateTimer = _isBirdsBursting
                        ? UnityEngine.Random.Range(birdBurstMinDuration, birdBurstMaxDuration)
                        : UnityEngine.Random.Range(birdPauseMinDuration, birdPauseMaxDuration);
                }
            }
            else
            {
                _isBirdsBursting = false;
            }

            float targetBirds = (canSing && _isBirdsBursting) ? 1.0f : 0.0f;
            _birdsEnvelope = Mathf.MoveTowards(_birdsEnvelope, targetBirds, Time.deltaTime * 1.5f);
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
        /// Samples tree cluster density around a ground point.
        /// Requires at least minTrees in the radius before registering as a forest.
        /// A single isolated tree will not trigger forest ambience.
        /// </summary>
        public static float SampleTreeDensityAtPoint(Vector3 point, float radius, int minTrees, int maxTrees)
        {
            if (maxTrees <= minTrees) return 0f;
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

            if (treeCount < minTrees) return 0f;
            return Mathf.Clamp01((float)(treeCount - minTrees) / (maxTrees - minTrees));
        }

        /// <summary>
        /// Backward-compatible helper with default minTrees = 3.
        /// </summary>
        public static float SampleTreeDensityAtPoint(Vector3 point, float radius, int maxTrees)
        {
            return SampleTreeDensityAtPoint(point, radius, 3, maxTrees);
        }

        /// <summary>
        /// Full volume calculation using procedural wind, bird, and cicada envelopes.
        /// </summary>
        public static void ComputeTargetVolumes(
            float zoom01,
            float treeDensity,
            float windEnvelope,
            float birdsEnvelope,
            float cicadasEnvelope,
            out float windCalm,
            out float windForest,
            out float forestBirds,
            out float cicadas)
        {
            zoom01 = Mathf.Clamp01(zoom01);
            treeDensity = Mathf.Clamp01(treeDensity);
            windEnvelope = Mathf.Clamp01(windEnvelope);
            birdsEnvelope = Mathf.Clamp01(birdsEnvelope);
            cicadasEnvelope = Mathf.Clamp01(cicadasEnvelope);

            // 1. Calm Wind: Breaths between gust swell (0.20 - 0.50) and calm lull (0.0).
            windCalm = windEnvelope * Mathf.Lerp(0.20f, 0.50f, zoom01) * Mathf.Lerp(1.0f, 0.65f, treeDensity);

            // 2. Forest Wind: Swells with wind gust when near tree cluster.
            windForest = windEnvelope * treeDensity * Mathf.Lerp(0.25f, 0.55f, zoom01);

            // 3. Forest Birds: Intermittent bursts near tree clusters, scaling with zoom.
            forestBirds = birdsEnvelope * treeDensity * Mathf.Lerp(0.60f, 0.16f, zoom01);

            // 4. Meadow Cicadas: Intermittent bursts in open plains, scaling with zoom.
            cicadas = cicadasEnvelope * (1.0f - treeDensity) * Mathf.Lerp(0.40f, 0.08f, zoom01);
        }

        /// <summary>
        /// Backward-compatible overload assuming full envelopes.
        /// </summary>
        public static void ComputeTargetVolumes(
            float zoom01,
            float treeDensity,
            out float windCalm,
            out float windForest,
            out float forestBirds,
            out float cicadas)
        {
            ComputeTargetVolumes(zoom01, treeDensity, 1.0f, 1.0f, 1.0f, out windCalm, out windForest, out forestBirds, out cicadas);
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

        // Testing and diagnostic helpers
        public void ForceTriggerCicadaBurst(float duration = 3.0f)
        {
            _isCicadaBursting = true;
            _cicadaStateTimer = duration;
            _cicadaEnvelope = 1.0f;
        }

        public void ForceTriggerBirdsBurst(float duration = 3.5f)
        {
            _isBirdsBursting = true;
            _birdsStateTimer = duration;
            _birdsEnvelope = 1.0f;
        }

        public void ForceTriggerWindGust(float duration = 8.0f)
        {
            _isWindGusting = true;
            _windStateTimer = duration;
            _windEnvelope = 1.0f;
        }

        public void ForceTriggerWindLull(float duration = 6.0f)
        {
            _isWindGusting = false;
            _windStateTimer = duration;
            _windEnvelope = 0.0f;
        }
    }
}
