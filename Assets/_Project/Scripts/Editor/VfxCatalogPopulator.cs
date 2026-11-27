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
            if (cat.fireMediumPrefab == null || cat.smokePlumePrefab == null || cat.moveMarkerRingPrefab == null || cat.buildingCollapseClip == null || cat.wallRubbleLargePrefab == null)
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

            // Use FreeQuickEffectsVol1 URP-upgraded prefabs (100% Unity 6 URP compatible, zero shader errors)
            var flames = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Flames_01.prefab");
            cat.fireSmallPrefab = flames;
            cat.fireMediumPrefab = flames;
            cat.fireBigPrefab = flames;
            cat.fireFloorPrefab = flames;

            cat.smokePlumePrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Smoke_01.prefab");
            cat.destructionSparksPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Explosion_01.prefab");
            cat.moveMarkerRingPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Shockwave_01.prefab");
            cat.rallyPointBeamPrefab = Load<GameObject>("Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_LootDrop_01.prefab");

            cat.wallRubbleLargePrefab = Load<GameObject>("Assets/_Project/Prefabs/ResourceBits/P_ResBit_Stone_Chunks_Large.prefab");
            cat.wallRubbleSmallPrefab = Load<GameObject>("Assets/_Project/Prefabs/ResourceBits/P_ResBit_Stone_Bricks_Stack_Small.prefab");

            cat.buildingCollapseClip = Load<AudioClip>("Assets/_Project/Audio/SFX/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/WAV Files/SFX/Spells/Rock Meteor Swarm 1.wav");
            cat.buildingCollapseClipAlt = Load<AudioClip>("Assets/_Project/Audio/SFX/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/OGG Files/SFX/Spells/Rock Wall 1.ogg");
            cat.fireLoopMediumClip = Load<AudioClip>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav");
            cat.fireLoopBigClip = Load<AudioClip>("Assets/_Project/Art/VFX/Vefects/Free Fire VFX URP/Audio/SFX_FireBig_L.wav");

            EditorUtility.SetDirty(cat);
            UpgradeFreeQuickEffectsMaterialsToUrp();
            AssetDatabase.SaveAssets();
            Debug.Log($"[VfxCatalogPopulator] Updated RuntimeAssetCatalog VFX & Audio (Fire={cat.fireMediumPrefab != null}, Smoke={cat.smokePlumePrefab != null}, Ring={cat.moveMarkerRingPrefab != null}, Rally={cat.rallyPointBeamPrefab != null}, CollapseSFX={cat.buildingCollapseClip != null}).");
        }

        [MenuItem("Emberfront/VFX/Upgrade FreeQuickEffects Materials to URP")]
        public static void UpgradeFreeQuickEffectsMaterialsToUrp()
        {
            Shader urpParticles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (urpParticles == null)
            {
                Debug.LogError("[VfxCatalogPopulator] Shader 'Universal Render Pipeline/Particles/Unlit' not found.");
                return;
            }

            string matFolder = "Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Materials";
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { matFolder });
            int upgraded = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.Contains("/Scene/")) continue;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                // Grab existing texture & tint before switching shader
                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                if (mainTex == null && mat.HasProperty("_BaseMap")) mainTex = mat.GetTexture("_BaseMap");

                Color tint = Color.white;
                if (mat.HasProperty("_TintColor")) tint = mat.GetColor("_TintColor");
                else if (mat.HasProperty("_BaseColor")) tint = mat.GetColor("_BaseColor");
                else if (mat.HasProperty("_Color")) tint = mat.GetColor("_Color");
                // Legacy Particles/Alpha Blended multiplies _TintColor by 2; normalize to clean bright tint
                tint = new Color(Mathf.Clamp01(tint.r * 1.4f), Mathf.Clamp01(tint.g * 1.4f), Mathf.Clamp01(tint.b * 1.4f), Mathf.Clamp01(tint.a * 1.4f));
                if (tint.a < 0.05f) tint = Color.white;

                mat.shader = urpParticles;
                if (mainTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
                }
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);

                // Configure URP Transparent Alpha-Blended Particle
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
                if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f); // Multiply
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Both sides (important for ground rings)

                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.DisableKeyword("_ALPHAMODULATE_ON");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                EditorUtility.SetDirty(mat);
                upgraded++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[VfxCatalogPopulator] Upgraded {upgraded} FreeQuickEffectsVol1 materials to URP Particles/Unlit.");
        }

        private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
    }
}
