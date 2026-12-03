using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;

// 씬 이름으로 BGM 화면 종류를 정확히 판별하는지 확인합니다(BGM 설계 문서 6.3).
public sealed class BgmDirectorTests
{
    [TestCase("BuildRun", BgmScreen.Title)]
    [TestCase("RunTest", BgmScreen.Title)]
    [TestCase("RunMain", BgmScreen.Title)]
    [TestCase("BuildRunMap", BgmScreen.Map)]
    [TestCase("StageSystem_Test", BgmScreen.Map)]
    [TestCase("BuildRunShop", BgmScreen.Shop)]
    [TestCase("RunShop", BgmScreen.Shop)]
    [TestCase("BuildRunEvent", BgmScreen.Event)]
    [TestCase("RunEvent", BgmScreen.Event)]
    [TestCase("BuildRunBattle", BgmScreen.Battle)]
    [TestCase("Battle", BgmScreen.Battle)]
    [TestCase("BuildRunIntermission", BgmScreen.Intermission)]
    [TestCase("RunIntermission", BgmScreen.Intermission)]
    [TestCase("CommonEvent", BgmScreen.Other)]
    [TestCase("BattleTest", BgmScreen.Other)]
    [TestCase("", BgmScreen.Other)]
    public void SceneNameMapsToScreen(string scene, BgmScreen screen)
    {
        Assert.That(BgmDirector.ScreenFor(scene), Is.EqualTo(screen));
    }

    [Test]
    public void RunScreensWithoutARunAreTreatedAsOther()
    {
        Assert.That(BgmDirector.ContextFor(BgmScreen.Battle, null, false).Screen, Is.EqualTo(BgmScreen.Other));
        Assert.That(BgmDirector.ContextFor(BgmScreen.Map, null, false).Screen, Is.EqualTo(BgmScreen.Other));
    }

    [Test]
    public void TitleNeedsNoRun()
    {
        Assert.That(BgmDirector.ContextFor(BgmScreen.Title, null, false).Screen, Is.EqualTo(BgmScreen.Title));
    }
}
