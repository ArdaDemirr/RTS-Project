using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Per-sound rate limiter so 30 units hitting at once do not stack into noise. Pure logic (testable).
    /// </summary>
    public class SfxCooldown
    {
        readonly float[] _last;

        public SfxCooldown()
        {
            _last = new float[SfxSynth.IdCount];
            Reset();
        }

        public void Reset()
        {
            for (int i = 0; i < _last.Length; i++) _last[i] = float.NegativeInfinity;
        }

        public static float Interval(SfxId id)
        {
            switch (id)
            {
                case SfxId.Select: return 0.06f;
                case SfxId.MoveAck: return 0.25f;
                case SfxId.AttackAck: return 0.25f;
                case SfxId.Hit: return 0.09f;
                case SfxId.Death: return 0.12f;
                case SfxId.BuildPlaced: return 0.15f;
                case SfxId.BuildComplete: return 0.3f;
                case SfxId.UnitTrained: return 0.15f;
                case SfxId.NotEnoughResources: return 0.4f;
                case SfxId.AgeUp: return 2f;
                default: return 0.1f;
            }
        }

        /// <summary>True (and records the play) when the sound is allowed at time <paramref name="now"/>.</summary>
        public bool TryPass(SfxId id, float now)
        {
            int i = (int)id;
            if (now - _last[i] < Interval(id)) return false;
            _last[i] = now;
            return true;
        }
    }

    /// <summary>
    /// Self-bootstrapping SFX singleton: pooled 2D AudioSources, procedural clips (SfxSynth), per-sound cooldown.
    /// Hooks gameplay purely by subscribing to existing events; nothing else references this class.
    /// </summary>
    [DisallowMultipleComponent]
    public class SfxService : MonoBehaviour
    {
        const int PoolSize = 12;

        static SfxService _instance;
        public static SfxService Instance => _instance;

        [Range(0f, 1f)]
        [SerializeField] float masterVolume = 0.6f;
        [SerializeField] bool sfxEnabled = true;

        AudioSource[] _pool;
        int _next;
        readonly SfxCooldown _cooldown = new SfxCooldown();

        BuildingPlacementManager _placement;
        Object _lastPrimary;

        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool SfxEnabled { get => sfxEnabled; set => sfxEnabled = value; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _instance = null;
            SfxSynth.ClearCache();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoInitialize()
        {
            if (_instance != null) return;
            var existing = FindAnyObjectByType<SfxService>();
            if (existing != null) { _instance = existing; return; }
            var go = new GameObject("[SfxService]");
            _instance = go.AddComponent<SfxService>();
            DontDestroyOnLoad(go);
        }

        void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.loop = false;
                _pool[i] = src;
            }
        }

        void OnEnable()
        {
            CommandBus.OnResult += HandleCommandResult;
            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
            Building.OnAnyBuildingDamaged += HandleBuildingDamaged;
            TechManager.OnAgeAdvanced += HandleAgeAdvanced;
            TechManager.OnTechResearched += HandleTechResearched;
            PlayerState.OnAgeChanged += HandleAgeAdvanced;
            ProductionQueue.AnyUnitProduced += HandleUnitProduced;
            ConstructionSite.AnyConstructionCompleted += HandleConstructionCompleted;
            SelectionManager.SelectionChanged += HandleSelectionChanged;
        }

        void OnDisable()
        {
            CommandBus.OnResult -= HandleCommandResult;
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
            Building.OnAnyBuildingDamaged -= HandleBuildingDamaged;
            TechManager.OnAgeAdvanced -= HandleAgeAdvanced;
            TechManager.OnTechResearched -= HandleTechResearched;
            PlayerState.OnAgeChanged -= HandleAgeAdvanced;
            ProductionQueue.AnyUnitProduced -= HandleUnitProduced;
            ConstructionSite.AnyConstructionCompleted -= HandleConstructionCompleted;
            SelectionManager.SelectionChanged -= HandleSelectionChanged;
            Unhook();
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        void Update()
        {
            HookPlacement();
        }

        // ---- Public API ----

        public static void PlaySfx(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (_instance != null) _instance.Play(id, volume, pitch);
        }

        float _lastLocalBuzz = float.NegativeInfinity;

        /// <summary>Local "not enough resources" buzz (UI pre-check, works on clients). Suppresses the host's CommandBus buzz for 1s.</summary>
        public static void PlayNotEnoughResources()
        {
            if (_instance == null) return;
            _instance._lastLocalBuzz = Time.unscaledTime;
            _instance.Play(SfxId.NotEnoughResources);
        }

        /// <summary>
        /// False for events where Arda's sample audio already plays (or he deliberately silenced it), so the synth must not layer on top.
        /// </summary>
        public static bool IsSynthEnabled(SfxId id)
        {
            switch (id)
            {
                case SfxId.Select:    // UnitVoiceService/CavalryAudioService: selection voice silenced on purpose (horse neigh only)
                case SfxId.MoveAck:   // UnitVoiceService: move voice silenced on purpose
                case SfxId.AttackAck: // UnitVoiceService: Voice_Male_Attack war cries
                case SfxId.Hit:       // UnitVoiceService hit grunts + UnitCombat/Projectile hit samples + CavalryAudioService neigh (building hit on clients re-enabled in HandleBuildingDamaged)
                case SfxId.Death:     // UnitVoiceService: Voice_Male_Pain death cries (non-human/non-cavalry deaths re-enabled in HandleUnitDamaged)
                    return false;
                default:              // BuildPlaced, BuildComplete, UnitTrained, NotEnoughResources, AgeUp: no Arda sample
                    return true;
            }
        }

        // Exceptions to the Hit/Death gate (Arda has no sample there):
        // building hits on non-authority clients (UnitCombat/Projectile hit samples only run on the host);
        // deaths of units neither UnitVoiceService (humans) nor CavalryAudioService covers (hunt animals, beasts).
        public static bool NeedsBuildingHitSynth(bool isAuthority) => !isAuthority;
        public static bool NeedsDeathSynth(bool isHumanUnit, bool isCavalry) => !isHumanUnit && !isCavalry;

        public void Play(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (!IsSynthEnabled(id)) return;
            PlayInternal(id, volume, pitch);
        }

        void PlayInternal(SfxId id, float volume, float pitch)
        {
            if (!sfxEnabled || masterVolume <= 0f || _pool == null) return;
            if (!_cooldown.TryPass(id, Time.unscaledTime)) return;

            var src = NextSource();
            src.clip = SfxSynth.Get(id);
            src.volume = Mathf.Clamp01(masterVolume * SfxSynth.BaseGain(id) * volume);
            src.pitch = pitch * Random.Range(0.97f, 1.03f);
            src.Play();
        }

        void PlayClip(AudioClip clip, SfxId cooldownId, float volume = 1f, float pitchJitter = 0f)
        {
            if (clip == null || !sfxEnabled || masterVolume <= 0f || _pool == null) return;
            if (!_cooldown.TryPass(cooldownId, Time.unscaledTime)) return;

            var src = NextSource();
            src.clip = clip;
            src.volume = Mathf.Clamp01(masterVolume * volume);
            src.pitch = pitchJitter > 0f ? Random.Range(1f - pitchJitter, 1f + pitchJitter) : 1f;
            src.Play();
        }

        // Prefer an idle source; otherwise steal the next one round-robin.
        AudioSource NextSource()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                int idx = (_next + i) % _pool.Length;
                if (!_pool[idx].isPlaying) { _next = (idx + 1) % _pool.Length; return _pool[idx]; }
            }
            var s = _pool[_next];
            _next = (_next + 1) % _pool.Length;
            return s;
        }

        // ---- Event handlers ----

        static bool IsLocal(PlayerSlot slot) => slot == GameAuthority.LocalSlot;

        /// <summary>
        /// Pure "involves the local player" rule for a hit: the victim is ours or the attacker's owner is us. The attacker
        /// slot comes from the attacker Unit on the host, or from the replicated LastHitBy on clients; None never matches.
        /// </summary>
        public static bool InvolvesLocal(PlayerSlot victimOwner, PlayerSlot attackerSlot, PlayerSlot localSlot) =>
            localSlot != PlayerSlot.None && (victimOwner == localSlot || attackerSlot == localSlot);

        void HandleCommandResult(GameCommand cmd, CommandResult result)
        {
            if (cmd == null || !IsLocal(cmd.Issuer)) return;
            if (!result.Ok)
            {
                if (result.Code == ErrorCodes.InsufficientResources || result.Code == ErrorCodes.PopCapExceeded)
                {
                    if (Time.unscaledTime - _lastLocalBuzz > 1f) Play(SfxId.NotEnoughResources);
                }
                return;
            }
            if (cmd.Type == CommandType.Move)
            {
                // Muted on user request - right-click move command produces no sound
            }
            else if (cmd.Type == CommandType.Attack) Play(SfxId.AttackAck);
        }

        void HandleUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (victim == null) return;
            if (!InvolvesLocal(victim.Owner, Unit.AttackerSlotOf(victim, attacker), GameAuthority.LocalSlot)) return;

            // Only play if within earshot of the camera (combat sounds follow proximity)
            if (!SoundEffectCatalog.IsWithinEarshot(victim.transform.position)) return;

            // Hit stays silent (Arda); Death only for units his services do not cover.
            if (victim.IsDead && NeedsDeathSynth(UnitVoiceService.IsHumanUnit(victim), CavalryAudioService.IsCavalry(victim)))
                PlayInternal(SfxId.Death, 1f, 1f);
        }

        void HandleBuildingDamaged(Building building, int damage)
        {
            if (building == null || !InvolvesLocal(building.Owner, building.LastAttackerSlot, GameAuthority.LocalSlot)) return;
            if (!SoundEffectCatalog.IsWithinEarshot(building.transform.position)) return;

            if (NeedsBuildingHitSynth(GameAuthority.IsAuthority)) PlayInternal(SfxId.Hit, 0.8f, 0.8f);
        }

        void HandleAgeAdvanced(PlayerSlot slot, int age)
        {
            if (!IsLocal(slot) || age <= 1) return;
            var clip = SoundEffectCatalog.Instance != null ? SoundEffectCatalog.Instance.ageAdvance : null;
            if (clip != null) PlayClip(clip, SfxId.AgeUp, 0.95f, 0f);
            else Play(SfxId.AgeUp);
        }

        void HandleTechResearched(PlayerSlot slot, string techId)
        {
            if (!IsLocal(slot) || string.IsNullOrEmpty(techId)) return;
            if (techId.StartsWith("age_", System.StringComparison.OrdinalIgnoreCase)) return;

            var clip = SoundEffectCatalog.Instance != null ? SoundEffectCatalog.Instance.researchComplete : null;
            if (clip != null) PlayClip(clip, SfxId.BuildComplete, 0.85f, 0f);
        }

        void HandleBuildingPlaced(Building building)
        {
            if (building != null && IsLocal(building.Owner)) Play(SfxId.BuildPlaced);
        }

        void HandleConstructionCompleted(ConstructionSite site)
        {
            if (site == null) return;
            var b = site.GetComponent<Building>();
            if (b == null || IsLocal(b.Owner)) Play(SfxId.BuildComplete);
        }

        void HandleUnitProduced(Building producer, Unit unit)
        {
            if (unit == null || !IsLocal(unit.Owner)) return;
            var cat = SoundEffectCatalog.Instance;
            var clip = cat != null
                ? (unit.Role == UnitRole.Worker ? cat.unitCreatedWorker : cat.unitCreatedMilitary)
                : null;
            if (clip != null) PlayClip(clip, SfxId.UnitTrained, 0.85f, 0.02f);
            else Play(SfxId.UnitTrained);
        }

        // BuildingPlacementManager has no static event yet: follow its Instance (a reference compare per frame, no scanning).
        void HookPlacement()
        {
            var pm = BuildingPlacementManager.Instance;
            if (pm == _placement) return;
            if (_placement != null) _placement.OnBuildingPlaced -= HandleBuildingPlaced;
            _placement = pm;
            if (_placement != null) _placement.OnBuildingPlaced += HandleBuildingPlaced;
        }

        void Unhook()
        {
            if (_placement != null) _placement.OnBuildingPlaced -= HandleBuildingPlaced;
            _placement = null;
        }

        // Click sound when the primary selection changes to something.
        void HandleSelectionChanged()
        {
            var sel = SelectionManager.Instance;
            Selectable primary = sel != null ? sel.PrimarySelected : null;
            if (primary == _lastPrimary) return;
            _lastPrimary = primary;
            if (primary == null) return;

            var building = primary.GetComponent<Building>();
            if (building != null)
            {
                var clip = SoundEffectCatalog.Instance != null
                    ? SoundEffectCatalog.Instance.GetBuildingSelectClip(building.CanonicalBuildingId)
                    : null;
                if (clip != null)
                {
                    PlayClip(clip, SfxId.Select, 0.8f, 0f);
                    return;
                }
            }

            Play(SfxId.Select);
        }
    }
}
