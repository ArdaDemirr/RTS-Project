using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    public enum AlertType
    {
        Military,
        Worker,
        Building
    }

    [Serializable]
    public class CombatCluster
    {
        public Vector3 Center;
        public float LastHitTime;
        public float LastAlertTime;
        public bool Acknowledged;
        public bool HasWorker;
    }

    /// <summary>
    /// Tactical Alert System (Age of Empires / RTS standard):
    /// - Detects when local player's units or buildings come under attack.
    /// - Only triggers audible alarm horn & minimap ping when combat is OFF-SCREEN to draw attention.
    /// - If the player is already looking at the fight, alerts are suppressed (player is aware).
    /// - Clustered combat: ongoing damage in the same battle sector does NOT repeatedly spam the alarm.
    /// - Pressing Spacebar jumps camera to the latest alert and acknowledges the battle.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class TacticalAlertService : MonoBehaviour
    {
        private static TacticalAlertService _instance;
        public static TacticalAlertService Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<TacticalAlertService>();
                    if (_instance == null && Application.isPlaying)
                    {
                        var go = new GameObject("TacticalAlertService");
                        _instance = go.AddComponent<TacticalAlertService>();
                    }
                }
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            var existing = FindAnyObjectByType<TacticalAlertService>();
            if (existing == null)
            {
                var go = new GameObject("TacticalAlertService");
                go.AddComponent<TacticalAlertService>();
                DontDestroyOnLoad(go);
            }
        }

        [Header("Audio Settings")]
        [Tooltip("Optional custom audio clip. If null, generates and uses procedural RTS brass alert horn.")]
        [SerializeField] private AudioClip customAlertClip;

        [Range(0f, 1f)]
        [SerializeField] private float alertVolume = 0.85f;

        [Tooltip("Minimum seconds between audible alarm sound triggers across all fronts to prevent noise spam.")]
        [SerializeField] private float soundCooldown = 5.0f;

        [Header("Awareness & Viewport Filtering")]
        [Tooltip("Whether to suppress the audible alarm and ping if the combat is already visible on the player's screen.")]
        [SerializeField] private bool filterOnScreenAlerts = true;

        [Tooltip("Viewport boundary margin (0.05 = 5% padding inside screen edges).")]
        [SerializeField] private float viewportMargin = 0.05f;

        [Header("Cluster Settings")]
        [Tooltip("Events within this distance are treated as the same ongoing combat engagement.")]
        [SerializeField] private float clusterRadius = 25.0f;

        [Tooltip("Seconds after the last hit before an engagement cluster is considered ended.")]
        [SerializeField] private float clusterCooldown = 12.0f;

        [Tooltip("Minimum seconds before the same unacknowledged cluster can re-trigger an audible alert.")]
        [SerializeField] private float repeatAlertCooldown = 25.0f;

        [Header("Alert Behavior")]
        [Tooltip("Enable Spacebar hotkey jumping camera directly to the latest attack location.")]
        [SerializeField] private bool enableSpacebarJump = true;

        // Internal State
        private AudioSource _audioSource;
        private AudioClip _proceduralAlertClip;
        private float _lastSoundPlayTime = -999f;
        private Vector3? _lastAlertPosition;
        private readonly List<CombatCluster> _activeClusters = new List<CombatCluster>();
        private float _testTime = 0f;

        // Public Properties & Events
        public static event Action<Vector3, AlertType> OnAlertTriggered;

        public Vector3? LastAlertPosition => _lastAlertPosition;
        public float SoundCooldown { get => soundCooldown; set => soundCooldown = value; }
        public float AlertVolume { get => alertVolume; set => alertVolume = value; }
        public bool EnableSpacebarJump { get => enableSpacebarJump; set => enableSpacebarJump = value; }
        public AudioClip CustomAlertClip { get => customAlertClip; set => customAlertClip = value; }
        public bool FilterOnScreenAlerts { get => filterOnScreenAlerts; set => filterOnScreenAlerts = value; }
        public float ViewportMargin { get => viewportMargin; set => viewportMargin = value; }
        public float ClusterRadius { get => clusterRadius; set => clusterRadius = value; }
        public float ClusterCooldown { get => clusterCooldown; set => clusterCooldown = value; }
        public float RepeatAlertCooldown { get => repeatAlertCooldown; set => repeatAlertCooldown = value; }
        public IReadOnlyList<CombatCluster> ActiveClusters => _activeClusters;

        private float CurrentTime => Application.isPlaying ? Time.time : _testTime;
        public void SetTestTime(float t) => _testTime = t;

        public Func<Vector3, bool> ViewportFilterOverride;

        public void ResetForTest()
        {
            _activeClusters.Clear();
            _lastAlertPosition = null;
            _lastSoundPlayTime = -999f;
            _testTime = 0f;
            ViewportFilterOverride = null;
        }

        private void Awake()
        {
            if (_instance == null) _instance = this;
            EnsureAudioSource();
        }

        private void OnEnable()
        {
            if (_instance == null) _instance = this;
            EnsureAudioSource();

            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
            Building.OnAnyBuildingDamaged += HandleBuildingDamaged;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
            Building.OnAnyBuildingDamaged -= HandleBuildingDamaged;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_proceduralAlertClip != null)
            {
                DestroyImmediate(_proceduralAlertClip);
                _proceduralAlertClip = null;
            }
        }

        private void EnsureAudioSource()
        {
            if (_audioSource == null)
            {
                _audioSource = GetComponent<AudioSource>();
                if (_audioSource == null)
                {
                    _audioSource = gameObject.AddComponent<AudioSource>();
                }
            }

            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f; // 2D flat sound so player hears alert clearly everywhere
        }

        public Camera GetActiveCamera()
        {
            var cam = Camera.main;
            if (cam != null) return cam;
            return FindAnyObjectByType<Camera>();
        }

        public bool IsPositionOnScreen(Vector3 worldPos)
        {
            if (ViewportFilterOverride != null)
                return ViewportFilterOverride(worldPos);

            if (!filterOnScreenAlerts)
                return false;

            var cam = GetActiveCamera();
            if (cam == null)
                return false;

            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            if (vp.z <= 0f) return false;

            float min = viewportMargin;
            float max = 1.0f - viewportMargin;
            return vp.x >= min && vp.x <= max && vp.y >= min && vp.y <= max;
        }

        public CombatCluster FindClusterNear(Vector3 pos)
        {
            for (int i = 0; i < _activeClusters.Count; i++)
            {
                if (Vector3.Distance(_activeClusters[i].Center, pos) <= clusterRadius)
                {
                    return _activeClusters[i];
                }
            }
            return null;
        }

        public void CleanExpiredClusters()
        {
            float now = CurrentTime;
            for (int i = _activeClusters.Count - 1; i >= 0; i--)
            {
                if (now - _activeClusters[i].LastHitTime > clusterCooldown)
                {
                    _activeClusters.RemoveAt(i);
                }
            }
        }

        public void UpdateClusters()
        {
            CleanExpiredClusters();

            // When player pans/looks at an unacknowledged combat zone, mark it acknowledged
            for (int i = 0; i < _activeClusters.Count; i++)
            {
                var c = _activeClusters[i];
                if (!c.Acknowledged && IsPositionOnScreen(c.Center))
                {
                    c.Acknowledged = true;
                }
            }
        }

        private void Update()
        {
            UpdateClusters();

            // Spacebar jump to last alert (classic RTS mechanic)
            if (enableSpacebarJump && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && !TextInputFocus.IsTyping)
            {
                JumpToLastAlert();
            }
        }

        public void HandleUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (victim == null || damage <= 0) return;
            if (victim.Role == UnitRole.Animal) return; // Animals taking hunting damage is normal gameplay
            if (victim.Owner != GameAuthority.LocalSlot) return; // Only alert for friendly local player units

            AlertType type = (victim.Role == UnitRole.Worker) ? AlertType.Worker : AlertType.Military;
            TriggerAlert(victim.transform.position, type, victim.gameObject);
        }

        public void HandleBuildingDamaged(Building building, int damage)
        {
            if (building == null || damage <= 0) return;
            if (building.Owner != GameAuthority.LocalSlot) return; // Only alert for friendly local player buildings

            TriggerAlert(building.transform.position, AlertType.Building, building.gameObject);
        }

        /// <summary>
        /// Triggers an attack alert:
        /// - Filters out on-screen combat if player is already looking at it.
        /// - Groups attacks within clusterRadius to prevent sound & ping spamming.
        /// - Only alerts once per engagement unless worker raid escalates or repeatAlertCooldown passes.
        /// </summary>
        public void TriggerAlert(Vector3 worldPos, AlertType type, GameObject target = null)
        {
            CleanExpiredClusters();

            float now = CurrentTime;
            bool isOnScreen = IsPositionOnScreen(worldPos);
            var cluster = FindClusterNear(worldPos);

            if (isOnScreen)
            {
                // Player is already looking directly at this fight!
                // Suppress audible alarm horn and minimap ping so it doesn't distract/spam.
                if (cluster == null)
                {
                    cluster = new CombatCluster
                    {
                        Center = worldPos,
                        LastHitTime = now,
                        LastAlertTime = now,
                        Acknowledged = true,
                        HasWorker = (type == AlertType.Worker)
                    };
                    _activeClusters.Add(cluster);
                }
                else
                {
                    cluster.LastHitTime = now;
                    cluster.Acknowledged = true;
                    if (type == AlertType.Worker) cluster.HasWorker = true;
                }
                return;
            }

            // OFF-SCREEN combat: Player needs to be alerted!
            bool shouldAlert = false;

            if (cluster == null)
            {
                // New combat front
                cluster = new CombatCluster
                {
                    Center = worldPos,
                    LastHitTime = now,
                    LastAlertTime = now,
                    Acknowledged = false,
                    HasWorker = (type == AlertType.Worker)
                };
                _activeClusters.Add(cluster);
                shouldAlert = true;
            }
            else
            {
                cluster.LastHitTime = now;

                // Priority escalation: If worker is raided in a cluster previously without worker casualties
                if (type == AlertType.Worker && !cluster.HasWorker)
                {
                    cluster.HasWorker = true;
                    shouldAlert = true;
                }
                // If combat has been ongoing without player acknowledging it, only remind after repeatAlertCooldown
                else if (!cluster.Acknowledged && (now - cluster.LastAlertTime >= repeatAlertCooldown))
                {
                    shouldAlert = true;
                }
            }

            if (shouldAlert)
            {
                cluster.LastAlertTime = now;
                _lastAlertPosition = worldPos;

                // 1. Fire tactical event (subscribed by UI / MinimapUI)
                OnAlertTriggered?.Invoke(worldPos, type);

                // 2. Play alert sound (throttled by cooldown)
                if (now - _lastSoundPlayTime >= soundCooldown)
                {
                    _lastSoundPlayTime = now;
                    PlayAlertSound();
                }
            }
        }

        public void PlayAlertSound()
        {
            EnsureAudioSource();

            AudioClip catalogAlert = SoundEffectCatalog.Instance != null ? SoundEffectCatalog.Instance.underAttackAlert : null;
            AudioClip clipToPlay = customAlertClip != null
                ? customAlertClip
                : (catalogAlert != null ? catalogAlert : GetProceduralAlertClip());
            if (clipToPlay != null && _audioSource != null)
            {
                _audioSource.PlayOneShot(clipToPlay, alertVolume);
            }
        }

        /// <summary>
        /// Generates a rich procedural two-tone RTS brass battle horn (G4 -> D5 fanfare).
        /// High quality, zero external asset dependencies, zero missing clip warnings.
        /// </summary>
        public AudioClip GetProceduralAlertClip()
        {
            if (_proceduralAlertClip != null) return _proceduralAlertClip;

            int sampleRate = 44100;
            float duration = 1.0f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float freq, env;

                if (t < 0.20f)
                {
                    freq = 392.0f; // Note 1: G4
                    if (t < 0.02f) env = t / 0.02f;
                    else env = 1.0f - ((t - 0.02f) / 0.18f) * 0.25f;
                }
                else if (t < 0.22f)
                {
                    freq = 392.0f;
                    env = 0f;
                }
                else
                {
                    freq = 587.33f; // Note 2: D5 (Perfect 5th fanfare)
                    float tNote2 = t - 0.22f;
                    float vibrato = 1.0f + 0.015f * Mathf.Sin(2.0f * Mathf.PI * 5.5f * tNote2);
                    freq *= vibrato;

                    if (tNote2 < 0.03f) env = tNote2 / 0.03f;
                    else env = Mathf.Max(0.0f, 1.0f - (tNote2 - 0.03f) / 0.70f);
                }

                float wave = Mathf.Sin(2.0f * Mathf.PI * freq * t) * 0.60f
                           + Mathf.Sin(2.0f * Mathf.PI * freq * 2.0f * t) * 0.25f
                           + Mathf.Sin(2.0f * Mathf.PI * freq * 3.0f * t) * 0.15f;

                samples[i] = wave * env * 0.75f;
            }

            _proceduralAlertClip = AudioClip.Create("UnderAttackHorn_Procedural", totalSamples, 1, sampleRate, false);
            _proceduralAlertClip.SetData(samples, 0);
            return _proceduralAlertClip;
        }

        /// <summary>
        /// Centers camera on the latest attack position and marks that sector acknowledged.
        /// </summary>
        public void JumpToLastAlert()
        {
            if (!_lastAlertPosition.HasValue) return;

            Vector3 pos = _lastAlertPosition.Value;
            var camCtrl = FindAnyObjectByType<RTSCameraController>();
            if (camCtrl != null)
            {
                camCtrl.SetPositionInstant(new Vector3(pos.x, camCtrl.transform.position.y, pos.z));
            }

            var cluster = FindClusterNear(pos);
            if (cluster != null)
            {
                cluster.Acknowledged = true;
            }
        }
    }
}
