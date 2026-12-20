using System;

namespace ScrappyGoblins.Shared
{
    public enum TerrainCell : byte { Empty, Destructible, Indestructible }

    /// <summary>A circular removal in world units. Only Destructible cells whose centre lies inside are removed.</summary>
    public readonly struct TerrainCarve
    {
        public Vector2Data Center { get; }
        public float Radius { get; }

        public TerrainCarve(Vector2Data center, float radius)
        {
            if (ContractGuard.Finite(radius, nameof(radius)) <= 0) throw new ArgumentOutOfRangeException(nameof(radius));
            Center = center;
            Radius = radius;
        }
    }

    /// <summary>Cell range [XMin, XMax) × [YMin, YMax).</summary>
    public readonly struct TerrainCellRect
    {
        public int XMin { get; }
        public int YMin { get; }
        public int XMax { get; }
        public int YMax { get; }
        public bool IsEmpty => XMin >= XMax || YMin >= YMax;

        public TerrainCellRect(int xMin, int yMin, int xMax, int yMax)
        { XMin = xMin; YMin = yMin; XMax = xMax; YMax = yMax; }
    }

    /// <summary>
    /// Pixel mask of one terrain (4.3.7): a grid of cells whose cell (0,0) has its lower-left corner at
    /// <see cref="Origin"/>. Authority and client replicas apply the same carves to reach the same cells;
    /// the owner of the authoritative instance (MOD-10) decides which carves are valid and tracks revisions.
    /// </summary>
    public sealed class TerrainMask
    {
        private readonly TerrainCell[] _cells;

        public int Width { get; }
        public int Height { get; }
        public float CellSize { get; }
        public Vector2Data Origin { get; }

        /// <summary>Raised after cells were removed, with the cells that changed.</summary>
        public event Action<TerrainCellRect> Changed;

