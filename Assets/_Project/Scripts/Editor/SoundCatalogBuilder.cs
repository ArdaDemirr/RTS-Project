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

            // Weapons (Medieval Action FX & Weapons of Choice)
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

            // Battle & Forest Ambience
            catalog.battleLoop = LoadSingleClip("Medieval Action - FX Pack 2.0/Battle (loop).wav");
            catalog.battleCrowd = LoadSingleClip("Medieval Action - FX Pack 2.0/Battle crowd (loop).wav");
            catalog.forestAmbient = LoadSingleClip("Medieval Action - FX Pack 2.0/Forest ambient (loop).wav");
            catalog.forestNight = null; // Crickets/cicadas removed per user request

            // -----------------------------------------------------------------
            // Free Fantasy SFX Pack By TomMusic Integration
            // -----------------------------------------------------------------
            string tomBase = FindTomMusicSfxRoot();
            if (!string.IsNullOrEmpty(tomBase))
            {
                // Chopping and Mining
                string chopMineFolder = Path.Combine(tomBase, "Chopping and Mining").Replace('\\', '/');
                catalog.woodChopClips = LoadClipsDirect(chopMineFolder, "chop");
                catalog.miningClips = LoadClipsDirect(chopMineFolder, "mine");
                catalog.buildingHammerClips = catalog.miningClips;

                // Footsteps
                string dirtFolder = Path.Combine(tomBase, "Footsteps/Dirt").Replace('\\', '/');
                catalog.footstepDirtWalk = LoadClipsDirect(dirtFolder, "Dirt Walk");
                catalog.footstepDirtRun = LoadClipsDirect(dirtFolder, "Dirt Run");
                catalog.footstepDirtChainWalk = LoadClipsDirect(dirtFolder, "Dirt Chain Walk");
                catalog.footstepDirtChainRun = LoadClipsDirect(dirtFolder, "Dirt Chain Run");

                string stoneFolder = Path.Combine(tomBase, "Footsteps/Stone").Replace('\\', '/');
                catalog.footstepStoneWalk = LoadClipsDirect(stoneFolder, "Stone Walk");
                catalog.footstepStoneRun = LoadClipsDirect(stoneFolder, "Stone Run");
                catalog.footstepStoneChainWalk = LoadClipsDirect(stoneFolder, "Stone Chain Walk");
                catalog.footstepStoneChainRun = LoadClipsDirect(stoneFolder, "Stone Chain Run");

                string woodFolder = Path.Combine(tomBase, "Footsteps/Wood").Replace('\\', '/');
                catalog.footstepWoodWalk = LoadClipsDirect(woodFolder, "Wood Walk");
                catalog.footstepWoodRun = LoadClipsDirect(woodFolder, "Wood Run");
                catalog.footstepWoodChainWalk = LoadClipsDirect(woodFolder, "Wood Chain Walk");
                catalog.footstepWoodChainRun = LoadClipsDirect(woodFolder, "Wood Chain Run");

                string waterFolder = Path.Combine(tomBase, "Footsteps/Water").Replace('\\', '/');
                catalog.footstepWaterWalk = LoadClipsDirect(waterFolder, "Water Walk");
                catalog.footstepWaterRun = LoadClipsDirect(waterFolder, "Water Run");
                catalog.footstepWaterChainWalk = LoadClipsDirect(waterFolder, "Water Chain Walk");
                catalog.footstepWaterChainRun = LoadClipsDirect(waterFolder, "Water Chain Run");

                // Attacks - Bow & Sword
                string bowFolder = Path.Combine(tomBase, "Attacks/Bow Attacks Hits and Blocks").Replace('\\', '/');
                catalog.bowAttacks = LoadClipsDirect(bowFolder, "Bow Attack");
                catalog.bowImpactHits = LoadClipsDirect(bowFolder, "Bow Impact Hit");
                catalog.bowBlocks = LoadClipsDirect(bowFolder, "Bow Blocked");

                string swordFolder = Path.Combine(tomBase, "Attacks/Sword Attacks Hits and Blocks").Replace('\\', '/');
                catalog.swordAttacks = LoadClipsDirect(swordFolder, "Sword Attack");
                catalog.swordImpactHits = LoadClipsDirect(swordFolder, "Sword Impact Hit");
                catalog.swordBlocks = LoadClipsDirect(swordFolder, "Sword Blocked");
                catalog.swordParries = LoadClipsDirect(swordFolder, "Sword Parry");

                // Spells
                string spellsFolder = Path.Combine(tomBase, "Spells").Replace('\\', '/');
                catalog.spellCasts = LoadClipsDirect(spellsFolder, "Throw");
                if (catalog.spellCasts == null || catalog.spellCasts.Length == 0)
                {
                    catalog.spellCasts = LoadClipsDirect(spellsFolder, "Fireball");
                }
                catalog.spellImpacts = LoadClipsDirect(spellsFolder, "Impact");

                // Doors, Gates & Chests
                string doorsFolder = Path.Combine(tomBase, "Doors Gates and Chests").Replace('\\', '/');
                catalog.doorOpenClips = LoadClipsDirect(doorsFolder, "Open");
                catalog.doorCloseClips = LoadClipsDirect(doorsFolder, "Close");
                catalog.gateOpenClips = LoadClipsDirect(doorsFolder, "Gate");
                catalog.gateCloseClips = LoadClipsDirect(doorsFolder, "Gate");
            }

            // -----------------------------------------------------------------
            // AoE2 / AoE3 Gameplay Event & Per-Building Selection SFX
            // -----------------------------------------------------------------
            catalog.unitCreatedMilitary = LoadSingleClip("AoE2/unit_created_military.ogg");
            catalog.unitCreatedWorker = LoadSingleClip("AoE2/unit_created_worker.ogg");
            catalog.ageAdvance = LoadSingleClip("AoE2/age_advance.ogg");
            catalog.researchComplete = LoadSingleClip("AoE2/research_complete.ogg");
            catalog.underAttackAlert = LoadSingleClip("AoE2/under_attack_alert.ogg");

            var buildingSelectList = new List<SoundEffectCatalog.BuildingSelectAudio>();
            string buildingsSfxDir = $"{SfxRoot}/AoE2/Buildings";
            if (Directory.Exists(buildingsSfxDir))
            {
                string[] oggFiles = Directory.GetFiles(buildingsSfxDir, "select_*.ogg");
                System.Array.Sort(oggFiles);
                foreach (string file in oggFiles)
                {
                    string assetPath = file.Replace('\\', '/');
                    if (assetPath.StartsWith(Application.dataPath))
                    {
                        assetPath = "Assets" + assetPath.Substring(Application.dataPath.Length);
                    }
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (clip == null) continue;

                    string stem = Path.GetFileNameWithoutExtension(file);
                    string buildingId = stem.StartsWith("select_") ? stem.Substring("select_".Length) : stem;
                    buildingSelectList.Add(new SoundEffectCatalog.BuildingSelectAudio
                    {
                        buildingId = buildingId,
                        clip = clip
                    });
                }
            }
            catalog.buildingSelectClips = buildingSelectList.ToArray();
            catalog.buildingSelectFallback = catalog.GetBuildingSelectClip("town_center");
            if (catalog.buildingSelectFallback == null && buildingSelectList.Count > 0)
            {
                catalog.buildingSelectFallback = buildingSelectList[0].clip;
            }

            EditorUtility.SetDirty(catalog);

            // Also update AmbienceCatalog
            var ambCatalog = AssetDatabase.LoadAssetAtPath<AmbienceCatalog>(AmbiencePath);
            if (ambCatalog != null)
            {
                ambCatalog.forestAmbient = catalog.forestAmbient;
                // Crickets/cicadas and night insect loops removed per user request
                ambCatalog.cicadas = null;
                ambCatalog.forestNight = null;

                string tomBgs = FindTomMusicBgsRoot();
                if (!string.IsNullOrEmpty(tomBgs))
                {
                    string forestDayPath = Path.Combine(tomBgs, "Forest Day/Forest Day.wav").Replace('\\', '/');
                    ambCatalog.forestDay = LoadSingleClipDirect(forestDayPath);
                }

                ambCatalog.battleLoop = catalog.battleLoop;
                ambCatalog.battleCrowd = catalog.battleCrowd;
                EditorUtility.SetDirty(ambCatalog);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[SoundCatalogBuilder] Successfully built and saved SoundEffectCatalog at {CatalogPath}!");
            return catalog;
        }

        private static string FindTomMusicBgsRoot()
        {
            string primary = $"{SfxRoot}/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/WAV Files/BGS Loops";
            if (Directory.Exists(primary)) return primary;

            string fallback = $"{SfxRoot}/Free Fantasy SFX Pack By TomMusic/WAV Files/BGS Loops";
            if (Directory.Exists(fallback)) return fallback;

            return null;
        }

        private static AudioClip LoadSingleClipDirect(string fullFilePath)
        {
            string assetPath = fullFilePath.Replace('\\', '/');
            if (assetPath.StartsWith(Application.dataPath))
            {
                assetPath = "Assets" + assetPath.Substring(Application.dataPath.Length);
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        }

        private static string FindTomMusicSfxRoot()
        {
            string primary = $"{SfxRoot}/Free Fantasy SFX Pack By TomMusic/Free Fantasy SFX Pack By TomMusic/WAV Files/SFX";
            if (Directory.Exists(primary)) return primary;

            string fallback = $"{SfxRoot}/Free Fantasy SFX Pack By TomMusic/WAV Files/SFX";
            if (Directory.Exists(fallback)) return fallback;

            return null;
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
            return LoadClipsDirect(folderPath, nameFilter);
        }

        private static AudioClip[] LoadClipsDirect(string folderPath, string nameFilter)
        {
            var list = new List<AudioClip>();
            if (!Directory.Exists(folderPath))
            {
                return list.ToArray();
            }

            string[] files = Directory.GetFiles(folderPath, "*.wav");
            System.Array.Sort(files);

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                if (!string.IsNullOrEmpty(nameFilter) && !fileName.ToLowerInvariant().Contains(nameFilter.ToLowerInvariant()))
                {
                    continue;
                }

                string assetPath = file.Replace('\\', '/');
                if (assetPath.StartsWith(Application.dataPath))
                {
                    assetPath = "Assets" + assetPath.Substring(Application.dataPath.Length);
                }

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                if (clip != null)
                {
                    list.Add(clip);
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
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (fileName.StartsWith("Sword Swish")) continue;

                string assetPath = file.Replace('\\', '/');
                if (assetPath.StartsWith(Application.dataPath))
                {
                    assetPath = "Assets" + assetPath.Substring(Application.dataPath.Length);
                }

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                if (clip != null)
                {
                    list.Add(clip);
                }
            }

            return list.ToArray();
        }
    }
}
