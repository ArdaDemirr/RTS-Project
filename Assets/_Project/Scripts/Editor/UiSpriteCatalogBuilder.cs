using System.Collections.Generic;
using Emberfront.UI.TacticalHUD;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Emberfront.Editor
{
    /// <summary>Generates Resources/UiSpriteCatalog.asset from Art/UI so HUD icons ship in standalone builds.</summary>
    public class UiSpriteCatalogBuilder : IPreprocessBuildWithReport
    {
        const string UiRoot = "Assets/_Project/Art/UI";
        const string CatalogPath = "Assets/_Project/Resources/UiSpriteCatalog.asset";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => Rebuild();

        [MenuItem("Emberfront/UI/Rebuild Sprite Catalog")]
        public static void Rebuild()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UiSpriteCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<UiSpriteCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            var keys = new List<string>();
            var sprites = new List<Sprite>();
            var textures = new List<Texture2D>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { UiRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) continue;
                keys.Add(path.Substring(UiRoot.Length + 1));
                sprites.Add(AssetDatabase.LoadAssetAtPath<Sprite>(path));
                textures.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            }

            catalog.keys = keys.ToArray();
            catalog.sprites = sprites.ToArray();
            catalog.textures = textures.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[UiSpriteCatalog] {keys.Count} UI textures registered.");
        }
    }
}
