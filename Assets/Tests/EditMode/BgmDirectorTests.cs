using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEngine.SceneManagement;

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
    [TestCase("CommonEvent", BgmScreen.Event)]
    [TestCase("RunEvent", BgmScreen.Event)]
    [TestCase("BuildRunBattle", BgmScreen.Battle)]
    [TestCase("Battle", BgmScreen.Battle)]
    [TestCase("BuildRunIntermission", BgmScreen.Intermission)]
    [TestCase("RunIntermission", BgmScreen.Intermission)]
    [TestCase("BuildRunEvent", BgmScreen.Other)]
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

    // 에디터에서 열린 씬으로 바로 Play하면 Unity가 첫 씬을 Single도 Additive도 아닌 값(4)으로 알려 줍니다.
    // 이 경우도 화면이 바뀐 것으로 보고 곡과 리스너를 정해야 합니다. Additive만 무시합니다.
    [TestCase(LoadSceneMode.Single, true)]
    [TestCase((LoadSceneMode)4, true)]
    [TestCase(LoadSceneMode.Additive, false)]
    public void OnlyAdditiveLoadsAreIgnored(LoadSceneMode mode, bool replaces)
    {
        Assert.That(BgmDirector.ReplacesScreen(mode), Is.EqualTo(replaces));
    }

    [Test]
    public void TitleNeedsNoRun()
    {
        Assert.That(BgmDirector.ContextFor(BgmScreen.Title, null, false).Screen, Is.EqualTo(BgmScreen.Title));
    }
}
