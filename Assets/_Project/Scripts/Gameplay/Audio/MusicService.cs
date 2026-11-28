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
        [SerializeField] private bool enableDebugHotkeys = true; // only honoured in Editor and development builds

        [Header("Runtime Debug State (View in Inspector)")]
        [SerializeField] private string debugCurrentClip = "None";
        [SerializeField] private MusicMood debugCurrentMood = MusicMood.Peace;
        [SerializeField] private float debugCurrentVolume = 0f;
        [SerializeField] private bool debugInBreathingPause = false;
        [SerializeField] private bool debugIsForced = false;

        [Header("Timing & Blending Tuning")]
        [Tooltip("Crossfade duration when transitioning between gameplay moods (e.g. Peace to Combat)")]
        [SerializeField] private float moodCrossfadeDuration = 3.2f;
        [Tooltip("Lush crossfade duration when a track naturally blends into the next track")]
        [SerializeField] private float trackEndCrossfadeDuration = 5.5f;
        [Tooltip("Seconds before clip end to initiate the next track crossfade while music is still rich")]
        [SerializeField] private float trackEndLeadTime = 6.5f;
        [Tooltip("Distance threshold in meters to consider an enemy military unit as a tension threat")]
        [SerializeField] private float enemyThreatProximity = 24.0f;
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
        private float _activeCrossfadeDuration = 3.2f;
        private float _fadingSourceStartVolume = 0f;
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

        private void OnEnable()
        {
            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
            Building.OnAnyBuildingDamaged += HandleBuildingDamaged;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
            Building.OnAnyBuildingDamaged -= HandleBuildingDamaged;
        }

        private void HandleUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (victim == null || damage <= 0) return;
            // Unexpected ambush / damage on our units immediately triggers Combat
            if (victim.Owner == GameAuthority.LocalSlot)
            {
                _lastCombatEventTime = Time.time;
                if (autoDirectorEnabled && !_isForcedMood)
                {
                    if (_currentMood != MusicMood.Combat && _currentMood != MusicMood.Crisis)
                    {
                        SetMood(MusicMood.Combat);
                    }
                }
            }
        }

        private void HandleBuildingDamaged(Building building, int damage)
        {
            if (building == null || damage <= 0) return;
            // Unexpected damage on our buildings immediately triggers Combat
            if (building.Owner == GameAuthority.LocalSlot)
            {
                _lastCombatEventTime = Time.time;
                if (autoDirectorEnabled && !_isForcedMood)
                {
                    if (_currentMood != MusicMood.Combat && _currentMood != MusicMood.Crisis)
                    {
                        SetMood(MusicMood.Combat);
                    }
                }
            }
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
                float targetVol = GetTargetVolume(_activeSource != null ? _activeSource.clip : null);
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
            if (!enableDebugHotkeys || !(Application.isEditor || Debug.isDebugBuild)) return;

            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || TextInputFocus.IsTyping) return;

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
        /// Evaluates active gameplay telemetry.
        /// Age of Empires standard:
        /// - Normal movement of workers or military across base = PEACE.
        /// - Explicit attack orders closing distance or enemy spotted nearby = TENSION.
        /// - Actively striking weapons, projectiles clashing, or taking damage = COMBAT.
        /// - Town Center < 45% HP or multiple burning structures = CRISIS.
        /// </summary>
        private void EvaluateGameMood()
        {
            PlayerSlot localSlot = GameAuthority.LocalSlot;
            int attackingUnits = 0;
            int damagedRecently = 0;
            bool townCenterInDanger = false;
            int burningBuildings = 0;
            bool hasTensionThreat = false;

            var allUnits = FindObjectsByType<Unit>(FindObjectsSortMode.None);
            var localMilitary = new List<Unit>();
            var enemyMilitary = new List<Unit>();

            for (int i = 0; i < allUnits.Length; i++)
            {
                var u = allUnits[i];
                if (u == null || u.IsDead) continue;

                if (u.Owner == localSlot)
                {
                    // Check active combat vs attack orders
                    if (u.TryGetComponent<UnitCombat>(out var combat))
                    {
                        // Active melee/ranged attack striking = COMBAT
                        if (combat.IsAttacking)
                        {
                            attackingUnits++;
                        }
                        // Explicit attack order issued (marching to engage target) = TENSION
                        else if ((combat.TargetUnit != null || combat.TargetBuilding != null) &&
                                 u.TryGetComponent<UnitMovement>(out var mov) && mov.IsMoving)
                        {
                            hasTensionThreat = true;
                        }
                    }

                    if (u.Role != UnitRole.Worker && u.Role != UnitRole.Animal)
                    {
                        localMilitary.Add(u);
                    }
                }
                else if (u.Owner != PlayerSlot.None && u.Role != UnitRole.Animal)
                {
                    enemyMilitary.Add(u);

                    // If enemy is currently attacking our units
                    if (u.TryGetComponent<UnitCombat>(out var combat) && combat.IsAttacking)
                    {
                        if (combat.TargetUnit != null && combat.TargetUnit.Owner == localSlot)
                        {
                            damagedRecently++;
                        }
                    }
                }
            }

            // Visual proximity check: if enemy military is spotted within visual threat range of our military
            if (!hasTensionThreat && localMilitary.Count > 0 && enemyMilitary.Count > 0)
            {
                float threatDistSqr = enemyThreatProximity * enemyThreatProximity;
                for (int m = 0; m < localMilitary.Count; m++)
                {
                    Vector3 myPos = localMilitary[m].transform.position;
                    for (int e = 0; e < enemyMilitary.Count; e++)
                    {
                        if ((enemyMilitary[e].transform.position - myPos).sqrMagnitude <= threatDistSqr)
                        {
                            hasTensionThreat = true;
                            break;
                        }
                    }
                    if (hasTensionThreat) break;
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
                hasTensionThreat: hasTensionThreat,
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
            if (hasTensionThreat)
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
            bool hasTensionThreat,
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

            // 4. Tension: Explicit attack march, nearby enemy scouting alert, or stepping down from combat
            if (hasTensionThreat || (currentTime - lastCombatTime < combatHoldDuration + tensionHoldDuration))
            {
                return MusicMood.Tension;
            }

            // 5. Calm: Economy, gathering, building, peaceful unit movement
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
        public void PlayTrackForMood(MusicMood mood, bool immediate = false, AudioClip preferredClip = null, float duration = -1f)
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
            StartCrossfade(nextClip, immediate, duration);
        }

        /// <summary>
        /// Initiates an equal-power crossfade to the next clip with smooth acoustic blending.
        /// </summary>
        private void StartCrossfade(AudioClip nextClip, bool immediate = false, float duration = -1f)
        {
            float targetDuration = duration > 0f ? duration : moodCrossfadeDuration;

            if (immediate)
            {
                _isCrossfading = false;
                if (_fadingSource != null)
                {
                    _fadingSource.Stop();
                    _fadingSource.volume = 0f;
                }

                _activeSource.clip = nextClip;
                _activeSource.loop = IsSeamlessLoopTrack(nextClip);
                _activeSource.time = 0f;
                _activeSource.volume = GetTargetVolume(nextClip);
                _activeSource.Play();
                return;
            }

            // Smoothly capture the exact current volume of the outgoing track to avoid volume jumps
            _fadingSourceStartVolume = _activeSource != null && _activeSource.isPlaying ? _activeSource.volume : 0f;

            // Swap active and fading sources
            var temp = _activeSource;
            _activeSource = _fadingSource;
            _fadingSource = temp;

            _activeSource.clip = nextClip;
            _activeSource.loop = IsSeamlessLoopTrack(nextClip);
            _activeSource.time = 0f;
            _activeSource.volume = 0f;
            _activeSource.Play();

            _activeCrossfadeDuration = targetDuration;
            _crossfadeTimer = 0f;
            _isCrossfading = true;
        }

        private void UpdateCrossfade()
        {
            _crossfadeTimer += Time.deltaTime;
            float t = Mathf.Clamp01(_crossfadeTimer / Mathf.Max(0.1f, _activeCrossfadeDuration));

            float targetVol = GetTargetVolume(_activeSource != null ? _activeSource.clip : null);

            CalculateSmoothCrossfadeVolumes(
                t: t,
                targetVolume: targetVol,
                outgoingStartVolume: _fadingSourceStartVolume,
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
        /// Smooth equal-power crossfade with independent outgoing start volume.
        /// Prevents volume popping when transitioning from quiet to loud tracks.
        /// </summary>
        public static void CalculateSmoothCrossfadeVolumes(
            float t,
            float targetVolume,
            float outgoingStartVolume,
            out float activeVolume,
            out float fadingVolume)
        {
            float clampedT = Mathf.Clamp01(t);
            float angle = clampedT * (Mathf.PI * 0.5f);
            activeVolume = Mathf.Sin(angle) * targetVolume;
            fadingVolume = Mathf.Cos(angle) * outgoingStartVolume;
        }

        /// <summary>
        /// Equal-power sinusoidal crossfade calculation (symmetric target).
        /// </summary>
        public static void CalculateCrossfadeVolumes(float t, float targetVolume, out float activeVolume, out float fadingVolume)
        {
            CalculateSmoothCrossfadeVolumes(t, targetVolume, targetVolume, out activeVolume, out fadingVolume);
        }

        /// <summary>
        /// Checks when the current track is approaching its tail or finishing,
        /// initiating lush DJ-style musical crossfades before the song fades to dead silence.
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

                // When 6.5s remain before the clip ends (while music is still audible and rich), start blending!
                if (remainingTime <= trackEndLeadTime && !_isCrossfading)
                {
                    if (_currentMood == MusicMood.Peace)
                    {
                        // Gently fade out into natural ambience breathing pause (5.0s lush fadeout)
                        _isBreathingPause = true;
                        _breathingPauseTimer = UnityEngine.Random.Range(peaceBreathingPauseMin, peaceBreathingPauseMax);
                        StartCrossfadeToSilence(duration: 5.0f);
                    }
                    else
                    {
                        // In Tension or Combat, seamlessly weave the next track into the outro (5.5s blend)
                        AudioClip nextClip = null;
                        if (MusicCatalog.Instance != null)
                        {
                            nextClip = MusicCatalog.Instance.GetAcousticTransitionClip(_activeSource.clip, _currentMood);
                        }
                        PlayTrackForMood(_currentMood, immediate: false, preferredClip: nextClip, duration: trackEndCrossfadeDuration);
                    }
                }
            }
        }

        private void StartCrossfadeToSilence(float duration = 4.5f)
        {
            _fadingSourceStartVolume = _activeSource != null && _activeSource.isPlaying ? _activeSource.volume : 0f;

            var temp = _activeSource;
            _activeSource = _fadingSource;
            _fadingSource = temp;

            if (_activeSource != null)
            {
                _activeSource.clip = null;
                _activeSource.volume = 0f;
            }

            _activeCrossfadeDuration = duration;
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

        /// <summary>Per-mood music level from code (MusicLevels), so scene-serialized values can never skew the balance.</summary>
        public float GetTargetVolumeForMood(MusicMood mood) => MusicLevels.MoodLevel(mood);

        private readonly Dictionary<AudioClip, float> _trackGain = new Dictionary<AudioClip, float>();

        /// <summary>Final source volume: mood level x user master x per-track loudness normalisation.</summary>
        private float GetTargetVolume(AudioClip clip)
        {
            return MusicLevels.FinalVolume(_currentMood, masterVolume, GetTrackGain(clip));
        }

        private float GetTrackGain(AudioClip clip)
        {
            if (clip == null) return 1f;
            if (_trackGain.TryGetValue(clip, out float g)) return g;
            g = 1f;
            try
            {
                if (clip.loadState == AudioDataLoadState.Loaded && clip.samples > 0)
                {
                    int ch = Mathf.Max(1, clip.channels);
                    int window = Mathf.Min(clip.samples, clip.frequency * MusicLevels.AnalysisSeconds);
                    int start = Mathf.Clamp(clip.samples / 4, 0, clip.samples - window);
                    var data = new float[window * ch];
                    if (clip.GetData(data, start)) g = MusicLevels.TrackGainFromSamples(data);
                }
            }
            catch (Exception) { g = 1f; }
            _trackGain[clip] = g;
            return g;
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

    /// <summary>Pure music loudness maths (EditMode-testable): narrow mood range plus per-track RMS normalisation.</summary>
    public static class MusicLevels
    {
        // moods sit within ~3 dB of each other so music never swings from inaudible to louder than the SFX
        public const float Peace = 0.30f, Tension = 0.32f, Combat = 0.36f, Crisis = 0.38f, Victory = 0.40f;
        /// <summary>RMS every track is steered toward (about -19 dBFS).</summary>
        public const float TargetRms = 0.11f;
        public const float MinTrackGain = 0.55f, MaxTrackGain = 1.6f;
        public const int AnalysisSeconds = 10;
        public const float MaxVolume = 0.5f;

        public static float MoodLevel(MusicMood mood)
        {
            switch (mood)
            {
                case MusicMood.Tension: return Tension;
                case MusicMood.Combat: return Combat;
                case MusicMood.Crisis: return Crisis;
                case MusicMood.Victory: return Victory;
                default: return Peace;
            }
        }

        public static float GainForRms(float rms)
        {
            if (!(rms > 1e-4f)) return 1f; // silent or invalid window: leave untouched
            return Mathf.Clamp(TargetRms / rms, MinTrackGain, MaxTrackGain);
        }

        public static float TrackGainFromSamples(float[] samples)
        {
            if (samples == null || samples.Length == 0) return 1f;
            double sum = 0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
            return GainForRms((float)System.Math.Sqrt(sum / samples.Length));
        }

        public static float FinalVolume(MusicMood mood, float master, float trackGain)
            => Mathf.Clamp(MoodLevel(mood) * Mathf.Clamp01(master) * trackGain, 0f, MaxVolume);
    }
}
