using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Incremental fog refresh for ONE FogGrid. Each vision source keeps a cached cell footprint; a per-cell reference
    /// count says how many sources cover the cell. Per pass only sources that moved (> threshold), changed radius,
    /// appeared or vanished touch the grid. Result equals FogGrid.BeginRefresh + Reveal for every source
    /// (when moveThreshold is 0 it is bit-identical; Explored memory is kept: a cell that loses all sources becomes Explored).
    /// Pure data: no scene access. Keys are compared by reference (no GetInstanceID).
    /// </summary>
    public sealed class FogVisionTracker
    {
        sealed class Entry
        {
            public Vector3 Pos;
            public float Radius;
            public int[] Cells;
            public int Stamp;
        }

        readonly FogGrid _grid;
        readonly byte[] _raw;
        readonly int[] _counts;
        readonly float _moveThreshold;
        readonly Dictionary<object, Entry> _entries = new Dictionary<object, Entry>(RefComparer.Instance);
        readonly List<object> _stale = new List<object>();
        readonly List<int> _scratch = new List<int>(512);
        int _stamp;

        public FogGrid Grid => _grid;
        public int SourceCount => _entries.Count;
        /// <summary>Footprints recomputed (added or moved) by the last pass; for logging/benchmarks.</summary>
        public int LastRecomputed { get; private set; }

        public FogVisionTracker(FogGrid grid, float moveThreshold = 0f)
        {
            _grid = grid;
            _raw = grid.Raw;
            _counts = new int[_raw.Length];
            _moveThreshold = Mathf.Max(0f, moveThreshold);
            grid.BeginRefresh();   // same starting point as a full recompute: nothing is Visible yet
        }

        public void BeginPass()
        {
            _stamp++;
            LastRecomputed = 0;
        }

        /// <summary>Declares a live source this pass. radius &lt;= 0 means "not a source".</summary>
        public void Submit(object key, Vector3 pos, float radius)
        {
            if (key == null || radius <= 0f) return;
            if (_entries.TryGetValue(key, out var e))
            {
                e.Stamp = _stamp;
                float dx = pos.x - e.Pos.x, dz = pos.z - e.Pos.z;
                if (e.Radius == radius && dx * dx + dz * dz <= _moveThreshold * _moveThreshold) return;   // unchanged: keep cached footprint
                Remove(e.Cells);
                e.Pos = pos; e.Radius = radius; e.Cells = Footprint(pos, radius);
                Add(e.Cells);
                LastRecomputed++;
                return;
            }
            e = new Entry { Pos = pos, Radius = radius, Stamp = _stamp, Cells = Footprint(pos, radius) };
            _entries[key] = e;
            Add(e.Cells);
            LastRecomputed++;
        }

        /// <summary>Drops every source that was not submitted since BeginPass (died, removed, changed owner).</summary>
        public void EndPass()
        {
            _stale.Clear();
            foreach (var kv in _entries)
                if (kv.Value.Stamp != _stamp) _stale.Add(kv.Key);
            for (int i = 0; i < _stale.Count; i++)
            {
                Remove(_entries[_stale[i]].Cells);
                _entries.Remove(_stale[i]);
            }
        }

        void Add(int[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                int c = cells[i];
                if (_counts[c]++ == 0) _raw[c] = (byte)FogCell.Visible;
            }
        }

        void Remove(int[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                int c = cells[i];
                if (--_counts[c] == 0) _raw[c] = (byte)FogCell.Explored;   // was Visible, so memory is kept
            }
        }

        // Same maths as FogGrid.Reveal so results are identical.
        int[] Footprint(Vector3 center, float radius)
        {
            var g = _grid;
            float cs = g.CellSize;
            float cx = (center.x - g.Origin.x) / cs, cz = (center.z - g.Origin.y) / cs, r = radius / cs, r2 = r * r;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(g.Width - 1, Mathf.CeilToInt(cx + r));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(cz - r)), z1 = Mathf.Min(g.Height - 1, Mathf.CeilToInt(cz + r));
            _scratch.Clear();
            for (int z = z0; z <= z1; z++)
            {
                float dz = z + 0.5f - cz;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    if (dx * dx + dz * dz <= r2) _scratch.Add(z * g.Width + x);
                }
            }
            return _scratch.ToArray();
        }

        sealed class RefComparer : IEqualityComparer<object>
        {
            public static readonly RefComparer Instance = new RefComparer();
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
    }
}