        /// <param name="cells">Row-major from the bottom row, Width × Height; copied.</param>
        public TerrainMask(int width, int height, float cellSize, Vector2Data origin, TerrainCell[] cells)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (ContractGuard.Finite(cellSize, nameof(cellSize)) <= 0) throw new ArgumentOutOfRangeException(nameof(cellSize));
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Length != width * height) throw new ArgumentException("Cell count must be width × height.", nameof(cells));
            foreach (TerrainCell cell in cells)
                if (cell > TerrainCell.Indestructible) throw new ArgumentException("Unknown terrain cell.", nameof(cells));
            Width = width;
            Height = height;
            CellSize = cellSize;
            Origin = origin;
            _cells = (TerrainCell[])cells.Clone();
        }

        /// <summary>Outside the mask is Empty.</summary>
        public TerrainCell this[int x, int y]
            => x < 0 || y < 0 || x >= Width || y >= Height ? TerrainCell.Empty : _cells[y * Width + x];

        public bool IsSolid(int x, int y) => this[x, y] != TerrainCell.Empty;

        /// <summary>The cell under a world point; Empty outside the mask.</summary>
        public TerrainCell CellAt(Vector2Data point)
            => this[(int)Math.Floor((point.X - Origin.X) / CellSize), (int)Math.Floor((point.Y - Origin.Y) / CellSize)];

        public TerrainCell[] CopyCells() => (TerrainCell[])_cells.Clone();

        /// <summary>Computes the FNV-1a checksum matching <c>TerrainBaseline.ComputeChecksum</c> without allocating.</summary>
        public uint ComputeChecksum()
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)Width) * 16777619u;
                hash = (hash ^ (uint)Height) * 16777619u;
                for (int i = 0; i < _cells.Length; i++)
                {
                    hash = (hash ^ (byte)_cells[i]) * 16777619u;
                }
                return hash;
            }
        }

        /// <summary>Replaces all cells in-place and notifies listeners so views and colliders refresh without rebinding.</summary>
        public void ReplaceCells(TerrainCell[] cells)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Length != _cells.Length) throw new ArgumentException("Cell count must be width × height.", nameof(cells));
            foreach (TerrainCell cell in cells)
                if (cell > TerrainCell.Indestructible) throw new ArgumentException("Unknown terrain cell.", nameof(cells));
            Array.Copy(cells, _cells, _cells.Length);
            Changed?.Invoke(new TerrainCellRect(0, 0, Width, Height));
        }

        /// <summary>Number of cells <see cref="Carve"/> would remove; changes nothing.</summary>
        public int CountRemovable(TerrainCarve carve)
        {
            int count = 0;
            Visit(carve, index => count++);
            return count;
        }

        /// <summary>Removes the Destructible cells inside the circle and returns how many were removed.</summary>
        public int Carve(TerrainCarve carve)
        {
            int removed = 0;
            TerrainCellRect bounds = Visit(carve, index =>
            {
                _cells[index] = TerrainCell.Empty;
                removed++;
            });
            if (removed > 0) Changed?.Invoke(bounds);
            return removed;
        }

        /// <summary>
        /// True when the segment passes through any Indestructible cell, endpoints included. Walks every cell
        /// the segment touches, so it cannot step over a one-cell-thick wall.
        /// </summary>
        public bool CrossesIndestructible(Vector2Data from, Vector2Data to)
        {
            double x0 = (from.X - Origin.X) / CellSize, y0 = (from.Y - Origin.Y) / CellSize;
            double dx = (to.X - Origin.X) / CellSize - x0, dy = (to.Y - Origin.Y) / CellSize - y0;
            int x = (int)Math.Floor(x0), y = (int)Math.Floor(y0);
            int stepX = Math.Sign(dx), stepY = Math.Sign(dy);
            // Segment parameter t (0..1) at which the next vertical/horizontal cell boundary is crossed.
            double nextX = stepX == 0 ? double.PositiveInfinity : ((stepX > 0 ? x + 1 : x) - x0) / dx;
            double nextY = stepY == 0 ? double.PositiveInfinity : ((stepY > 0 ? y + 1 : y) - y0) / dy;
            double deltaX = stepX == 0 ? double.PositiveInfinity : Math.Abs(1 / dx);
            double deltaY = stepY == 0 ? double.PositiveInfinity : Math.Abs(1 / dy);
            while (true)
            {
                if (this[x, y] == TerrainCell.Indestructible) return true;
                double next = Math.Min(nextX, nextY);
                if (next > 1) return false;
                // Through a corner exactly: both neighbours are touched, so check both.
                if (nextX == nextY && this[x + stepX, y] == TerrainCell.Indestructible) return true;
                if (nextX == nextY && this[x, y + stepY] == TerrainCell.Indestructible) return true;
                if (nextX <= nextY) { x += stepX; nextX += deltaX; }
                if (next == nextY) { y += stepY; nextY += deltaY; }
            }
        }

        private TerrainCellRect Visit(TerrainCarve carve, Action<int> removable)
        {
            double cx = (carve.Center.X - Origin.X) / CellSize;
            double cy = (carve.Center.Y - Origin.Y) / CellSize;
            double r = carve.Radius / CellSize;
            double r2 = r * r;
            int xMin = Math.Max(0, (int)Math.Floor(cx - r)), xMax = Math.Min(Width, (int)Math.Ceiling(cx + r) + 1);
            int yMin = Math.Max(0, (int)Math.Floor(cy - r)), yMax = Math.Min(Height, (int)Math.Ceiling(cy + r) + 1);
            int changedXMin = int.MaxValue, changedYMin = int.MaxValue, changedXMax = 0, changedYMax = 0;
            for (int y = yMin; y < yMax; y++)
            {
                double py = y + 0.5 - cy;
                for (int x = xMin; x < xMax; x++)
                {
                    int index = y * Width + x;
                    if (_cells[index] != TerrainCell.Destructible) continue;
                    double px = x + 0.5 - cx;
                    if (px * px + py * py > r2) continue;
                    removable(index);
                    changedXMin = Math.Min(changedXMin, x);
                    changedYMin = Math.Min(changedYMin, y);
                    changedXMax = Math.Max(changedXMax, x + 1);
                    changedYMax = Math.Max(changedYMax, y + 1);
                }
            }
            return changedXMin == int.MaxValue ? default : new TerrainCellRect(changedXMin, changedYMin, changedXMax, changedYMax);
        }
    }
}
