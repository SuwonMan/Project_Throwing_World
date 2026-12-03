using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    /// <summary>Node selection and externally acknowledged progression. Does not execute content or save data.</summary>
    public sealed class StageStartSelection
    {
        private readonly HashSet<(int row, int col)> starts;
        public (int row, int col)? Selected { get; private set; }
        public (int row, int col)? Requested { get; private set; }
        public (int row, int col)? Confirmed { get; private set; }
        private readonly Dictionary<(int row, int col), HashSet<(int row, int col)>> next;
        private readonly HashSet<(int row, int col)> completed = new HashSet<(int, int)>();
        public (int row, int col)? Current { get; private set; }
        public bool ContentActive { get; private set; }
        public bool IsFinished => Current == (9, 0);
        public bool IsCompleted((int row, int col) node) => completed.Contains(node);
        public bool CanConfirm => Selected.HasValue && !Requested.HasValue;

        public StageStartSelection(IEnumerable<(int row, int col)> startNodes) : this(startNodes, 2)
        {
        }

        private StageStartSelection(IEnumerable<(int row, int col)> startNodes, int expectedStarts)
        {
            if (startNodes == null) throw new ArgumentNullException(nameof(startNodes));
            starts = new HashSet<(int row, int col)>(startNodes);
            if (starts.Count != expectedStarts) throw new ArgumentException("Exactly two starting nodes are required.");
            foreach (var node in starts)
                if (node.row != 1 || node.col < 1 || node.col > 5)
                    throw new ArgumentException("Starting nodes must be in row 1, columns 1..5.");
        }

        public StageStartSelection(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
            : this(GetStarts(graph), IsChain(graph) ? 1 : 2)
        {
            // Copy adjacency so later caller edits cannot change the confirmed map's movement rules.
            next = new Dictionary<(int, int), HashSet<(int, int)>>();
            foreach (var pair in graph)
            {
                if (pair.Value == null) throw new ArgumentException("Missing exits.", nameof(graph));
                foreach (var target in pair.Value)
                    if (!graph.ContainsKey(target) || target.row != pair.Key.row + 1)
                        throw new ArgumentException("Invalid next-row connection.", nameof(graph));
                next.Add(pair.Key, new HashSet<(int, int)>(pair.Value));
            }
        }

        // 갈림길 없이 한 줄로 이어진 고정 지도(튜토리얼)만 시작점 하나를 허용합니다.
        private static bool IsChain(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
        {
            if (graph == null || graph.Count == 0) return false;
            var rows = new HashSet<int>();
            int ends = 0;
            foreach (var pair in graph)
            {
                if (pair.Value == null || pair.Value.Count > 1 || !rows.Add(pair.Key.row)) return false;
                if (pair.Value.Count == 0) ends++;
            }
            return ends == 1;
        }

        private static IEnumerable<(int row, int col)> GetStarts(
            IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            foreach (var node in graph.Keys) if (node.row == 1) yield return node;
        }

        public bool CanSelect((int row, int col) node)
        {
            if (Requested.HasValue || IsFinished || completed.Contains(node)) return false;
            if (!Current.HasValue) return starts.Contains(node);
            return next != null && next.TryGetValue(Current.Value, out var exits) && exits.Contains(node);
        }

        /// <summary>
        /// Nodes still visitable by connection from the requested move, or else the current position
        /// (from the starting nodes before the first move). The origin itself is not included.
        /// </summary>
        public HashSet<(int row, int col)> GetReachable()
        {
            var reachable = new HashSet<(int row, int col)>();
            var frontier = new Stack<(int row, int col)>();
            var origin = Requested ?? Current;
            if (!origin.HasValue)
                foreach (var node in starts) frontier.Push(node);
            else if (next != null && next.TryGetValue(origin.Value, out var originExits))
                foreach (var node in originExits) frontier.Push(node);
            while (frontier.Count > 0)
            {
                var node = frontier.Pop();
                if (!reachable.Add(node) || next == null || !next.TryGetValue(node, out var exits)) continue;
                foreach (var target in exits) frontier.Push(target);
            }
            return reachable;
        }

        public bool TrySelect((int row, int col) node)
        {
            if (!CanSelect(node)) return false;
            Selected = node;
            return true;
        }

        /// <summary>
        /// Drops only the temporary selection (e.g. when a map popup opens). Refused once a move was
        /// requested; completed nodes and the current position are kept.
        /// </summary>
        public bool ClearSelection()
        {
            if (Requested.HasValue) return false;
            Selected = null;
            return true;
        }

        public bool TryRequestConfirmation()
        {
            if (!CanConfirm) return false;
            Requested = Selected;
            return true;
        }

        // Failed/unknown saves leave the target locked for reconciliation. Only a verified
        // successful save for this exact target may confirm it; duplicate callbacks do nothing.
        public bool TryConfirmSaved((int row, int col) target)
        {
            if (!Requested.HasValue || Requested.Value != target || Confirmed.HasValue) return false;
            Confirmed = target;
            return true;
        }
        /// <summary>Call after content preparation has succeeded for the saved target.</summary>
        public bool TryBeginContent((int row, int col) target)
        {
            if (Confirmed != target || ContentActive) return false;
            ContentActive = true;
            return true;
        }

        /// <summary>
        /// Call only after content success, all required rewards/follow-up work, and completion
        /// persistence have succeeded. Failed/unknown operations must not call this method.
        /// </summary>
        public bool TryCompleteSaved((int row, int col) target)
        {
            if (!ContentActive || Confirmed != target || completed.Contains(target)) return false;
            completed.Add(target);
            Current = target;
            ContentActive = false;
            Selected = Requested = Confirmed = null;
            return true;
        }
        public StageStartSelection Copy()
        {
            var copy = next == null ? new StageStartSelection(starts) : new StageStartSelection(next);
            var ordered = new List<(int row, int col)>(completed);
            ordered.Sort((a, b) => a.row.CompareTo(b.row));
            foreach (var node in ordered)
            {
                copy.TrySelect(node); copy.TryRequestConfirmation(); copy.TryConfirmSaved(node);
                copy.TryBeginContent(node); copy.TryCompleteSaved(node);
            }
            if (Selected.HasValue) copy.TrySelect(Selected.Value);
            if (Requested.HasValue) copy.TryRequestConfirmation();
            if (Confirmed.HasValue) copy.TryConfirmSaved(Confirmed.Value);
            if (ContentActive) copy.TryBeginContent(Confirmed.Value);
            return copy;
        }

        public static StageStartSelection Restore(
            IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph, StageSaveData data)
        {
            if (!data.hasPending) data.pending = null;
            if (data.completed == null || (data.hasPending && data.pending == null) || (data.contentActive && data.pending == null) ||
                (!string.IsNullOrEmpty(data.outcome) && ((!data.contentActive && !data.resultPending) || (data.outcome != "victory" && data.outcome != "defeat"))))
                throw new ArgumentException("Invalid saved progress phase.");
            StageResumeRules.Validate(data);
            var state = new StageStartSelection(graph);
            foreach (var node in data.completed)
            {
                if (node == null || !state.TrySelect((node.row, node.col)) || !state.TryRequestConfirmation())
                    throw new ArgumentException("Completed nodes must be one connected path in progression order.");
                state.TryConfirmSaved((node.row, node.col));
                state.TryBeginContent((node.row, node.col));
                state.TryCompleteSaved((node.row, node.col));
            }
            if (data.pending != null)
            {
                var target = (data.pending.row, data.pending.col);
                if (!state.TrySelect(target) || !state.TryRequestConfirmation())
                    throw new ArgumentException("Saved target is not a valid next node.");
                state.TryConfirmSaved(target);
                if (data.contentActive) state.TryBeginContent(target);
            }
            return state;
        }    }
}
