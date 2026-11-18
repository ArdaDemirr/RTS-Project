using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Dynamic, camera-zoom-coupled and region-aware Ambience Service.
    /// Manages 4 continuous stereo audio loops:
    /// - Calm Wind (continuous base layer, increases at higher altitude)
    /// - Forest Canopy Wind (scales with tree density, deep foliage rustling)
    /// - Forest Birds (scales with tree density & zoom-in, rich wildlife chatter)
    /// - Open Meadow Cicadas (scales with open fields & zoom-in, warm summer insects)
    /// 
    /// Interpolates channel volumes smoothly with zero pops or sudden cutoffs.
    /// Also exposes static references for 3D positional fire SFX on damaged buildings.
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
        [SerializeField] private float volumeFadeSpeed = 1.2f;

        [Header("Tree Sampling")]
        [Tooltip("Radius around camera ground focal point to scan for trees (ResourceNode.ResourceType == Wood)")]
        [SerializeField] private float treeScanRadius = 32.0f;
        [Tooltip("Tree count within scan radius that corresponds to 100% forest density")]
        [SerializeField] private int maxTreesForFullDensity = 8;
        [Tooltip("Seconds between tree density recalculations for optimal performance")]
        [SerializeField] private float treeScanInterval = 0.35f;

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

            if (Time.time >= _nextTreeScanTime)
            {
                _nextTreeScanTime = Time.time + treeScanInterval;
                _targetTreeDensity = SampleTreeDensityAtPoint(_currentFocalPoint, treeScanRadius, maxTreesForFullDensity);
            }

            // Smooth tree density transitions
            _currentTreeDensity = Mathf.MoveTowards(_currentTreeDensity, _targetTreeDensity, Time.deltaTime * 1.5f);

            // Compute target channel volumes
            ComputeTargetVolumes(
                _currentZoom01,
                _currentTreeDensity,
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

            return Mathf.Clamp01((float)treeCount / maxTrees);
        }

        /// <summary>
        /// Pure algorithmic volume calculation for blending the 4 nature ambience channels.
        /// zoom01: 0 = closest to ground (zoom-in), 1 = highest tactical view (zoom-out).
        /// treeDensity: 0 = open plain / meadow, 1 = dense forest.
        /// </summary>
        public static void ComputeTargetVolumes(
            float zoom01,
            float treeDensity,
            out float windCalm,
            out float windForest,
            out float forestBirds,
            out float cicadas)
        {
            zoom01 = Mathf.Clamp01(zoom01);
            treeDensity = Mathf.Clamp01(treeDensity);

            // 1. Calm Wind: Continuous outdoor air foundation.
            //    Zooms in -> softer ground breeze (0.16).
            //    Zooms out -> stronger high-altitude wind (0.45).
            //    Slightly attenuated inside deep forest canopy.
            windCalm = Mathf.Lerp(0.16f, 0.45f, zoom01) * Mathf.Lerp(1.0f, 0.65f, treeDensity);

            // 2. Forest Wind: Rustling trees and canopy.
            //    Strongly tied to tree density.
            //    Zooming out widens hearing range over tree crowns.
            windForest = treeDensity * Mathf.Lerp(0.22f, 0.45f, zoom01);

            // 3. Forest Birds: Chirping songbirds and woodland life.
            //    Requires trees.
            //    Strongest when zoomed in close to the foliage (0.55).
            //    Softens when zoomed far out into high altitude (0.12).
            forestBirds = treeDensity * Mathf.Lerp(0.55f, 0.12f, zoom01);

            // 4. Meadow Cicadas: Warm summer grass insects.
            //    Dominant in open fields away from forests (1 - treeDensity).
            //    Strongest when zoomed in close to the grass (0.35).
            //    Fades into a soft distance hum when zoomed out high (0.05).
            cicadas = (1.0f - treeDensity) * Mathf.Lerp(0.35f, 0.05f, zoom01);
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

            if (src.volume <= 0.0001f && targetVolume <= 0.0001f && src.isPlaying)
            {
                // Leave playing or pause/unpause if needed, keeping playing keeps loop seamless
            }
        }
    }
}
