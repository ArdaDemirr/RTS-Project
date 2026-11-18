using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Age of Empires style adaptive Dynamic Music Service.
    /// Features:
    /// 1. State-Driven Adaptive Music Machine (Peace, Tension, Combat, Crisis, Victory).
    /// 2. Equal-Power Dual-Source Crossfader (preserves acoustic power with zero volume dips or clicks).
    /// 3. Ear Fatigue Prevention: Natural breathing pauses (silence gaps) in Peace mode where only
    ///    nature ambience breathes, breaking ear exhaustion.
    /// 4. Combat Hysteresis & Cooloff: Never cuts music abruptly; stays in combat theme during brief
    ///    skirmish pauses before gracefully stepping down to Tension and Peace.
    /// 5. Thematic Bridging: Connects "Forward!" (Theme 3) directly to "The Battle Begins" (Theme 2)
    ///    and "Boss Battle" (Theme 4) upon combat escalation.
    /// 6. Subtle Volume Calibration: Calibrated for RTS gameplay so music sits warmly under sound effects.
    /// </summary>
    [DisallowMultipleComponent]
    public class MusicService : MonoBehaviour
    {
        private static MusicService _instance;
        public static MusicService Instance => _instance;

        [Header("Master Settings")]
        [Range(0f, 1f)]
        [SerializeField] private float masterVolume = 0.65f;
        [SerializeField] private bool musicEnabled = true;
        [SerializeField] private bool autoDirectorEnabled = true;
        [SerializeField] private bool enableDebugHotkeys = true;

        [Header("Runtime Debug State (View in Inspector)")]
        [SerializeField] private string debugCurrentClip = "None";
        [SerializeField] private MusicMood debugCurrentMood = MusicMood.Peace;
        [SerializeField] private float debugCurrentVolume = 0f;
        [SerializeField] private bool debugInBreathingPause = false;
        [SerializeField] private bool debugIsForced = false;

        [Header("Mood Volume Levels (AoE Style Dynamic Range)")]
        [Range(0f, 1f)]
        [SerializeField] private float peaceVolume = 0.18f;
        [Range(0f, 1f)]
        [SerializeField] private float tensionVolume = 0.25f;
        [Range(0f, 1f)]
        [SerializeField] private float combatVolume = 0.36f;
        [Range(0f, 1f)]
        [SerializeField] private float crisisVolume = 0.40f;
        [Range(0f, 1f)]
        [SerializeField] private float victoryVolume = 0.42f;

        [Header("Timing & Transition")]
        [Tooltip("Crossfade duration between tracks in seconds")]
        [SerializeField] private float crossfadeDuration = 2.8f;
        [Tooltip("Hold time in combat mode after the last attack/damage before dropping mood")]
        [SerializeField] private float combatHoldDuration = 6.0f;
        [Tooltip("Hold time in tension mode before returning to peace")]
        [SerializeField] private float tensionHoldDuration = 5.0f;
        [Tooltip("Minimum breathing pause between peace tracks in seconds (where only ambience plays)")]
        [SerializeField] private float peaceBreathingPauseMin = 14.0f;
        [Tooltip("Maximum breathing pause between peace tracks in seconds")]
        [SerializeField] private float peaceBreathingPauseMax = 28.0f;

        // Dual AudioSources for equal-power crossfading
        private AudioSource _sourceA;
        private AudioSource _sourceB;
        private AudioSource _activeSource;
        private AudioSource _fadingSource;

        // Runtime states
        private MusicMood _currentMood = MusicMood.Peace;
        private MusicMood _forcedMood = MusicMood.Peace;
        private bool _isForcedMood = false;
        private float _forcedMoodTimer = 0f;

        private float _crossfadeTimer = 0f;
        private bool _isCrossfading = false;
        private float _lastCombatEventTime = -999f;
        private float _lastTensionEventTime = -999f;
        private float _breathingPauseTimer = 0f;
        private bool _isBreathingPause = false;
        private float _nextScanTime = 0f;

        private AudioClip _lastPlayedClip;
        private System.Random _random = new System.Random();

        // Public getters for testing, HUD and debug inspect
        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool MusicEnabled { get => musicEnabled; set => musicEnabled = value; }
        public bool AutoDirectorEnabled { get => autoDirectorEnabled; set => autoDirectorEnabled = value; }
        public MusicMood CurrentMood => _currentMood;
        public bool IsCrossfading => _isCrossfading;
        public bool IsBreathingPause => _isBreathingPause;
        public AudioClip CurrentClip => _activeSource != null ? _activeSource.clip : null;
        public float ActiveSourceVolume => _activeSource != null ? _activeSource.volume : 0f;
        public float FadingSourceVolume => _fadingSource != null ? _fadingSource.volume : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (_instance == null)
            {
                var existing = FindAnyObjectByType<MusicService>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var go = new GameObject("[MusicService]");
                    _instance = go.AddComponent<MusicService>();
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

            _sourceA = gameObject.AddComponent<AudioSource>();
            _sourceB = gameObject.AddComponent<AudioSource>();

            ConfigureAudioSource(_sourceA);
            ConfigureAudioSource(_sourceB);

            _activeSource = _sourceA;
            _fadingSource = _sourceB;
        }

        private void ConfigureAudioSource(AudioSource src)
        {
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0.0f; // Pure stereo 2D music bed
            src.priority = 10;       // High priority, never stolen by SFX
            src.volume = 0.0f;
        }

        private void Start()
        {
            // Start the musical journey in Peace mode
            _currentMood = MusicMood.Peace;
            PlayTrackForMood(MusicMood.Peace, immediate: false);
        }

        private void Update()
        {
            if (!musicEnabled)
            {
                if (_sourceA.isPlaying) _sourceA.Stop();
                if (_sourceB.isPlaying) _sourceB.Stop();
                return;
            }

            // Forced mood timer check (for debug or scripted cutscenes)
            if (_isForcedMood && _forcedMoodTimer > 0f)
            {
                _forcedMoodTimer -= Time.deltaTime;
                if (_forcedMoodTimer <= 0f)
                {
                    _isForcedMood = false;
                }
            }

            // Auto-director scans gameplay telemetry every 0.4s
            if (autoDirectorEnabled && !_isForcedMood && Time.time >= _nextScanTime)
            {
                _nextScanTime = Time.time + 0.4f;
                EvaluateGameMood();
            }

            // Handle crossfade progression
            if (_isCrossfading)
            {
                UpdateCrossfade();
            }
            else
            {
                // Maintain active track volume scaled to current mood
                float targetVol = GetTargetVolumeForMood(_currentMood) * masterVolume;
                if (_activeSource != null && _activeSource.isPlaying)
                {
                    _activeSource.volume = Mathf.MoveTowards(_activeSource.volume, targetVol, Time.deltaTime * 0.5f);
                }
            }

            // Check track end / loop / breathing intervals
            CheckTrackProgression();

            // Debug hotkeys: F5=Peace, F6=Tension, F7=Combat, F8=Crisis, F9=Victory, F10=Skip, F11=Auto
            HandleDebugHotkeys();

            // Update inspector debug displays
            debugCurrentClip = _activeSource != null && _activeSource.clip != null ? _activeSource.clip.name : "None";
            debugCurrentMood = _currentMood;
            debugCurrentVolume = _activeSource != null ? _activeSource.volume : 0f;
            debugInBreathingPause = _isBreathingPause;
            debugIsForced = _isForcedMood;
        }

        private void HandleDebugHotkeys()
        {
            if (!enableDebugHotkeys) return;

            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F5 -> Force Peace");
                ForceMood(MusicMood.Peace);
            }
            else if (keyboard.f6Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F6 -> Force Tension");
                ForceMood(MusicMood.Tension);
            }
            else if (keyboard.f7Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F7 -> Force Combat");
                ForceMood(MusicMood.Combat);
            }
            else if (keyboard.f8Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F8 -> Force Crisis");
                ForceMood(MusicMood.Crisis);
            }
            else if (keyboard.f9Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F9 -> Force Victory");
                ForceMood(MusicMood.Victory);
            }
            else if (keyboard.f10Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F10 -> Skip to Next Track");
                SkipToNextTrack();
            }
            else if (keyboard.f11Key.wasPressedThisFrame)
            {
                Debug.Log("[MusicService] Debug Hotkey: F11 -> Revert to Auto Director");
                ClearForcedMood();
            }
        }

        public void SkipToNextTrack()
        {
            _isBreathingPause = false;
            _breathingPauseTimer = 0f;
            PlayTrackForMood(_currentMood, immediate: false);
        }

        /// <summary>
        /// Evaluates active gameplay telemetry (units in combat, damage taken, military movement).
        /// </summary>
        private void EvaluateGameMood()
        {
            PlayerSlot localSlot = GameAuthority.LocalSlot;
            int attackingUnits = 0;
            int damagedRecently = 0;
            bool townCenterInDanger = false;
            int burningBuildings = 0;
            bool militaryMarching = false;

            var allUnits = FindObjectsByType<Unit>(FindObjectsSortMode.None);
            for (int i = 0; i < allUnits.Length; i++)
            {
                var u = allUnits[i];
                if (u == null || u.IsDead) continue;

                if (u.Owner == localSlot)
                {
                    // Check active combat
                    if (u.TryGetComponent<UnitCombat>(out var combat))
                    {
                        if (combat.TargetUnit != null || combat.TargetBuilding != null)
                        {
                            attackingUnits++;
                        }
                    }

                    // Check military movement (Tension)
                    if (u.Role != UnitRole.Worker && u.TryGetComponent<UnitMovement>(out var mov) && mov.IsMoving)
                    {
                        militaryMarching = true;
                    }
                }
                else
                {
                    // If enemy is currently attacking our units
                    if (u.TryGetComponent<UnitCombat>(out var combat))
                    {
                        if (combat.TargetUnit != null && combat.TargetUnit.Owner == localSlot)
                        {
                            damagedRecently++;
                        }
                    }
                }
            }

            // Check buildings under attack / burning
            var allBuildings = FindObjectsByType<Building>(FindObjectsSortMode.None);
            for (int i = 0; i < allBuildings.Length; i++)
            {
                var b = allBuildings[i];
                if (b == null || b.Owner != localSlot || b.IsDead) continue;

                float hpRatio = (float)b.CurrentHp / Mathf.Max(1, b.MaxHp);
                if (hpRatio < 0.45f)
                {
                    burningBuildings++;
                    if (b.CanonicalBuildingId == "town_center")
                    {
                        townCenterInDanger = true;
                    }
                }
            }

            // Decide new mood based on pure telemetry
            MusicMood evaluated = ComputeDynamicMood(
                attackingUnits: attackingUnits,
                damagedRecently: damagedRecently,
                burningBuildings: burningBuildings,
                townCenterInDanger: townCenterInDanger,
                militaryMarching: militaryMarching,
                currentTime: Time.time,
                lastCombatTime: _lastCombatEventTime,
                lastTensionTime: _lastTensionEventTime,
                combatHoldDuration: combatHoldDuration,
                tensionHoldDuration: tensionHoldDuration
            );

            if (attackingUnits > 0 || damagedRecently > 0)
            {
                _lastCombatEventTime = Time.time;
            }
            if (militaryMarching)
            {
                _lastTensionEventTime = Time.time;
            }

            if (evaluated != _currentMood)
            {
                SetMood(evaluated);
            }
        }

        /// <summary>
        /// Pure function calculating dynamic mood based on game telemetry.
        /// </summary>
        public static MusicMood ComputeDynamicMood(
            int attackingUnits,
            int damagedRecently,
            int burningBuildings,
            bool townCenterInDanger,
            bool militaryMarching,
            float currentTime,
            float lastCombatTime,
            float lastTensionTime,
            float combatHoldDuration = 6.0f,
            float tensionHoldDuration = 5.0f)
        {
            // 1. Crisis: Town center heavily damaged or multiple burning structures
            if (townCenterInDanger || burningBuildings >= 2)
            {
                return MusicMood.Crisis;
            }

            // 2. Active Combat: Attacking units or incoming damage
            if (attackingUnits > 0 || damagedRecently > 0)
            {
                return MusicMood.Combat;
            }

            // 3. Combat Hold (Hysteresis): Hold combat mood for a short window after battle
            if (currentTime - lastCombatTime < combatHoldDuration)
            {
                return MusicMood.Combat;
            }

            // 4. Tension: Military units on the march or recently in combat
            if (militaryMarching || (currentTime - lastCombatTime < combatHoldDuration + tensionHoldDuration))
            {
                return MusicMood.Tension;
            }

            // 5. Calm: Economy, gathering, building
            return MusicMood.Peace;
        }

        /// <summary>
        /// Transitions to a new mood with appropriate audio track and crossfade.
        /// </summary>
        public void SetMood(MusicMood newMood)
        {
            if (_currentMood == newMood && !_isBreathingPause) return;

            MusicMood oldMood = _currentMood;
            _currentMood = newMood;

            // If we were in a breathing pause and tension/combat breaks out, wake up immediately!
            if (_isBreathingPause)
            {
                _isBreathingPause = false;
                _breathingPauseTimer = 0f;
            }

            // Dynamic Acoustic Transition: Automatically finds the best acoustic partner
            // across waveforms, tempo, and instrumentation families (zero hardcoded exceptions)
            AudioClip preferredClip = null;
            if (_activeSource != null && _activeSource.clip != null && MusicCatalog.Instance != null)
            {
                preferredClip = MusicCatalog.Instance.GetAcousticTransitionClip(_activeSource.clip, newMood);
            }

            PlayTrackForMood(newMood, immediate: false, preferredClip: preferredClip);
        }

        /// <summary>
        /// Plays a track suited for the specified mood using equal-power crossfading.
        /// </summary>
        public void PlayTrackForMood(MusicMood mood, bool immediate = false, AudioClip preferredClip = null)
        {
            var catalog = MusicCatalog.Instance;
            if (catalog == null) return;

            AudioClip nextClip = preferredClip;
            if (nextClip == null)
            {
                var clips = catalog.GetClipsForMood(mood);
                if (clips.Length == 0) return;

                // Pick next track, avoiding playing the exact same track twice in a row if possible
                var candidates = new List<AudioClip>(clips);
                if (candidates.Count > 1 && _lastPlayedClip != null)
                {
                    candidates.Remove(_lastPlayedClip);
                }
                nextClip = candidates[_random.Next(candidates.Count)];
            }

            if (nextClip == null) return;

            _lastPlayedClip = nextClip;
            StartCrossfade(nextClip, immediate);
        }

        /// <summary>
        /// Initiates an equal-power crossfade to the next clip.
        /// </summary>
        private void StartCrossfade(AudioClip nextClip, bool immediate)
        {
            if (immediate)
            {
                _isCrossfading = false;
                if (_fadingSource != null) _fadingSource.Stop();

                _activeSource.clip = nextClip;
                _activeSource.loop = IsSeamlessLoopTrack(nextClip);
                _activeSource.time = 0f;
                _activeSource.volume = GetTargetVolumeForMood(_currentMood) * masterVolume;
                _activeSource.Play();
                return;
            }

            // Swap active and fading sources
            var temp = _activeSource;
            _activeSource = _fadingSource;
            _fadingSource = temp;

            _activeSource.clip = nextClip;
            _activeSource.loop = IsSeamlessLoopTrack(nextClip);
            _activeSource.time = 0f;
            _activeSource.volume = 0f;
            _activeSource.Play();

            _crossfadeTimer = 0f;
            _isCrossfading = true;
        }

        private void UpdateCrossfade()
        {
            _crossfadeTimer += Time.deltaTime;
            float t = Mathf.Clamp01(_crossfadeTimer / Mathf.Max(0.1f, crossfadeDuration));

            CalculateCrossfadeVolumes(
                t: t,
                targetVolume: GetTargetVolumeForMood(_currentMood) * masterVolume,
                out float activeVol,
                out float fadingVol
            );

            if (_activeSource != null) _activeSource.volume = activeVol;
            if (_fadingSource != null) _fadingSource.volume = fadingVol;

            if (t >= 1.0f)
            {
                _isCrossfading = false;
                if (_fadingSource != null)
                {
                    _fadingSource.Stop();
                    _fadingSource.volume = 0f;
                }
            }
        }

        /// <summary>
        /// Equal-power sinusoidal crossfade calculation.
        /// Guarantees perceived acoustic volume remains smooth and stable during transition.
        /// </summary>
        public static void CalculateCrossfadeVolumes(float t, float targetVolume, out float activeVolume, out float fadingVolume)
        {
            float clampedT = Mathf.Clamp01(t);
            float angle = clampedT * (Mathf.PI * 0.5f);
            activeVolume = Mathf.Sin(angle) * targetVolume;
            fadingVolume = Mathf.Cos(angle) * targetVolume;
        }

        /// <summary>
        /// Checks when the current track is approaching its tail or finishing,
        /// handling seamless looping, track progression, or AoE breathing pauses.
        /// </summary>
        private void CheckTrackProgression()
        {
            if (_isBreathingPause)
            {
                _breathingPauseTimer -= Time.deltaTime;
                if (_breathingPauseTimer <= 0f)
                {
                    _isBreathingPause = false;
                    PlayTrackForMood(_currentMood, immediate: false);
                }
                return;
            }

            if (_activeSource == null || _activeSource.clip == null || !_activeSource.isPlaying) return;

            // Non-loop tracks approaching their outro
            if (!_activeSource.loop)
            {
                float remainingTime = _activeSource.clip.length - _activeSource.time;

                // When 3.2 seconds remain before the clip ends, prepare the next transition
                if (remainingTime <= crossfadeDuration + 0.5f && !_isCrossfading)
                {
                    if (_currentMood == MusicMood.Peace)
                    {
                        // Enter Age of Empires natural breathing pause where nature ambience shines!
                        _isBreathingPause = true;
                        _breathingPauseTimer = UnityEngine.Random.Range(peaceBreathingPauseMin, peaceBreathingPauseMax);
                        StartCrossfadeToSilence();
                    }
                    else
                    {
                        // In Tension or Combat, consult the acoustic transition matrix for progression
                        AudioClip nextClip = null;
                        if (_activeSource != null && _activeSource.clip != null && MusicCatalog.Instance != null)
                        {
                            nextClip = MusicCatalog.Instance.GetAcousticTransitionClip(_activeSource.clip, _currentMood);
                        }
                        PlayTrackForMood(_currentMood, immediate: false, preferredClip: nextClip);
                    }
                }
            }
        }

        private void StartCrossfadeToSilence()
        {
            // Gently fade out active source
            var temp = _activeSource;
            _activeSource = _fadingSource;
            _fadingSource = temp;

            _crossfadeTimer = 0f;
            _isCrossfading = true;
        }

        /// <summary>
        /// Identifies tracks designated as continuous seamless combat/tension loops.
        /// </summary>
        public static bool IsSeamlessLoopTrack(AudioClip clip)
        {
            if (clip == null) return false;
            string name = clip.name;
            return name.Contains("Loop") || name.Contains("loop");
        }

        public float GetTargetVolumeForMood(MusicMood mood)
        {
            switch (mood)
            {
                case MusicMood.Peace: return peaceVolume;
                case MusicMood.Tension: return tensionVolume;
                case MusicMood.Combat: return combatVolume;
                case MusicMood.Crisis: return crisisVolume;
                case MusicMood.Victory: return victoryVolume;
                default: return peaceVolume;
            }
        }

        // --- Debug & Testing Controls ---

        public void ForceMood(MusicMood mood, float duration = -1f)
        {
            _isForcedMood = true;
            _forcedMood = mood;
            _forcedMoodTimer = duration;
            SetMood(mood);
        }

        public void ClearForcedMood()
        {
            _isForcedMood = false;
            _forcedMoodTimer = 0f;
        }

        public void PlaySpecificTrack(AudioClip clip, bool immediate = false)
        {
            if (clip == null) return;
            _lastPlayedClip = clip;
            StartCrossfade(clip, immediate);
        }

        [ContextMenu("Debug: Force Peace (F5)")]
        private void CtxForcePeace() => ForceMood(MusicMood.Peace);

        [ContextMenu("Debug: Force Tension (F6)")]
        private void CtxForceTension() => ForceMood(MusicMood.Tension);

        [ContextMenu("Debug: Force Combat (F7)")]
        private void CtxForceCombat() => ForceMood(MusicMood.Combat);

        [ContextMenu("Debug: Force Crisis (F8)")]
        private void CtxForceCrisis() => ForceMood(MusicMood.Crisis);

        [ContextMenu("Debug: Force Victory (F9)")]
        private void CtxForceVictory() => ForceMood(MusicMood.Victory);

        [ContextMenu("Debug: Skip To Next Track (F10)")]
        private void CtxSkipTrack() => SkipToNextTrack();

        [ContextMenu("Debug: Resume Auto Director (F11)")]
        private void CtxResumeAuto() => ClearForcedMood();
    }
}
