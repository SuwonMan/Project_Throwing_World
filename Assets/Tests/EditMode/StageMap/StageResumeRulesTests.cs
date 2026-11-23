using NUnit.Framework;
using ThrowingWorld.StageMap;

public class StageResumeRulesTests
{
    private StageSaveData Battle(float hp) => new StageSaveData {
        hasPending = true, pending = new StageSavedCoordinate(1, 1), contentActive = true,
        hasBattleVitals = true, playerHp = hp, playerMaxHp = 100
    };
    [TestCase(0, StageResumeAction.Defeat)]
    [TestCase(1, StageResumeAction.Defeat)]
    [TestCase(1.001f, StageResumeAction.EnterContent)]
    public void OngoingBattleUsesSavedHpThreshold(float hp, StageResumeAction expected)
        => Assert.That(StageResumeRules.Decide(Battle(hp), true), Is.EqualTo(expected));

    [Test]
    public void ThresholdDoesNotApplyToOtherContentOrUnenteredBattle()
    {
        var data = Battle(0);
        Assert.That(StageResumeRules.Decide(data, false), Is.EqualTo(StageResumeAction.EnterContent));
        data.contentActive = false;
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.EnterContent));
    }
    [Test]
    public void ConfirmedOutcomeNeverRestartsBattle()
    {
        var data = Battle(1); data.outcome = "victory";
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.FollowUp));
        data.followUpComplete = true;
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.FollowUp));
        data.hasPending = data.contentActive = false; data.resultPending = true;
        data.completed.Add(new StageSavedCoordinate(1, 1));
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.Result));
        data.abandoned = true;
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.Abandoned));
    }
    [Test]
    public void LegacyBattleDoesNotInventHpAndMissingTargetReturnsToSavedMap()
    {
        var data = Battle(10); data.hasBattleVitals = false;
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.MissingVitals));
        data.hasPending = data.contentActive = false;
        Assert.That(StageResumeRules.Decide(data, true), Is.EqualTo(StageResumeAction.Map));
    }
}
