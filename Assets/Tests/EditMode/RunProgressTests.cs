using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;

public sealed class RunProgressTests
{
    [TestCase(0, "mon_gob_001")]
    [TestCase(1, "mon_orc_001")]
    public void PrototypeMonsterSelectionUsesTwoEqualBuckets(int bucket, string expected)
    {
        int calls = 0;
        Assert.That(RunStageRules.ChooseMonster(upper =>
        {
            calls++;
            Assert.That(upper, Is.EqualTo(2));
            return bucket;
        }), Is.EqualTo(expected));
        Assert.That(calls, Is.EqualTo(1));
    }

    [TestCase(true, false, true)]
    [TestCase(false, true, false)]
    [TestCase(true, true, false)]
    public void ResolutionUsesPlayerHpAndAcceptsOnlyOneResult(bool monsterFirst, bool playerDepleted, bool expectedVictory)
    {
        var resolution = new BattleResolution();
        Assert.That(resolution.TryResolve(monsterFirst, playerDepleted, _ => false, out _), Is.False);
        Assert.That(resolution.IsResolved, Is.False);
        Assert.That(resolution.TryResolve(monsterFirst, playerDepleted, result =>
        {
            Assert.That(result, Is.EqualTo(expectedVictory));
            Assert.That(resolution.TryResolve(!monsterFirst, playerDepleted, _ => true, out _), Is.False);
            return true;
        }, out bool victory), Is.True);
        Assert.That(victory, Is.EqualTo(expectedVictory));
        Assert.That(resolution.TryResolve(!monsterFirst, playerDepleted, _ => true, out _), Is.False);
    }

    [Test]
    public void RetryUsesIdenticalCandidateAndIgnoresDuplicateAndStaleResults()
    {
        bool fail = false;
        int draws = 0;
        RunCheckpoint written = null;
        var progress = new RunProgress(candidate =>
        {
            written = candidate;
            if (fail) throw new IOException("Injected write error");
        }, RestoreStage, _ => draws++);
        Start(progress);
        string stage = progress.Current.StageId;
        var original = progress.Current;
        fail = true;

        Assert.Throws<IOException>(() => progress.Enter(stage, 1, 1, .37f));
        var failedEntry = written;
        Assert.That(failedEntry.Stage.mapScrollPosition, Is.EqualTo(.37f));
        Assert.That(progress.Current, Is.SameAs(original));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(progress.Enter(stage, 1, 2), Is.False);
        Assert.That(draws, Is.EqualTo(1));

        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(written, Is.SameAs(failedEntry));
        var entry = progress.BattleStart();
        Assert.That(entry.MonsterId, Is.EqualTo("mon_gob_001"));
        Assert.That(entry.Character.CurrentHp, Is.EqualTo(50));
        Assert.That(entry.Slots[0].InstanceId, Is.Not.EqualTo(entry.Slots[1].InstanceId));
        var previousSession = new RunContentTicket(entry.RunId, Guid.NewGuid().ToString("N"), entry.NodeId, entry.NodeType);
        Assert.That(progress.ApplyBattleResult(new BattleResult(previousSession, true, 33)), Is.False);
        Assert.That(progress.ApplyBattleResult(new BattleResult(entry.Ticket, true, float.NaN)), Is.False);
        Assert.That(progress.ApplyBattleResult(new BattleResult(entry.Ticket, true, 51)), Is.False);

        fail = true;
        var result = new BattleResult(entry.Ticket, true, 33);
        Assert.Throws<IOException>(() => progress.ApplyBattleResult(result));
        var failedResult = written;
        Assert.That(progress.ApplyBattleResult(result), Is.False);
        Assert.That(progress.Current.Character.CurrentHp, Is.EqualTo(50));
        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(written, Is.SameAs(failedResult));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(progress.Current.Character.CurrentHp, Is.EqualTo(33));
        Assert.That(progress.ApplyBattleResult(result), Is.False);
        Assert.That(progress.Complete(RunPhase.Reward, previousSession), Is.False);
        Assert.That(progress.Complete(RunPhase.Reward, entry.Ticket), Is.True);
        Assert.That(progress.Saved.Stage.mapScrollPosition, Is.EqualTo(.37f));
        Assert.That(progress.Complete(RunPhase.Reward, entry.Ticket), Is.False);

        Assert.That(progress.Enter(stage, 2, 1), Is.True);
        Assert.That(progress.BattleStart().MonsterId, Is.EqualTo("mon_orc_001"));
        Assert.That(progress.BattleStart().Character.CurrentHp, Is.EqualTo(33));
        Assert.That(progress.ApplyBattleResult(result), Is.False);
    }

