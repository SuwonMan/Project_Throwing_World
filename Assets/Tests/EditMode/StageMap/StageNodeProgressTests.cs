using System;
using System.Collections.Generic;
using NUnit.Framework;
using ThrowingWorld.StageMap;

public class StageNodeProgressTests
{
    private Dictionary<(int row, int col), HashSet<(int row, int col)>> Graph()
    {
        // Merge at row 2, branch at row 3, merge again at row 4.
        var graph = new Dictionary<(int, int), HashSet<(int, int)>>
        {
            [(1, 1)] = new HashSet<(int, int)> { (2, 2) },
            [(1, 3)] = new HashSet<(int, int)> { (2, 2) },
            [(2, 2)] = new HashSet<(int, int)> { (3, 1), (3, 3) },
            [(3, 1)] = new HashSet<(int, int)> { (4, 2) },
            [(3, 3)] = new HashSet<(int, int)> { (4, 2) },
            [(9, 0)] = new HashSet<(int, int)>()
        };
        for (int row = 4; row <= 8; row++)
            graph[(row, 2)] = new HashSet<(int, int)> { row == 8 ? (9, 0) : (row + 1, 2) };
        return graph;
    }

    private void Complete(StageStartSelection state, (int row, int col) node)
    {
        Assert.That(state.TrySelect(node), Is.True);
        Assert.That(state.TryRequestConfirmation(), Is.True);
        Assert.That(state.TryConfirmSaved(node), Is.True);
        Assert.That(state.TryBeginContent(node), Is.True);
        Assert.That(state.TryCompleteSaved(node), Is.True);
    }

    [Test]
    public void ReachableFollowsConnectionsFromStartsCurrentAndRequestedMove()
    {
        var state = new StageStartSelection(Graph());
        var all = state.GetReachable();
        Assert.That(all, Is.SupersetOf(new[] { (1, 1), (1, 3), (3, 1), (3, 3), (9, 0) }));

        Complete(state, (1, 1));
        var afterStart = state.GetReachable();
        Assert.That(afterStart, Has.None.EqualTo((1, 1)).And.None.EqualTo((1, 3)), "Visited and skipped start nodes are behind.");
        Assert.That(afterStart, Is.SupersetOf(new[] { (2, 2), (3, 1), (3, 3) }));

        Complete(state, (2, 2));
        Assert.That(state.TrySelect((3, 1)), Is.True);
        Assert.That(state.GetReachable(), Has.Member((3, 3)), "Selecting alone does not close the other branch.");
        Assert.That(state.TryRequestConfirmation(), Is.True);
        var requested = state.GetReachable();
        Assert.That(requested, Has.None.EqualTo((3, 3)).And.None.EqualTo((3, 1)));
        Assert.That(requested, Is.SupersetOf(new[] { (4, 2), (9, 0) }));
    }

    [Test]
    public void ReachableWithoutGraphIsOnlyTheStartingNodes()
    {
        var state = new StageStartSelection(new[] { (1, 2), (1, 4) });
        Assert.That(state.GetReachable(), Is.EquivalentTo(new[] { (1, 2), (1, 4) }));
    }

    [Test]
    public void CompletionRequiresSavedConfirmationAndPreparedContent()
    {
        var state = new StageStartSelection(Graph());
        state.TrySelect((1, 1));
        state.TryRequestConfirmation();
        Assert.That(state.TryBeginContent((1, 1)), Is.False);
        Assert.That(state.TryCompleteSaved((1, 1)), Is.False);
        Assert.That(state.CanSelect((2, 2)), Is.False);
        state.TryConfirmSaved((1, 1));
        Assert.That(state.TryCompleteSaved((1, 1)), Is.False);
        Assert.That(state.TryBeginContent((1, 3)), Is.False);
        Assert.That(state.TryBeginContent((1, 1)), Is.True);
        Assert.That(state.TryBeginContent((1, 1)), Is.False);
        Assert.That(state.CanSelect((2, 2)), Is.False);
        Assert.That(state.TryCompleteSaved((1, 1)), Is.True);
        Assert.That(state.IsCompleted((1, 1)), Is.True);
        Assert.That(state.Current, Is.EqualTo((1, 1)));
        Assert.That(state.CanSelect((2, 2)), Is.True);
        Assert.That(state.CanConfirm, Is.False);
    }

    [Test]
    public void MergesAllowEitherBranchButNoBackwardsSkippedOrUnconnectedNodes()
    {
        var state = new StageStartSelection(Graph());
        Complete(state, (1, 1));
        Assert.That(state.CanSelect((1, 3)), Is.False);
        Assert.That(state.CanSelect((3, 1)), Is.False);
        Complete(state, (2, 2));
        Assert.That(state.CanSelect((3, 1)), Is.True);
        Assert.That(state.CanSelect((3, 3)), Is.True);
        Assert.That(state.CanSelect((3, 2)), Is.False);
        Complete(state, (3, 3));
        Assert.That(state.CanSelect((3, 1)), Is.False);
        Assert.That(state.CanSelect((4, 2)), Is.True);
    }

    [Test]
    public void DuplicateAndStaleCallbacksDoNotAdvanceOrUnlockAnotherRequest()
    {
        var state = new StageStartSelection(Graph());
        Complete(state, (1, 1));
        state.TrySelect((2, 2));
        state.TryRequestConfirmation();
        Assert.That(state.TryCompleteSaved((1, 1)), Is.False);
        Assert.That(state.TryConfirmSaved((1, 1)), Is.False);
        Assert.That(state.TryBeginContent((1, 1)), Is.False);
        Assert.That(state.Requested, Is.EqualTo((2, 2)));
        Assert.That(state.Confirmed, Is.Null);
        Assert.That(state.CanSelect((3, 3)), Is.False);
    }

    [Test]
    public void BossCompletionLocksMapWithoutAutomaticallyStartingAnotherLayer()
    {
        var state = new StageStartSelection(Graph());
        Complete(state, (1, 3));
        Complete(state, (2, 2));
        Complete(state, (3, 1));
        for (int row = 4; row <= 8; row++) Complete(state, (row, 2));
        Assert.That(state.CanSelect((9, 0)), Is.True);
        Complete(state, (9, 0));
        Assert.That(state.IsFinished, Is.True);
        Assert.That(state.Current, Is.EqualTo((9, 0)));
        Assert.That(state.TryRequestConfirmation(), Is.False);
        foreach (var node in Graph().Keys) Assert.That(state.CanSelect(node), Is.False);
    }

    [Test]
    public void CallerCannotChangeMovementByMutatingOriginalGraph()
    {
        var graph = Graph();
        var state = new StageStartSelection(graph);
        graph[(1, 1)].Clear();
        Complete(state, (1, 1));
        Assert.That(state.CanSelect((2, 2)), Is.True);
    }
}
