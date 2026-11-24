using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    public enum StageContent { Battle, Event, Shop, Boss }

    /// <summary>Content constraints over every complete path of an already validated stage graph.</summary>
    public sealed class StageContentRules
    {
        private readonly List<(int row, int col)[]> paths = new List<(int, int)[]>();
        private readonly HashSet<(int row, int col)> nodes;

        public StageContentRules(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> next)
        {
            if (next == null) throw new ArgumentNullException(nameof(next));
            nodes = new HashSet<(int, int)>(next.Keys);
            if (!next.TryGetValue((9, 0), out var boss) || boss.Count != 0)
                throw new ArgumentException("A terminal boss (9, 0) is required.", nameof(next));
            int starts = 0;
            foreach (var pair in next)
            {
                if (pair.Key == (9, 0)) continue;
                if (pair.Key.row < 1 || pair.Key.row > 8 || pair.Key.col < 1 || pair.Key.col > 5 || pair.Value.Count == 0)
                    throw new ArgumentException("Invalid stage node or dead end.", nameof(next));
                if (pair.Key.row == 1) starts++;
                foreach (var target in pair.Value)
                    if (!nodes.Contains(target) || target.row != pair.Key.row + 1)
                        throw new ArgumentException("Edges must lead to an existing node in the next row.", nameof(next));
            }
            if (starts != 2) throw new ArgumentException("Two starts are required.", nameof(next));
            var visited = new HashSet<(int, int)>();
            var path = new List<(int, int)>();
            void Walk((int row, int col) node)
            {
                visited.Add(node);
                path.Add(node);
                if (node == (9, 0)) paths.Add(path.ToArray());
                else foreach (var target in next[node]) Walk(target);
                path.RemoveAt(path.Count - 1);
            }
            // Stable traversal for repeatable diagnostics. No random numbers are consumed.
            for (int col = 1; col <= 5; col++) if (nodes.Contains((1, col))) Walk((1, col));
            if (!visited.SetEquals(nodes)) throw new ArgumentException("Unreachable node.", nameof(next));
        }

        public int CompletePathCount => paths.Count;

        public Dictionary<(int row, int col), StageContent> CreateFixedAssignment()
        {
            var result = new Dictionary<(int, int), StageContent> { [(9, 0)] = StageContent.Boss };
            foreach (var node in nodes) if (node.row == 1) result[node] = StageContent.Battle;
            return result;
        }

        /// <summary>Necessary per-path feasibility, not proof of a globally completable assignment.</summary>
        public bool CanStillComplete(IReadOnlyDictionary<(int row, int col), StageContent> assignment)
        {
            return Check(assignment, false) == null;
        }

        public string Validate(IReadOnlyDictionary<(int row, int col), StageContent> assignment)
        {
            return Check(assignment, true);
        }

        private string Check(IReadOnlyDictionary<(int row, int col), StageContent> assignment, bool complete)
        {
            if (assignment == null) return "Content assignment missing.";
            foreach (var pair in assignment)
            {
                if (!nodes.Contains(pair.Key)) return "Content assigned outside the graph.";
                if (pair.Key.row == 9 ? pair.Value != StageContent.Boss :
                    pair.Value < StageContent.Battle || pair.Value > StageContent.Shop)
                    return "Invalid content type.";
            }
            foreach (var node in nodes)
            {
                bool present = assignment.TryGetValue(node, out var content);
                if (node.row == 1 && (!present || content != StageContent.Battle)) return "Start must be battle.";
                if (node.row == 9 && (!present || content != StageContent.Boss)) return "Boss must be fixed.";
                if (complete && !present) return "Unassigned node.";
            }
            foreach (var path in paths)
            {
                int battles = 0, events = 0, shops = 0, free = 0;
                foreach (var node in path)
                {
                    if (node.row == 9) continue;
                    if (!assignment.TryGetValue(node, out var content)) free++;
                    else if (content == StageContent.Battle) battles++;
                    else if (content == StageContent.Event) events++;
                    else if (content == StageContent.Shop) shops++;
                }
                // Actual unassigned nodes, including earlier rows, supply the deficits.
                int required = Math.Max(0, 4 - battles) + Math.Max(0, 1 - events) + Math.Max(0, 1 - shops);
                if (shops > 2 || required > free) return "A complete path cannot satisfy battle >= 4, event >= 1, shop 1..2.";
            }
            return null;
        }

        public int CountDistinctSequences(IReadOnlyDictionary<(int row, int col), StageContent> assignment)
        {
            string error = Validate(assignment);
            if (error != null) throw new ArgumentException(error, nameof(assignment));
            var sequences = new HashSet<int>();
            foreach (var path in paths)
            {
                int code = 0;
                foreach (var node in path) code = code * 4 + (int)assignment[node];
                sequences.Add(code);
            }
            return sequences.Count;
        }
    }
}
