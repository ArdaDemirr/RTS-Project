using System.Collections.Generic;
using System.IO;
using Emberfront.Core;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class UnitSilhouetteTests
    {
        private List<GameObject> _createdObjects;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
            GameAuthority.LocalSlot = PlayerSlot.P1;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
            PlayerState.ResetAll();
        }

        [Test]
        public void UnitSilhouetteShaders_ExistAndHaveRequiredConfigurations()
        {
            string silhouetteShaderPath = "Assets/_Project/Art/Shaders/UnitXRaySilhouette.shader";
            string stencilMaskShaderPath = "Assets/_Project/Art/Shaders/UnitStencilMask.shader";

            Assert.IsTrue(File.Exists(silhouetteShaderPath), "UnitXRaySilhouette.shader file must exist.");
            Assert.IsTrue(File.Exists(stencilMaskShaderPath), "UnitStencilMask.shader file must exist.");

            string silText = File.ReadAllText(silhouetteShaderPath);
            Assert.IsTrue(silText.Contains("Custom/UnitXRaySilhouette"), "Shader name must be Custom/UnitXRaySilhouette.");
            Assert.IsTrue(silText.Contains("ZTest Greater"), "Shader must use ZTest Greater for occlusion rendering.");
            Assert.IsTrue(silText.Contains("ZWrite Off"), "Shader must have ZWrite Off.");
            Assert.IsTrue(silText.Contains("DOTS_INSTANCING_ON"), "Shader must declare DOTS_INSTANCING_ON for GPU Resident Drawer.");
            Assert.IsTrue(silText.Contains("Stencil"), "Shader must use Stencil to prevent self-occlusion.");
            Assert.IsTrue(silText.Contains("_CustomSilhouetteColor"), "Shader must support per-unit _CustomSilhouetteColor property.");

            string maskText = File.ReadAllText(stencilMaskShaderPath);
            Assert.IsTrue(maskText.Contains("Custom/UnitStencilMask"), "Shader name must be Custom/UnitStencilMask.");
            Assert.IsTrue(maskText.Contains("ColorMask 0"), "Mask shader must not output color.");
            Assert.IsTrue(maskText.Contains("ZWrite Off"), "Mask shader must have ZWrite Off.");
            Assert.IsTrue(maskText.Contains("ZTest LEqual"), "Mask shader must test LessEqual.");
            Assert.IsTrue(maskText.Contains("DOTS_INSTANCING_ON"), "Mask shader must declare DOTS_INSTANCING_ON for GPU Resident Drawer.");
        }

        [Test]
        public void UnitSilhouetteMaterials_ExistAndConfigured()
        {
            string silMatPath = "Assets/_Project/Art/Materials/M_UnitXRaySilhouette.mat";
            string maskMatPath = "Assets/_Project/Art/Materials/M_UnitStencilMask.mat";

            Assert.IsTrue(File.Exists(silMatPath), "M_UnitXRaySilhouette.mat file must exist.");
            Assert.IsTrue(File.Exists(maskMatPath), "M_UnitStencilMask.mat file must exist.");

            var silMat = AssetDatabase.LoadAssetAtPath<Material>(silMatPath);
            Assert.IsNotNull(silMat, "Silhouette material must load via AssetDatabase.");
            Assert.AreEqual("Custom/UnitXRaySilhouette", silMat.shader.name, "Material must use Custom/UnitXRaySilhouette shader.");

            var maskMat = AssetDatabase.LoadAssetAtPath<Material>(maskMatPath);
            Assert.IsNotNull(maskMat, "Mask material must load via AssetDatabase.");
            Assert.AreEqual("Custom/UnitStencilMask", maskMat.shader.name, "Material must use Custom/UnitStencilMask shader.");
        }

        [Test]
        public void TeamColor_ReturnsDistinctSilhouetteColorsPerTeam()
        {
            var go = new GameObject("TestUnit_Colors");
            _createdObjects.Add(go);
            var tc = go.AddComponent<TeamColor>();

            Color p1Color = tc.GetSilhouetteColor(PlayerSlot.P1);
            Color p2Color = tc.GetSilhouetteColor(PlayerSlot.P2);
            Color neutralColor = tc.GetSilhouetteColor(PlayerSlot.None);

            // P1: Electric Blue (dominant blue)
            Assert.Greater(p1Color.b, p1Color.r, "P1 silhouette must be dominantly blue.");
            Assert.Greater(p1Color.b, 0.7f, "P1 silhouette blue channel must be bright.");

            // P2: Crimson Red (dominant red)
            Assert.Greater(p2Color.r, p2Color.b, "P2 silhouette must be dominantly red.");
            Assert.Greater(p2Color.r, 0.7f, "P2 silhouette red channel must be bright.");

            // Neutral: Amber Gold
            Assert.Greater(neutralColor.r, 0.7f, "Neutral silhouette red channel must be high.");
            Assert.Greater(neutralColor.g, 0.6f, "Neutral silhouette green channel must form gold/amber.");

            // Ensure distinct
            Assert.AreNotEqual(p1Color, p2Color, "P1 and P2 silhouettes must be distinct.");
            Assert.AreNotEqual(p1Color, neutralColor, "P1 and neutral silhouettes must be distinct.");
        }

        [Test]
        public void TeamColor_ReturnsMinimapColorForAnimals()
        {
            var go = new GameObject("TestAnimal_Colors");
            _createdObjects.Add(go);
            var unit = go.AddComponent<Unit>();
            unit.Initialize("stag_1", "Stag", UnitRole.Animal, 80, 0, 4.0f, PlayerSlot.None);

            var tc = go.AddComponent<TeamColor>();
            Color animalColor = tc.GetSilhouetteColor(PlayerSlot.None);

            // Animal silhouette: warm caramel/brown matching minimap
            Assert.Greater(animalColor.r, animalColor.b, "Animal silhouette red channel must exceed blue (warm brown tone).");
            Assert.Greater(animalColor.g, animalColor.b, "Animal silhouette green channel must exceed blue (brown tone).");
            Assert.Greater(animalColor.a, 0.5f, "Animal silhouette alpha must be solid.");
            Assert.AreEqual(tc.AnimalSilhouetteColor, animalColor, "Must match AnimalSilhouetteColor property.");
        }

        [Test]
        public void TeamColor_Refresh_AssignsSilhouetteUnitLayerToAllUnitRenderers()
        {
            int silhouetteLayer = LayerMask.NameToLayer("SilhouetteUnit");
            if (silhouetteLayer == -1) silhouetteLayer = 15;

            // 1. Friendly Unit
            var friendlyGo = new GameObject("Soldier_Friendly");
            _createdObjects.Add(friendlyGo);
            var u1 = friendlyGo.AddComponent<Unit>();
            u1.Initialize("soldier_p1", "Soldier", UnitRole.Melee, 100, 10, 1.5f, PlayerSlot.P1);
            var tc1 = friendlyGo.AddComponent<TeamColor>();
            var b1 = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            b1.transform.SetParent(friendlyGo.transform, false);
            tc1.Refresh();
            Assert.AreEqual(silhouetteLayer, b1.layer, "Friendly unit child renderer must be on SilhouetteUnit layer.");

            // 2. Enemy Unit
            var enemyGo = new GameObject("Soldier_Enemy");
            _createdObjects.Add(enemyGo);
            var u2 = enemyGo.AddComponent<Unit>();
            u2.Initialize("soldier_p2", "Enemy Soldier", UnitRole.Melee, 100, 10, 1.5f, PlayerSlot.P2);
            var tc2 = enemyGo.AddComponent<TeamColor>();
            var b2 = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            b2.transform.SetParent(enemyGo.transform, false);
            tc2.Refresh();
            Assert.AreEqual(silhouetteLayer, b2.layer, "Enemy unit child renderer must be on SilhouetteUnit layer.");

            // 3. Animal Unit
            var animalGo = new GameObject("Animal_Stag");
            _createdObjects.Add(animalGo);
            var u3 = animalGo.AddComponent<Unit>();
            u3.Initialize("stag", "Stag", UnitRole.Animal, 80, 0, 4.0f, PlayerSlot.None);
            var tc3 = animalGo.AddComponent<TeamColor>();
            var b3 = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            b3.transform.SetParent(animalGo.transform, false);
            tc3.Refresh();
            Assert.AreEqual(silhouetteLayer, b3.layer, "Animal unit child renderer must be on SilhouetteUnit layer.");
        }

        [Test]
        public void TeamColor_Refresh_AppliesBlueSilhouetteToFriendlyUnits()
        {
            var rootGo = new GameObject("Soldier_P1");
            _createdObjects.Add(rootGo);
            var unit = rootGo.AddComponent<Unit>();
            unit.Initialize("soldier_p1", "Soldier P1", UnitRole.Melee, 100, 10, 1.5f, PlayerSlot.P1);
            var tc = rootGo.AddComponent<TeamColor>();

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(rootGo.transform, false);
            var renderer = body.GetComponent<Renderer>();

            tc.Refresh();

            var mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);

            int propId = Shader.PropertyToID("_CustomSilhouetteColor");
            Color appliedColor = mpb.GetColor(propId);
            Color expectedColor = tc.GetSilhouetteColor(PlayerSlot.P1);

            Assert.AreEqual(expectedColor.r, appliedColor.r, 0.01f, "Applied red channel must match P1 silhouette.");
            Assert.AreEqual(expectedColor.b, appliedColor.b, 0.01f, "Applied blue channel must match P1 silhouette.");
            Assert.Greater(appliedColor.b, appliedColor.r, "P1 must be dominantly blue.");
        }

        [Test]
        public void TeamColor_Refresh_AppliesRedSilhouetteToEnemyUnits()
        {
            var rootGo = new GameObject("Soldier_P2");
            _createdObjects.Add(rootGo);
            var unit = rootGo.AddComponent<Unit>();
            unit.Initialize("soldier_p2", "Enemy Soldier P2", UnitRole.Melee, 100, 10, 1.5f, PlayerSlot.P2);
            var tc = rootGo.AddComponent<TeamColor>();

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(rootGo.transform, false);
            var renderer = body.GetComponent<Renderer>();

            tc.Refresh();

            var mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);

            int propId = Shader.PropertyToID("_CustomSilhouetteColor");
            Color appliedColor = mpb.GetColor(propId);
            Color expectedColor = tc.GetSilhouetteColor(PlayerSlot.P2);

            Assert.AreEqual(expectedColor.r, appliedColor.r, 0.01f, "Applied red channel must match P2 silhouette.");
            Assert.AreEqual(expectedColor.b, appliedColor.b, 0.01f, "Applied blue channel must match P2 silhouette.");
            Assert.Greater(appliedColor.r, appliedColor.b, "P2 must be dominantly red.");
        }

        [Test]
        public void TeamColor_Refresh_AppliesAnimalSilhouetteToAnimalUnits()
        {
            var rootGo = new GameObject("Animal_Stag");
            _createdObjects.Add(rootGo);
            var unit = rootGo.AddComponent<Unit>();
            unit.Initialize("stag", "Stag", UnitRole.Animal, 80, 0, 4.0f, PlayerSlot.None);
            var tc = rootGo.AddComponent<TeamColor>();

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(rootGo.transform, false);
            var renderer = body.GetComponent<Renderer>();

            tc.Refresh();

            var mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);

            int propId = Shader.PropertyToID("_CustomSilhouetteColor");
            Color appliedColor = mpb.GetColor(propId);
            Color expectedColor = tc.AnimalSilhouetteColor;

            Assert.AreEqual(expectedColor.r, appliedColor.r, 0.01f, "Applied red channel must match animal silhouette.");
            Assert.AreEqual(expectedColor.g, appliedColor.g, 0.01f, "Applied green channel must match animal silhouette.");
            Assert.AreEqual(expectedColor.b, appliedColor.b, 0.01f, "Applied blue channel must match animal silhouette.");
        }

        [Test]
        public void RendererAssets_HaveTwoPassStencilMaskAndSilhouetteConfigured()
        {
            string pcPath = "Assets/Settings/PC_Renderer.asset";
            string mobilePath = "Assets/Settings/Mobile_Renderer.asset";

            Assert.IsTrue(File.Exists(pcPath), "PC_Renderer.asset must exist.");
            Assert.IsTrue(File.Exists(mobilePath), "Mobile_Renderer.asset must exist.");

            string pcYaml = File.ReadAllText(pcPath);
            Assert.IsTrue(pcYaml.Contains("UnitStencilMask"), "PC_Renderer must contain UnitStencilMask pass.");
            Assert.IsTrue(pcYaml.Contains("UnitOcclusionSilhouette"), "PC_Renderer must contain UnitOcclusionSilhouette pass.");
            Assert.IsTrue(pcYaml.Contains("m_Bits: 32768"), "PC_Renderer must filter Layer 15 (SilhouetteUnit, mask 32768).");

            string mobileYaml = File.ReadAllText(mobilePath);
            Assert.IsTrue(mobileYaml.Contains("UnitStencilMask"), "Mobile_Renderer must contain UnitStencilMask pass.");
            Assert.IsTrue(mobileYaml.Contains("UnitOcclusionSilhouette"), "Mobile_Renderer must contain UnitOcclusionSilhouette pass.");
            Assert.IsTrue(mobileYaml.Contains("m_Bits: 32768"), "Mobile_Renderer must filter Layer 15 (SilhouetteUnit, mask 32768).");
        }
    }
}
