using Emberfront.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Editor
{
    /// <summary>
    /// Wires Vefects URP Fire, GabrielAguiar FreeQuickEffectsVol1 (Smoke, Sparks, Shockwave Move Marker,
    /// LootDrop Rally Beam), and Building Collapse/Fire Audio into Resources/RuntimeAssetCatalog.asset.
    /// </summary>
    [InitializeOnLoad]
    public static class VfxCatalogPopulator
    {
        private const string CatalogPath = "Assets/_Project/Resources/RuntimeAssetCatalog.asset";

        static VfxCatalogPopulator()
        {
            EditorApplication.delayCall += PopulateIfMissing;
        }

        private static void PopulateIfMissing()
        {
            var cat = AssetDatabase.LoadAssetAtPath<RuntimeAssetCatalog>(CatalogPath);
            if (cat == null) return;
            if (cat.fireMediumPrefab == null || cat.smokePlumePrefab == null || cat.moveMarkerRingPrefab == null || cat.buildingCollapseClip == null)
            {
                PopulateCatalog();
            }
        }

        [MenuItem("Emberfront/VFX/Populate RuntimeAssetCatalog VFX & Audio")]
        public static void PopulateCatalog()
        {
            var cat = AssetDatabase.LoadAssetAtPath<RuntimeAssetCatalog>(CatalogPath);
            if (cat == null)
            {
                Debug.LogWarning($"[VfxCatalogPopulator] {CatalogPath} not found.");
                return;
            }

            cat.fireSmallPrefab = Load<GameObject>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab");
            cat.fireMediumPrefab = Load<GameObject>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium.prefab");
            cat.fireBigPrefab = Load<GameObject>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Big.prefab");
            cat.fireFloorPrefab = Load<GameObject>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Particles/VFX_Fire_Floor_01.prefab");

            cat.smokePlumePrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Smoke_01.prefab");
            cat.destructionSparksPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Sparks_01.prefab");
            cat.moveMarkerRingPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Shockwave_01.prefab");
            cat.rallyPointBeamPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_LootDrop_01.prefab");

            cat.buildingCollapseClip = Load<AudioClip>("Assets/_Project/Audio/SFX/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/WAV Files/SFX/Spells/Rock Meteor Swarm 1.wav");
            cat.buildingCollapseClipAlt = Load<AudioClip>("Assets/_Project/Audio/SFX/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/OGG Files/SFX/Spells/Rock Wall 1.ogg");
            cat.fireLoopMediumClip = Load<AudioClip>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav");
            cat.fireLoopBigClip = Load<AudioClip>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Audio/SFX_FireBig_L.wav");

            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            Debug.Log($"[VfxCatalogPopulator] Updated RuntimeAssetCatalog VFX & Audio (Fire={cat.fireMediumPrefab != null}, Smoke={cat.smokePlumePrefab != null}, Ring={cat.moveMarkerRingPrefab != null}, Rally={cat.rallyPointBeamPrefab != null}, CollapseSFX={cat.buildingCollapseClip != null}).");
        }

        private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
    }
}
