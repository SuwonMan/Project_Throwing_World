using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;

// 화면·단계·계층·노드·몬스터로 BGM이 정확히 골라지는지 확인합니다(BGM 설계 문서 2절).
public sealed class BgmRulesTests
{
    private static BgmCue Select(BgmScreen screen, RunPhase phase = RunPhase.Map, int floor = 1,
        StageContent node = StageContent.Battle, string monster = null, bool eventBattlePending = false) =>
        BgmRules.Select(new BgmContext(screen, phase, floor, node, monster, eventBattlePending));

    private static void AssertPlays(BgmCue cue, string track)
    {
        Assert.That(cue.Kind, Is.EqualTo(BgmCueKind.Play));
        Assert.That(cue.TrackId, Is.EqualTo(track));
    }

    [Test]
    public void TitleMapAndShopPlayTheirTracks()
    {
        AssertPlays(Select(BgmScreen.Title, RunPhase.Main), "Main_Title");
        AssertPlays(Select(BgmScreen.Map, floor: 3), "Map_Basement");
        AssertPlays(Select(BgmScreen.Shop, RunPhase.Shop, floor: 2, node: StageContent.Shop), "Map_Shop");
    }

    [Test]
    public void EventPlaysEventTrackUntilABattleResultIsPending()
    {
        AssertPlays(Select(BgmScreen.Event, RunPhase.Event, node: StageContent.Event), "Map_Event");
        Assert.That(Select(BgmScreen.Event, RunPhase.Event, node: StageContent.Event, eventBattlePending: true).Kind,
            Is.EqualTo(BgmCueKind.Silence));
    }

    [TestCase(1, "Battle_Plains")]
    [TestCase(2, "Battle_Canyon")]
    [TestCase(3, "Battle_Volcano")]
    public void NormalBattleFollowsTheFloor(int floor, string track)
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Battle, floor, StageContent.Battle, "mon_x"), track);
    }

    [TestCase(1, "Boss_Plains")]
    [TestCase(3, "Boss_Volcano")]
    public void BossFollowsTheFloor(int floor, string track)
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Battle, floor, StageContent.Boss, "mon_x"), track);
    }

    [Test]
    public void SecondFloorGolemBossPlaysItsOwnTrack()
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Battle, 2, StageContent.Boss, "mon_golem_valley"), "Boss_Canyon_G");
    }

    [Test]
    public void UnlistedSecondFloorBossFallsBackToTheGolemTrack()
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Battle, 2, StageContent.Boss, "mon_unknown"), "Boss_Canyon_G");
    }

    [Test]
    public void BossOverrideIgnoredOutsideBossNodes()
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Battle, 2, StageContent.Battle, "mon_golem_valley"), "Battle_Canyon");
    }

    [TestCase(RunPhase.Battle)]
    [TestCase(RunPhase.Reward)]
    public void BattleFromAnEventPlaysEventBattleTrackOnAnyFloor(RunPhase phase)
    {
        AssertPlays(Select(BgmScreen.Battle, phase, 3, StageContent.Event, "mon_x"), "Battle_Event");
    }

    [Test]
    public void RewardKeepsTheBattleTrackOfTheNode()
    {
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Reward, 2, StageContent.Boss, "mon_golem_valley"), "Boss_Canyon_G");
        AssertPlays(Select(BgmScreen.Battle, RunPhase.Reward, 1, StageContent.Battle, "mon_x"), "Battle_Plains");
    }

    [TestCase(RunPhase.NextFloor)]
    [TestCase(RunPhase.PreparingFloor)]
    public void FloorTransitionPlaysTheMapTrack(RunPhase phase)
    {
        AssertPlays(Select(BgmScreen.Intermission, phase, 1), "Map_Basement");
    }

    [Test]
    public void EndedRunKeepsWhateverIsPlaying()
    {
        Assert.That(Select(BgmScreen.Intermission, RunPhase.Ended, 3, StageContent.Boss).Kind, Is.EqualTo(BgmCueKind.Keep));
    }

    [Test]
    public void OtherScreensKeepWhateverIsPlaying()
    {
        Assert.That(Select(BgmScreen.Other, RunPhase.Battle).Kind, Is.EqualTo(BgmCueKind.Keep));
    }

    [TestCase(0)]
    [TestCase(4)]
    public void BattleOutsideKnownFloorsKeepsWhateverIsPlaying(int floor)
    {
        Assert.That(Select(BgmScreen.Battle, RunPhase.Battle, floor, StageContent.Battle, "mon_x").Kind,
            Is.EqualTo(BgmCueKind.Keep));
        Assert.That(Select(BgmScreen.Battle, RunPhase.Battle, floor, StageContent.Boss, "mon_x").Kind,
            Is.EqualTo(BgmCueKind.Keep));
    }

    [Test]
    public void BattleScreenOutsideBattleOrRewardKeepsWhateverIsPlaying()
    {
        Assert.That(Select(BgmScreen.Battle, RunPhase.Ended, 1, StageContent.Battle, "mon_x").Kind,
            Is.EqualTo(BgmCueKind.Keep));
    }

    [Test]
    public void TrackListNamesEveryFileOnce()
    {
        Assert.That(BgmTracks.All, Is.EquivalentTo(new[]
        {
            "Main_Title", "Map_Basement", "Map_Shop", "Map_Event", "Battle_Event", "Battle_Plains",
            "Battle_Canyon", "Battle_Volcano", "Boss_Plains", "Boss_Canyon_G", "Boss_Canyon_L", "Boss_Volcano"
        }));
    }
}
