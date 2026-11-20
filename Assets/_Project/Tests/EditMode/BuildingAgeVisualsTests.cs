using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// U6/U7: the age-2 swap used to load raw UF FBX files, reset their import rotation to identity
    /// (model on its side) and keep their tiny native scale. These tests pin the fixed behaviour.
    /// </summary>
    public class BuildingAgeVisualsTests
    {
        private const string Buildings = "Assets/_Project/Prefabs/Final Prefabs/Buildings/";
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private GameObject Track(GameObject go) { _spawned.Add(go); return go; }

        private Building CreateBuildingWithVisual(string id)
        {
            var go = Track(new GameObject("TestBuilding_" + id));
            go.transform.rotation = Quaternion.Euler(0f, -45f, 0f);
            go.AddComponent<BoxCollider>();
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = Vector3.one * 3f;
            new GameObject("SelectionIndicator").transform.SetParent(go.transform, false);
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 1000, new Vector2Int(4, 4));
            b.SetConstructionProgress(1f);
            return b;
        }

        [Test]
        public void AgeSwap_KeepsAuthoredRotationAndScale_AndHidesOnlyOldModel()
        {
            var source = Track(new GameObject("Age2Source"));
            var srcVisual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            srcVisual.name = "Visual";
            srcVisual.transform.SetParent(source.transform, false);
            srcVisual.transform.localRotation = Quaternion.Euler(270f, 0f, 0f);
            srcVisual.transform.localScale = Vector3.one * 5f;

            var tc = CreateBuildingWithVisual("town_center");
            var ageVisuals = tc.GetComponent<BuildingAgeVisuals>();
            ageVisuals.SetAgePrefabs(source);
            ageVisuals.ApplyAgeVisual(2, playEffects: false);

            var inst = ageVisuals.DynamicVisualInstance;
            Assert.IsNotNull(inst, "age-2 model should be created");
            var visualRoot = tc.transform.Find("Visual");
            Assert.AreEqual(visualRoot, inst.transform.parent, "age model lives under Visual so construction hide/show covers it");
            Quaternion expected = tc.transform.rotation * Quaternion.Euler(270f, 0f, 0f);
            Assert.Less(Quaternion.Angle(expected, inst.transform.rotation), 0.5f, "import rotation must be preserved (not reset to identity)");
            Assert.AreEqual(5f, inst.transform.lossyScale.x, 0.01f, "authored scale must be preserved");
            Assert.IsNull(inst.GetComponent<Collider>(), "age model must not carry colliders");
            Assert.IsFalse(visualRoot.GetComponent<Renderer>().enabled, "old model renderer hidden");
            Assert.IsTrue(inst.GetComponent<Renderer>().enabled);
            Assert.IsTrue(tc.transform.Find("SelectionIndicator").gameObject.activeSelf, "selection indicator must stay");
        }

        [Test]
        public void AgeSwap_WithoutAgePrefab_KeepsAge1Model()
        {
            var range = CreateBuildingWithVisual("archery_range");
            var ageVisuals = range.GetComponent<BuildingAgeVisuals>();
            int before = range.transform.Find("Visual").childCount;

            ageVisuals.ApplyAgeVisual(2, playEffects: false);

            Assert.IsNull(ageVisuals.DynamicVisualInstance);
            Assert.AreEqual(before, range.transform.Find("Visual").childCount);
            Assert.IsTrue(range.transform.Find("Visual").GetComponent<Renderer>().enabled);
        }

        [TestCase("home tower.prefab", "Center/TownCenter_Age_2_Visual.prefab")]
        [TestCase("Walls/Wall_Age_1.prefab", "Walls/Wall_Age_2.prefab")]
        [TestCase("Walls/Wall_Door_Age_1.prefab", "Walls/Wall_Door_Age_2.prefab")]
        public void CatalogPrefab_HasAge2Visual(string prefab, string age2)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Buildings + prefab);
            Assert.IsNotNull(go, prefab);
            var v = go.GetComponent<BuildingAgeVisuals>();
            Assert.IsNotNull(v, prefab + " needs BuildingAgeVisuals");
            Assert.AreEqual(AssetDatabase.LoadAssetAtPath<GameObject>(Buildings + age2), v.Age2Prefab);
            Assert.IsNotNull(v.Age2Prefab.transform.Find("Visual"), "age-2 prefab needs a Visual child");
        }

        [Test]
        public void TownCenterAge2Visual_IsBiggerThanAge1()
        {
            float Size(GameObject root)
            {
                var b = new Bounds(); bool first = true;
                foreach (var r in root.transform.Find("Visual").GetComponentsInChildren<Renderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var wb = TransformBounds(r.transform.localToWorldMatrix, mf.sharedMesh.bounds);
                    if (first) { b = wb; first = false; } else b.Encapsulate(wb);
                }
                return b.size.x * b.size.y * b.size.z;
            }

            var age1 = AssetDatabase.LoadAssetAtPath<GameObject>(Buildings + "home tower.prefab");
            var age2 = AssetDatabase.LoadAssetAtPath<GameObject>(Buildings + "Center/TownCenter_Age_2_Visual.prefab");
            Assert.Greater(Size(age2), Size(age1));
        }

        private static Bounds TransformBounds(Matrix4x4 m, Bounds local)
        {
            var result = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }
    }
}
