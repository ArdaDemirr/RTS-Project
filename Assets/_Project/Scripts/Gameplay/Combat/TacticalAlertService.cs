using System;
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

    /// <summary>
    /// Tactical Alert System (Age of Empires / RTS standard):
    /// - Detects when local player's units or buildings come under attack.
    /// - Plays a tactical battle warning horn with internal cooldown.
    /// - Triggers expanding radar shockwave pings on the circular minimap.
    /// - Allows pressing Spacebar to immediately pan the camera to the attack location.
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

        [Tooltip("Minimum seconds between audible alarm sound triggers to prevent cacophony.")]
        [SerializeField] private float soundCooldown = 5.0f;

        [Header("Alert Behavior")]
        [Tooltip("Enable Spacebar hotkey jumping camera directly to the latest attack location.")]
        [SerializeField] private bool enableSpacebarJump = true;

        // Internal State
        private AudioSource _audioSource;
        private AudioClip _proceduralAlertClip;
        private float _lastSoundPlayTime = -999f;
        private Vector3? _lastAlertPosition;

        // Public Properties & Events
        public static event Action<Vector3, AlertType> OnAlertTriggered;

        public Vector3? LastAlertPosition => _lastAlertPosition;
        public float SoundCooldown { get => soundCooldown; set => soundCooldown = value; }
        public float AlertVolume { get => alertVolume; set => alertVolume = value; }
        public bool EnableSpacebarJump { get => enableSpacebarJump; set => enableSpacebarJump = value; }
        public AudioClip CustomAlertClip { get => customAlertClip; set => customAlertClip = value; }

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

        private void Update()
        {
            // Spacebar jump to last alert (classic RTS mechanic)
            if (enableSpacebarJump && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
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
        /// Triggers an attack alert: plays alarm sound with cooldown and fires tactical alert event.
        /// </summary>
        public void TriggerAlert(Vector3 worldPos, AlertType type, GameObject target = null)
        {
            _lastAlertPosition = worldPos;

            // 1. Fire tactical event (subscribed by UI / MinimapUI)
            OnAlertTriggered?.Invoke(worldPos, type);

            // 2. Play alert sound (throttled by cooldown)
            float now = Application.isPlaying ? Time.time : 0f;
            if (now - _lastSoundPlayTime >= soundCooldown)
            {
                _lastSoundPlayTime = now;
                PlayAlertSound();
            }
        }

        public void PlayAlertSound()
        {
            EnsureAudioSource();

            AudioClip clipToPlay = customAlertClip != null ? customAlertClip : GetProceduralAlertClip();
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
        /// Centers camera on the latest attack position.
        /// </summary>
        public void JumpToLastAlert()
        {
            if (!_lastAlertPosition.HasValue) return;

            var camCtrl = FindAnyObjectByType<RTSCameraController>();
            if (camCtrl != null)
            {
                Vector3 pos = _lastAlertPosition.Value;
                camCtrl.SetPositionInstant(new Vector3(pos.x, camCtrl.transform.position.y, pos.z));
            }
        }
    }
}
