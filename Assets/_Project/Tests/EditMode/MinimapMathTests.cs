using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class MinimapMathTests
    {
        static readonly Rect MapRect = new Rect(-160f, -160f, 320f, 320f);   // pivot-centred 320 px map

        [Test]
        public void SquareBounds_SquareMap_IsUnchanged()
        {
            MinimapMath.SquareBounds(Vector2.zero, new Vector2(384f, 384f), out var min, out float side);
            Assert.AreEqual(Vector2.zero, min);
            Assert.AreEqual(384f, side, 1e-4f);
        }

        [Test]
        public void SquareBounds_WideMap_UsesLargerSideAndStaysCentred()
        {
            MinimapMath.SquareBounds(new Vector2(10f, 20f), new Vector2(200f, 100f), out var min, out float side);
            Assert.AreEqual(200f, side, 1e-4f);
            Assert.AreEqual(10f, min.x, 1e-4f);
            Assert.AreEqual(20f + 50f - 100f, min.y, 1e-4f);   // centre z = 70, half side = 100
        }

        [Test]
        public void WorldToLocal_CentreAndCorners()
        {
            var min = Vector2.zero; const float side = 384f;
            Assert.AreEqual(Vector2.zero, MinimapMath.WorldToLocal(new Vector3(192f, 5f, 192f), min, side, MapRect));
            Assert.AreEqual(new Vector2(-160f, -160f), MinimapMath.WorldToLocal(new Vector3(0f, 0f, 0f), min, side, MapRect));
            Assert.AreEqual(new Vector2(160f, 160f), MinimapMath.WorldToLocal(new Vector3(384f, 0f, 384f), min, side, MapRect));
            // +X is right, +Z is up (north)
            var east = MinimapMath.WorldToLocal(new Vector3(288f, 0f, 192f), min, side, MapRect);
            var north = MinimapMath.WorldToLocal(new Vector3(192f, 0f, 288f), min, side, MapRect);
            Assert.Greater(east.x, 0f); Assert.AreEqual(0f, east.y, 1e-3f);
            Assert.Greater(north.y, 0f); Assert.AreEqual(0f, north.x, 1e-3f);
        }

        [Test]
        public void WorldToLocal_ClampsOnlyWhenAsked()
        {
            var outside = new Vector3(-100f, 0f, 500f);
            var clamped = MinimapMath.WorldToLocal(outside, Vector2.zero, 384f, MapRect);
            var free = MinimapMath.WorldToLocal(outside, Vector2.zero, 384f, MapRect, false);
            Assert.AreEqual(new Vector2(-160f, 160f), clamped);
            Assert.Less(free.x, -160f);
            Assert.Greater(free.y, 160f);
        }

        [Test]
        public void LocalToWorld_RoundTripsWorldToLocal()
        {
            var min = new Vector2(-20f, 30f); const float side = 300f;
            var world = new Vector3(55.5f, 0f, 211.25f);
            var local = MinimapMath.WorldToLocal(world, min, side, MapRect);
            var back = MinimapMath.LocalToWorld(local, MapRect, min, side, 2f);
            Assert.AreEqual(world.x, back.x, 1e-3f);
            Assert.AreEqual(world.z, back.z, 1e-3f);
            Assert.AreEqual(2f, back.y, 1e-6f);
        }

        [Test]
        public void LocalToWorld_ClicksOnTheFrameClampToTheMapEdge()
        {
            var w = MinimapMath.LocalToWorld(new Vector2(500f, -500f), MapRect, Vector2.zero, 384f);
            Assert.AreEqual(384f, w.x, 1e-3f);
            Assert.AreEqual(0f, w.z, 1e-3f);
        }

        [Test]
        public void FogColor_MapsEachState()
        {
            var u = new Color32(10, 9, 8, 250); var e = new Color32(40, 38, 35, 150); var v = new Color32(0, 0, 0, 0);
            Assert.AreEqual(u, MinimapMath.FogColor(FogCell.Unexplored, u, e, v));
            Assert.AreEqual(e, MinimapMath.FogColor(FogCell.Explored, u, e, v));
            Assert.AreEqual(v, MinimapMath.FogColor(FogCell.Visible, u, e, v));
        }

        [Test]
        public void FillFogPixels_WritesOnlyChangedCells_AndReportsChange()
        {
            var u = new Color32(10, 9, 8, 250); var e = new Color32(40, 38, 35, 150); var v = new Color32(0, 0, 0, 0);
            var raw = new byte[] { 0, 1, 2, 0 };
            var dst = new Color32[4];
            var last = new byte[4];

            Assert.IsTrue(MinimapMath.FillFogPixels(raw, dst, last, u, e, v, true));
            Assert.AreEqual(u, dst[0]); Assert.AreEqual(e, dst[1]); Assert.AreEqual(v, dst[2]); Assert.AreEqual(u, dst[3]);

            Assert.IsFalse(MinimapMath.FillFogPixels(raw, dst, last, u, e, v, false), "unchanged grid must not request a texture upload");

            raw[3] = (byte)FogCell.Visible;
            dst[0] = new Color32(1, 2, 3, 4);   // untouched cells are not rewritten
            Assert.IsTrue(MinimapMath.FillFogPixels(raw, dst, last, u, e, v, false));
            Assert.AreEqual(v, dst[3]);
            Assert.AreEqual(new Color32(1, 2, 3, 4), dst[0]);
        }

        [Test]
        public void FillFogPixels_FromRealGrid_RevealedCellsBecomeClear()
        {
            var grid = new FogGrid(Vector2.zero, new Vector2(20f, 20f), 2f);
            grid.Reveal(new Vector3(10f, 0f, 10f), 3f);
            var dst = new Color32[grid.Width * grid.Height];
            var last = new byte[dst.Length];
            var u = new Color32(10, 9, 8, 250); var e = new Color32(40, 38, 35, 150); var v = new Color32(0, 0, 0, 0);
            MinimapMath.FillFogPixels(grid.Raw, dst, last, u, e, v, true);

            grid.WorldToCell(new Vector3(10f, 0f, 10f), out int cx, out int cz);
            Assert.AreEqual(v, dst[cz * grid.Width + cx]);
            Assert.AreEqual(u, dst[0]);
        }

        [Test]
        public void ProjectToGround_StraightDown_HitsBelow()
        {
            var p = MinimapMath.ProjectToGround(new Ray(new Vector3(10f, 50f, 20f), Vector3.down), 0f, 1000f);
            Assert.AreEqual(10f, p.x, 1e-3f); Assert.AreEqual(0f, p.y, 1e-6f); Assert.AreEqual(20f, p.z, 1e-3f);
        }

        [Test]
        public void ProjectToGround_HorizonRay_IsCutToMaxDistance()
        {
            var p = MinimapMath.ProjectToGround(new Ray(new Vector3(0f, 30f, 0f), new Vector3(0f, 0.2f, 1f)), 0f, 500f);
            Assert.AreEqual(500f, p.z, 1e-2f);
            Assert.AreEqual(0f, p.x, 1e-3f);

            var far = MinimapMath.ProjectToGround(new Ray(new Vector3(0f, 30f, 0f), new Vector3(1f, -0.001f, 0f)), 0f, 500f);
            Assert.AreEqual(500f, far.x, 1e-2f);
        }

        [Test]
        public void MinimapArt_SpritesBuild_AndBoxSdfIsSigned()
        {
            var tex = MinimapArt.Dot().texture;
            Assert.AreEqual(32, tex.width);
            Assert.IsNotNull(MinimapArt.Frame());
            Assert.Greater(MinimapArt.Frame().border.x, MinimapArt.FrameBorder, "frame slice border must contain the whole band");
            Assert.AreEqual(0f, MinimapArt.RoundedBoxSdf(10f, 0f, 10f, 10f, 2f), 1e-4f);
            Assert.Less(MinimapArt.RoundedBoxSdf(0f, 0f, 10f, 10f, 2f), 0f);
        }
    }
}
