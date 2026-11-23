using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    public sealed class StageContentAllocation
    {
        public readonly Dictionary<(int row, int col), StageContent> Content;
        public readonly int[] CandidateChecks = new int[2];
        public readonly int[] ImmediateRejections = new int[2];
        public readonly int[] Backtracks = new int[2];
        public int SearchAttempts { get; internal set; }
        public bool UsedRecovery { get; internal set; }
        public int RecoveryProposals { get; internal set; }
        public int RecoveryChecks { get; internal set; }
        public int RecoveryAccepted { get; internal set; }
        internal StageContentAllocation(Dictionary<(int row, int col), StageContent> content) { Content = content; }
    }

    public static class StageContentAllocator
    {
        private static readonly int[] Weights = { 60, 27, 13 };

        /// <summary>
        /// Check each type before drawing among feasible types. A type feasibility check costs
        /// one unit, including immediate rejections; selecting an already checked type costs none.
        /// Re-entering a node from a different prefix rebuilds its candidates. Backtracking draws
        /// from the remaining candidates without replacement. Restart keeps the RNG stream advancing.
        /// A partially checked candidate set is never sampled when the budget runs out.
        /// Exceptions are technical failures, not reasons to invoke recovery.
        /// </summary>
        public static StageContentAllocation Allocate(
            IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> next,
            Func<int, int, int> searchRandom, Func<int, int, int> recoveryRandom,
            int maxChecksPerAttempt = 500)
        {
            if (searchRandom == null || recoveryRandom == null) throw new ArgumentNullException("Random sources are required.");
            if (maxChecksPerAttempt < 0 || maxChecksPerAttempt > 500) throw new ArgumentOutOfRangeException(nameof(maxChecksPerAttempt));
            var rules = new StageContentRules(next);
            var order = StagePlacementOrder.GetPlacementOrder(next, out _);
            var assignment = rules.CreateFixedAssignment();
            var result = new StageContentAllocation(assignment);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                result.SearchAttempts++;
                bool budgetHit = false;
                bool Search(int index)
                {
                    if (index == order.Count) return rules.Validate(assignment) == null;
                    var key = (order[index].row, order[index].col);
                    var candidates = new List<int>(3);
                    for (int type = 0; type < 3; type++)
                    {
                        if (result.CandidateChecks[attempt] >= maxChecksPerAttempt)
                        {
                            budgetHit = true;
                            return false;
                        }
                        result.CandidateChecks[attempt]++;
                        assignment[key] = (StageContent)type;
                        bool feasible = rules.CanStillComplete(assignment);
                        assignment.Remove(key);
                        if (feasible) candidates.Add(type);
                        else result.ImmediateRejections[attempt]++;
                    }
                    while (candidates.Count > 0)
                    {
                        int chosen = Draw(candidates, searchRandom);
                        candidates.Remove(chosen);
                        assignment[key] = (StageContent)chosen;
                        if (Search(index + 1)) return true;
                        assignment.Remove(key);
                        result.Backtracks[attempt]++;
                        if (budgetHit) return false;
                    }
                    return false;
                }
                if (Search(0)) return result;
                // All speculative assignments were unwound; fixed nodes survive both attempts.
            }

            result.UsedRecovery = true;
            Dictionary<(int row, int col), StageContent> best = null;
            int bestDiversity = -1;
            for (int candidate = 0; candidate < 4; candidate++)
            {
                var content = rules.CreateFixedAssignment();
                int eventRow = Pick(recoveryRandom, 2, 9);
                int shopRow = Pick(recoveryRandom, 2, 8);
                if (shopRow >= eventRow) shopRow++;
                foreach (var node in order)
                    content[(node.row, node.col)] = node.row == eventRow ? StageContent.Event :
                        node.row == shopRow ? StageContent.Shop : StageContent.Battle;
                int diversity = rules.CountDistinctSequences(content);
                for (int pass = 0; pass < 2; pass++)
                {
                    var shuffled = new List<(int row, int col, int paths)>(order);
                    for (int i = shuffled.Count - 1; i > 0; i--)
                    {
                        int j = Pick(recoveryRandom, 0, i + 1);
                        var temp = shuffled[i]; shuffled[i] = shuffled[j]; shuffled[j] = temp;
                    }
                    foreach (var node in shuffled)
                    {
                        result.RecoveryProposals++;
                        var key = (node.row, node.col);
                        var old = content[key];
                        var proposed = (StageContent)Draw(new List<int> { 0, 1, 2 }, recoveryRandom);
                        if (proposed == old) continue;
                        result.RecoveryChecks++;
                        content[key] = proposed;
                        if (rules.Validate(content) == null)
                        {
                            int improved = rules.CountDistinctSequences(content);
                            if (improved >= diversity)
                            {
                                diversity = improved;
                                result.RecoveryAccepted++;
                                continue;
                            }
                        }
                        content[key] = old;
                    }
                }
                if (diversity > bestDiversity) { best = content; bestDiversity = diversity; }
            }
            string error = rules.Validate(best);
            if (error != null) throw new InvalidOperationException(error);
            assignment.Clear();
            foreach (var pair in best) assignment.Add(pair.Key, pair.Value);
            return result;
        }

        private static int Draw(List<int> candidates, Func<int, int, int> random)
        {
            int sum = 0;
            foreach (int type in candidates) sum += Weights[type];
            int ticket = Pick(random, 0, sum);
            foreach (int type in candidates)
            {
                ticket -= Weights[type];
                if (ticket < 0) return type;
            }
            throw new InvalidOperationException("No weighted candidate.");
        }

        private static int Pick(Func<int, int, int> random, int min, int max)
        {
            int value = random(min, max);
            if (value < min || value >= max) throw new InvalidOperationException("Random source returned an out-of-range value.");
            return value;
        }
    }
}
