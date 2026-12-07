using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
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

        // 해금 창에서 앱을 껐다가 이어하기 → 메인으로(Acknowledge) → 다시 이어하기도 같은 결과를 유지합니다.
        var resumed = CreateBossProgress();
        resumed.Restore(progress.Saved);
        Assert.That(resumed.Acknowledge(resumed.Saved.runId), Is.True);
        Assert.That(resumed.Current.Phase, Is.EqualTo(RunPhase.Main));
        Assert.That((resumed.Current.Outcome, resumed.Current.UnlockedFloor), Is.EqualTo((RunOutcome.Success, 2)));
        Assert.DoesNotThrow(() => CreateBossProgress().Restore(resumed.Saved));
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

    private RunProgress CreateBossProgress(Action<RunCheckpoint> write = null) =>
        new(write ?? (_ => { }), BossRestore, _ => 0, Pools.Find,
            catalog.ValidateEncounterMonster, catalog.GetMaxCharacterStatLevels, LoadCharacter, MaxGold, FixtureBattleGold);

    private static StageStartSelection BossRestore(StageSaveData stage) => StageStartSelection.Restore(BossGraph, stage);

    // ---- 해금 저장(RunSaveStore) 경계: 손상·파일 없음·런 삭제·부분 저장 실패 ----

    [Test]
    public void BossClearSavedThroughTheStoreRecordsTheUnlockAndDeletingTheRunKeepsIt()
    {
        InBossStore((directory, store) =>
        {
            var run = SaveFirstFloorClear(store);
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2));
            store.Delete(run.runId);
            Assert.That(File.Exists(Path.Combine(directory, run.runId + ".json")), Is.False);
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2), "New game deletes only the run.");
        });
    }

    [Test]
    public void MissingUnlockFileIsRebuiltFromEveryRemainingRunNotOnlyTheNewest()
    {
        InBossStore((directory, store) =>
        {
            SaveFirstFloorClear(store);
            var newer = CreateBossProgress(store.Save);
            StartBossRun(newer, floorLimit: 1);
            File.Delete(UnlockPath(directory));

            var reopened = BossStore();
            Assert.That(reopened.LoadLatest().runId, Is.EqualTo(newer.Saved.runId), "Resume still picks the newest run.");
            Assert.That(reopened.LoadUnlockedFloor(), Is.EqualTo(2), "The older run's boss clear is not lost.");
            Assert.That(File.Exists(UnlockPath(directory)), Is.True);
        });
    }

    [Test]
    public void CorruptUnlockFileIsQuarantinedAndRebuiltInsteadOfDroppingToTheFirstFloor()
    {
        InBossStore((directory, store) =>
        {
            SaveFirstFloorClear(store);
            File.WriteAllText(UnlockPath(directory), "broken");

            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2));
            var kept = Directory.GetFiles(Path.Combine(directory, "Corrupt"), "LayerUnlock.json", SearchOption.AllDirectories);
            Assert.That(kept, Has.Length.EqualTo(1), "The damaged file is kept aside, not overwritten.");
            Assert.That(File.ReadAllText(kept[0]), Is.EqualTo("broken"));
            Assert.That(BossStore().LoadUnlockedFloor(), Is.EqualTo(2), "The rebuilt value is saved.");
        });
    }

    [Test]
    public void DeletingARunStopsWhenItsUnlockCannotBeRecorded()
    {
        InBossStore((directory, store) =>
        {
            var run = SaveFirstFloorClear(store);
            File.Delete(UnlockPath(directory));
            string blocker = UnlockPath(directory) + ".tmp";
            Directory.CreateDirectory(blocker);

            Assert.Catch<Exception>(() => store.Delete(run.runId));
            Assert.That(File.Exists(Path.Combine(directory, run.runId + ".json")), Is.True, "The run is the only record of the boss clear.");

            Directory.Delete(blocker);
            store.Delete(run.runId);
            Assert.That(File.Exists(Path.Combine(directory, run.runId + ".json")), Is.False);
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2));
        });
    }

    [Test]
    public void FailedUnlockWriteRetriesTheSameCheckpointAndThenRecordsTheUnlock()
    {
        InBossStore((directory, store) =>
        {
            var progress = CreateBossProgress(store.Save);
            StartBossRun(progress, floorLimit: 2);
            var boss = ClearFloorUntilBoss(progress);
            string blocker = UnlockPath(directory) + ".tmp";
            Directory.CreateDirectory(blocker);

            Assert.Catch<Exception>(() => progress.Complete(RunPhase.Reward, boss));
            Assert.That(progress.NeedsSave, Is.True);
            Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Reward), "Memory keeps the last published state.");
            Assert.That(store.Load(progress.Saved.runId).phase, Is.EqualTo(RunPhase.NextFloor), "The run file was already written.");

            Directory.Delete(blocker);
            Assert.That(progress.Retry(), Is.True);
            Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.NextFloor));
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2));
        });
    }

    [Test]
    public void LegacyJsonWithoutTheNewFieldsLoadsWithoutAFloorLimit()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(progress.Saved),
            "\"(floorLimit|unlockedFloor)\":-?\\d+,?", "");
        Assert.That(json, Does.Not.Contain("floorLimit"));

        var legacy = JsonUtility.FromJson<RunCheckpoint>(json);
        Assert.That((legacy.floorLimit, legacy.unlockedFloor), Is.EqualTo((0, 0)));
        var restored = CreateBossProgress();
        restored.Restore(legacy);
        Assert.That(restored.Current.Phase, Is.EqualTo(RunPhase.NextFloor));
    }

    [Test]
    public void UnlockFileLeftAsOnlyATempFileIsRebuiltInsteadOfBlockingRetries()
    {
        InBossStore((directory, store) =>
        {
            SaveFirstFloorClear(store);
            File.Delete(UnlockPath(directory));
            File.Delete(UnlockPath(directory) + ".bak");
            File.WriteAllText(UnlockPath(directory) + ".tmp", "interrupted");

            Assert.That(BossStore().LoadUnlockedFloor(), Is.EqualTo(2), "A reopened store recovers from the run.");
            Assert.That(File.Exists(UnlockPath(directory) + ".tmp"), Is.False, "The saved value replaced the temp file.");
            Assert.That(BossStore().LoadUnlockedFloor(), Is.EqualTo(2));
        });
    }

    // writerAllowsReaders: 다른 프로그램이 쓰기 모드로 열고 읽기 공유만 허용한 경우입니다. 실제 읽기(ReadAllText)는
    // 실패하지만 더 느슨한 공유로 여는 확인은 통과할 수 있어, 엄격 읽기로만 막을 수 있습니다.
    [Test]
    public void ALockedRunIsRetriedInsteadOfBeingCountedFromItsOlderBackup([Values(false, true)] bool writerAllowsReaders)
    {
        InBossStore((directory, store) =>
        {
            var deeper = SaveSecondFloorClear(store);
            SaveFirstFloorClear(store);
            File.Delete(UnlockPath(directory));
            File.Delete(UnlockPath(directory) + ".bak");
            string runFile = Path.Combine(directory, deeper.runId + ".json");
            Assert.That(File.Exists(runFile + ".bak"), Is.True, "The older backup only proves the second floor.");

            using (Lock(runFile, writerAllowsReaders))
                Assert.Catch<IOException>(() => store.LoadUnlockedFloor());
            Assert.That(File.Exists(UnlockPath(directory)), Is.False, "No lower value is saved while a run is unreadable.");

            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(3));
        });
    }

    [Test]
    public void DeletingARunThatCannotBeReadRightNowDeletesNothing([Values(false, true)] bool writerAllowsReaders)
    {
        InBossStore((directory, store) =>
        {
            var run = SaveFirstFloorClear(store);
            File.Delete(UnlockPath(directory));
            File.Delete(UnlockPath(directory) + ".bak");
            string runFile = Path.Combine(directory, run.runId + ".json");

            using (Lock(runFile, writerAllowsReaders))
                Assert.Catch<IOException>(() => store.Delete(run.runId));
            Assert.That(File.Exists(UnlockPath(directory)), Is.False, "No unlock is guessed from the older backup.");
            Assert.That(File.Exists(runFile) && File.Exists(runFile + ".bak"), Is.True);

            store.Delete(run.runId);
            Assert.That(File.Exists(runFile), Is.False);
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(2));
        });
    }

    [Test]
    public void UnlockRecoveredFromItsBackupIsRaisedToWhatTheRunsProve()
    {
        InBossStore((directory, store) =>
        {
            SaveSecondFloorClear(store);
            File.WriteAllText(UnlockPath(directory), "broken");
            Assert.That(File.Exists(UnlockPath(directory) + ".bak"), Is.True, "The backup still holds the second floor.");

            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(3));
            Assert.That(BossStore().LoadUnlockedFloor(), Is.EqualTo(3), "The merged value is written back.");
        });
    }

    [Test]
    public void LayerResetArchivesRunsAndUnlocksSoTheNextRunStartsAtTheFirstFloor()
    {
        InBossStore((directory, store) =>
        {
            var deeper = SaveSecondFloorClear(store);
            SaveFirstFloorClear(store);
            File.WriteAllText(Path.Combine(directory, "notes.txt"), "keep");
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(3));

            string archived = store.ArchiveRunsAndLayerUnlocks();

            Assert.That(archived, Is.Not.Null);
            Assert.That(File.Exists(Path.Combine(archived, "LayerUnlock.json")), Is.True, "Nothing is deleted, only moved.");
            Assert.That(File.Exists(Path.Combine(archived, deeper.runId + ".json")), Is.True);
            Assert.That(File.Exists(Path.Combine(directory, "notes.txt")), Is.True, "Other files stay.");
            Assert.That(store.LoadLatest(), Is.Null, "No test run is left to resume.");
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(1), "Archived runs no longer rebuild the unlock.");
            Assert.That(File.Exists(UnlockPath(directory)), Is.False);
            Assert.That(store.ArchiveRunsAndLayerUnlocks(), Is.Null, "A second reset has nothing to move.");
        });
    }

    [Test]
    public void LayerResetThatStopsHalfwayLeavesAConsistentRunAndUnlockUntilItIsRepeated()
    {
        InBossStore((directory, store) =>
        {
            var run = SaveFirstFloorClear(store);
            string runFile = Path.Combine(directory, run.runId + ".json");
            Assert.That(File.Exists(runFile + ".bak"), Is.True);

            using (File.Open(runFile, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Catch<IOException>(() => store.ArchiveRunsAndLayerUnlocks());

            // 백업은 먼저 옮겨졌지만 본 파일과 해금 파일은 남아, 다시 열어도 같은 런·같은 해금입니다.
            Assert.That(File.Exists(runFile), Is.True);
            Assert.That(File.Exists(UnlockPath(directory)), Is.True, "The unlock file moves only after every run.");
            var reopened = BossStore();
            Assert.That(reopened.LoadLatest().runId, Is.EqualTo(run.runId));
            Assert.That(reopened.LoadLatest().phase, Is.EqualTo(RunPhase.NextFloor), "No older backup comes back.");
            Assert.That(reopened.LoadUnlockedFloor(), Is.EqualTo(2));

            Assert.That(store.ArchiveRunsAndLayerUnlocks(), Is.Not.Null, "Pressing again moves the rest.");
            Assert.That(store.LoadLatest(), Is.Null);
            Assert.That(store.LoadUnlockedFloor(), Is.EqualTo(1));
        });
    }

    [Test]
    public void LayerResetMovesTheResumableRunLastSoAStopNeverSwitchesWhichRunResumes()
    {
        InBossStore((directory, store) =>
        {
            var first = SaveFirstFloorClear(store);
            var second = SaveFirstFloorClear(store);
            // GUID 순서와 최신 순서를 반대로 맞춥니다: GUID가 작은 런을 가장 최근 런으로 만듭니다.
            var (newest, older) = string.CompareOrdinal(first.runId, second.runId) < 0 ? (first, second) : (second, first);
            void Stamp(string runId, DateTime time)
            {
                foreach (string suffix in new[] { ".json", ".json.bak" })
                    File.SetLastWriteTimeUtc(Path.Combine(directory, runId + suffix), time);
            }
            Stamp(newest.runId, DateTime.UtcNow.AddHours(1));
            Stamp(older.runId, DateTime.UtcNow.AddHours(-1));
            Assert.That(BossStore().LoadLatest().runId, Is.EqualTo(newest.runId));

            // 오래된 런에서 멈추게 합니다. GUID 순서였다면 최신 런이 먼저 옮겨져 이어하기 대상이 바뀝니다.
            string olderFile = Path.Combine(directory, older.runId + ".json");
            using (File.Open(olderFile, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Catch<IOException>(() => store.ArchiveRunsAndLayerUnlocks());

            Assert.That(File.Exists(Path.Combine(directory, newest.runId + ".json")), Is.True, "The resumable run moves last.");
            Assert.That(BossStore().LoadLatest().runId, Is.EqualTo(newest.runId), "Resume still picks the same run.");

            Assert.That(store.ArchiveRunsAndLayerUnlocks(), Is.Not.Null);
            Assert.That(store.LoadLatest(), Is.Null);
        });
    }

    // 2계층 보스까지 처치한 런입니다. 해금 파일은 2 → 3 순서로 기록되어 백업에는 2가 남습니다.
    private RunCheckpoint SaveSecondFloorClear(RunSaveStore store)
    {
        var progress = CreateBossProgress(store.Save);
        StartBossRun(progress, floorLimit: RunStageRules.FloorCount);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        EnterNextFloor(progress);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        Assert.That(LayerUnlockRules.UnlockedBy(progress.Saved), Is.EqualTo(3));
        return progress.Saved;
    }

    private RunCheckpoint SaveFirstFloorClear(RunSaveStore store)
    {
        var progress = CreateBossProgress(store.Save);
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.NextFloor));
        return progress.Saved;
    }

    private RunSaveStore BossStore() =>
        new(BossRestore, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster);

    private static FileStream Lock(string path, bool writerAllowsReaders) => writerAllowsReaders
        ? File.Open(path, FileMode.Open, FileAccess.Write, FileShare.Read)
        : File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);

    private static string UnlockPath(string directory) => Path.Combine(directory, "LayerUnlock.json");

    private void InBossStore(Action<string, RunSaveStore> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "LayerUnlock_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try { test(directory, BossStore()); }
        finally
        {
            RunSaveStore.TestDirectoryOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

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

    // 다음 계층으로 넘어가면 체력이 최대 체력까지 회복됩니다. 보스 전투까지 체력이 줄어든 채 이어집니다.
    [Test]
    public void MovingToTheNextFloorRestoresHpToMax()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        float maxHp = progress.Saved.maxHp;
        float damagedHp = maxHp * 0.4f;
        Assert.That(damagedHp, Is.GreaterThan(0f).And.LessThan(maxHp));

        string stage = progress.Current.StageId;
        Assert.That(progress.Enter(stage, 1, 1), Is.True);
        var first = progress.BattleStart();
        Assert.That(progress.ApplyBattleResult(new BattleResult(first.Ticket, true, damagedHp)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, first.Ticket), Is.True);
        for (int row = 2; row <= 8; row++)
            Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, row, 1)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, 9, 0)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.NextFloor));
        Assert.That(progress.Saved.hp, Is.EqualTo(damagedHp), "The window before moving still shows the damaged hp.");

        Assert.That(progress.ConfirmNextFloor(progress.Current.StageId), Is.True);
        Assert.That(progress.Saved.hp, Is.EqualTo(damagedHp), "Entering does not heal yet; the next floor is prepared first.");
        Assert.That(progress.PrepareNextFloor(BossStage), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(progress.Saved.hp, Is.EqualTo(maxHp));
        Assert.That(progress.Saved.maxHp, Is.EqualTo(maxHp));
        Assert.DoesNotThrow(() => CreateBossProgress().Restore(progress.Saved));
    }

    // PreparingFloor 상태로 저장된 런을 다시 열어도 회복은 한 번이고, 최대 체력은 그대로입니다.
    [Test]
    public void ReopeningWhilePreparingTheFloorStillRestoresHpOnce()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        string stage = progress.Current.StageId;
        Assert.That(progress.Enter(stage, 1, 1), Is.True);
        var first = progress.BattleStart();
        float maxHp = progress.Saved.maxHp;
        Assert.That(progress.ApplyBattleResult(new BattleResult(first.Ticket, true, maxHp * 0.25f)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, first.Ticket), Is.True);
        for (int row = 2; row <= 8; row++)
            Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, row, 1)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, 9, 0)), Is.True);
        Assert.That(progress.ConfirmNextFloor(progress.Current.StageId), Is.True);

        var reopened = CreateBossProgress();
        reopened.Restore(Clone(progress.Saved));
        Assert.That(reopened.Current.Phase, Is.EqualTo(RunPhase.PreparingFloor));
        Assert.That(reopened.PrepareNextFloor(BossStage), Is.True);
        Assert.That(reopened.Saved.hp, Is.EqualTo(maxHp));
        Assert.That(reopened.Saved.maxHp, Is.EqualTo(maxHp));
        Assert.That(reopened.Current.Floor, Is.EqualTo(2));
    }

    // 마지막 해금 계층의 보스를 잡으면 런이 성공으로 끝나므로 체력을 회복하지 않습니다.
    [Test]
    public void ClearingTheLastUnlockedFloorEndsTheRunWithoutRestoringHp()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 1);
        string stage = progress.Current.StageId;
        Assert.That(progress.Enter(stage, 1, 1), Is.True);
        var first = progress.BattleStart();
        float damagedHp = progress.Saved.maxHp * 0.4f;
        Assert.That(progress.ApplyBattleResult(new BattleResult(first.Ticket, true, damagedHp)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, first.Ticket), Is.True);
        for (int row = 2; row <= 8; row++)
            Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, row, 1)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, Fight(progress, stage, 9, 0)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Ended));
        Assert.That(progress.Saved.hp, Is.EqualTo(damagedHp));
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