    [Test]
    public void OldCheckpointCanResumeAndAbandonWithOriginalSlotInstances()
    {
        var directory = Path.Combine(Path.GetTempPath(), "RunMigration_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try
        {
            var store = new RunSaveStore(RestoreStage);
            var progress = new RunProgress(store.Save, RestoreStage, _ => 0);
            Start(progress);
            var old = progress.Saved;
            old.slots[0].skillId = "SK_SWEETPOTATO";
            old.slots[0].enhancementLevel = 3;
            old.slots[1].skillId = "SK_REDCARROT";
            old.subs.Add(new RunSavedSub { index = 5, instanceId = 12, skillId = "SK_TREE" });
            old.gold = 37;
            store.Save(old);

            var loaded = store.LoadLatest();
            Assert.That(loaded.runId, Is.EqualTo(old.runId));
            Assert.That(loaded.slots[0].skillId, Is.EqualTo("SK_POTATO"));
            Assert.That(loaded.slots[0].instanceId, Is.EqualTo(old.slots[0].instanceId));
            Assert.That(loaded.slots[0].enhancementLevel, Is.EqualTo(3));
            Assert.That(loaded.slots[1].skillId, Is.EqualTo("SK_CARROT"));
            Assert.That(loaded.subs[0].index, Is.EqualTo(5));
            Assert.That(loaded.subs[0].instanceId, Is.EqualTo(12));
            Assert.That(loaded.subs[0].skillId, Is.EqualTo("SK_WOODLOG"));
            Assert.That(loaded.gold, Is.EqualTo(37));
            progress.Restore(loaded);
            Assert.That(progress.Enter(loaded.Stage.stageId, 1, 1), Is.True);
            Assert.That(progress.Abandon(loaded.runId), Is.True);
            Assert.That(store.Load(loaded.runId).outcome, Is.EqualTo(RunOutcome.Abandoned));
        }
        finally
        {
            RunSaveStore.TestDirectoryOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Test]
    public void RunCheckpointRecoversVerifiedBackup()
    {
        string directory = Path.Combine(Path.GetTempPath(), "RunStore_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try
        {
            var store = new RunSaveStore(RestoreStage);
            var progress = new RunProgress(store.Save, RestoreStage, _ => 1);
            Start(progress);
            var stage = progress.Current.StageId;
            Assert.That(progress.Enter(stage, 1, 1), Is.True);
            string id = progress.Current.RunId;
            File.WriteAllText(Path.Combine(directory, id + ".json"), "damaged");
            var recovered = store.Load(id);
            Assert.That(recovered.phase, Is.EqualTo(RunPhase.Map));
            Assert.That(recovered.Stage.stageId, Is.EqualTo(stage));
            progress.Restore(recovered);
            Assert.That(progress.Enter(stage, 1, 2), Is.True);
            Assert.That(store.Load(id).phase, Is.EqualTo(RunPhase.Battle));
        }
        finally
        {
            RunSaveStore.TestDirectoryOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Test]
    public void RunCheckpointPreservesUnreadablePrimaryEvenWithDamagedBackup()
    {
        string directory = Path.Combine(Path.GetTempPath(), "RunStore_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try
        {
            var store = new RunSaveStore(RestoreStage);
            var progress = new RunProgress(store.Save, RestoreStage, _ => 0);
            Start(progress);
            string path = Path.Combine(directory, progress.Current.RunId + ".json");
            File.WriteAllText(path + ".bak", "damaged");

            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.Throws<IOException>(() => store.LoadLatest());

            Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
            Assert.That(store.LoadLatest().runId, Is.EqualTo(progress.Current.RunId));
        }
        finally
        {
            RunSaveStore.TestDirectoryOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Test]
    public void AbandonedRunIsDistinctAndCannotAcceptContent()
    {
        var progress = new RunProgress(_ => { }, RestoreStage, _ => 0);
        Start(progress);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        var battle = progress.BattleStart();
        Assert.That(progress.Abandon(progress.Current.RunId), Is.True);
        Assert.That(progress.Current.Outcome, Is.EqualTo(RunOutcome.Abandoned));
        Assert.That(progress.ApplyBattleResult(new BattleResult(battle.Ticket, false, 0)), Is.False);
        Assert.That(progress.Acknowledge(progress.Current.RunId), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Main));
    }

    private static void Start(RunProgress progress)
    {
        var stage = new StageSaveData { stageId = Guid.NewGuid().ToString("N") };
        foreach (var point in Graph.Keys)
            stage.content.Add(new StageSavedContent { row = point.row, col = point.col, type = StageContent.Battle });
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        Assert.That(progress.Start(new CharacterData("pc_hero", 50, 50, 50, 10), 1, new[] { "A", "A" },
            stage, theme, regions), Is.True);
    }

    private static StageStartSelection RestoreStage(StageSaveData stage) => StageStartSelection.Restore(Graph, stage);

    private static readonly Dictionary<(int row, int col), HashSet<(int row, int col)>> Graph = new()
    {
        [(1, 1)] = new() { (2, 1) },
        [(1, 2)] = new() { (2, 1) },
        [(2, 1)] = new()
    };
}
