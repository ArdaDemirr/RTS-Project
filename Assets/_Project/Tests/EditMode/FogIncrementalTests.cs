using System.Collections.Generic;
using System.Diagnostics;
using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Incremental fog (FogVisionTracker) must equal the full recompute (BeginRefresh + Reveal per source).</summary>
    public class FogIncrementalTests
    {
        sealed class Src { public Vector3 Pos; public float Radius; }

        static FogGrid NewGrid() => new FogGrid(Vector2.zero, new Vector2(200f, 200f), 2f);   // 100x100 cells

        static void FullRefresh(FogGrid g, List<Src> sources)
        {
            g.BeginRefresh();
            foreach (var s in sources) g.Reveal(s.Pos, s.Radius);
        }

        static void IncrementalRefresh(FogVisionTracker t, List<Src> sources)
        {
            t.BeginPass();
            foreach (var s in sources) t.Submit(s, s.Pos, s.Radius);
            t.EndPass();
        }

        static void AssertSame(FogGrid expected, FogGrid actual, string ctx)
        {
            var a = expected.Raw; var b = actual.Raw;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) Assert.Fail($"{ctx}: cell {i} (x={i % expected.Width}, z={i / expected.Width}) full={a[i]} incremental={b[i]}");
        }

        [Test]
        public void Incremental_MatchesFullRecompute_OverRandomMovesAddsRemoves()
        {
            var rng = new System.Random(12345);
            var full = NewGrid(); var inc = NewGrid();
            var tracker = new FogVisionTracker(inc, 0f);
            var sources = new List<Src>();
            for (int tick = 0; tick < 300; tick++)
            {
                int ops = rng.Next(0, 6);
                for (int k = 0; k < ops; k++)
                {
                    int op = rng.Next(0, 5);
                    if (op == 0 || sources.Count == 0)   // add (positions sometimes slightly off-map)
                        sources.Add(new Src { Pos = new Vector3((float)rng.NextDouble() * 220f - 10f, 0f, (float)rng.NextDouble() * 220f - 10f), Radius = 4f + (float)rng.NextDouble() * 30f });
                    else if (op == 1) sources.RemoveAt(rng.Next(sources.Count));   // died / destroyed
                    else if (op == 2) sources[rng.Next(sources.Count)].Pos += new Vector3((float)rng.NextDouble() * 6f - 3f, 0f, (float)rng.NextDouble() * 6f - 3f);   // moved
                    else if (op == 3) sources[rng.Next(sources.Count)].Radius = 3f + (float)rng.NextDouble() * 40f;   // radius changed (age up)
                    else sources[rng.Next(sources.Count)].Radius = 0f;   // not a source any more
                }
                FullRefresh(full, sources);
                IncrementalRefresh(tracker, sources);
                AssertSame(full, inc, $"tick {tick}");
            }
        }

        [Test]
        public void Incremental_UnmovedSources_AreNotRecomputed()
        {
            var g = NewGrid();
            var t = new FogVisionTracker(g, 0.02f);
            var a = new Src { Pos = new Vector3(50f, 0f, 50f), Radius = 10f };
            var b = new Src { Pos = new Vector3(120f, 0f, 90f), Radius = 12f };
            var list = new List<Src> { a, b };
            IncrementalRefresh(t, list);
            Assert.AreEqual(2, t.LastRecomputed);
            IncrementalRefresh(t, list);
            Assert.AreEqual(0, t.LastRecomputed, "nothing changed");
            a.Pos += new Vector3(0.01f, 0f, 0f);   // below the threshold
            IncrementalRefresh(t, list);
            Assert.AreEqual(0, t.LastRecomputed);
            a.Pos += new Vector3(5f, 0f, 0f);
            IncrementalRefresh(t, list);
            Assert.AreEqual(1, t.LastRecomputed);
        }

        [Test]
        public void Incremental_RemovedSource_LeavesExploredMemory_OverlapStaysVisible()
        {
            var g = NewGrid();
            var t = new FogVisionTracker(g, 0f);
            var a = new Src { Pos = new Vector3(50f, 0f, 50f), Radius = 10f };
            var b = new Src { Pos = new Vector3(56f, 0f, 50f), Radius = 10f };
            var list = new List<Src> { a, b };
            IncrementalRefresh(t, list);
            list.Remove(a);
            IncrementalRefresh(t, list);
            Assert.AreEqual(FogCell.Visible, g.Get(new Vector3(60f, 0f, 50f)), "still covered by b");
            Assert.AreEqual(FogCell.Explored, g.Get(new Vector3(42f, 0f, 50f)), "only a covered it: grey memory");
            list.Clear();
            IncrementalRefresh(t, list);
            Assert.AreEqual(FogCell.Explored, g.Get(new Vector3(60f, 0f, 50f)));
            Assert.AreEqual(FogCell.Unexplored, g.Get(new Vector3(150f, 0f, 150f)));
        }

        [Test]
        public void Incremental_Benchmark_Log()
        {
            const int Sources = 200, Ticks = 100;
            var rng = new System.Random(7);
            var list = new List<Src>();
            for (int i = 0; i < Sources; i++)
                list.Add(new Src { Pos = new Vector3((float)rng.NextDouble() * 200f, 0f, (float)rng.NextDouble() * 200f), Radius = 8f + (float)rng.NextDouble() * 10f });
            var full = NewGrid(); var inc = NewGrid();
            var tracker = new FogVisionTracker(inc, 0.02f);

            // 10% of the sources move each tick, like a few units walking while the rest stand or build
            var sw = Stopwatch.StartNew();
            for (int t = 0; t < Ticks; t++)
            {
                for (int i = 0; i < Sources; i += 10) list[(i + t) % Sources].Pos += new Vector3(0.5f, 0f, 0.3f);
                FullRefresh(full, list);
            }
            double fullMs = sw.Elapsed.TotalMilliseconds;

            var list2 = new List<Src>();
            foreach (var s in list) list2.Add(new Src { Pos = s.Pos - new Vector3(0.5f, 0f, 0.3f) * (Ticks / Sources + 0), Radius = s.Radius });
            sw.Restart();
            for (int t = 0; t < Ticks; t++)
            {
                for (int i = 0; i < Sources; i += 10) list2[(i + t) % Sources].Pos += new Vector3(0.5f, 0f, 0.3f);
                IncrementalRefresh(tracker, list2);
            }
            double incMs = sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[FogBench] {Sources} sources, 10% moving, {Ticks} ticks: full={fullMs:F1} ms ({fullMs / Ticks:F3} ms/tick), incremental={incMs:F1} ms ({incMs / Ticks:F3} ms/tick)");
            Assert.Pass();
        }
    }
}
