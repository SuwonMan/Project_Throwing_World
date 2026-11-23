using System;
using NUnit.Framework;
using ThrowingWorld.StageMap;

public class StageStartSelectionTests
{
    private StageStartSelection Create() => new StageStartSelection(new[] { (1, 1), (1, 4) });

    [Test]
    public void OnlyStartsCanBeSelectedAndConfirmationNeedsASelection()
    {
        var state = Create();
        Assert.That(state.CanConfirm, Is.False);
        Assert.That(state.TryRequestConfirmation(), Is.False);
        Assert.That(state.TrySelect((2, 1)), Is.False);
        Assert.That(state.TrySelect((1, 2)), Is.False);
        Assert.That(state.TrySelect((9, 0)), Is.False);
        Assert.That(state.Selected, Is.Null);
        Assert.That(state.TrySelect((1, 1)), Is.True);
        Assert.That(state.CanConfirm, Is.True);
    }

    [Test]
    public void SelectionCanChangeUntilRequestThenLocksWithoutConfirming()
    {
        var state = Create();
        state.TrySelect((1, 1));
        Assert.That(state.TrySelect((1, 4)), Is.True);
        Assert.That(state.TryRequestConfirmation(), Is.True);
        Assert.That(state.Requested, Is.EqualTo((1, 4)));
        Assert.That(state.Confirmed, Is.Null);
        Assert.That(state.TrySelect((1, 1)), Is.False);
        Assert.That(state.TryRequestConfirmation(), Is.False);
        Assert.That(state.CanConfirm, Is.False);
    }

    [Test]
    public void OnlyMatchingSavedTargetConfirmsAndDuplicateAcknowledgementIsIgnored()
    {
        var state = Create();
        Assert.That(state.TryConfirmSaved((1, 4)), Is.False);
        state.TrySelect((1, 4));
        state.TryRequestConfirmation();
        Assert.That(state.TryConfirmSaved((1, 1)), Is.False);
        Assert.That(state.Confirmed, Is.Null);
        Assert.That(state.TryConfirmSaved((1, 4)), Is.True);
        Assert.That(state.TryConfirmSaved((1, 4)), Is.False);
        Assert.That(state.Confirmed, Is.EqualTo((1, 4)));
        Assert.That(state.TrySelect((2, 4)), Is.False);
    }

    [Test]
    public void InvalidStartSetsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new StageStartSelection(new[] { (1, 1), (1, 1) }));
        Assert.Throws<ArgumentException>(() => new StageStartSelection(new[] { (1, 1), (2, 4) }));
    }
}
