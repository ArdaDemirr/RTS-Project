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

        readonly HashSet<ProductionQueue> _queues = new HashSet<ProductionQueue>();
        readonly HashSet<ConstructionSite> _sites = new HashSet<ConstructionSite>();
        BuildingPlacementManager _placement;
        SelectionManager _selection;
        Object _lastPrimary;
        float _nextScan;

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
            PlayerState.OnAgeChanged += HandleAgeAdvanced;
        }

        void OnDisable()
        {
            CommandBus.OnResult -= HandleCommandResult;
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
            Building.OnAnyBuildingDamaged -= HandleBuildingDamaged;
            TechManager.OnAgeAdvanced -= HandleAgeAdvanced;
            PlayerState.OnAgeChanged -= HandleAgeAdvanced;
            Unhook();
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        void Update()
        {
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.5f;
                ScanForInstanceEvents();
            }
            PollSelection();
        }

        // ---- Public API ----

        public static void PlaySfx(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (_instance != null) _instance.Play(id, volume, pitch);
        }

        public void Play(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (!sfxEnabled || masterVolume <= 0f || _pool == null) return;
            if (!_cooldown.TryPass(id, Time.unscaledTime)) return;

            var src = NextSource();
            src.clip = SfxSynth.Get(id);
            src.volume = Mathf.Clamp01(masterVolume * SfxSynth.BaseGain(id) * volume);
            src.pitch = pitch * Random.Range(0.97f, 1.03f);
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

        void HandleCommandResult(GameCommand cmd, CommandResult result)
        {
            if (cmd == null || !IsLocal(cmd.Issuer)) return;
            if (!result.Ok)
            {
                if (result.Code == ErrorCodes.InsufficientResources || result.Code == ErrorCodes.PopCapExceeded)
                    Play(SfxId.NotEnoughResources);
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
            bool involvesLocal = IsLocal(victim.Owner) || (attacker != null && IsLocal(attacker.Owner));
            if (!involvesLocal) return;

            // Only play if within earshot of the camera (combat sounds follow proximity)
            if (!SoundEffectCatalog.IsWithinEarshot(victim.transform.position)) return;

            Play(victim.IsDead ? SfxId.Death : SfxId.Hit);
        }

        void HandleBuildingDamaged(Building building, int damage)
        {
            if (building == null || !IsLocal(building.Owner)) return;
            if (!SoundEffectCatalog.IsWithinEarshot(building.transform.position)) return;

            Play(SfxId.Hit, 0.8f, 0.8f);
        }

        void HandleAgeAdvanced(PlayerSlot slot, int age)
        {
            if (IsLocal(slot) && age > 1) Play(SfxId.AgeUp);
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

        void HandleUnitProduced(Unit unit)
        {
            if (unit != null && IsLocal(unit.Owner)) Play(SfxId.UnitTrained);
        }

        // ---- Instance-event discovery (runs twice a second; subscribe once per object) ----

        void ScanForInstanceEvents()
        {
            var pm = BuildingPlacementManager.Instance;
            if (pm != _placement)
            {
                if (_placement != null) _placement.OnBuildingPlaced -= HandleBuildingPlaced;
                _placement = pm;
                if (_placement != null) _placement.OnBuildingPlaced += HandleBuildingPlaced;
            }

            var sites = ConstructionSite.AllSites;
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                if (s != null && _sites.Add(s)) s.OnConstructionCompleted += HandleConstructionCompleted;
            }
            _sites.RemoveWhere(s => s == null);

            var buildings = Building.Active;
            for (int i = 0; i < buildings.Count; i++)
            {
                var bld = buildings[i];
                if (bld == null) continue;
                if (bld.TryGetComponent(out ProductionQueue q) && _queues.Add(q)) q.OnUnitProduced += HandleUnitProduced;
            }
            _queues.RemoveWhere(q => q == null);
        }

        void Unhook()
        {
            if (_placement != null) _placement.OnBuildingPlaced -= HandleBuildingPlaced;
            _placement = null;
            foreach (var s in _sites) if (s != null) s.OnConstructionCompleted -= HandleConstructionCompleted;
            foreach (var q in _queues) if (q != null) q.OnUnitProduced -= HandleUnitProduced;
            _sites.Clear();
            _queues.Clear();
        }

        // Selection has no static event; click sound when the primary selection changes to something.
        void PollSelection()
        {
            if (_selection == null)
            {
                if (Time.unscaledTime < _nextScan) return; // avoid a FindAnyObjectByType every frame
                _selection = SelectionManager.Instance;
                if (_selection == null) return;
            }
            Object primary = _selection.PrimarySelected;
            if (primary != _lastPrimary)
            {
                _lastPrimary = primary;
                if (primary != null) Play(SfxId.Select);
            }
        }
    }
}
