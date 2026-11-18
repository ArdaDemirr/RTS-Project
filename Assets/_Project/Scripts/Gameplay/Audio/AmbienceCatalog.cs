using System;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// ScriptableObject catalog holding references to background nature ambience loops
    /// and positional SFX clips (like burning fires).
    /// Loaded automatically at runtime via Resources.Load("AmbienceCatalog").
    /// </summary>
    [CreateAssetMenu(fileName = "AmbienceCatalog", menuName = "Emberfront/Audio/Ambience Catalog")]
    public class AmbienceCatalog : ScriptableObject
    {
        [Header("Ambient Nature Loops (Stereo 2D)")]
        [Tooltip("Calm baseline wind loop, continuous outdoor foundation")]
        public AudioClip windCalm;

        [Tooltip("Forest canopy & tree foliage rustling wind loop")]
        public AudioClip windForest;

        [Tooltip("Forest birds and wildlife chirping loop")]
        public AudioClip forestBirds;

        [Tooltip("Cicadas and open meadow / grassland insects loop")]
        public AudioClip cicadas;

        [Tooltip("Subtle evening/night nature ambience loop")]
        public AudioClip night;

        [Header("Positional SFX Loops (Mono 3D)")]
        [Tooltip("Medium fire / campfire crackle loop for damaged buildings")]
        public AudioClip fireMedium;

        [Tooltip("Intense raging fire loop for heavily damaged buildings and ruins")]
        public AudioClip fireBig;

        private static AmbienceCatalog _instance;

        public static AmbienceCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<AmbienceCatalog>("AmbienceCatalog");
                }
                return _instance;
            }
        }
    }
}
