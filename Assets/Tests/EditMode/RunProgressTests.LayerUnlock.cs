using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;

// 계층 해금: 해금된 가장 깊은 계층의 보스를 처치하면 보상 뒤 다음 계층을 해금하고 런을 성공으로 마칩니다.
public sealed partial class RunProgressTests
{
    [Test]
    public void FirstRunUnlocksTheSecondFloorAfterTheBossRewardAndEndsAsSuccess()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 1);
        Assert.That(LayerUnlockRules.UnlockedBy(progress.Saved), Is.EqualTo(1));

        var boss = ClearFloorUntilBoss(progress);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Reward), "The boss reward comes before the unlock.");
        Assert.That(progress.Complete(RunPhase.Reward, boss), Is.True);

        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Ended));
        Assert.That(progress.Current.Outcome, Is.EqualTo(RunOutcome.Success));
        Assert.That(progress.Current.UnlockedFloor, Is.EqualTo(2));
        Assert.That(LayerUnlockRules.UnlockedBy(progress.Saved), Is.EqualTo(2));
        Assert.DoesNotThrow(() => CreateBossProgress().Restore(progress.Saved));
    }

    [Test]
    public void UnlockedSecondFloorContinuesAndItsBossUnlocksTheFinalFloor()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.NextFloor), "An unlocked floor keeps the existing next-floor flow.");
        Assert.That(progress.Current.UnlockedFloor, Is.EqualTo(0));

        EnterNextFloor(progress);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Ended));
        Assert.That(progress.Current.Outcome, Is.EqualTo(RunOutcome.Success));
        Assert.That(progress.Current.UnlockedFloor, Is.EqualTo(3));
        Assert.That(LayerUnlockRules.UnlockedBy(progress.Saved), Is.EqualTo(3));
        Assert.DoesNotThrow(() => CreateBossProgress().Restore(progress.Saved));
    }

    [Test]
    public void FullyUnlockedRunClearsTheFinalBossAsAPlainSuccess()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: RunStageRules.FloorCount);
        for (int floor = 1; floor < RunStageRules.FloorCount; floor++)
        {
            Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
            EnterNextFloor(progress);
        }
        ClearFloorUntilBoss(progress);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Ended), "The final boss still skips the reward.");
        Assert.That(progress.Current.Outcome, Is.EqualTo(RunOutcome.Success));
        Assert.That(progress.Current.UnlockedFloor, Is.EqualTo(0), "There is no floor after the final one.");
    }

    [Test]
    public void SavesBeforeLayerUnlocksContinueWithoutAFloorLimit()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        var legacy = Clone(progress.Saved);
        legacy.floorLimit = 0;

        var restored = CreateBossProgress();
        restored.Restore(legacy);
        Assert.That(restored.Current.Phase, Is.EqualTo(RunPhase.NextFloor));
        EnterNextFloor(restored);
        Assert.That(restored.Complete(RunPhase.Reward, ClearFloorUntilBoss(restored)), Is.True);
        Assert.That(restored.Current.Phase, Is.EqualTo(RunPhase.NextFloor), "An old save keeps going to the final floor.");
        Assert.That(LayerUnlockRules.UnlockedBy(restored.Saved), Is.EqualTo(3), "Clearing a boss still unlocks the next floor.");
    }

    [Test]
    public void InconsistentFloorLimitsAndUnlockResultsAreRejected()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);

        var pastLimit = Clone(progress.Saved);
        pastLimit.floorLimit = 1;
        Assert.Throws<InvalidDataException>(() => CreateBossProgress().Restore(pastLimit), "Next floor beyond the limit.");

        var unlockMidRun = Clone(progress.Saved);
        unlockMidRun.unlockedFloor = 2;
        Assert.Throws<InvalidDataException>(() => CreateBossProgress().Restore(unlockMidRun), "Unlock without ending the run.");

        var outOfRange = Clone(progress.Saved);
        outOfRange.floorLimit = RunStageRules.FloorCount + 1;
        Assert.Throws<InvalidDataException>(() => CreateBossProgress().Restore(outOfRange));

        Assert.Throws<ArgumentOutOfRangeException>(() => StartBossRun(CreateBossProgress(), floorLimit: 0));
    }

    [Test]
    public void LayerUnlockRulesClampAndTreatZeroAsNoLimit()
    {
        Assert.That(LayerUnlockRules.EffectiveLimit(0), Is.EqualTo(RunStageRules.FloorCount));
        Assert.That(LayerUnlockRules.EffectiveLimit(2), Is.EqualTo(2));
        Assert.That(LayerUnlockRules.IsValidLimit(0), Is.True);
        Assert.That(LayerUnlockRules.IsValidLimit(RunStageRules.FloorCount + 1), Is.False);
        Assert.That(LayerUnlockRules.Clamp(0), Is.EqualTo(1));
        Assert.That(LayerUnlockRules.Clamp(99), Is.EqualTo(RunStageRules.FloorCount));
        Assert.That(LayerUnlockRules.UnlockedBy(null), Is.EqualTo(1));
    }

    // 1~8행은 한 줄로 이어지고 9행 보스(9,0)로 끝나는 계층 지도입니다(시작 노드는 2개).
    private static readonly Dictionary<(int row, int col), HashSet<(int row, int col)>> BossGraph = CreateBossGraph();

    private static Dictionary<(int row, int col), HashSet<(int row, int col)>> CreateBossGraph()
    {
        var graph = new Dictionary<(int row, int col), HashSet<(int row, int col)>>
        {
            [(1, 1)] = new() { (2, 1) },
            [(1, 2)] = new() { (2, 1) },
            [(8, 1)] = new() { (9, 0) },
            [(9, 0)] = new()
        };
        for (int row = 2; row <= 7; row++) graph[(row, 1)] = new() { (row + 1, 1) };
        return graph;
    }

    private static StageSaveData BossStage()
    {
        var stage = new StageSaveData { stageId = Guid.NewGuid().ToString("N") };
        foreach (var point in BossGraph.Keys)
            stage.content.Add(new StageSavedContent
            {
                row = point.row,
                col = point.col,
                type = point.row == 9 ? StageContent.Boss : StageContent.Battle
            });
        return stage;
    }

    private RunProgress CreateBossProgress() =>
        new(_ => { }, stage => StageStartSelection.Restore(BossGraph, stage), _ => 0, Pools.Find,
            catalog.ValidateEncounterMonster, catalog.GetMaxCharacterStatLevels, LoadCharacter, MaxGold, FixtureBattleGold);

    private static void StartBossRun(RunProgress progress, int floorLimit)
    {
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        Assert.That(progress.Start("pc_hero", StartingLevels, InitialGold, new[] { "A", "A" }, BossStage, theme, regions,
            floorLimit: floorLimit), Is.True);
    }

    /// <summary>1~8행 전투를 마치고 보스와 싸워 이깁니다. 보스 전투 티켓을 돌려줍니다.</summary>
    private static RunContentTicket ClearFloorUntilBoss(RunProgress progress)
    {
        string stage = progress.Current.StageId;
        for (int row = 1; row <= 8; row++)
        {
            var battle = Fight(progress, stage, row, 1);
            Assert.That(progress.Complete(RunPhase.Reward, battle), Is.True);
        }
        return Fight(progress, stage, 9, 0);
    }

    private static RunContentTicket Fight(RunProgress progress, string stage, int row, int col)
    {
        Assert.That(progress.Enter(stage, row, col), Is.True, $"Enter {row},{col}");
        var battle = progress.BattleStart();
        Assert.That(progress.ApplyBattleResult(new BattleResult(battle.Ticket, true, progress.Saved.hp)), Is.True);
        return battle.Ticket;
    }

    private static void EnterNextFloor(RunProgress progress)
    {
        Assert.That(progress.ConfirmNextFloor(progress.Current.StageId), Is.True);
        Assert.That(progress.PrepareNextFloor(BossStage), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
    }

    private static RunCheckpoint Clone(RunCheckpoint saved) =>
        JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(saved));
}
