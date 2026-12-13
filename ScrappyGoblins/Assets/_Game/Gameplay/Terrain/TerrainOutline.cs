using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// Traces the solid cells of one chunk into closed paths along cell edges, so the collider follows the
    /// mask exactly (4.3.7: no invisible collider where cells are gone). Cells outside the chunk count as
    /// empty, which closes every path on the chunk border. Solid areas come out counter-clockwise and holes
    /// clockwise; diagonal-only contact gives separate paths. Straight runs are merged into one edge.
    /// Points are in world units relative to the mask origin.
    /// </summary>
    public static class TerrainOutline
    {
        // Directions: 0 right, 1 up, 2 left, 3 down.
        private static readonly int[] StepX = { 1, 0, -1, 0 };
        private static readonly int[] StepY = { 0, 1, 0, -1 };

        public static List<Vector2[]> Trace(TerrainMask mask, TerrainCellRect chunk)
        {
            int width = chunk.XMax - chunk.XMin, height = chunk.YMax - chunk.YMin;
            int stride = width + 1;
            // Up to two edges leave a lattice point (a saddle where two solid cells touch diagonally).
            var outgoing = new int[stride * (height + 1) * 2];
            for (int i = 0; i < outgoing.Length; i++) outgoing[i] = -1;
            var edgeStart = new List<int>();
            var edgeDirection = new List<int>();

            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && mask.IsSolid(chunk.XMin + x, chunk.YMin + y);
            void Add(int x, int y, int direction)
            {
                int point = y * stride + x;
                int slot = outgoing[point * 2] < 0 ? point * 2 : point * 2 + 1;
                outgoing[slot] = edgeStart.Count;
                edgeStart.Add(point);
                edgeDirection.Add(direction);
            }

            // Each exposed side becomes one edge with the solid cell on its left.
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!Solid(x, y)) continue;
                if (!Solid(x, y - 1)) Add(x, y, 0);
                if (!Solid(x + 1, y)) Add(x + 1, y, 1);
                if (!Solid(x, y + 1)) Add(x + 1, y + 1, 2);
                if (!Solid(x - 1, y)) Add(x, y + 1, 3);
            }

            var paths = new List<Vector2[]>();
            var used = new bool[edgeStart.Count];
            var corners = new List<Vector2>();
            for (int first = 0; first < used.Length; first++)
            {
                if (used[first]) continue;
                corners.Clear();
                int edge = first;
                int previousDirection = -1;
                while (!used[edge])
                {
                    used[edge] = true;
                    int point = edgeStart[edge], direction = edgeDirection[edge];
                    if (direction != previousDirection)
                        corners.Add(new Vector2((chunk.XMin + point % stride) * mask.CellSize,
                            (chunk.YMin + point / stride) * mask.CellSize));
                    previousDirection = direction;
                    int end = point + StepY[direction] * stride + StepX[direction];
                    edge = Next(outgoing, edgeDirection, used, end, direction);
                    if (edge < 0) break;
                }
                // The loop's first corner is redundant when it continues the last edge's direction.
                if (corners.Count > 2 && edgeDirection[first] == previousDirection) corners.RemoveAt(0);
                if (corners.Count >= 3) paths.Add(corners.ToArray());
            }
            return paths;
        }

        private static int Next(int[] outgoing, List<int> edgeDirection, bool[] used, int point, int direction)
        {
            int a = outgoing[point * 2], b = outgoing[point * 2 + 1];
            if (b < 0) return a;
            // At a saddle, turn left so diagonal neighbours stay in separate paths.
            int left = (direction + 1) % 4;
            if (!used[a] && edgeDirection[a] == left) return a;
            if (!used[b] && edgeDirection[b] == left) return b;
            return used[a] ? b : a;
        }
    }
}
