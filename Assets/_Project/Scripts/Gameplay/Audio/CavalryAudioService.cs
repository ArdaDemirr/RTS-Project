using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Dedicated audio service for horse and cavalry units:
    /// - Fast gallop loop (Horse gallop) for a single horse.
    /// - Thundering gallop loop (Horses gallop) when multiple cavalry units are moving together.
    /// - Trotting loop (Horse trotting / Horses Trotting) when walking or slowed.
    /// - Horse neighing and vocalizations on taking damage or selection.
    /// </summary>
    [DisallowMultipleComponent]
    public class CavalryAudioService : MonoBehaviour
    {
        private static CavalryAudioService _instance;
        public static CavalryAudioService Instance => _instance;

        [Header("Master Settings")]
        [Range(0f, 1f)]
        [SerializeField] private float masterVolume = 0.65f;
        [SerializeField] private bool audioEnabled = true;

        [Header("Tuning")]
        [SerializeField] private float fadeSpeed = 3.5f;
        [SerializeField] private float targetGallopVolume = 0.5f;
        [SerializeField] private float slowSpeedThreshold = 5.5f;
        [SerializeField] private float minAmbientNeighInterval = 9.0f;
        [SerializeField] private float maxAmbientNeighInterval = 22.0f;

        private AudioSource _movementSource;
        private AudioSource _neighSource;

        private float _lastNeighTime = -999f;
        private float _nextAmbientNeighTime = 0f;
        private AudioClip _currentMovementClip;
        private float _targetVolume = 0f;

        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public bool AudioEnabled { get => audioEnabled; set => audioEnabled = value; }
        public float MovementVolume => _movementSource != null ? _movementSource.volume : 0f;
        public AudioClip CurrentMovementClip => _currentMovementClip;

        public static bool IsCavalry(Unit u)
        {
            if (u == null) return false;
            return u.Role == UnitRole.Cavalry ||
                   u.ArmorClass == ArmorClass.Cavalry ||
                   u.UnitId == "cavalry" ||
                   u.UnitId == "knight" ||
                   u.UnitId == "horse_archer" ||
                   u.UnitId == "horse_rifleman";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (_instance == null)
            {
                var existing = FindAnyObjectByType<CavalryAudioService>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var go = new GameObject("[CavalryAudioService]");
                    _instance = go.AddComponent<CavalryAudioService>();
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

            _movementSource = gameObject.AddComponent<AudioSource>();
            _movementSource.playOnAwake = false;
            _movementSource.loop = true;
            _movementSource.spatialBlend = 0f;
            _movementSource.volume = 0f;

            _neighSource = gameObject.AddComponent<AudioSource>();
            _neighSource.playOnAwake = false;
            _neighSource.loop = false;
            _neighSource.spatialBlend = 0f;
            _neighSource.volume = 0.6f;

            _nextAmbientNeighTime = Time.time + Random.Range(6.0f, 14.0f);
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void HandleUnitDamaged(Unit victim, int damage, Unit attacker)
        {
            if (!audioEnabled || victim == null) return;
            if (!IsCavalry(victim)) return;

            // Only trigger for local player or relevant combat
            if (victim.Owner != GameAuthority.LocalSlot && (attacker == null || attacker.Owner != GameAuthority.LocalSlot))
                return;

            if (!SoundEffectCatalog.IsWithinEarshot(victim.transform.position)) return;

            PlayHorseNeighAt(victim.transform.position);
        }

        public void PlayHorseNeigh(float volumeMult = 1.0f)
        {
            PlayHorseNeighAt(transform.position, volumeMult);
        }

        public void PlayHorseNeighAt(Vector3 position, float volumeMult = 1.0f)
        {
            if (!audioEnabled || Time.time - _lastNeighTime < 0.35f) return;
            if (!SoundEffectCatalog.IsWithinEarshot(position)) return;
            _lastNeighTime = Time.time;

            var catalog = SoundEffectCatalog.Instance;
            if (catalog == null) return;

            AudioClip clip = catalog.GetRandomHorseNeigh();
            if (clip != null)
            {
                SoundEffectCatalog.PlayAtPosition(clip, position, masterVolume * 0.7f * volumeMult);
            }
        }

        private void Update()
        {
            if (!audioEnabled || masterVolume <= 0f)
            {
                if (_movementSource != null && _movementSource.volume > 0f)
                {
                    _movementSource.volume = Mathf.MoveTowards(_movementSource.volume, 0f, Time.deltaTime * fadeSpeed);
                }
                return;
            }

            var catalog = SoundEffectCatalog.Instance;
            if (catalog == null) return;

            // Analyze active cavalry units
            CountMovingCavalry(out int movingCount, out float averageSpeed);

            AudioClip targetClip = null;

            if (movingCount <= 0)
            {
                _targetVolume = 0f;
            }
            else if (movingCount == 1)
            {
                // Single horse
                bool isSlow = averageSpeed <= slowSpeedThreshold;
                targetClip = isSlow
                    ? (catalog.horseTrottingSingle != null ? catalog.horseTrottingSingle : catalog.horseGallopSingle)
                    : catalog.horseGallopSingle;
                _targetVolume = targetGallopVolume * masterVolume;
            }
            else
            {
                // Multiple horses moving together
                bool isSlow = averageSpeed <= slowSpeedThreshold;
                targetClip = isSlow
                    ? (catalog.horseTrottingGroup != null ? catalog.horseTrottingGroup : catalog.horseGallopGroup)
                    : (catalog.horseGallopGroup != null ? catalog.horseGallopGroup : catalog.horseGallopSingle);
                _targetVolume = targetGallopVolume * 1.15f * masterVolume;
            }

            // Periodic ambient horse neighing when cavalry units are in earshot of the camera
            if (Time.time >= _nextAmbientNeighTime)
            {
                _nextAmbientNeighTime = Time.time + Random.Range(minAmbientNeighInterval, maxAmbientNeighInterval);
                if (TryGetLivingCavalryNearCamera(out Vector3 nearHorsePos))
                {
                    PlayHorseNeighAt(nearHorsePos, Random.Range(0.6f, 0.85f));
                }
            }

            // Clip switching with smooth volume crossfade
            if (targetClip != _currentMovementClip && targetClip != null)
            {
                if (_movementSource.isPlaying && _movementSource.volume > 0.05f)
                {
                    // Fade out old before swapping
                    _movementSource.volume = Mathf.MoveTowards(_movementSource.volume, 0f, Time.deltaTime * fadeSpeed * 2f);
                    if (_movementSource.volume <= 0.02f)
                    {
                        _currentMovementClip = targetClip;
                        _movementSource.clip = targetClip;
                        _movementSource.Play();
                    }
                }
                else
                {
                    _currentMovementClip = targetClip;
                    _movementSource.clip = targetClip;
                    if (!_movementSource.isPlaying && Application.isPlaying)
                    {
                        _movementSource.Play();
                    }
                }
            }

            // Smoothly move towards target volume
            if (_movementSource != null)
            {
                if (_targetVolume > 0.001f && !_movementSource.isPlaying && _movementSource.clip != null && Application.isPlaying)
                {
                    _movementSource.Play();
                }

                _movementSource.volume = Mathf.MoveTowards(_movementSource.volume, _targetVolume, Time.deltaTime * fadeSpeed);

                if (_movementSource.volume <= 0.001f && _targetVolume <= 0.001f && _movementSource.isPlaying)
                {
                    _movementSource.Stop();
                    _currentMovementClip = null;
                }
            }
        }

        private void CountMovingCavalry(out int movingCount, out float averageSpeed)
        {
            movingCount = 0;
            averageSpeed = 0f;
            float totalSpeed = 0f;

            // 1. Check if user has selected cavalry units in earshot
            var selMgr = SelectionManager.Instance;
            if (selMgr != null && selMgr.SelectedUnits != null && selMgr.SelectedUnits.Count > 0)
            {
                var selected = selMgr.SelectedUnits;
                int selectedCavalry = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    var s = selected[i];
                    if (s == null) continue;
                    if (s.TryGetComponent<Unit>(out var u) && IsCavalry(u) && SoundEffectCatalog.IsWithinEarshot(u.transform.position))
                    {
                        selectedCavalry++;
                        if (u.Movement != null && u.Movement.IsMoving)
                        {
                            movingCount++;
                            totalSpeed += u.Agent != null ? u.Agent.velocity.magnitude : u.MoveSpeed;
                        }
                    }
                }

                if (selectedCavalry > 0)
                {
                    if (movingCount > 0) averageSpeed = totalSpeed / movingCount;
                    return;
                }
            }

            // 2. Otherwise check all local player active units in earshot of camera
            var active = Unit.Active;
            if (active == null) return;

            for (int i = 0; i < active.Count; i++)
            {
                var u = active[i];
                if (u == null || !u.isActiveAndEnabled || u.Owner != GameAuthority.LocalSlot) continue;
                if (!IsCavalry(u) || !SoundEffectCatalog.IsWithinEarshot(u.transform.position)) continue;

                if (u.Movement != null && u.Movement.IsMoving)
                {
                    movingCount++;
                    totalSpeed += u.Agent != null ? u.Agent.velocity.magnitude : u.MoveSpeed;
                }
            }

            if (movingCount > 0)
            {
                averageSpeed = totalSpeed / movingCount;
            }
        }

        private bool TryGetLivingCavalryNearCamera(out Vector3 horsePos)
        {
            horsePos = Vector3.zero;
            var selMgr = SelectionManager.Instance;
            if (selMgr != null && selMgr.SelectedUnits != null)
            {
                for (int i = 0; i < selMgr.SelectedUnits.Count; i++)
                {
                    var s = selMgr.SelectedUnits[i];
                    if (s != null && s.TryGetComponent<Unit>(out var u) && IsCavalry(u) && !u.IsDead)
                    {
                        if (SoundEffectCatalog.IsWithinEarshot(u.transform.position))
                        {
                            horsePos = u.transform.position;
                            return true;
                        }
                    }
                }
            }

            var active = Unit.Active;
            if (active != null)
            {
                for (int i = 0; i < active.Count; i++)
                {
                    var u = active[i];
                    if (u != null && !u.IsDead && u.Owner == GameAuthority.LocalSlot && IsCavalry(u))
                    {
                        if (SoundEffectCatalog.IsWithinEarshot(u.transform.position))
                        {
                            horsePos = u.transform.position;
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
