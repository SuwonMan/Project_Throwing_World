using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;

// 계층 클리어 씬 배경(2026-12-04): 1계층 클리어는 평원 모닥불, 2계층 클리어는 협곡 화산 전망이고 3계층 이후는 미정(그림 없음)입니다.
public class RunClearBackdropTests
{
    [TestCase(1, RunClearBackdrop.PlainsPath)]
    [TestCase(2, RunClearBackdrop.CanyonPath)]
    [TestCase(3, null)]
    [TestCase(0, null)]
    public void PicksTheImageByClearedFloor(int floor, string expected) =>
        Assert.That(RunClearBackdrop.ImagePath(floor), Is.EqualTo(expected));

    [Test]
    public void OnlyTheNextFloorPromptAndASuccessfulEndCountAsCleared()
    {
        Assert.That(RunClearBackdrop.ClearedFloor(RunPhase.NextFloor, RunOutcome.None, 2), Is.EqualTo(2));
        Assert.That(RunClearBackdrop.ClearedFloor(RunPhase.Ended, RunOutcome.Success, 1), Is.EqualTo(1));
        Assert.That(RunClearBackdrop.ClearedFloor(RunPhase.Ended, RunOutcome.Defeat, 2), Is.Zero);
        Assert.That(RunClearBackdrop.ClearedFloor(RunPhase.Ended, RunOutcome.Abandoned, 1), Is.Zero);
        Assert.That(RunClearBackdrop.ClearedFloor(RunPhase.Map, RunOutcome.None, 1), Is.Zero);
    }

    [Test]
    public void ImageFadesInHoldsAndFadesOut()
    {
        Assert.That(RunClearBackdrop.ImageAlpha(0f), Is.Zero);
        Assert.That(RunClearBackdrop.ImageAlpha(RunClearBackdrop.FadeIn / 2f), Is.EqualTo(0.5f).Within(1e-4f));
        Assert.That(RunClearBackdrop.ImageAlpha(RunClearBackdrop.FadeIn + RunClearBackdrop.Hold / 2f), Is.EqualTo(1f));
        float fadeOutStart = RunClearBackdrop.FadeIn + RunClearBackdrop.Hold;
        Assert.That(RunClearBackdrop.ImageAlpha(fadeOutStart + RunClearBackdrop.FadeOut / 2f), Is.EqualTo(0.5f).Within(1e-4f));
        Assert.That(RunClearBackdrop.ImageAlpha(RunClearBackdrop.TotalSeconds), Is.Zero);
    }

    [Test]
    public void PanelAppearsOnlyAfterTheImageIsGoneAndTheScreenIsBlack()
    {
        float imageGone = RunClearBackdrop.FadeIn + RunClearBackdrop.Hold + RunClearBackdrop.FadeOut;
        Assert.That(RunClearBackdrop.PanelAlpha(0f), Is.Zero);
        Assert.That(RunClearBackdrop.PanelAlpha(imageGone), Is.Zero);
        Assert.That(RunClearBackdrop.PanelAlpha(imageGone + RunClearBackdrop.Black), Is.Zero);
        Assert.That(RunClearBackdrop.PanelAlpha(RunClearBackdrop.TotalSeconds), Is.EqualTo(1f));
    }
}
