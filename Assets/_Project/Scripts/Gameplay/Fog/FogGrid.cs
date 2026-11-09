using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum FogCell : byte { Unexplored = 0, Explored = 1, Visible = 2 }

    /// <summary>
    /// Fog-of-war grid for ONE player (plan §7.9, Task C11). Pure data: no scene access, unit-testable.
    /// Each refresh: BeginRefresh() turns Visible into Explored, then every vision source calls Reveal().
    /// </summary>
    public class FogGrid
    {
        public readonly int Width, Height;
        public readonly float CellSize;
        public readonly Vector2 Origin;   // world XZ of cell (0,0)'s corner
        private readonly byte[] _cells;

        public FogGrid(Vector2 origin, Vector2 worldSize, float cellSize)
        {
            CellSize = Mathf.Max(0.1f, cellSize);
            Origin = origin;
            Width = Mathf.Max(1, Mathf.CeilToInt(worldSize.x / CellSize));
            Height = Mathf.Max(1, Mathf.CeilToInt(worldSize.y / CellSize));
            _cells = new byte[Width * Height];
        }

        public byte[] Raw => _cells;

        public bool WorldToCell(Vector3 world, out int x, out int z)
        {
            x = Mathf.FloorToInt((world.x - Origin.x) / CellSize);
            z = Mathf.FloorToInt((world.z - Origin.y) / CellSize);
            return x >= 0 && z >= 0 && x < Width && z < Height;
        }

        public FogCell Get(Vector3 world) => WorldToCell(world, out int x, out int z) ? (FogCell)_cells[z * Width + x] : FogCell.Unexplored;

        public void BeginRefresh()
        {
            for (int i = 0; i < _cells.Length; i++)
                if (_cells[i] == (byte)FogCell.Visible) _cells[i] = (byte)FogCell.Explored;
        }

        /// <summary>Marks every cell whose centre lies within radius of center as Visible.</summary>
        public void Reveal(Vector3 center, float radius)
        {
            if (radius <= 0f) return;
            float cx = (center.x - Origin.x) / CellSize, cz = (center.z - Origin.y) / CellSize, r = radius / CellSize, r2 = r * r;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(cx + r));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(cz - r)), z1 = Mathf.Min(Height - 1, Mathf.CeilToInt(cz + r));
            for (int z = z0; z <= z1; z++)
            {
                float dz = z + 0.5f - cz;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    if (dx * dx + dz * dz <= r2) _cells[z * Width + x] = (byte)FogCell.Visible;
                }
            }
        }
    }
}
