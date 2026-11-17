using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class BuildingScaleAndFootprintTests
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
        }

        [Test]
        public void BarracksPrefab_HasCorrectScaleAndTileFootprint()
        {
            string[] paths = {
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/barracks_red.prefab",
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/barracks_blue.prefab"
            };

            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Prefab not found at {path}");

                var building = prefab.GetComponent<Building>();
                Assert.IsNotNull(building, "Building component missing");
                Assert.AreEqual(new Vector2Int(5, 5), building.SizeInTiles, "Barracks must have a 5x5 tile footprint.");

                var col = prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(col, "BoxCollider missing");
                Assert.LessOrEqual(col.size.x, 5.0f, "Barracks width must fit within 5x5 tile footprint (<= 5.0m).");
                Assert.LessOrEqual(col.size.z, 5.1f, "Barracks depth must fit within 5x5 tile footprint (<= 5.1m).");
                Assert.GreaterOrEqual(col.size.y, 4.8f, "Barracks height must be larger than house (> 4.8m).");

                var vis = prefab.transform.Find("Visual");
                Assert.IsNotNull(vis, "Visual child transform missing");
                Assert.GreaterOrEqual(vis.localScale.x, 3.0f, "Visual scale must be scaled to 3.2.");
            }
        }

        [Test]
        public void ArcheryRangePrefab_HasCorrectScaleAndTileFootprint()
        {
            string[] paths = {
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/archery_red.prefab",
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/archery_blue.prefab"
            };

            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Prefab not found at {path}");

                var building = prefab.GetComponent<Building>();
                Assert.IsNotNull(building, "Building component missing");
                Assert.AreEqual(new Vector2Int(5, 5), building.SizeInTiles, "Archery Range must have a 5x5 tile footprint.");

                var col = prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(col, "BoxCollider missing");
                Assert.LessOrEqual(col.size.x, 5.25f, "Archery width must fit closely within 5x5 footprint.");
                Assert.LessOrEqual(col.size.z, 5.0f, "Archery depth must fit within 5x5 footprint.");
                Assert.GreaterOrEqual(col.size.y, 5.0f, "Archery height must be larger than house (> 5.0m).");

                var vis = prefab.transform.Find("Visual");
                Assert.IsNotNull(vis, "Visual child transform missing");
                Assert.GreaterOrEqual(vis.localScale.x, 3.0f, "Visual scale must be scaled to 3.1.");
            }
        }

        [Test]
        public void WatchTowerPrefab_HasCorrectScaleAndTileFootprint()
        {
            string[] paths = {
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/watchtower_A_red.prefab",
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/watchtower_A_blue.prefab"
            };

            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Prefab not found at {path}");

                var building = prefab.GetComponent<Building>();
                Assert.IsNotNull(building, "Building component missing");
                Assert.AreEqual(new Vector2Int(4, 4), building.SizeInTiles, "Watchtower must have a 4x4 tile footprint.");

                var col = prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(col, "BoxCollider missing");
                Assert.LessOrEqual(col.size.x, 3.8f, "Watchtower width must fit within 4x4 tile footprint (<= 3.8m).");
                Assert.LessOrEqual(col.size.z, 4.0f, "Watchtower depth must fit within 4x4 tile footprint (<= 4.0m).");
                Assert.GreaterOrEqual(col.size.y, 6.8f, "Watchtower height must roughly match Town Center (7.14m).");
                Assert.LessOrEqual(col.size.y, 7.3f, "Watchtower height must roughly match Town Center (7.14m).");

                var vis = prefab.transform.Find("Visual");
                Assert.IsNotNull(vis, "Visual child transform missing");
                Assert.GreaterOrEqual(vis.localScale.x, 3.0f, "Visual scale must be scaled to ~3.25.");
            }
        }

        [Test]
        public void WindmillPrefab_HasCorrectScaleAndTileFootprint()
        {
            string[] paths = {
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/red/windmill_red.prefab",
                "Assets/_Project/Prefabs/Final Prefabs/Buildings/blue/windmill_blue.prefab"
            };

            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Prefab not found at {path}");

                var col = prefab.GetComponent<BoxCollider>();
                Assert.IsNotNull(col, "BoxCollider missing");
                Assert.Greater(col.size.y, 4.5f, "Windmill must be taller than house (> 4.5m).");
                Assert.Less(col.size.y, 7.14f, "Windmill must be shorter than Town Center (< 7.14m).");
            }
        }

        [Test]
        public void BlacksmithAndLumberMill_LargerThanHouse()
        {
            var blacksmith = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/blacksmith_red.prefab");
            var lumbermill = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/lumbermill_red.prefab");
            var house = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/home_A_red.prefab");

            var bCol = blacksmith.GetComponent<BoxCollider>();
            var lCol = lumbermill.GetComponent<BoxCollider>();
            var hCol = house.GetComponent<BoxCollider>();

            Assert.Greater(bCol.size.x, hCol.size.x, "Blacksmith width must be larger than house.");
            Assert.Greater(bCol.size.z, hCol.size.z, "Blacksmith depth must be larger than house.");
            Assert.Greater(lCol.size.x, hCol.size.x, "Lumbermill width must be larger than house.");
            Assert.Greater(lCol.size.y, hCol.size.y, "Lumbermill height must be larger than house.");
        }

        [Test]
        public void CastlePrefab_LargerThanTownCenterAndHouse()
        {
            var castle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/castle_red.prefab");
            var tc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/home tower.prefab");
            var house = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Final Prefabs/Buildings/red/home_A_red.prefab");

            var cCol = castle.GetComponent<BoxCollider>();
            var tcCol = tc.GetComponent<BoxCollider>();
            var hCol = house.GetComponent<BoxCollider>();

            Assert.Greater(cCol.size.y, tcCol.size.y, "Castle must be taller than Town Center.");
            Assert.Greater(cCol.size.y, hCol.size.y, "Castle must be taller than House.");
            Assert.Greater(cCol.size.x, tcCol.size.x, "Castle footprint must be larger than Town Center.");
        }

        [Test]
        public void BuildingsJson_BarracksAndArcheryRange_SizesMatchCatalog()
        {
            var dbDef = GameDatabase.Building("barracks");
            Assert.IsNotNull(dbDef);
            Assert.AreEqual(5, dbDef.size[0]);
            Assert.AreEqual(5, dbDef.size[1]);

            var archeryDef = GameDatabase.Building("archery_range");
            Assert.IsNotNull(archeryDef);
            Assert.AreEqual(5, archeryDef.size[0]);
            Assert.AreEqual(5, archeryDef.size[1]);
        }
    }
}
