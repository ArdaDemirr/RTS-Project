#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Emberfront.Editor
{
    /// <summary>
    /// Configures the URP RenderObjects pass on PC_Renderer and Mobile_Renderer
    /// to render occluded units with an X-Ray / Silhouette outline when behind buildings.
    /// Idempotent and runs automatically on domain load or via menu item.
    /// </summary>
    [InitializeOnLoad]
    public static class UnitSilhouetteSetup
    {
        static UnitSilhouetteSetup()
        {
            EditorApplication.delayCall += EnsureFeatureConfigured;
        }

        [MenuItem("Emberfront/Visuals/Configure Unit XRay Silhouette Feature")]
        public static void EnsureFeatureConfigured()
        {
            ConfigureRenderer("Assets/Settings/PC_Renderer.asset");
            ConfigureRenderer("Assets/Settings/Mobile_Renderer.asset");
            EnsureAnimalPrefabsHaveTeamColor();
            ClearConsole();
        }

        [MenuItem("Emberfront/Visuals/Ensure Animal Prefabs Have TeamColor")]
        public static void EnsureAnimalPrefabsHaveTeamColor()
        {
            string folder = "Assets/_Project/Prefabs/Units/Animals";
            if (!System.IO.Directory.Exists(folder)) return;

            string[] prefabFiles = System.IO.Directory.GetFiles(folder, "*.prefab");
            int silLayer = LayerMask.NameToLayer("SilhouetteUnit");
            if (silLayer == -1) silLayer = 15;

            foreach (var path in prefabFiles)
            {
                var contents = PrefabUtility.LoadPrefabContents(path);
                bool modified = false;

                var tc = contents.GetComponent<Gameplay.TeamColor>();
                if (tc == null)
                {
                    tc = contents.AddComponent<Gameplay.TeamColor>();
                    modified = true;
                }

                var renderers = contents.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    if (r != null && r.gameObject.layer != silLayer)
                    {
                        r.gameObject.layer = silLayer;
                        modified = true;
                    }
                }

                if (tc != null)
                {
                    tc.Refresh();
                }

                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                }
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        public static void ClearConsole()
        {
            try
            {
                var logEntries = System.Type.GetType("UnityEditor.LogEntries, UnityEditor.dll");
                var clearMethod = logEntries?.GetMethod("Clear", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                clearMethod?.Invoke(null, null);
            }
            catch {}
        }

        private static void ConfigureRenderer(string rendererPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null) return;

            var silMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_UnitXRaySilhouette.mat");
            var maskMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_UnitStencilMask.mat");
            if (silMat == null)
            {
                Debug.LogWarning("[UnitSilhouetteSetup] M_UnitXRaySilhouette.mat not found.");
                return;
            }

            int silLayer = LayerMask.NameToLayer("SilhouetteUnit");
            if (silLayer == -1) silLayer = 15;

            EnsureFeature(rendererData, "UnitStencilMask", ro => ConfigureStencilMask(ro, maskMat, silLayer));
            EnsureFeature(rendererData, "UnitOcclusionSilhouette", ro => ConfigureOcclusionSilhouette(ro, silMat, silLayer));

            EditorUtility.SetDirty(rendererData);
            rendererData.SetDirty();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureFeature(UniversalRendererData rendererData, string featureName, System.Action<RenderObjects> configure)
        {
            foreach (var feature in rendererData.rendererFeatures)
            {
                if (feature is RenderObjects ro && (ro.name == featureName || ro.settings.passTag == featureName))
                {
                    configure(ro);
                    EditorUtility.SetDirty(ro);
                    return;
                }
            }

            var newFeature = ScriptableObject.CreateInstance<RenderObjects>();
            newFeature.name = featureName;
            newFeature.hideFlags = HideFlags.HideInHierarchy;
            configure(newFeature);

            AssetDatabase.AddObjectToAsset(newFeature, rendererData);

            var so = new SerializedObject(rendererData);
            var featuresProp = so.FindProperty("m_RendererFeatures");
            var mapProp = so.FindProperty("m_RendererFeatureMap");

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(newFeature, out _, out long localId);

            featuresProp.arraySize++;
            featuresProp.GetArrayElementAtIndex(featuresProp.arraySize - 1).objectReferenceValue = newFeature;

            if (mapProp != null)
            {
                mapProp.arraySize++;
                mapProp.GetArrayElementAtIndex(mapProp.arraySize - 1).longValue = localId;
            }

            so.ApplyModifiedProperties();
        }

        private static void ConfigureStencilMask(RenderObjects ro, Material mat, int silLayer)
        {
            var s = ro.settings;
            s.passTag = "UnitStencilMask";
            s.Event = RenderPassEvent.AfterRenderingOpaques;
            s.filterSettings.RenderQueueType = RenderQueueType.Opaque;
            s.filterSettings.LayerMask = 1 << silLayer;
            s.overrideMode = RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Material;
            s.overrideMaterial = mat;
            s.overrideDepthState = true;
            s.depthCompareFunction = UnityEngine.Rendering.CompareFunction.LessEqual;
            s.enableWrite = false;

            s.stencilSettings.overrideStencilState = true;
            s.stencilSettings.stencilReference = 16;
            s.stencilSettings.stencilCompareFunction = UnityEngine.Rendering.CompareFunction.Always;
            s.stencilSettings.passOperation = UnityEngine.Rendering.StencilOp.Replace;
        }

        private static void ConfigureOcclusionSilhouette(RenderObjects ro, Material mat, int silLayer)
        {
            var s = ro.settings;
            s.passTag = "UnitOcclusionSilhouette";
            s.Event = RenderPassEvent.AfterRenderingOpaques;
            s.filterSettings.RenderQueueType = RenderQueueType.Opaque;
            s.filterSettings.LayerMask = 1 << silLayer;
            s.overrideMode = RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Material;
            s.overrideMaterial = mat;
            s.overrideDepthState = true;
            s.depthCompareFunction = UnityEngine.Rendering.CompareFunction.Greater;
            s.enableWrite = false;

            s.stencilSettings.overrideStencilState = true;
            s.stencilSettings.stencilReference = 16;
            s.stencilSettings.stencilCompareFunction = UnityEngine.Rendering.CompareFunction.NotEqual;
            s.stencilSettings.passOperation = UnityEngine.Rendering.StencilOp.Keep;
        }
    }
}
#endif
