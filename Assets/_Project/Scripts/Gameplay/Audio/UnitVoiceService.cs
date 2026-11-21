using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Comprehensive Unit Voice Service:
    /// Applies male voice lines (Voices - Essentials) to all humanoid units across all gameplay states:
    /// - Selection: Affirmative nod and acknowledgment ("Mhm", "Yes").
    /// - Move Order: Movement confirmation nods.
    /// - Attack Order: Aggressive battle shouts and war cries.
    /// - Taking Damage / Hit: Grunts of physical impact.
    /// - Death: Agonized cries and pain groans.
    /// - Gathering / Building: Physical labor and exertion grunts.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitVoiceService : MonoBehaviour
    {
        private static UnitVoiceService _instance;
        public static UnitVoiceService Instance => _instance;

        [Header("Master Settings")]
        [Range(0f, 1f)]
        [SerializeField] private float masterVolume = 0.75f;
        [SerializeField] private bool voiceEnabled = true;

        [Header("Cooldowns (Seconds)")]
        [SerializeField] private float attackCooldown = 0.35f;
        [SerializeField] private float hitCooldown = 0.12f;
        [SerializeField] private float deathCooldown = 0.15f;

        private AudioSource[] _voicePool;
        private int _poolIndex = 0;
        private const int PoolSize = 6;

        private float _lastAttackTime = -999f;
        private float _lastHitTime = -999f;
        private float _lastDeathTime = -999f;

        private Selectable _lastPrimarySelected;

        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool VoiceEnabled { get => voiceEnabled; set => voiceEnabled = value; }

        public static bool IsHumanUnit(Unit u)
        {
            if (u == null) return false;
            // Exclude wild animals
            return u.Role != UnitRole.Animal && u.Role != UnitRole.Beast && u.UnitId != "deer" && u.UnitId != "wolf" && u.UnitId != "boar";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (_instance == null)
            {
                var existing = FindAnyObjectByType<UnitVoiceService>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var go = new GameObject("[UnitVoiceService]");
                    _instance = go.AddComponent<UnitVoiceService>();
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

            _voicePool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f; // Clear audible 2D HUD/Order voice
                _voicePool[i] = src;
            }
        }

        private void OnEnable()
        {
            CommandBus.OnResult += HandleCommandResult;
            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
        }

        private void OnDisable()
        {
            CommandBus.OnResult -= HandleCommandResult;
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            PollSelection();
        }

        private void PollSelection()
        {
            var selMgr = SelectionManager.Instance;
            if (selMgr == null) return;

            var primary = selMgr.PrimarySelected;
            if (primary != _lastPrimarySelected)
            {
                _lastPrimarySelected = primary;
                if (primary != null && primary.TryGetComponent<Unit>(out var u))
                {
                    if (u.Owner == GameAuthority.LocalSlot && IsHumanUnit(u))
                    {
                        PlaySelectionVoice(u);
                    }
                }
            }
        }

        public void PlaySelectionVoice(Unit unit = null)
        {
            // Human voice lines for selection are reserved for custom developer voiceovers (Arda).
            // Only trigger gentle horse snort if a cavalry unit is selected.
            if (unit != null && CavalryAudioService.IsCavalry(unit) && Random.value < 0.35f)
            {
                if (CavalryAudioService.Instance != null)
                {
                    CavalryAudioService.Instance.PlayHorseNeigh(0.7f);
                }
            }
        }

        private void HandleCommandResult(GameCommand cmd, CommandResult result)
        {
            if (cmd == null || cmd.Issuer != GameAuthority.LocalSlot || !result.Ok) return;

            var catalog = SoundEffectCatalog.Instance;
            if (catalog == null) return;

            // Movement and selection voices are reserved for custom voice recordings.
            // Attack war cries (naralar) are active for aggressive combat response:
            if (cmd.Type == CommandType.Attack)
            {
                if (Time.time - _lastAttackTime >= attackCooldown)
                {
                    _lastAttackTime = Time.time;
                    AudioClip clip = catalog.GetRandomMaleAttack();
                    PlayClip(clip, 0.95f);
                }
            }
        }

        private void HandleUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (!voiceEnabled || victim == null || !IsHumanUnit(victim)) return;

            // Only trigger voices for units involved in local player actions and within earshot of the camera
            bool involvesLocal = victim.Owner == GameAuthority.LocalSlot || (attacker != null && attacker.Owner == GameAuthority.LocalSlot);
            if (!involvesLocal) return;

            if (!SoundEffectCatalog.IsWithinEarshot(victim.transform.position)) return;

            var catalog = SoundEffectCatalog.Instance;
            if (catalog == null) return;

            if (victim.IsDead)
            {
                if (Time.time - _lastDeathTime >= deathCooldown)
                {
                    _lastDeathTime = Time.time;
                    AudioClip deathClip = catalog.GetRandomMalePain();
                    SoundEffectCatalog.PlayAtPosition(deathClip, victim.transform.position, 0.95f);
                }
            }
            else
            {
                if (Time.time - _lastHitTime >= hitCooldown)
                {
                    _lastHitTime = Time.time;
                    AudioClip hitClip = catalog.GetRandomMaleHit();
                    SoundEffectCatalog.PlayAtPosition(hitClip, victim.transform.position, 0.75f);
                }
            }
        }

        private void PlayClip(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null || !voiceEnabled || masterVolume <= 0f || _voicePool == null) return;

            AudioSource src = NextSource();
            src.clip = clip;
            src.volume = Mathf.Clamp01(masterVolume * volume);
            src.pitch = pitch;
            src.Play();
        }

        private AudioSource NextSource()
        {
            for (int i = 0; i < _voicePool.Length; i++)
            {
                int idx = (_poolIndex + i) % _voicePool.Length;
                if (!_voicePool[idx].isPlaying)
                {
                    _poolIndex = (idx + 1) % _voicePool.Length;
                    return _voicePool[idx];
                }
            }

            var fallback = _voicePool[_poolIndex];
            _poolIndex = (_poolIndex + 1) % _voicePool.Length;
            return fallback;
        }
    }
}
