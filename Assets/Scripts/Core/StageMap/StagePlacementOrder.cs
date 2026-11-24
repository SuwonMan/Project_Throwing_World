using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    /// <summary>Placement priority for a validated, merged 5-column, 9-row stage graph.</summary>
    public static class StagePlacementOrder
    {
        public static List<(int row, int col, int paths)> GetPlacementOrder(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> next, out int totalPaths)
        {
            // 1~8행은 1~5열을 쓰고 보스는 (9, 0)에 있습니다.
            var fromStarts = new int[10, 6];
            var toBoss = new int[10, 6];
            var order = new List<(int row, int col, int paths)>();
            for (int row = 1; row <= 8; row++)
            {
                for (int col = 1; col <= 5; col++)
                {
                    if (!next.TryGetValue((row, col), out var targets)) continue;
                    if (row == 1) fromStarts[row, col] = 1;
                    foreach (var target in targets)
                        fromStarts[target.row, target.col] += fromStarts[row, col];
                }
            }

            totalPaths = fromStarts[9, 0];
            toBoss[9, 0] = 1;
            for (int row = 8; row >= 2; row--)
            {
                for (int col = 1; col <= 5; col++)
                {
                    if (!next.TryGetValue((row, col), out var targets)) continue;
                    foreach (var target in targets)
                        toBoss[row, col] += toBoss[target.row, target.col];
                    order.Add((row, col, fromStarts[row, col] * toBoss[row, col]));
                }
            }

            order.Sort((a, b) =>
            {
                int byPaths = b.paths.CompareTo(a.paths);
                if (byPaths != 0) return byPaths;
                int byRow = a.row.CompareTo(b.row);
                return byRow != 0 ? byRow : a.col.CompareTo(b.col);
            });
            return order;
        }

    }
}
