using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum UnitVoiceCategory : byte
    {
        Select = 0,
        Move = 1,
        Attack = 2,
        GatherWood = 3,
        GatherMine = 4,
        GatherHunt = 5,
        GatherFarm = 6,
        Build = 7,
        Repair = 8,
    }

    [Serializable]
    public class UnitVoiceSet
    {
        public string unitId;
        public AudioClip[] selectClips = Array.Empty<AudioClip>();
        public AudioClip[] moveClips = Array.Empty<AudioClip>();
        public AudioClip[] attackClips = Array.Empty<AudioClip>();
        public AudioClip[] gatherWoodClips = Array.Empty<AudioClip>();
        public AudioClip[] gatherMineClips = Array.Empty<AudioClip>();
        public AudioClip[] gatherHuntClips = Array.Empty<AudioClip>();
        public AudioClip[] gatherFarmClips = Array.Empty<AudioClip>();
        public AudioClip[] buildClips = Array.Empty<AudioClip>();
        public AudioClip[] repairClips = Array.Empty<AudioClip>();

        public AudioClip[] GetPool(UnitVoiceCategory category)
        {
            switch (category)
            {
                case UnitVoiceCategory.Select: return selectClips;
                case UnitVoiceCategory.Move: return moveClips;
                case UnitVoiceCategory.Attack: return attackClips;
                case UnitVoiceCategory.GatherWood: return gatherWoodClips;
                case UnitVoiceCategory.GatherMine: return gatherMineClips;
                case UnitVoiceCategory.GatherHunt: return gatherHuntClips;
                case UnitVoiceCategory.GatherFarm: return gatherFarmClips;
                case UnitVoiceCategory.Build: return buildClips;
                case UnitVoiceCategory.Repair: return repairClips;
                default: return selectClips;
            }
        }
    }

    /// <summary>
    /// Build-safe catalog of per-unit Turkish RTS voice lines (Resources/UnitVoiceCatalog.asset).
    /// Clips live in Assets/_Project/Audio/Voice/<unitId>/ and are referenced here so standalone builds include them.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberfront/Unit Voice Catalog")]
    public class UnitVoiceCatalog : ScriptableObject
    {
        public UnitVoiceSet[] unitSets = Array.Empty<UnitVoiceSet>();

        private static UnitVoiceCatalog _instance;
        private static readonly Dictionary<string, int> _lastClipIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _lastClipIndex.Clear();
        }

        public static UnitVoiceCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<UnitVoiceCatalog>("UnitVoiceCatalog");
                }
                return _instance;
            }
        }

        public AudioClip GetRandomClip(string unitId, UnitVoiceCategory category)
        {
            if (unitSets == null || unitSets.Length == 0) return null;

            string key = string.IsNullOrEmpty(unitId) ? "worker" : unitId.ToLowerInvariant();
            UnitVoiceSet set = FindSet(key) ?? FindSet("worker") ?? unitSets[0];
            if (set == null) return null;

            AudioClip[] pool = set.GetPool(category);
            if (pool == null || pool.Length == 0)
            {
                // Fallback for job-specific worker lines -> generic Move/Select
                if (category >= UnitVoiceCategory.GatherWood)
                {
                    pool = set.moveClips;
                }
                if (pool == null || pool.Length == 0) return null;
            }

            if (pool.Length == 1) return pool[0];

            string cacheKey = key + ":" + (int)category;
            _lastClipIndex.TryGetValue(cacheKey, out int prev);
            int pick = UnityEngine.Random.Range(0, pool.Length);
            if (pick == prev)
            {
                pick = (pick + 1 + UnityEngine.Random.Range(0, pool.Length - 1)) % pool.Length;
            }
            _lastClipIndex[cacheKey] = pick;
            return pool[pick];
        }

        private UnitVoiceSet FindSet(string normalizedId)
        {
            for (int i = 0; i < unitSets.Length; i++)
            {
                var s = unitSets[i];
                if (s != null && string.Equals(s.unitId, normalizedId, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }
            return null;
        }
    }
}
