using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using UnityEditor;
using UnityEngine;

public class StageContentRulesTests
{
    private Dictionary<(int row, int col), HashSet<(int row, int col)>> next;
    private StageContentRules rules;

    [SetUp]
    public void LoadD2()
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var csv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv");
        var args = new object[] { csv.text, new List<int[]>(), null, default(Vector2Int) };
        Assert.That(generator.GetMethod("LoadFallback", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args), Is.Null);
        next = (Dictionary<(int, int), HashSet<(int, int)>>)args[2].GetType().GetField("Next").GetValue(args[2]);
        rules = new StageContentRules(next);
    }

    private Dictionary<(int row, int col), StageContent> AssignRows(int eventRow, params int[] shopRows)
    {
        var result = rules.CreateFixedAssignment();
        foreach (var node in next.Keys)
            if (node.row >= 2 && node.row <= 8)
                result[node] = node.row == eventRow ? StageContent.Event :
                    Array.IndexOf(shopRows, node.row) >= 0 ? StageContent.Shop : StageContent.Battle;
        return result;
    }

    [Test]
    public void EveryRecoveryRowPairIsValidAndHasOneSequence()
    {
        Assert.That(rules.CompletePathCount, Is.EqualTo(29));
        for (int e = 2; e <= 8; e++)
            for (int s = 2; s <= 8; s++)
                if (e != s)
                {
                    var assignment = AssignRows(e, s);
                    Assert.That(rules.Validate(assignment), Is.Null, $"event {e}, shop {s}");
                    Assert.That(rules.CountDistinctSequences(assignment), Is.EqualTo(1));
                }
    }

    [Test]
    public void AdjacentShopsAndEventShopAreAllowedButThreeShopsAreRejected()
    {
        Assert.That(rules.Validate(AssignRows(4, 5, 6)), Is.Null);
        Assert.That(rules.Validate(AssignRows(4, 5, 6, 7)), Is.Not.Null);
    }

    [Test]
    public void PartialAssignmentUsesActualUnassignedNodesInEarlierRows()
    {
        var assignment = rules.CreateFixedAssignment();
        foreach (var node in next.Keys)
            if (node.row == 8) assignment[node] = StageContent.Shop;
        Assert.That(rules.CanStillComplete(assignment), Is.True);
        Assert.That(rules.Validate(assignment), Is.Not.Null);
        foreach (var node in next.Keys)
            if (node.row >= 2 && node.row <= 7) assignment[node] = StageContent.Event;
        Assert.That(rules.CanStillComplete(assignment), Is.False);
    }

    [Test]
    public void FixedNodesMissingEventsAndForeignAssignmentsAreRejected()
    {
        var assignment = AssignRows(4, 5);
        assignment[(1, 1)] = StageContent.Event;
        Assert.That(rules.Validate(assignment), Is.Not.Null);
        assignment[(1, 1)] = StageContent.Battle;
        assignment[(9, 0)] = StageContent.Battle;
        Assert.That(rules.Validate(assignment), Is.Not.Null);
        assignment[(9, 0)] = StageContent.Boss;
        assignment[(2, 99)] = StageContent.Battle;
        Assert.That(rules.CanStillComplete(assignment), Is.False);
        assignment.Remove((2, 99));
        foreach (var node in next.Keys) if (node.row == 4) assignment[node] = StageContent.Battle;
        Assert.That(rules.Validate(assignment), Is.Not.Null);
    }

    [Test]
    public void CombinedDeficitsCannotShareOneRemainingSlot()
    {
        var assignment = rules.CreateFixedAssignment();
        foreach (var node in next.Keys)
            if (node.row >= 2 && node.row <= 7) assignment[node] = StageContent.Battle;
        // Each minimum alone is reachable, but both event and shop cannot fit in row 8.
        Assert.That(rules.CanStillComplete(assignment), Is.False);
    }

    [Test]
    public void BrokenGraphIsTechnicalErrorRatherThanContentSearchFailure()
    {
        next[(4, 3)].Clear();
        Assert.Throws<ArgumentException>(() => new StageContentRules(next));
    }

    [Test]
    public void SeededD2SearchesMeetEveryPathConstraintAndReplayExactly()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            var first = StageContentAllocator.Allocate(next, new System.Random(seed).Next, new System.Random(seed + 1000).Next);
            var replay = StageContentAllocator.Allocate(next, new System.Random(seed).Next, new System.Random(seed + 1000).Next);
            Assert.That(rules.Validate(first.Content), Is.Null, $"seed {seed}");
            AssertPathCountsIndependently(next, first.Content);
            CollectionAssert.AreEquivalent(first.Content, replay.Content);
            foreach (int checks in first.CandidateChecks) Assert.That(checks, Is.InRange(0, 500));
            if (!first.UsedRecovery) Assert.That(first.RecoveryProposals, Is.Zero);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(74)]
    public void ExhaustedBudgetsUseSeparateBoundedRecovery(int budget)
    {
        int searchCalls = 0;
        var random = new System.Random(24);
        var result = StageContentAllocator.Allocate(next, (min, max) => { searchCalls++; return min; }, random.Next, budget);
        Assert.That(result.UsedRecovery, Is.True);
        Assert.That(result.SearchAttempts, Is.EqualTo(2));
        foreach (int checks in result.CandidateChecks) Assert.That(checks, Is.EqualTo(budget));
        Assert.That(result.RecoveryProposals, Is.EqualTo(8 * 25));
        Assert.That(result.RecoveryChecks, Is.LessThanOrEqualTo(result.RecoveryProposals));
        Assert.That(result.RecoveryAccepted, Is.LessThanOrEqualTo(result.RecoveryChecks));
        Assert.That(rules.Validate(result.Content), Is.Null);
        if (budget < 3) Assert.That(searchCalls, Is.Zero);
    }

    [Test]
    public void ValidSearchNeverConsumesRecoveryRandomAndTechnicalErrorsPropagate()
    {
        var result = StageContentAllocator.Allocate(next, (min, max) => min,
            (min, max) => throw new Exception("Recovery should not run."));
        Assert.That(result.UsedRecovery, Is.False);
        Assert.That(rules.Validate(result.Content), Is.Null);
        Assert.Throws<InvalidOperationException>(() => StageContentAllocator.Allocate(next, (min, max) => max,
            (min, max) => throw new Exception("Do not conceal a random source error with recovery.")));
    }

    [Test]
    public void WeightedSelectionRenormalizesOnlyEligibleTypes()
    {
        var draw = typeof(StageContentAllocator).GetMethod("Draw", BindingFlags.NonPublic | BindingFlags.Static);
        int[] counts = new int[3];
        for (int ticket = 0; ticket < 87; ticket++)
        {
            int captured = ticket;
            Func<int, int, int> random = (min, max) => { Assert.That(max, Is.EqualTo(87)); return captured; };
            counts[(int)draw.Invoke(null, new object[] { new List<int> { 0, 1 }, random })]++;
        }
        CollectionAssert.AreEqual(new[] { 60, 27, 0 }, counts);
    }

    [Test]
    public void GeneratedGraphsAlsoSatisfyAllEnumeratedPaths()
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var build = generator.GetMethod("TryBuildRoutes", BindingFlags.NonPublic | BindingFlags.Static);
        var graphType = generator.GetNestedType("StageGraph", BindingFlags.NonPublic);
        for (int seed = 0; seed < 100; seed++)
        {
            var routes = new List<int[]>();
            Func<int, int, int> random = new System.Random(seed).Next;
            Assert.That(build.Invoke(null, new object[] { 1, 3, 5, 8, random, routes }), Is.True);
            var graph = graphType.GetMethod("Merge").Invoke(null, new object[] { routes });
            Assert.That(graphType.GetMethod("Validate").Invoke(graph, new object[] { routes, 1, 3 }), Is.Null);
            var edges = (Dictionary<(int, int), HashSet<(int, int)>>)graphType.GetField("Next").GetValue(graph);
            var result = StageContentAllocator.Allocate(edges, new System.Random(seed + 200).Next, new System.Random(seed + 300).Next);
            Assert.That(new StageContentRules(edges).Validate(result.Content), Is.Null, $"seed {seed}");
            AssertPathCountsIndependently(edges, result.Content);
        }
    }

    private static void AssertPathCountsIndependently(
        Dictionary<(int row, int col), HashSet<(int row, int col)>> edges,
        Dictionary<(int row, int col), StageContent> content)
    {
        void Walk((int row, int col) node, int battles, int events, int shops)
        {
            if (node == (9, 0))
            {
                Assert.That(content[node], Is.EqualTo(StageContent.Boss));
                Assert.That(battles, Is.GreaterThanOrEqualTo(4));
                Assert.That(events, Is.GreaterThanOrEqualTo(1));
                Assert.That(shops, Is.InRange(1, 2));
                return;
            }
            var type = content[node];
            foreach (var target in edges[node]) Walk(target, battles + (type == StageContent.Battle ? 1 : 0),
                events + (type == StageContent.Event ? 1 : 0), shops + (type == StageContent.Shop ? 1 : 0));
        }
        foreach (var node in edges.Keys) if (node.row == 1) Walk(node, 0, 0, 0);
    }
}
