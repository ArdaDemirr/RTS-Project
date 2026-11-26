using System;
using System.Collections.Generic;
using System.IO;
using Emberfront.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Editor
{
    /// <summary>
    /// Automatically populates Resources/UnitVoiceCatalog.asset from Assets/_Project/Audio/Voice/<unitId>/*.mp3
    /// so all 9 units' Turkish voiceovers work in both Editor and standalone builds.
    /// </summary>
    [InitializeOnLoad]
    public static class UnitVoiceCatalogPopulator
    {
        private const string VoiceRoot = "Assets/_Project/Audio/Voice";
        private const string CatalogAssetPath = "Assets/_Project/Resources/UnitVoiceCatalog.asset";

        private static readonly string[] KnownUnits =
        {
            "worker", "spearman", "swordsman", "archer", "rifleman",
            "cavalry", "knight", "horse_archer", "horse_rifleman"
        };

        static UnitVoiceCatalogPopulator()
        {
            EditorApplication.delayCall += EnsureCatalogPopulated;
        }

        private static void EnsureCatalogPopulated()
        {
            if (Application.isPlaying) return;
            var existing = AssetDatabase.LoadAssetAtPath<UnitVoiceCatalog>(CatalogAssetPath);
            if (existing != null && existing.unitSets != null && existing.unitSets.Length >= KnownUnits.Length)
            {
                bool allFilled = true;
                for (int i = 0; i < existing.unitSets.Length; i++)
                {
                    var s = existing.unitSets[i];
                    if (s == null || s.selectClips == null || s.selectClips.Length == 0)
                    {
                        allFilled = false;
                        break;
                    }
                }
                if (allFilled) return;
            }
            RebuildCatalog();
        }

        [MenuItem("Emberfront/Audio/Rebuild Unit Voice Catalog")]
        public static void RebuildCatalog()
        {
            if (!AssetDatabase.IsValidFolder(VoiceRoot))
            {
                Debug.LogWarning($"[UnitVoiceCatalogPopulator] Folder missing: {VoiceRoot}");
                return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/_Project/Resources"))
            {
                AssetDatabase.CreateFolder("Assets/_Project", "Resources");
            }

            var catalog = AssetDatabase.LoadAssetAtPath<UnitVoiceCatalog>(CatalogAssetPath);
            bool created = false;
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<UnitVoiceCatalog>();
                created = true;
            }

            var sets = new List<UnitVoiceSet>();
            int totalClips = 0;

            for (int u = 0; u < KnownUnits.Length; u++)
            {
                string unitId = KnownUnits[u];
                string unitFolder = $"{VoiceRoot}/{unitId}";
                if (!AssetDatabase.IsValidFolder(unitFolder)) continue;

                var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { unitFolder });
                var select = new List<AudioClip>();
                var move = new List<AudioClip>();
                var attack = new List<AudioClip>();
                var gWood = new List<AudioClip>();
                var gMine = new List<AudioClip>();
                var gHunt = new List<AudioClip>();
                var gFarm = new List<AudioClip>();
                var build = new List<AudioClip>();
                var repair = new List<AudioClip>();

                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip == null) continue;
                    string fname = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

                    if (fname.StartsWith("select_")) select.Add(clip);
                    else if (fname.StartsWith("move_")) move.Add(clip);
                    else if (fname.StartsWith("attack_")) attack.Add(clip);
                    else if (fname.StartsWith("gather_wood_")) gWood.Add(clip);
                    else if (fname.StartsWith("gather_mine_")) gMine.Add(clip);
                    else if (fname.StartsWith("gather_hunt_")) gHunt.Add(clip);
                    else if (fname.StartsWith("gather_farm_")) gFarm.Add(clip);
                    else if (fname.StartsWith("build_")) build.Add(clip);
                    else if (fname.StartsWith("repair_")) repair.Add(clip);
                }

                totalClips += select.Count + move.Count + attack.Count + gWood.Count + gMine.Count + gHunt.Count + gFarm.Count + build.Count + repair.Count;

                sets.Add(new UnitVoiceSet
                {
                    unitId = unitId,
                    selectClips = select.ToArray(),
                    moveClips = move.ToArray(),
                    attackClips = attack.ToArray(),
                    gatherWoodClips = gWood.ToArray(),
                    gatherMineClips = gMine.ToArray(),
                    gatherHuntClips = gHunt.ToArray(),
                    gatherFarmClips = gFarm.ToArray(),
                    buildClips = build.ToArray(),
                    repairClips = repair.ToArray(),
                });
            }

            catalog.unitSets = sets.ToArray();
            if (created)
            {
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[UnitVoiceCatalogPopulator] Saved {CatalogAssetPath}: {sets.Count} units, {totalClips} voice clips.");
        }
    }
}
