using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Trailer bug "walls float / rise into the air": a wall/gate site sinks its "Visual" below ground and raises it
    /// with progress; the Age II model was attached under the sunk Visual keeping its world height, so it started on
    /// the ground, rose with progress and ended ~2.5 m in the air. The model must sit on the ground when finished.
    /// </summary>
    public class WallGroundSnapTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        private GameObject Track(GameObject go) { _spawned.Add(go); return go; }

        private Building CreateWall(string id)
        {
            var go = Track(new GameObject("TestWall_" + id));
            go.AddComponent<BoxCollider>();
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = new Vector3(6f, 3f, 0.5f);
            visual.transform.localPosition = new Vector3(0f, 1.5f, 0f);   // bottom on the ground
            new GameObject("SelectionIndicator").transform.SetParent(go.transform, false);
            var b = go.AddComponent<Building>();
            b.Initialize(id, id, 1000, new Vector2Int(6, 2));
            return b;
        }

        private GameObject Age2Source()
        {
            var source = Track(new GameObject("Wall_Age_2_Source"));
            var v = GameObject.CreatePrimitive(PrimitiveType.Cube);
            v.name = "Visual";
            Object.DestroyImmediate(v.GetComponent<Collider>());
            v.transform.SetParent(source.transform, false);
            v.transform.localScale = new Vector3(7f, 2f, 1f);
            v.transform.localPosition = new Vector3(0f, 1f, 0f);          // authored bottom at the pivot
            return source;
        }

        [TestCase("wall")]
        [TestCase("wall_door")]
        public void AgeModelSwappedMidConstruction_SitsOnGroundWhenFinished(string id)
        {
            var wall = CreateWall(id);
            var site = wall.StartConstruction(10f);
            Assert.IsNotNull(site);
            var visual = wall.transform.Find("Visual");
            Assert.Less(visual.localPosition.y, 0f, "a wall site starts sunk below the ground");

            var ageVisuals = wall.GetComponent<BuildingAgeVisuals>();
            ageVisuals.SetAgePrefabs(Age2Source());
            ageVisuals.ApplyAgeVisual(2, playEffects: false);   // e.g. BuildingAgeVisuals.Start after the site sank it
            var model = ageVisuals.DynamicVisualInstance;
            Assert.IsNotNull(model);
            Assert.Less(model.transform.position.y, 1f - 0.01f, "while building, the model is sunk with the Visual (grows from the ground)");

            site.Complete();
            var r = model.GetComponent<Renderer>();
            Assert.AreEqual(0f, r.bounds.min.y, 0.01f, "finished wall model must stand on the ground, not float");
        }

        [Test]
        public void AttachUnderVisual_UsesRestPose_KeepsCurrentOffset()
        {
            var root = Track(new GameObject("Root"));
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0f, -2.5f, 0f);   // sunk by the site
            visual.localScale = Vector3.one * 500f;
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            model.localPosition = Vector3.zero;

            BuildingAgeVisuals.AttachUnderVisual(model, visual, new Vector3(0f, 0.06f, 0f));

            Assert.AreEqual(new Vector3(0f, -2.5f, 0f), visual.localPosition, "current offset untouched");
            visual.localPosition = new Vector3(0f, 0.06f, 0f);  // site completes
            Assert.AreEqual(0f, model.position.y, 0.001f);
        }
    }
}
