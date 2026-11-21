using System.Collections.Generic;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Build safety: resource prefabs must use resources.json ids (JSON is the single source of truth via
    /// ResourceNode.InitializeFromDatabase), and runtime art must come from Resources catalogs, not AssetDatabase.
    /// </summary>
    public class BuildSafetyAndResourceIdTests
    {
        [Test]
        public void EveryResourcePrefab_NodeDefId_ExistsInResourcesJson()
        {
            GameDatabase.LoadAll();
            var bad = new List<string>();
            int checkedNodes = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                foreach (var node in go.GetComponentsInChildren<ResourceNode>(true))
                {
                    checkedNodes++;
                    if (!GameDatabase.TryGetResourceNode(node.NodeDefId, out _)) bad.Add($"{path} -> '{node.NodeDefId}'");
                }
            }
            Assert.Greater(checkedNodes, 0, "no ResourceNode prefabs found");
            Assert.IsEmpty(bad, "nodeDefId not in resources.json:\n" + string.Join("\n", bad));
        }

        [Test]
        public void RuntimeAssetCatalog_InResources_HasAllReferences()
        {
            var c = Resources.Load<RuntimeAssetCatalog>("RuntimeAssetCatalog");
            Assert.IsNotNull(c, "Resources/RuntimeAssetCatalog.asset missing");
            Assert.IsNotNull(c.destroyedBuildingPrefab, "destroyed building");
            Assert.IsNotNull(c.scaffoldPrefab, "scaffold");
            Assert.AreEqual(4, c.constructionStagePrefabs.Length);
            for (int i = 0; i < 4; i++) Assert.IsNotNull(c.constructionStagePrefabs[i], "stage " + (i + 1));
            Assert.IsNotNull(c.showcaseHouseB, "home_B_red");
            Assert.IsNotNull(c.showcaseWatchtowerB, "watchtower_B_red");
            Assert.IsNotNull(c.selectionBeamMaterial, "selection beam material");
            Assert.IsNotNull(c.selectionGroundRingMaterial, "selection ring material");
            Assert.IsNotNull(c.nameBarSprite, "name_bar sprite");
        }

        [Test]
        public void RuntimeShaders_ComeFromShaderRefs()
        {
            foreach (var p in new[] { "ShaderRefs/URP_Unlit", "ShaderRefs/URP_Unlit_Transparent", "ShaderRefs/URP_Lit", "ShaderRefs/URP_ParticlesUnlit", "ShaderRefs/SelectionBeam" })
                Assert.IsNotNull(Resources.Load<Material>(p), "Resources/" + p + ".mat missing");
            Assert.AreEqual(RuntimeShaders.UnlitName, RuntimeShaders.Unlit.name);
            Assert.AreEqual(RuntimeShaders.LitName, RuntimeShaders.Lit.name);
            Assert.AreEqual(RuntimeShaders.ParticlesUnlitName, RuntimeShaders.ParticlesUnlit.name);
            Assert.AreEqual(RuntimeShaders.SelectionBeamName, RuntimeShaders.SelectionBeam.name);
            Assert.IsTrue(Resources.Load<Material>("ShaderRefs/URP_Unlit_Transparent").IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
        }
    }
}
