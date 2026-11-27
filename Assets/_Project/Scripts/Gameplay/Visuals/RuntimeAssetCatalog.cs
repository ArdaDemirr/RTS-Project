using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Build-safe references to art assets that runtime code used to load with AssetDatabase (editor only).
    /// Lives at Resources/RuntimeAssetCatalog so the referenced assets ship with standalone builds.
    /// Same pattern as UnitPrefabCatalog.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberfront/Runtime Asset Catalog")]
    public class RuntimeAssetCatalog : ScriptableObject
    {
        [Header("Buildings")]
        public GameObject destroyedBuildingPrefab;
        public GameObject wallRubbleLargePrefab;
        public GameObject wallRubbleSmallPrefab;
        public GameObject scaffoldPrefab;
        [Tooltip("Construction stage visuals 1..4 (building_stage_N).")]
        public GameObject[] constructionStagePrefabs = new GameObject[4];
        [Tooltip("Farm construction stage visuals 1..5 (farm_dirt_stage_1..3, farm_wheat_stage_1..2).")]
        public GameObject[] farmStagePrefabs = new GameObject[5];
        public GameObject showcaseHouseB;
        public GameObject showcaseWatchtowerB;

        [Header("Selection")]
        public Material selectionBeamMaterial;
        public Material selectionGroundRingMaterial;

        [Header("UI")]
        public Sprite nameBarSprite;

        [Header("VFX (7.14 Fire/Smoke/Destruction & 7.35 Move/Rally)")]
        public GameObject fireSmallPrefab;
        public GameObject fireMediumPrefab;
        public GameObject fireBigPrefab;
        public GameObject fireFloorPrefab;
        public GameObject smokePlumePrefab;
        public GameObject destructionSparksPrefab;
        public GameObject moveMarkerRingPrefab;
        public GameObject rallyPointBeamPrefab;
        public GameObject areaHealCrossPrefab;
        public GameObject areaHealSparklePrefab;

        [Header("Building Destruction & Fire Audio")]
        public AudioClip buildingCollapseClip;
        public AudioClip buildingCollapseClipAlt;
        public AudioClip fireLoopMediumClip;
        public AudioClip fireLoopBigClip;

        static RuntimeAssetCatalog _instance;
        static bool _warned;

        public static RuntimeAssetCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<RuntimeAssetCatalog>("RuntimeAssetCatalog");
                    if (_instance == null && !_warned)
                    {
                        _warned = true;
                        Debug.LogWarning("[RuntimeAssetCatalog] Resources/RuntimeAssetCatalog.asset missing: scaffold, ruins, selection and banner art fall back to procedural visuals.");
                    }
                }
                return _instance;
            }
        }

        public static GameObject StagePrefab(int stageIndex)
        {
            var c = Instance;
            if (c == null || c.constructionStagePrefabs == null) return null;
            if (stageIndex < 0 || stageIndex >= c.constructionStagePrefabs.Length) return null;
            return c.constructionStagePrefabs[stageIndex];
        }

        public static GameObject FarmStagePrefab(int stageIndex)
        {
            var c = Instance;
            if (c == null || c.farmStagePrefabs == null) return null;
            if (stageIndex < 0 || stageIndex >= c.farmStagePrefabs.Length) return null;
            return c.farmStagePrefabs[stageIndex];
        }
    }
}
