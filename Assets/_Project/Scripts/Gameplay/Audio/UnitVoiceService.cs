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
        [SerializeField] private float masterVolume = 1.0f;
        [SerializeField] private bool voiceEnabled = true;

        [Header("Cooldowns (Seconds)")]
        [SerializeField] private float selectCooldown = 0.35f;
        [SerializeField] private float commandCooldown = 0.35f;
        [SerializeField] private float attackCooldown = 0.35f;
        [SerializeField] private float hitCooldown = 0.12f;
        [SerializeField] private float deathCooldown = 0.15f;

        private AudioSource[] _voicePool;
        private int _poolIndex = 0;
        private const int PoolSize = 6;

        private float _lastSelectTime = -999f;
        private float _lastCommandTime = -999f;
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
            if (!voiceEnabled) return;

            if (unit != null && Time.unscaledTime - _lastSelectTime >= selectCooldown)
            {
                var voiceCatalog = UnitVoiceCatalog.Instance;
                if (voiceCatalog != null)
                {
                    var clip = voiceCatalog.GetRandomClip(unit.UnitId, UnitVoiceCategory.Select);
                    if (clip != null)
                    {
                        _lastSelectTime = Time.unscaledTime;
                        PlayClip(clip, 1.0f);
                    }
                }
            }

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
            if (!voiceEnabled || cmd == null || cmd.Issuer != GameAuthority.LocalSlot || !result.Ok) return;

            var voiceCatalog = UnitVoiceCatalog.Instance;
            Unit speaker = ResolveSpeakerUnit(cmd);
            string unitId = speaker != null ? speaker.UnitId : "worker";

            switch (cmd.Type)
            {
                case CommandType.Move:
                    if (voiceCatalog != null && Time.unscaledTime - _lastCommandTime >= commandCooldown)
                    {
                        var moveClip = voiceCatalog.GetRandomClip(unitId, UnitVoiceCategory.Move);
                        if (moveClip != null)
                        {
                            _lastCommandTime = Time.unscaledTime;
                            PlayClip(moveClip, 1.0f);
                        }
                    }
                    break;

                case CommandType.Attack:
                    if (Time.unscaledTime - _lastAttackTime >= attackCooldown)
                    {
                        _lastAttackTime = Time.unscaledTime;
                        AudioClip atkClip = voiceCatalog != null ? voiceCatalog.GetRandomClip(unitId, UnitVoiceCategory.Attack) : null;
                        if (atkClip == null && SoundEffectCatalog.Instance != null)
                        {
                            atkClip = SoundEffectCatalog.Instance.GetRandomMaleAttack();
                        }
                        PlayClip(atkClip, 0.98f);
                    }
                    break;

                case CommandType.Gather:
                    if (voiceCatalog != null && Time.unscaledTime - _lastCommandTime >= commandCooldown)
                    {
                        var gatherCat = ResolveGatherCategory(cmd as GatherCommand);
                        var gatherClip = voiceCatalog.GetRandomClip(unitId, gatherCat);
                        if (gatherClip != null)
                        {
                            _lastCommandTime = Time.unscaledTime;
                            PlayClip(gatherClip, 0.95f);
                        }
                    }
                    break;

                case CommandType.Build:
                case CommandType.BuildLine:
                    if (voiceCatalog != null && Time.unscaledTime - _lastCommandTime >= commandCooldown)
                    {
                        var buildClip = voiceCatalog.GetRandomClip(unitId, UnitVoiceCategory.Build);
                        if (buildClip != null)
                        {
                            _lastCommandTime = Time.unscaledTime;
                            PlayClip(buildClip, 0.95f);
                        }
                    }
                    break;

                case CommandType.Repair:
                    if (voiceCatalog != null && Time.unscaledTime - _lastCommandTime >= commandCooldown)
                    {
                        var repairCat = ResolveRepairCategory(cmd as RepairCommand);
                        var repairClip = voiceCatalog.GetRandomClip(unitId, repairCat);
                        if (repairClip != null)
                        {
                            _lastCommandTime = Time.unscaledTime;
                            PlayClip(repairClip, 0.95f);
                        }
                    }
                    break;
            }
        }

        private static Unit ResolveSpeakerUnit(GameCommand cmd)
        {
            Emberfront.Core.EntityId[] ids = null;
            if (cmd is MoveCommand mc) ids = mc.Units;
            else if (cmd is AttackCommand ac) ids = ac.Units;
            else if (cmd is GatherCommand gc) ids = gc.Workers;
            else if (cmd is BuildCommand bc) ids = bc.Workers;
            else if (cmd is BuildLineCommand blc) ids = blc.Workers;
            else if (cmd is RepairCommand rc) ids = rc.Workers;

            if (ids != null && ids.Length > 0)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    var u = EntityRegistry.Resolve<Unit>(ids[i]);
                    if (u != null && IsHumanUnit(u))
                    {
                        return u;
                    }
                }
            }

            var selMgr = SelectionManager.Instance;
            if (selMgr != null && selMgr.PrimarySelected != null && selMgr.PrimarySelected.TryGetComponent<Unit>(out var primary) && IsHumanUnit(primary))
            {
                return primary;
            }
            return null;
        }

        private static UnitVoiceCategory ResolveGatherCategory(GatherCommand gc)
        {
            if (gc == null) return UnitVoiceCategory.Move;
            ResourceNode node = EntityRegistry.Resolve<ResourceNode>(gc.Node);
            if (node == null)
            {
                var b = EntityRegistry.Resolve<Building>(gc.Node);
                if (b != null)
                {
                    node = b.GetComponentInChildren<ResourceNode>();
                }
            }
            if (node == null) return UnitVoiceCategory.Move;

            if (node.ResourceType == ResourceType.Wood) return UnitVoiceCategory.GatherWood;
            if (node.ResourceType == ResourceType.Gold || node.ResourceType == ResourceType.Stone) return UnitVoiceCategory.GatherMine;
            if (node.IsFarmField) return UnitVoiceCategory.GatherFarm;
            if (node.NodeDefId == "food_carcass" || node.GetComponent<AnimalAI>() != null) return UnitVoiceCategory.GatherHunt;
            return UnitVoiceCategory.GatherFarm;
        }

        private static UnitVoiceCategory ResolveRepairCategory(RepairCommand rc)
        {
            if (rc != null)
            {
                var b = EntityRegistry.Resolve<Building>(rc.Building);
                if (b != null) return b.IsConstructed ? UnitVoiceCategory.Repair : UnitVoiceCategory.Build;
            }
            return UnitVoiceCategory.Repair;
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
