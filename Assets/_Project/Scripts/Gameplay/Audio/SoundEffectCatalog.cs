using System;
using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum SurfaceType
    {
        Dirt,
        Stone,
        Wood,
        Water
    }

    /// <summary>
    /// Master ScriptableObject catalog holding references to voice lines, weapon SFX,
    /// cavalry/horse sounds, footsteps, gathering/mining/building audio, and battlefield ambient loops.
    /// Loaded automatically at runtime via Resources.Load("SoundEffectCatalog").
    /// </summary>
    [CreateAssetMenu(fileName = "SoundEffectCatalog", menuName = "Emberfront/Audio/Sound Effect Catalog")]
    public class SoundEffectCatalog : ScriptableObject
    {
        [Header("Male Unit Voices (Voices - Essentials)")]
        [Tooltip("Affirmative acknowledgment and selection nods")]
        public AudioClip[] maleSelectVoices;

        [Tooltip("Order confirmation and movement nods")]
        public AudioClip[] maleMoveVoices;

        [Tooltip("Aggressive combat war cries and attack shouts")]
        public AudioClip[] maleAttackVoices;

        [Tooltip("Hit grunts and physical impact pain reactions")]
        public AudioClip[] maleHitVoices;

        [Tooltip("Severe pain grunts and death cries")]
        public AudioClip[] malePainVoices;

        [Tooltip("Physical exertion and labor grunts for gathering and construction")]
        public AudioClip[] maleEffortVoices;

        [Header("Weapons - Archery")]
        [Tooltip("Bow string draw and arrow release sound")]
        public AudioClip bowShoot;

        [Tooltip("Arrow flight and target impact sounds")]
        public AudioClip[] arrowHits;

        [Header("Weapons - Firearms")]
        [Tooltip("Rifle and pistol gunshot sound effects")]
        public AudioClip[] gunFires;

        [Tooltip("Bullet ricochet and metal deflection sounds")]
        public AudioClip[] bulletRicochets;

        [Header("Weapons - Melee")]
        [Tooltip("Blade and melee weapon swings in the air")]
        public AudioClip[] swordSwings;

        [Tooltip("Blade impacts, clashes, and cuts against armor/flesh")]
        public AudioClip[] swordHits;

        [Header("Worker Resources & Construction (TomMusic)")]
        [Tooltip("Axe chopping wood audio clips")]
        public AudioClip[] woodChopClips;

        [Tooltip("Pickaxe mining stone and gold audio clips")]
        public AudioClip[] miningClips;

        [Tooltip("Building construction and repair hammer audio clips (defaults to mining clips)")]
        public AudioClip[] buildingHammerClips;

        [Header("Footsteps - Dirt")]
        public AudioClip[] footstepDirtWalk;
        public AudioClip[] footstepDirtRun;
        public AudioClip[] footstepDirtChainWalk;
        public AudioClip[] footstepDirtChainRun;

        [Header("Footsteps - Stone")]
        public AudioClip[] footstepStoneWalk;
        public AudioClip[] footstepStoneRun;
        public AudioClip[] footstepStoneChainWalk;
        public AudioClip[] footstepStoneChainRun;

        [Header("Footsteps - Wood")]
        public AudioClip[] footstepWoodWalk;
        public AudioClip[] footstepWoodRun;
        public AudioClip[] footstepWoodChainWalk;
        public AudioClip[] footstepWoodChainRun;

        [Header("Footsteps - Water")]
        public AudioClip[] footstepWaterWalk;
        public AudioClip[] footstepWaterRun;
        public AudioClip[] footstepWaterChainWalk;
        public AudioClip[] footstepWaterChainRun;

        [Header("Weapons - Additional Archery (TomMusic)")]
        public AudioClip[] bowAttacks;
        public AudioClip[] bowImpactHits;
        public AudioClip[] bowBlocks;

        [Header("Weapons - Additional Melee (TomMusic)")]
        public AudioClip[] swordAttacks;
        public AudioClip[] swordImpactHits;
        public AudioClip[] swordBlocks;
        public AudioClip[] swordParries;

        [Header("Spells & Magic (TomMusic)")]
        public AudioClip[] spellCasts;
        public AudioClip[] spellImpacts;

        [Header("Doors, Gates & Chests (TomMusic)")]
        public AudioClip[] doorOpenClips;
        public AudioClip[] doorCloseClips;
        public AudioClip[] gateOpenClips;
        public AudioClip[] gateCloseClips;

        [Header("Cavalry & Horses")]
        [Tooltip("Fast galloping loop for a single horse unit")]
        public AudioClip horseGallopSingle;

        [Tooltip("Thundering galloping loop for multiple horse units moving together")]
        public AudioClip horseGallopGroup;

        [Tooltip("Steady trotting loop for a single horse walking or slowed")]
        public AudioClip horseTrottingSingle;

        [Tooltip("Trotting loop for multiple horses walking or slowed together")]
        public AudioClip horseTrottingGroup;

        [Tooltip("Horse whinnying and neighing sounds for damage and reactions")]
        public AudioClip[] horseNeighing;

        [Header("Battle Ambience Loops")]
        [Tooltip("Continuous clashing battle action loop for active combat")]
        public AudioClip battleLoop;

        [Tooltip("Distant shouting battlefield crowd loop for active combat")]
        public AudioClip battleCrowd;

        [Header("Nature Ambience Loops")]
        [Tooltip("Atmospheric forest woodland nature loop")]
        public AudioClip forestAmbient;

        [Tooltip("Deep forest nighttime insects and woodland night loop")]
        public AudioClip forestNight;

        [Serializable]
        public struct BuildingSelectAudio
        {
            public string buildingId;
            public AudioClip clip;
        }

        [Header("AoE2 / AoE3 Gameplay Event SFX")]
        [Tooltip("Sound played when a military unit finishes training")]
        public AudioClip unitCreatedMilitary;

        [Tooltip("Sound played when a worker unit finishes training")]
        public AudioClip unitCreatedWorker;

        [Tooltip("Fanfare played when advancing to Age II, III, or IV")]
        public AudioClip ageAdvance;

        [Tooltip("Chime played when a non-age technology finishes researching")]
        public AudioClip researchComplete;

        [Tooltip("AoE3 under-attack tactical alert sound")]
        public AudioClip underAttackAlert;

        [Tooltip("Per-building selection sounds keyed by canonical building ID")]
        public BuildingSelectAudio[] buildingSelectClips;

        [Tooltip("Fallback selection sound when a building has no dedicated clip")]
        public AudioClip buildingSelectFallback;

        private static SoundEffectCatalog _instance;

        public static SoundEffectCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<SoundEffectCatalog>("SoundEffectCatalog");
                }
                return _instance;
            }
        }

        public AudioClip GetRandomMaleSelect() => PickRandom(maleSelectVoices);
        public AudioClip GetRandomMaleMove() => PickRandom(maleMoveVoices);
        public AudioClip GetRandomMaleAttack() => PickRandom(maleAttackVoices);
        public AudioClip GetRandomMaleHit() => PickRandom(maleHitVoices);
        public AudioClip GetRandomMalePain() => PickRandom(malePainVoices);
        public AudioClip GetRandomMaleEffort() => PickRandom(maleEffortVoices);

        public AudioClip GetRandomWoodChop() => PickRandom(woodChopClips);
        public AudioClip GetRandomMine() => PickRandom(miningClips);
        public AudioClip GetRandomBuildingHammer() => PickRandom(buildingHammerClips != null && buildingHammerClips.Length > 0 ? buildingHammerClips : miningClips);

        public AudioClip GetRandomBowShoot()
        {
            if (bowAttacks != null && bowAttacks.Length > 0)
            {
                if (bowShoot != null && UnityEngine.Random.value < 0.35f) return bowShoot;
                return PickRandom(bowAttacks);
            }
            return bowShoot;
        }

        public AudioClip GetRandomSwordSwing()
        {
            bool hasPack = swordAttacks != null && swordAttacks.Length > 0;
            if (hasPack && (swordSwings == null || swordSwings.Length == 0 || UnityEngine.Random.value < 0.6f))
            {
                return PickRandom(swordAttacks);
            }
            return PickRandom(swordSwings);
        }

        public AudioClip GetRandomSwordHit()
        {
            bool hasPack = swordImpactHits != null && swordImpactHits.Length > 0;
            if (hasPack && (swordHits == null || swordHits.Length == 0 || UnityEngine.Random.value < 0.6f))
            {
                return PickRandom(swordImpactHits);
            }
            return PickRandom(swordHits);
        }

        public AudioClip GetRandomArrowHit()
        {
            bool hasPack = bowImpactHits != null && bowImpactHits.Length > 0;
            if (hasPack && (arrowHits == null || arrowHits.Length == 0 || UnityEngine.Random.value < 0.5f))
            {
                return PickRandom(bowImpactHits);
            }
            return PickRandom(arrowHits);
        }

        public AudioClip GetRandomGunFire() => PickRandom(gunFires);
        public AudioClip GetRandomBulletRicochet() => PickRandom(bulletRicochets);
        public AudioClip GetRandomHorseNeigh() => PickRandom(horseNeighing);

        public AudioClip GetRandomSpellCast() => PickRandom(spellCasts);
        public AudioClip GetRandomSpellImpact() => PickRandom(spellImpacts);

        public AudioClip GetRandomDoorOpen() => PickRandom(doorOpenClips);
        public AudioClip GetRandomDoorClose() => PickRandom(doorCloseClips);
        public AudioClip GetRandomGateOpen() => PickRandom(gateOpenClips);
        public AudioClip GetRandomGateClose() => PickRandom(gateCloseClips);

        public AudioClip GetBuildingSelectClip(string canonicalBuildingId)
        {
            if (!string.IsNullOrEmpty(canonicalBuildingId) && buildingSelectClips != null)
            {
                for (int i = 0; i < buildingSelectClips.Length; i++)
                {
                    if (string.Equals(buildingSelectClips[i].buildingId, canonicalBuildingId, StringComparison.OrdinalIgnoreCase)
                        && buildingSelectClips[i].clip != null)
                    {
                        return buildingSelectClips[i].clip;
                    }
                }
            }
            return buildingSelectFallback;
        }

        public AudioClip GetFootstep(SurfaceType surface, bool isArmored, bool isRunning)
        {
            switch (surface)
            {
                case SurfaceType.Stone:
                    if (isArmored) return PickRandom(isRunning ? footstepStoneChainRun : footstepStoneChainWalk) ?? PickRandom(isRunning ? footstepStoneRun : footstepStoneWalk);
                    return PickRandom(isRunning ? footstepStoneRun : footstepStoneWalk);
                case SurfaceType.Wood:
                    if (isArmored) return PickRandom(isRunning ? footstepWoodChainRun : footstepWoodChainWalk) ?? PickRandom(isRunning ? footstepWoodRun : footstepWoodWalk);
                    return PickRandom(isRunning ? footstepWoodRun : footstepWoodWalk);
                case SurfaceType.Water:
                    if (isArmored) return PickRandom(isRunning ? footstepWaterChainRun : footstepWaterChainWalk) ?? PickRandom(isRunning ? footstepWaterRun : footstepWaterWalk);
                    return PickRandom(isRunning ? footstepWaterRun : footstepWaterWalk);
                case SurfaceType.Dirt:
                default:
                    if (isArmored) return PickRandom(isRunning ? footstepDirtChainRun : footstepDirtChainWalk) ?? PickRandom(isRunning ? footstepDirtRun : footstepDirtWalk);
                    return PickRandom(isRunning ? footstepDirtRun : footstepDirtWalk);
            }
        }

        public const float MaxAudibleDistance = 42.0f;

        /// <summary>
        /// Gets the ground-level focal point that the player is actively looking at.
        /// </summary>
        public static Vector3 GetGroundFocalPoint()
        {
            if (RTSCameraController.Instance != null)
            {
                return RTSCameraController.Instance.transform.position;
            }

            var cam = Camera.main;
            if (cam != null)
            {
                Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                Plane ground = new Plane(Vector3.up, Vector3.zero);
                if (ground.Raycast(ray, out float enter))
                {
                    return ray.GetPoint(enter);
                }
                return cam.transform.position;
            }
            return Vector3.zero;
        }

        /// <summary>
        /// Returns true if the given world position is within audible range of the camera viewport ground center.
        /// </summary>
        public static bool IsWithinEarshot(Vector3 position, float maxDistance = MaxAudibleDistance)
        {
            var cam = Camera.main;
            if (cam == null && RTSCameraController.Instance == null) return true;

            Vector3 focal = GetGroundFocalPoint();
            float dx = position.x - focal.x;
            float dz = position.z - focal.z;
            return (dx * dx + dz * dz) <= (maxDistance * maxDistance);
        }

        /// <summary>
        /// Plays a sound effect in 100% 3D space with natural distance attenuation and directional panning.
        /// Sounds outside the camera's viewport reach are automatically culled and completely silent.
        /// </summary>
        public static void PlayAtPosition(AudioClip clip, Vector3 position, float volume = 0.8f, float minDistance = 6f, float maxDistance = MaxAudibleDistance)
        {
            if (clip == null) return;

            // Distance culling: If outside camera viewport reach on ground plane, do not instantiate or play
            if (!IsWithinEarshot(position, maxDistance)) return;

            var go = new GameObject("Audio_" + clip.name);
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.spatialBlend = 1.0f; // 100% 3D spatialized - zero 2D bleed across the map!
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.dopplerLevel = 0.0f;
            src.playOnAwake = false;
            src.Play();
            Destroy(go, clip.length + 0.15f);
        }

        private static AudioClip PickRandom(AudioClip[] array)
        {
            if (array == null || array.Length == 0) return null;
            return array[UnityEngine.Random.Range(0, array.Length)];
        }
    }
}
