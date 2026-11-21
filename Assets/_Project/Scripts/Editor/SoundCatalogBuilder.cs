using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Gameplay.Editor
{
    public static class SoundCatalogBuilder
    {
        private const string SfxRoot = "Assets/_Project/Audio/SFX";
        private const string CatalogPath = "Assets/_Project/Resources/SoundEffectCatalog.asset";
        private const string AmbiencePath = "Assets/_Project/Resources/AmbienceCatalog.asset";

        [MenuItem("Emberfront/Audio/Build Sound Effect Catalog")]
        public static SoundEffectCatalog BuildOrUpdateCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<SoundEffectCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<SoundEffectCatalog>();
                string resDir = Path.GetDirectoryName(CatalogPath);
                if (!Directory.Exists(resDir)) Directory.CreateDirectory(resDir);
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            // Male Voices
            catalog.maleSelectVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Expressions", "Nod");
            catalog.maleMoveVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Expressions", "Nod");
            catalog.maleAttackVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Attack", "");
            catalog.maleHitVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Hit", "");
            catalog.malePainVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Pain", "");
            catalog.maleEffortVoices = LoadClips("Voices - Essentials/Voice_Male/Voice_Male_Effort", "");

            // Weapons
            catalog.bowShoot = LoadSingleClip("Medieval Action - FX Pack 2.0/Bow.wav");
            catalog.arrowHits = LoadClips("Medieval Action - FX Pack 2.0", "Arrow");
            catalog.gunFires = LoadClips("Weapons of Choice FREE - Komposite Sound/GUN", "Pistol_01_Fire");
            catalog.bulletRicochets = LoadClips("Weapons of Choice FREE - Komposite Sound/BULLETS/Ricochets", "Ricochet");
            catalog.swordSwings = LoadClips("Medieval Action - FX Pack 2.0", "Sword Swish");
            catalog.swordHits = LoadSwordHitClips("Medieval Action - FX Pack 2.0");

            // Horses
            catalog.horseGallopSingle = LoadSingleClip("Medieval Action - FX Pack 2.0/Horse gallop (loop).wav");
            catalog.horseGallopGroup = LoadSingleClip("Medieval Action - FX Pack 2.0/Horses gallop (loop).wav");
            catalog.horseTrottingSingle = LoadSingleClip("Medieval Action - FX Pack 2.0/Horse trotting (loop).wav");
            catalog.horseTrottingGroup = LoadSingleClip("Medieval Action - FX Pack 2.0/Horses Trotting (loop).wav");
            catalog.horseNeighing = LoadClips("Medieval Action - FX Pack 2.0", "Horse neighing");

            // Battle & Forest
            catalog.battleLoop = LoadSingleClip("Medieval Action - FX Pack 2.0/Battle (loop).wav");
            catalog.battleCrowd = LoadSingleClip("Medieval Action - FX Pack 2.0/Battle crowd (loop).wav");
            catalog.forestAmbient = LoadSingleClip("Medieval Action - FX Pack 2.0/Forest ambient (loop).wav");
            catalog.forestNight = LoadSingleClip("Medieval Action - FX Pack 2.0/Forest at night (loop).wav");

            EditorUtility.SetDirty(catalog);

            // Also update AmbienceCatalog
            var ambCatalog = AssetDatabase.LoadAssetAtPath<AmbienceCatalog>(AmbiencePath);
            if (ambCatalog != null)
            {
                ambCatalog.forestAmbient = catalog.forestAmbient;
                ambCatalog.forestNight = catalog.forestNight;
                ambCatalog.battleLoop = catalog.battleLoop;
                ambCatalog.battleCrowd = catalog.battleCrowd;
                EditorUtility.SetDirty(ambCatalog);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[SoundCatalogBuilder] Successfully built and saved SoundEffectCatalog at {CatalogPath}!");
            return catalog;
        }

        private static AudioClip LoadSingleClip(string relativePath)
        {
            string fullPath = $"{SfxRoot}/{relativePath}";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(fullPath);
            if (clip == null)
            {
                Debug.LogWarning($"[SoundCatalogBuilder] Could not find clip at {fullPath}");
            }
            return clip;
        }

        private static AudioClip[] LoadClips(string relativeFolder, string nameFilter)
        {
            string folderPath = $"{SfxRoot}/{relativeFolder}";
            var list = new List<AudioClip>();

            if (!Directory.Exists(folderPath))
            {
                Debug.LogWarning($"[SoundCatalogBuilder] Folder does not exist: {folderPath}");
                return list.ToArray();
            }

            string[] files = Directory.GetFiles(folderPath, "*.wav");
            System.Array.Sort(files);

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                if (string.IsNullOrEmpty(nameFilter) || fileName.IndexOf(nameFilter, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string assetPath = file.Replace("\\", "/");
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (clip != null)
                    {
                        list.Add(clip);
                    }
                }
            }

            return list.ToArray();
        }

        private static AudioClip[] LoadSwordHitClips(string relativeFolder)
        {
            string folderPath = $"{SfxRoot}/{relativeFolder}";
            var list = new List<AudioClip>();

            if (!Directory.Exists(folderPath)) return list.ToArray();

            string[] files = Directory.GetFiles(folderPath, "Sword *.wav");
            System.Array.Sort(files);

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                // Exclude "Sword Swish"
                if (fileName.IndexOf("Swish", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    string assetPath = file.Replace("\\", "/");
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (clip != null) list.Add(clip);
                }
            }

            return list.ToArray();
        }
    }
}
