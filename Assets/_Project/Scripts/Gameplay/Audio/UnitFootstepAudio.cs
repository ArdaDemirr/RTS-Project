using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles realistic, surface-responsive footstep audio for pedestrian and infantry units.
    /// Differentiates between Dirt, Stone, Wood, and Water ground surfaces.
    /// Uses chain/plate armor footsteps for heavy infantry (Swordsman, armored guards)
    /// and standard footwear for workers and light units.
    /// Automatically skips cavalry (which have their own gallop/trotting loops in CavalryAudioService).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Unit))]
    public class UnitFootstepAudio : MonoBehaviour
    {
        private static int s_activeFootstepsThisFrame = 0;
        private static int s_lastFrameCount = -1;
        private const int MaxFootstepsPerFrame = 4;
        private const float MaxAudibleDistanceSqr = 55f * 55f;

        [Header("Tuning")]
        [Range(0f, 1f)]
        [SerializeField] private float footstepVolume = 0.35f;
        [SerializeField] private float walkCadence = 0.46f;
        [SerializeField] private float runCadence = 0.32f;
        [SerializeField] private float minMovingSpeed = 0.25f;

        private Unit _unit;
        private UnitMovement _movement;
        private UnitAnimator _animator;
        private AudioSource _audioSource;
        private float _stepTimer;
        private bool _isCavalry;
        private SurfaceType _cachedSurface = SurfaceType.Dirt;
        private float _surfaceCheckTimer;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _movement = GetComponent<UnitMovement>();
            _animator = GetComponent<UnitAnimator>();
            _isCavalry = CavalryAudioService.IsCavalry(_unit);

            // Reusable attached AudioSource for clean spatialized playback
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.spatialBlend = 1.0f; // 100% 3D spatialized
            _audioSource.minDistance = 6f;
            _audioSource.maxDistance = 45f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
            _audioSource.dopplerLevel = 0.0f;
            _audioSource.playOnAwake = false;

            // Offset timer so units in a group don't all step at the identical millisecond
            _stepTimer = UnityEngine.Random.Range(0f, walkCadence);
        }

        private void Update()
        {
            // Cavalry units have their own gallop & trot audio loops
            if (_isCavalry || _unit == null || _unit.IsDead) return;

            // Determine if unit is traveling
            float speed = 0f;
            if (_animator != null)
            {
                speed = _animator.LocomotionSpeed;
            }
            else if (_movement != null && _movement.IsMoving && _movement.Agent != null)
            {
                speed = _movement.Agent.velocity.magnitude;
            }

            if (speed < minMovingSpeed)
            {
                // Unit is standing or idle
                _stepTimer = walkCadence * 0.6f;
                return;
            }

            bool isRunning = speed > 4.2f;
            float targetCadence = isRunning ? runCadence : walkCadence;

            _stepTimer -= Time.deltaTime;
            if (_stepTimer <= 0f)
            {
                _stepTimer = targetCadence;
                PlayStep(isRunning);
            }
        }

        private void PlayStep(bool isRunning)
        {
            // Frame concurrency limiter prevents audio clipping when large armies march together
            if (Time.frameCount != s_lastFrameCount)
            {
                s_lastFrameCount = Time.frameCount;
                s_activeFootstepsThisFrame = 0;
            }
            if (s_activeFootstepsThisFrame >= MaxFootstepsPerFrame) return;

            // Distance culling relative to main camera
            var cam = Camera.main;
            if (cam != null)
            {
                float distSqr = (transform.position - cam.transform.position).sqrMagnitude;
                if (distSqr > MaxAudibleDistanceSqr) return;
            }

            // Periodically re-evaluate surface type
            _surfaceCheckTimer -= Time.deltaTime;
            if (_surfaceCheckTimer <= 0f)
            {
                _surfaceCheckTimer = 0.5f;
                _cachedSurface = FootstepSurfaceDetector.Detect(transform.position);
            }

            bool isArmored = _unit.Armor > 0 || _unit.ArmorClass == ArmorClass.Infantry || _unit.Role == UnitRole.Melee;
            AudioClip clip = SoundEffectCatalog.Instance?.GetFootstep(_cachedSurface, isArmored, isRunning);

            if (clip != null && _audioSource != null)
            {
                s_activeFootstepsThisFrame++;
                _audioSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
                _audioSource.PlayOneShot(clip, footstepVolume);
            }
        }
    }
}
