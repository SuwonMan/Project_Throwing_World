#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using ThrowingWorld.Tests;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// 실제 런 화면 전환에서 BGM이 규칙대로 바뀌는지 확인합니다(BGM 설계 문서 2절, 6.3, 7.1).
public sealed partial class RunIntegrationPlayTests
{
    private const float BgmBaseVolume = 0.6f;

    [UnityTest]
    public IEnumerator EventBattleSilencesUntilBattleThenPlaysBattleEvent()
    {
        var player = BgmTestUtility.FreshPlayer();
        var (_, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(player.TargetTrackId, Is.EqualTo("Map_Basement"));
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        Assert.That(player.TargetTrackId, Is.EqualTo("Map_Event"));
        yield return new WaitForSecondsRealtime(1f);
        Assert.That(player.IsAudible, Is.True);

        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        entry.Events.Begin("M_EV_01");
        entry.Events.ShowResult("M_EV_S_02");
        Assert.That(player.IsAudible, Is.False, "A battle result silences the event track at once.");
        Assert.That(player.TargetTrackId, Is.Null);

        entry.Events.View.Interact();
        float deadline = Time.realtimeSinceStartup + 15;
        while (SceneManager.GetActiveScene().name != GameManager.Arena)
        {
            Assert.That(player.IsAudible, Is.False, "Silence lasts until the battle scene loads.");
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for the battle scene");
            yield return null;
        }
        yield return null;
        Assert.That(player.TargetTrackId, Is.EqualTo("Battle_Event"));
    }

    [UnityTest]
    public IEnumerator RestoredBattleResultNeverPlaysEventTrack()
    {
        var player = BgmTestUtility.FreshPlayer();
        var (fixture, node) = SeedMap(1, StageContent.Event);
        // 재개 때 저장된 결과를 다시 열려면 노드의 이벤트가 전투 결과가 있는 M_EV_01이어야 합니다.
        fixture.Stage.events.Single(e => e.row == node.row && e.col == node.col).eventId = "M_EV_01";
        MakeStore().Save(fixture);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var first = Object.FindAnyObjectByType<RunEventEntry>();
        first.Events.Begin("M_EV_01");
        first.Events.ShowResult("M_EV_S_02");
        Assert.That(MakeStore().Load(fixture.runId).eventResultId, Is.EqualTo("M_EV_S_02"));

        yield return Resume();
        float deadline = Time.realtimeSinceStartup + 15;
        RunEventEntry entry;
        while ((entry = Object.FindAnyObjectByType<RunEventEntry>()) == null || !entry.RestoredResult)
        {
            Assert.That(player.TargetTrackId, Is.Not.EqualTo("Map_Event"));
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for the restored result");
            yield return null;
        }
        Assert.That(player.TargetTrackId, Is.Not.EqualTo("Map_Event"));
        Assert.That(player.IsAudible, Is.False, "A restored battle result stays silent.");
    }

    [UnityTest]
    public IEnumerator ReturningToMapPlaysMapTrack()
    {
        var player = BgmTestUtility.FreshPlayer();
        var (_, node) = SeedMap(1, StageContent.Shop);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(player.TargetTrackId, Is.EqualTo("Map_Shop"));

        Click(ShopButton("상점 나가기"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(player.TargetTrackId, Is.EqualTo("Map_Basement"));
    }

    // 일시정지해도 BGM 볼륨은 그대로입니다(전투 일시정지 설계 결정 7, BGM duck 폐기).
    [UnityTest]
    public IEnumerator BattlePauseDoesNotLowerBgm()
    {
        int savedBgm = AudioVolume.BgmPercent;
        AudioVolume.SetBgm(100);
        try
        {
            var player = BgmTestUtility.FreshPlayer();
            var (_, node) = SeedMap(1, StageContent.Battle);
            yield return Resume();
            yield return WaitForScene(GameManager.MapScene);
            EnterNode(node);
            yield return WaitForScene(GameManager.Arena);
            Assert.That(player.TargetTrackId, Is.EqualTo("Battle_Plains"));
            yield return new WaitForSecondsRealtime(1f);

            Battle.SetPaused(true);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(player.Volume, Is.EqualTo(BgmBaseVolume).Within(0.02f), "Pausing a battle keeps the BGM volume.");
        }
        finally
        {
            AudioVolume.SetBgm(savedBgm);
        }
    }

    [UnityTest]
    public IEnumerator ListenerFallbackFollowsScene()
    {
        var player = BgmTestUtility.FreshPlayer();
        var listener = player.GetComponent<AudioListener>();
        var (_, node) = SeedMap(1, StageContent.Shop);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(listener.enabled, Is.False, "The map scene has its own listener.");
        Assert.That(EnabledListeners(), Is.EqualTo(1));

        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(listener.enabled, Is.True, "The shop scene has no listener, so the player supplies one.");
        Assert.That(EnabledListeners(), Is.EqualTo(1));
    }

    private static int EnabledListeners() =>
        Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled);
}
#endif
