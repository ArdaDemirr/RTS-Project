using System;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Master ScriptableObject catalog holding references to voice lines, weapon SFX,
    /// cavalry/horse sounds, and battlefield ambient loops.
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

        public AudioClip GetRandomSwordSwing() => PickRandom(swordSwings);
        public AudioClip GetRandomSwordHit() => PickRandom(swordHits);
        public AudioClip GetRandomArrowHit() => PickRandom(arrowHits);
        public AudioClip GetRandomGunFire() => PickRandom(gunFires);
        public AudioClip GetRandomBulletRicochet() => PickRandom(bulletRicochets);
        public AudioClip GetRandomHorseNeigh() => PickRandom(horseNeighing);

        /// <summary>
        /// Plays a sound effect in 3D space with a pleasant blend of spatial attenuation and 2D player presence.
        /// </summary>
        public static void PlayAtPosition(AudioClip clip, Vector3 position, float volume = 0.8f)
        {
            if (clip == null) return;
            var go = new GameObject("Audio_" + clip.name);
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.spatialBlend = 0.65f; // Spatialized 3D with 35% 2D floor so it's always audible to player
            src.minDistance = 6f;
            src.maxDistance = 50f;
            src.rolloffMode = AudioRolloffMode.Linear;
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
