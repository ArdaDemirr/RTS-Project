using System;
using System.IO;
using Emberfront.UI;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class CursorTests
    {
        [TearDown]
        public void TearDown() => CursorArt.ClearCache();

        [Test]
        public void EveryKind_GeneratesReadableTextureWithPixelsAndTransparentCorner()
        {
            foreach (CursorKind kind in Enum.GetValues(typeof(CursorKind)))
            {
                var tex = CursorArt.Generate(kind);
                try
                {
                    Assert.AreEqual(CursorArt.Size, tex.width);
                    Assert.AreEqual(CursorArt.Size, tex.height);
                    var px = tex.GetPixels32();
                    int opaque = 0;
                    foreach (var p in px) if (p.a > 0) opaque++;
                    Assert.Greater(opaque, 40, kind.ToString());
                    Assert.AreEqual(0, px[0].a == 0 && px[px.Length - 1].a == 0 ? 0 : 1, kind + " corners");
                }
                finally { UnityEngine.Object.DestroyImmediate(tex); }
            }
        }

        [Test]
        public void Hotspots_AreInsideTexture()
        {
            foreach (CursorKind kind in Enum.GetValues(typeof(CursorKind)))
            {
                var h = CursorArt.Hotspot(kind);
                Assert.That(h.x, Is.InRange(0f, CursorArt.Size - 1f));
                Assert.That(h.y, Is.InRange(0f, CursorArt.Size - 1f));
            }
        }

        [Test]
        public void Get_IsCached_AndKindsDiffer()
        {
            var a = CursorArt.Get(CursorKind.Attack);
            Assert.AreSame(a, CursorArt.Get(CursorKind.Attack));
            var g = CursorArt.Get(CursorKind.Gather);
            CollectionAssert.AreNotEqual(a.GetPixels32(), g.GetPixels32());
        }

        [TestCase(CursorSelection.Military, CursorHover.Enemy, CursorKind.Attack)]
        [TestCase(CursorSelection.Military | CursorSelection.Ranged, CursorHover.Enemy, CursorKind.Shoot)]
        [TestCase(CursorSelection.Worker, CursorHover.Enemy, CursorKind.Default)]
        [TestCase(CursorSelection.Worker, CursorHover.Resource, CursorKind.Gather)]
        [TestCase(CursorSelection.Military, CursorHover.Resource, CursorKind.Default)]
        [TestCase(CursorSelection.Worker, CursorHover.OwnRepairable, CursorKind.Build)]
        [TestCase(CursorSelection.Military, CursorHover.OwnRepairable, CursorKind.Select)]
        [TestCase(CursorSelection.None, CursorHover.OwnRepairable, CursorKind.Select)]
        [TestCase(CursorSelection.Military, CursorHover.Ground, CursorKind.Move)]
        [TestCase(CursorSelection.Building, CursorHover.Ground, CursorKind.Move)]
        [TestCase(CursorSelection.None, CursorHover.Ground, CursorKind.Default)]
        [TestCase(CursorSelection.None, CursorHover.Enemy, CursorKind.Default)]
        [TestCase(CursorSelection.None, CursorHover.OwnOther, CursorKind.Select)]
        [TestCase(CursorSelection.Military, CursorHover.OwnOther, CursorKind.Select)]
        [TestCase(CursorSelection.Worker | CursorSelection.Military, CursorHover.Enemy, CursorKind.Attack)]
        [TestCase(CursorSelection.Worker | CursorSelection.Military, CursorHover.Resource, CursorKind.Gather)]
        [TestCase(CursorSelection.Worker, CursorHover.Animal, CursorKind.Hunt)]
        [TestCase(CursorSelection.Worker | CursorSelection.Military, CursorHover.Animal, CursorKind.Hunt)]
        [TestCase(CursorSelection.Military, CursorHover.Animal, CursorKind.Attack)]
        [TestCase(CursorSelection.Military | CursorSelection.Ranged, CursorHover.Animal, CursorKind.Shoot)]
        [TestCase(CursorSelection.Building, CursorHover.Animal, CursorKind.Default)]
        [TestCase(CursorSelection.None, CursorHover.Animal, CursorKind.Default)]
        [TestCase(CursorSelection.Worker, CursorHover.Tree, CursorKind.Chop)]
        [TestCase(CursorSelection.Worker, CursorHover.Mine, CursorKind.Mine)]
        [TestCase(CursorSelection.Worker, CursorHover.Food, CursorKind.Harvest)]
        [TestCase(CursorSelection.Military, CursorHover.Tree, CursorKind.Default)]
        public void Decide_ByContext(CursorSelection sel, CursorHover hover, CursorKind expected)
        {
            Assert.AreEqual(expected, CursorContext.Decide(sel, hover, false, false, true));
        }

        [Test]
        public void Decide_UiAndPlacementOverrides()
        {
            Assert.AreEqual(CursorKind.Default, CursorContext.Decide(CursorSelection.Military, CursorHover.Enemy, true, false, true));
            Assert.AreEqual(CursorKind.Invalid, CursorContext.Decide(CursorSelection.Worker, CursorHover.Ground, false, true, false));
            Assert.AreEqual(CursorKind.Default, CursorContext.Decide(CursorSelection.Worker, CursorHover.Ground, false, true, true));
            Assert.AreEqual(CursorKind.Default, CursorContext.Decide(CursorSelection.Worker, CursorHover.Ground, true, true, false));
        }

        [Test]
        public void Hotspot_ToolCursors_AreNotCentered_RingsAre()
        {
            Assert.AreEqual(new Vector2(CursorArt.Size / 2, CursorArt.Size / 2), CursorArt.Hotspot(CursorKind.Move));
            Assert.AreNotEqual(CursorArt.Hotspot(CursorKind.Move), CursorArt.Hotspot(CursorKind.Hunt));
        }

        // Verifier helper: only writes files when CURSOR_PNG_DIR is set (editor tests are never in a player build).
        [Test]
        public void ExportPngs_WhenEnvVarSet()
        {
            var dir = Environment.GetEnvironmentVariable("CURSOR_PNG_DIR");
            if (string.IsNullOrEmpty(dir)) Assert.Ignore("CURSOR_PNG_DIR not set");
            Directory.CreateDirectory(dir);
            foreach (CursorKind kind in Enum.GetValues(typeof(CursorKind)))
            {
                var tex = CursorArt.Generate(kind);
                try
                {
                    File.WriteAllBytes(Path.Combine(dir, kind + ".png"), tex.EncodeToPNG());
                    // 8x nearest-neighbour preview for easy inspection
                    var big = new Texture2D(tex.width * 8, tex.height * 8, TextureFormat.RGBA32, false);
                    var src = tex.GetPixels32();
                    var dst = new Color32[big.width * big.height];
                    for (int y = 0; y < big.height; y++)
                        for (int x = 0; x < big.width; x++)
                            dst[y * big.width + x] = src[(y / 8) * tex.width + (x / 8)];
                    big.SetPixels32(dst); big.Apply();
                    File.WriteAllBytes(Path.Combine(dir, kind + "_x8.png"), big.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(big);
                }
                finally { UnityEngine.Object.DestroyImmediate(tex); }
            }
        }
    }
}
