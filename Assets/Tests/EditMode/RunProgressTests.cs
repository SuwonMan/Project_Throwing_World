using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEditor;

public sealed partial class RunProgressTests
{
    private CombatantCatalog catalog;
    private const int MaxGold = 100;
    private const int InitialGold = 23;
    private const int BattleRewardAmount = 12;
    private static readonly CharacterStatLevels StartingLevels = new(1, 1, 1);

    [SetUp]
    public void LoadCatalog()
    {
        catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
    }

    private MonsterPoolCatalog Pools => MonsterPoolCatalog.Load();

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(9)]
    public void EveryRandomIndexSelectsOneMonsterId(int count)
    {
        var entries = catalog.Monsters.Take(count).Select(monster => new MonsterPoolEntry(monster.Id, 1)).ToList();
        Assert.That(entries, Has.Count.EqualTo(count));
        var pool = new RunSavedMonsterPool { original = entries, remaining = new List<MonsterPoolEntry>(entries) };
        var selected = Enumerable.Range(0, count).Select(index => RunStageRules.ChooseMonster(pool, upper =>
        {
            Assert.That(upper, Is.EqualTo(count));
            return index;
        }, out _)).ToArray();
        Assert.That(selected, Is.EqualTo(entries));
        Assert.That(pool.remaining, Is.EqualTo(entries));
    }

    [Test]
    public void InvalidEncounterCandidatesAndRandomIndexesAreReported()
    {
        var pools = RunStageRules.CreateMonsterPools("stage", "PLANE", Pools.Find, catalog.ValidateEncounterMonster);
        Assert.Throws<InvalidOperationException>(() =>
            RunStageRules.ChooseMonster(new RunSavedMonsterPool(), _ => throw new AssertionException("Unexpected roll"), out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunStageRules.ChooseMonster(pools[0], _ => -1, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunStageRules.ChooseMonster(pools[0], upper => upper, out _));
    }

    [Test]
    public void NoReplacementUntilExhaustionAndTheNextCycleMayRepeatTheLastPick()
    {
        var pools = RunStageRules.CreateMonsterPools("stage", "PLANE", Pools.Find, catalog.ValidateEncounterMonster);
        var normal = pools.Single(pool => pool.battleType == MonsterBattleType.NORMAL);
        var boss = pools.Single(pool => pool.battleType == MonsterBattleType.BOSS);
        var elite = pools.Single(pool => pool.battleType == MonsterBattleType.ELITE);
        var expected = normal.original.ToArray();
        var selected = new List<MonsterPoolEntry>();
        for (int i = 0; i < expected.Length; i++)
        {
            var prior = normal;
            selected.Add(RunStageRules.ChooseMonster(prior, upper =>
            {
                Assert.That(upper, Is.EqualTo(expected.Length - i));
                return 0;
            }, out normal));
            Assert.That(prior.remaining, Is.EqualTo(expected.Skip(i)));
        }

        Assert.That(selected, Is.EqualTo(expected));
        Assert.That(normal.remaining, Is.Empty);
        var repeat = RunStageRules.ChooseMonster(normal, upper =>
        {
            Assert.That(upper, Is.EqualTo(expected.Length));
            return upper - 1;
        }, out var refilled);
        Assert.That(repeat, Is.EqualTo(selected.Last()));
        Assert.That(refilled.remaining, Is.EqualTo(expected.Take(expected.Length - 1)));
        var elitePick = RunStageRules.ChooseMonster(elite, _ => 0, out var usedElite);
        Assert.That(elitePick.MonsterId, Is.EqualTo("mon_troll_default"));
        Assert.That(usedElite.remaining, Is.Empty);
        Assert.That(boss.remaining.Select(entry => entry.MonsterId), Is.EqualTo(new[] { "mon_kinggob_default", "mon_devilsl_default" }));
        var bossPick = RunStageRules.ChooseMonster(boss, _ => 1, out var usedBoss);
        Assert.That(bossPick.MonsterId, Is.EqualTo("mon_devilsl_default"));
        Assert.That(usedBoss.remaining.Single().MonsterId, Is.EqualTo("mon_kinggob_default"));
        Assert.That(refilled.remaining, Is.EqualTo(expected.Take(expected.Length - 1)));
        Assert.That(Pools.Find("PLANE", MonsterBattleType.NORMAL).Items, Is.EqualTo(expected));
    }

    [Test]
    public void EmptyAndMissingPoolsUseTheDefaultAndIdentifyTheReason()
    {
        var warnings = new List<string>();
        var volcano = RunStageRules.CreateMonsterPools("second", "VOLCANO", Pools.Find,
            catalog.ValidateEncounterMonster, warnings.Add);
        var coast = RunStageRules.CreateMonsterPools("first", "coast", Pools.Find,
            catalog.ValidateEncounterMonster, warnings.Add);

        // 3계층(VOLCANO) 일반 풀은 Lv.2 몬스터로 채워졌으므로 아직 비어 있는 엘리트·보스 풀만 기본 몬스터로 대체된다.
        Assert.That(warnings.Count, Is.EqualTo(5));
        Assert.That(volcano.Single(pool => pool.battleType == MonsterBattleType.NORMAL).original,
            Is.Not.EqualTo(new[] { new MonsterPoolEntry(RunStageRules.DefaultMonsterId, RunStageRules.DefaultMonsterLevel) }));
        foreach (var pool in volcano.Where(pool => pool.battleType != MonsterBattleType.NORMAL).Concat(coast))
        {
            var fallback = new MonsterPoolEntry(RunStageRules.DefaultMonsterId, RunStageRules.DefaultMonsterLevel);
            Assert.That(pool.original, Is.EqualTo(new[] { fallback }));
            Assert.That(pool.remaining, Is.EqualTo(pool.original));
            Assert.That(warnings.Any(message => message.Contains($"{pool.areaId}/{pool.battleType}") &&
                message.Contains(pool.areaId == "VOLCANO" ? "empty pool" : "missing pool")), Is.True);
        }
        Assert.That(volcano.Select(pool => pool.poolId), Is.All.Not.Empty);
        Assert.That(coast.Select(pool => pool.poolId), Is.All.Null);
        Assert.Throws<KeyNotFoundException>(() => RunStageRules.CreateMonsterPools("stage", "PLANE", Pools.Find,
            (_, _) => throw new KeyNotFoundException()));
    }

    [Test]
    public void PoolCsvLevelReachesBattleStartAndRestoreKeepsTheExhaustedPool()
    {
        const string id = RunStageRules.DefaultMonsterId;
        var testCatalog = UnityEngine.Object.Instantiate(catalog);
        try
        {
            var monsterLevels = catalog.MonsterLevels.Append(new CombatantLevel(id, 2, 60, 50, 10)).ToArray();
            testCatalog.SetImportedData(catalog.Characters.ToArray(), catalog.CharacterLevels.ToArray(),
                catalog.GetMaxCharacterStatLevels(), catalog.Monsters.ToArray(), monsterLevels);
            var definition = MonsterPoolImporter.Read(MonsterPoolImporterTests.Header + $"test,NORMAL,PLANE,,test,{id},2\n",
                testCatalog.ValidateEncounterMonster).Single();
            var progress = new RunProgress(_ => { }, RestoreStage, _ => 0, Find, testCatalog.ValidateEncounterMonster,
                catalog.GetMaxCharacterStatLevels, LoadCharacter, MaxGold, FixtureBattleGold);
            Start(progress);
            var mapPool = progress.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value;
            Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
            Assert.That(progress.BattleStart().MonsterLevel, Is.EqualTo(2));
            Assert.That(mapPool.Remaining.Count, Is.EqualTo(1));
            Assert.That(progress.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value.Remaining, Is.Empty);

            var snapshot = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
            int draws = 0;
            var restored = new RunProgress(_ => { }, RestoreStage, upper =>
                {
                    Assert.That(upper, Is.EqualTo(1));
                    draws++;
                    return 0;
                },
                (_, _) => throw new AssertionException("Unexpected catalog refresh"), testCatalog.ValidateEncounterMonster,
                catalog.GetMaxCharacterStatLevels, LoadCharacter, MaxGold, FixtureBattleGold);
            restored.Restore(snapshot);
            var battle = restored.BattleStart();
            Assert.That(battle.MonsterLevel, Is.EqualTo(2));
            Assert.That(draws, Is.Zero);
            var restoredPool = restored.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value;
            snapshot.monsterPools[0].original.Clear();
            Assert.That(restoredPool.Original.Single().MonsterLevel, Is.EqualTo(2));
            Assert.That(restoredPool.Remaining, Is.Empty);
            Assert.Throws<NotSupportedException>(() => ((IList<MonsterPoolEntry>)restoredPool.Original).Clear());

            Assert.That(restored.ApplyBattleResult(new BattleResult(battle.Ticket, true, 30)), Is.True);
            Assert.That(restored.Complete(RunPhase.Reward, battle.Ticket), Is.True);
            Assert.That(restored.Enter(restored.Current.StageId, 2, 1), Is.True);
            Assert.That(restored.BattleStart().MonsterLevel, Is.EqualTo(2));
            Assert.That(draws, Is.EqualTo(1));

            (string, IReadOnlyList<MonsterPoolEntry>) Find(string area, MonsterBattleType type) =>
                area == definition.AreaId && type == definition.BattleType ?
                    (definition.Id, definition.Items) : Pools.Find(area, type);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(testCatalog);
        }
    }

    [TestCase("missing pools")]
    [TestCase("wrong stage")]
    [TestCase("duplicate type")]
    [TestCase("unknown remaining entry")]
    [TestCase("drawn entry still remaining")]
    [TestCase("wrong level")]
    public void RejectsInvalidPoolCheckpoints(string damage)
    {
        var progress = CreateProgress(_ => { });
        Start(progress);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        var checkpoint = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
        var normal = checkpoint.monsterPools.Single(pool => pool.battleType == MonsterBattleType.NORMAL);
        switch (damage)
        {
            case "missing pools": checkpoint.monsterPools.Clear(); break;
            case "wrong stage": normal.stageId = "another floor"; break;
            case "duplicate type": checkpoint.monsterPools[1].battleType = normal.battleType; break;
            case "unknown remaining entry": normal.remaining.Add(new MonsterPoolEntry("unknown", 1)); break;
            case "drawn entry still remaining": normal.remaining.Insert(0, normal.original[0]); break;
            case "wrong level": checkpoint.monsterLevel = 999; break;
        }
        var restored = CreateProgress(_ => throw new AssertionException("Unexpected save"));
        if (damage == "wrong level")
            Assert.Throws<IncompatibleRunMonsterException>(() => restored.Restore(checkpoint));
        else
            Assert.Throws<InvalidDataException>(() => restored.Restore(checkpoint));
    }

    // BGM이 보스별 곡을 고를 수 있도록 현재 몬스터 ID를 런 데이터로 노출합니다(BGM 설계 문서 6.4).
    [Test]
    public void CurrentRunExposesMonsterIdUntilNodeCompletes()
    {
        var progress = CreateProgress(_ => { });
        Start(progress);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        var monster = progress.Saved.monsterId;
        Assert.That(monster, Is.Not.Null.And.Not.Empty);
        Assert.That(progress.Current.MonsterId, Is.EqualTo(monster));

        var ticket = progress.Current.Content;
        Assert.That(progress.ApplyBattleResult(new BattleResult(ticket, true, 30)), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(progress.Current.MonsterId, Is.EqualTo(monster));

        Assert.That(progress.Complete(RunPhase.Reward, ticket), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(progress.Current.MonsterId, Is.Null);
    }

    [TestCase(StageContent.Shop, RunPhase.Shop)]
    [TestCase(StageContent.Event, RunPhase.Event)]
    public void RewardAndNonBattleNodesPreserveAllThreePools(StageContent destination, RunPhase phase)
    {
        int draws = 0;
        var progress = CreateProgress(_ => { }, _ => { draws++; return 0; });
        Start(progress, destination: destination);
        var stage = progress.Current.StageId;
        Assert.That(progress.Enter(stage, 1, 1), Is.True);
        var pools = progress.Current;
        var ticket = pools.Content;
        Assert.That(progress.ApplyBattleResult(new BattleResult(ticket, true, 30)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, ticket), Is.True);
        Assert.That(progress.Enter(stage, 2, 1), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(phase));
        Assert.That(draws, Is.EqualTo(1));

        foreach (MonsterBattleType type in Enum.GetValues(typeof(MonsterBattleType)))
        {
            var prior = pools.GetMonsterPool(type).Value;
            var current = progress.Current.GetMonsterPool(type).Value;
            Assert.That(current.PoolId, Is.EqualTo(prior.PoolId));
            Assert.That(current.Original, Is.EqualTo(prior.Original));
            Assert.That(current.Remaining, Is.EqualTo(prior.Remaining));
        }
    }

    [Test]
    public void LandRouteUsesCanonicalIdsAndOverrideLeavesNormalThemeSelectionAvailable()
    {
        var (theme, regions) = RunStageRules.ChooseTheme(_ => throw new AssertionException("Unexpected roll"), forceLand: true);
        Assert.That(theme, Is.EqualTo("land"));
        Assert.That(regions, Is.EqualTo(new[] { "PLANE", "VALLEY", "VOLCANO" }));
        Assert.That(RunStageRules.IsValidRoute(theme, regions), Is.True);
        Assert.That(RunStageRules.IsValidRoute(theme, new[] { "plains", "canyon", "volcano" }), Is.False);
        Assert.That(RunStageRules.IsValidRoute(theme, new[] { "PLANE", "VALLEY", "VALCANO" }), Is.False);
        var sea = RunStageRules.ChooseTheme(upper => { Assert.That(upper, Is.EqualTo(3)); return 1; });
        var sky = RunStageRules.ChooseTheme(_ => 2, forceLand: false);
        Assert.That(sea.themeId, Is.EqualTo("sea"));
        Assert.That(sea.regionIds, Is.EqualTo(new[] { "coast", "ship", "pirate_island" }));
        Assert.That(sky.themeId, Is.EqualTo("sky"));
        Assert.That(sky.regionIds, Is.EqualTo(new[] { "jungle", "tower", "sky_island" }));
    }

    [TestCase(RunPhase.Battle)]
    [TestCase(RunPhase.Reward)]
    [TestCase(RunPhase.Ended)]
    public void CurrentMonsterRestoresWithoutARollAndRetiredMonsterLeavesSaveIntact(RunPhase phase)
    {
        InTestStore((directory, store) =>
        {
            var progress = CreateProgress(store.Save, _ => 1);
            Start(progress);
            Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
            Assert.That(progress.BattleStart().MonsterId, Is.EqualTo("mon_kobold_default"));
            if (phase != RunPhase.Battle)
                Assert.That(progress.ApplyBattleResult(new BattleResult(progress.Current.Content,
                    phase == RunPhase.Reward, phase == RunPhase.Reward ? 23 : 0)), Is.True);
            var restored = CreateProgress(_ => throw new AssertionException("Unexpected save"),
                _ => throw new AssertionException("Unexpected roll"));
            restored.Restore(store.LoadLatest());
            Assert.That(restored.Saved.phase, Is.EqualTo(phase));
            Assert.That(restored.Saved.monsterId, Is.EqualTo("mon_kobold_default"));
            Assert.That(restored.Saved.monsterLevel, Is.EqualTo(1));
            Assert.That(restored.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value.Remaining,
                Is.EqualTo(progress.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value.Remaining));

            var retired = store.LoadLatest();
            retired.monsterId = "mon_orc_001";
            store.Save(retired);
            var path = Path.Combine(directory, retired.runId + ".json");
            var bytes = File.ReadAllBytes(path);
            var error = Assert.Throws<IncompatibleRunMonsterException>(() => store.LoadLatest());
            Assert.That(error.MonsterId, Is.EqualTo(retired.monsterId));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);

            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-1));
            File.SetLastWriteTimeUtc(path + ".bak", DateTime.UtcNow.AddMinutes(-1));
            var newRun = CreateProgress(store.Save);
            Start(newRun);
            Assert.That(store.LoadLatest().runId, Is.EqualTo(newRun.Saved.runId));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        });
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
        int rolls = 0;
        RunCheckpoint written = null;
        var progress = CreateProgress(candidate =>
        {
            written = candidate;
            if (fail) throw new IOException("Injected write error");
        }, _ => draws++, roll: (floor, node) =>
        {
            rolls++;
            return FixtureBattleGold(floor, node);
        });
        Start(progress);
        string stage = progress.Current.StageId;
        var original = progress.Current;
        fail = true;

        Assert.Throws<IOException>(() => progress.Enter(stage, 1, 1, .37f));
        var failedEntry = written;
        Assert.That(failedEntry.Stage.mapScrollPosition, Is.EqualTo(.37f));
        Assert.That(progress.Current, Is.SameAs(original));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
        var originalPool = original.GetMonsterPool(MonsterBattleType.NORMAL).Value;
        Assert.That(originalPool.Remaining, Is.EqualTo(originalPool.Original));
        Assert.That(progress.Enter(stage, 1, 2), Is.False);
        Assert.That(draws, Is.EqualTo(1));

        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(written, Is.SameAs(failedEntry));
        Assert.That(progress.Enter(stage, 1, 1), Is.False);
        var updatedPool = progress.Current.GetMonsterPool(MonsterBattleType.NORMAL).Value;
        Assert.That(updatedPool.Original, Is.EqualTo(originalPool.Original));
        Assert.That(updatedPool.Remaining, Is.EqualTo(originalPool.Original.Skip(1)));
        Assert.That(originalPool.Remaining, Is.EqualTo(originalPool.Original));
        Assert.That(draws, Is.EqualTo(1));
        var entry = progress.BattleStart();
        Assert.That(entry.MonsterId, Is.EqualTo("mon_gob_default"));
        Assert.That(entry.MonsterLevel, Is.EqualTo(1));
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
        Assert.That(rolls, Is.EqualTo(1));
        Assert.That(progress.Current.GoldReward.Value.Amount, Is.EqualTo(BattleRewardAmount));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(progress.Current.Character.CurrentHp, Is.EqualTo(33));
        Assert.That(progress.ApplyBattleResult(result), Is.False);
        Assert.That(progress.Complete(RunPhase.Reward, previousSession), Is.False);
        Assert.That(progress.Complete(RunPhase.Reward, entry.Ticket), Is.True);
        Assert.That(progress.Saved.Stage.mapScrollPosition, Is.EqualTo(.37f));
        Assert.That(progress.Complete(RunPhase.Reward, entry.Ticket), Is.False);

        Assert.That(progress.Enter(stage, 2, 1), Is.True);
        Assert.That(progress.BattleStart().MonsterId, Is.EqualTo("mon_bandit_default"));
        Assert.That(progress.BattleStart().Character.CurrentHp, Is.EqualTo(33));
        Assert.That(progress.ApplyBattleResult(result), Is.False);
    }

    [TestCase(InitialGold)]
    [TestCase(MaxGold)]
    public void BattleGoldClaimPublishesBalanceAndTakenTogetherAndCannotBeRepeated(int initialGold)
    {
        InTestStore((_, store) =>
        {
            bool fail = false;
            RunCheckpoint attempted = null;
            var progress = CreateProgress(candidate =>
            {
                if (fail)
                {
                    attempted = candidate;
                    throw new IOException("Could not write the reward.");
                }
                if (attempted != null)
                {
                    Assert.That(candidate, Is.SameAs(attempted));
                    attempted = null;
                }
                store.Save(candidate);
            });
            Start(progress, initialGold: initialGold);
            Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
            var ticket = progress.Current.Content;
            Assert.That(progress.ApplyBattleResult(new BattleResult(ticket, true, 33)), Is.True);
            var before = progress.Current;
            int expected = Math.Min(initialGold + BattleRewardAmount, MaxGold);
            fail = true;

            Assert.That(progress.TakeBattleGold(ticket).Status, Is.EqualTo(RunGoldChangeStatus.SaveFailed));
            Assert.That(progress.TakeBattleGold(ticket).Status, Is.EqualTo(RunGoldChangeStatus.SavePending));
            Assert.That(progress.Complete(RunPhase.Reward, ticket), Is.False);
            Assert.That(attempted.gold, Is.EqualTo(expected));
            Assert.That(attempted.rewardGoldTaken, Is.True);
            Assert.That(progress.Current, Is.SameAs(before));
            Assert.That(store.Load(ticket.RunId).rewardGoldTaken, Is.False);
            Assert.That(store.Load(ticket.RunId).gold, Is.EqualTo(initialGold));

            fail = false;
            Assert.That(progress.Retry(), Is.True);
            var restored = CreateProgress(store.Save);
            restored.Restore(store.Load(ticket.RunId));
            Assert.That(restored.Current.Gold, Is.EqualTo(expected));
            Assert.That(restored.Current.GoldReward.Value.Taken, Is.True);
            Assert.That(restored.ChangeGold(ticket, -3).Status, Is.EqualTo(RunGoldChangeStatus.Applied));
            Assert.That(restored.TakeBattleGold(ticket).Status, Is.EqualTo(RunGoldChangeStatus.RewardAlreadyTaken));
            Assert.That(restored.Complete(RunPhase.Reward, ticket), Is.True);
            Assert.That(restored.Current.Gold, Is.EqualTo(expected - 3));
            Assert.That(restored.Current.GoldReward, Is.Null);
            Assert.That(restored.Current.CompletedNodeIds, Contains.Item(ticket.NodeId));
        });
    }

    [Test]
    public void EarlierVersionTwoRewardIsPreparedOnceAndNeverRerolledOnRetryOrRestore()
    {
        var original = CreateProgress(_ => { });
        Start(original);
        Assert.That(original.Enter(original.Current.StageId, 1, 1), Is.True);
        var ticket = original.Current.Content;
        Assert.That(original.ApplyBattleResult(new BattleResult(ticket, true, 31)), Is.True);
        var json = UnityEngine.JsonUtility.ToJson(original.Saved);
        json = json.Replace(",\"rewardGoldRuleId\":\"fixture-1-Battle\",\"rewardGold\":12,\"rewardGoldTaken\":false", "");
        Assert.That(json, Does.Not.Contain("rewardGold"));
        var old = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(json);

        int rolls = 0;
        bool fail = true;
        var restored = CreateProgress(_ =>
        {
            if (fail) throw new IOException("Injected prepare write error.");
        }, roll: (_, _) => ("saved-roll", ++rolls * 7));
        restored.Restore(old);
        Assert.That(restored.Current.GoldReward, Is.Null);
        Assert.That(restored.TakeBattleGold(ticket).Status, Is.EqualTo(RunGoldChangeStatus.RewardUnavailable));
        Assert.Throws<IOException>(() => restored.PrepareBattleGoldReward(ticket));
        Assert.That(restored.Current.GoldReward, Is.Null);
        fail = false;
        Assert.That(restored.Retry(), Is.True);
        Assert.That(restored.Current.GoldReward.Value.Amount, Is.EqualTo(7));
        Assert.That(restored.Current.Gold, Is.EqualTo(InitialGold));
        Assert.That(restored.Current.Character.CurrentHp, Is.EqualTo(31));
        Assert.That(restored.PrepareBattleGoldReward(ticket), Is.False);

        restored.Restore(restored.Saved);
        Assert.That(restored.PrepareBattleGoldReward(ticket), Is.False);
        Assert.That(restored.Current.GoldReward.Value.RuleId, Is.EqualTo("saved-roll"));
        Assert.That(rolls, Is.EqualTo(1));
    }

    [Test]
    public void OldCheckpointCanResumeAndAbandonWithOriginalSlotInstances()
    {
        var directory = Path.Combine(Path.GetTempPath(), "RunMigration_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try
        {
            var store = new RunSaveStore(RestoreStage, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster);
            var progress = CreateProgress(store.Save);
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
            var store = new RunSaveStore(RestoreStage, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster);
            var progress = CreateProgress(store.Save, _ => 1);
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
            var store = new RunSaveStore(RestoreStage, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster);
            var progress = CreateProgress(store.Save);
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
        var progress = CreateProgress(_ => { });
        Start(progress);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        var battle = progress.BattleStart();
        Assert.That(progress.Abandon(progress.Current.RunId), Is.True);
        Assert.That(progress.Current.Outcome, Is.EqualTo(RunOutcome.Abandoned));
        Assert.That(progress.ApplyBattleResult(new BattleResult(battle.Ticket, false, 0)), Is.False);
        Assert.That(progress.Acknowledge(progress.Current.RunId), Is.True);
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Main));
    }

    [Test]
    public void StartCommitsMixedLevelsAndTheirStatsAtFullHp()
    {
        RunCheckpoint written = null;
        var progress = CreateProgress(candidate => written = candidate);
        Start(progress, new CharacterStatLevels(1, 2, 3));
        Assert.That(written.StatLevels, Is.EqualTo(new CharacterStatLevels(1, 2, 3)));
        Assert.That(written.version, Is.EqualTo(RunCheckpoint.CurrentVersion));
        Assert.That(progress.Current.StatLevels, Is.EqualTo(written.StatLevels));
        Assert.That(Stats(progress.Current), Is.EqualTo((50f, 50f, 60f, 14f)));
    }

    [Test]
    public void FailedInitialLookupOrSaveDoesNotActivateAnIncompleteRun()
    {
        bool failLookup = true;
        bool failWrite = true;
        int writes = 0;
        RunCheckpoint firstCandidate = null;
        var progress = CreateProgress(candidate =>
        {
            writes++;
            firstCandidate ??= candidate;
            Assert.That(candidate, Is.SameAs(firstCandidate));
            if (failWrite) throw new IOException("Injected write error");
        }, load: (id, requested) =>
            failLookup ? throw new KeyNotFoundException("Missing initial level") : LoadCharacter(id, requested));
        var levels = new CharacterStatLevels(1, 2, 3);

        Assert.Throws<KeyNotFoundException>(() => Start(progress, levels));
        Assert.That(progress.Current, Is.Null);
        Assert.That(progress.NeedsSave, Is.False);
        Assert.That(writes, Is.Zero);

        failLookup = false;
        Assert.Throws<IOException>(() => Start(progress, levels));
        Assert.That(progress.Current, Is.Null);
        Assert.That(progress.Saved, Is.Null);
        Assert.That(progress.NeedsSave, Is.True);
        Assert.That(writes, Is.EqualTo(1));

        failWrite = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(progress.Current.StatLevels, Is.EqualTo(levels));
        Assert.That(Stats(progress.Current), Is.EqualTo((50f, 50f, 60f, 14f)));
    }

    [TestCase(StageContent.Shop, CharacterStat.MaxHp, 1, 3, 70f, 100f, 70f, 16f)]
    [TestCase(StageContent.Event, CharacterStat.MaxHp, 1, 3, 45f, 100f, 70f, 16f)]
    [TestCase(StageContent.Event, CharacterStat.MaxHp, -1, 1, 45f, 50f, 70f, 16f)]
    [TestCase(StageContent.Shop, CharacterStat.MaxStamina, 1, 4, 45f, 75f, 80f, 16f)]
    [TestCase(StageContent.Event, CharacterStat.MaxStamina, -1, 2, 45f, 75f, 60f, 16f)]
    [TestCase(StageContent.Shop, CharacterStat.StaminaRegen, 1, 5, 45f, 75f, 70f, 18f)]
    [TestCase(StageContent.Event, CharacterStat.StaminaRegen, -1, 3, 45f, 75f, 70f, 14f)]
    public void ShopAndEventChangeOnlyTheRequestedLevelAndValue(StageContent content, CharacterStat stat, int delta,
        int newLevel, float hp, float maxHp, float maxStamina, float regen)
    {
        var progress = CreateProgress(_ => { });
        var initial = new CharacterStatLevels(2, 3, 4);
        EnterGrowthContent(progress, initial, content, 45f);
        var ticket = progress.Current.Content;

        var result = progress.ChangeStatLevel(stat, delta);
        Assert.That(result.Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(result.Stat, Is.EqualTo(stat));
        Assert.That(result.RequestedDelta, Is.EqualTo(delta));
        Assert.That(result.PreviousLevel, Is.EqualTo(initial.GetLevel(stat)));
        Assert.That(result.NewLevel, Is.EqualTo(newLevel));
        Assert.That(result.AppliedDelta, Is.EqualTo(delta));
        foreach (CharacterStat value in Enum.GetValues(typeof(CharacterStat)))
            Assert.That(progress.Current.StatLevels.GetLevel(value), Is.EqualTo(value == stat ? newLevel : initial.GetLevel(value)));
        Assert.That(progress.Saved.StatLevels, Is.EqualTo(progress.Current.StatLevels));
        Assert.That(Stats(progress.Current), Is.EqualTo((hp, maxHp, maxStamina, regen)));
        Assert.That(progress.Current.Content, Is.EqualTo(ticket));
    }

    [Test]
    public void ShopPurchaseAddsTheActualMaximumIncreaseAndHpLossClampsToTheNewMaximum()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, new CharacterStatLevels(4, 2, 3), StageContent.Shop, 60);

        var purchase = progress.ChangeStatLevel(CharacterStat.MaxHp, 3);
        Assert.That(purchase.Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(purchase.AppliedDelta, Is.EqualTo(1));
        Assert.That(Stats(progress.Current), Is.EqualTo((85f, 150f, 60f, 14f)));
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.AtMaximum));
        Assert.That(Stats(progress.Current), Is.EqualTo((85f, 150f, 60f, 14f)));
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, -4).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(Stats(progress.Current), Is.EqualTo((50f, 50f, 60f, 14f)));
    }

    [Test]
    public void ClampUsesTheSelectedCapAndExtremeDeltasAndSkipsNoOpWrites()
    {
        int writes = 0;
        var progress = new RunProgress(_ => writes++, RestoreStage, _ => 0, Pools.Find, catalog.ValidateEncounterMonster, () => new CharacterStatLevels(3, 4, 5), LoadCharacter, MaxGold, FixtureBattleGold);
        EnterGrowthContent(progress, new CharacterStatLevels(2, 2, 3), StageContent.Event, 40f);
        int before = writes;

        var up = progress.ChangeStatLevel(CharacterStat.MaxStamina, int.MaxValue);
        Assert.That((up.Status, up.PreviousLevel, up.NewLevel, up.AppliedDelta),
            Is.EqualTo((StatLevelChangeStatus.Applied, (int?)2, (int?)4, 2)));
        Assert.That(progress.Current.Character.MaxStamina, Is.EqualTo(80f));
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxStamina, 1).Status, Is.EqualTo(StatLevelChangeStatus.AtMaximum));
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxStamina, 0).Status, Is.EqualTo(StatLevelChangeStatus.ZeroDelta));

        var down = progress.ChangeStatLevel(CharacterStat.MaxStamina, int.MinValue);
        Assert.That((down.Status, down.PreviousLevel, down.NewLevel, down.AppliedDelta),
            Is.EqualTo((StatLevelChangeStatus.Applied, (int?)4, (int?)1, -3)));
        Assert.That(progress.Current.Character.MaxStamina, Is.EqualTo(50f));
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxStamina, -1).Status, Is.EqualTo(StatLevelChangeStatus.AtMinimum));
        Assert.That(writes, Is.EqualTo(before + 2));
    }

    [Test]
    public void GrowthRejectsMissingEndedAndNonContentRuns()
    {
        int writes = 0;
        var progress = CreateProgress(_ => writes++);
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.NoActiveRun));
        Start(progress);
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.InvalidPhase));
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        var battle = progress.BattleStart();
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.InvalidPhase));
        Assert.That(progress.ApplyBattleResult(new BattleResult(battle.Ticket, false, 0)), Is.True);
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.NoActiveRun));
        Assert.That(writes, Is.EqualTo(3));
        Assert.That(progress.Current.StatLevels, Is.EqualTo(StartingLevels));
    }

    [Test]
    public void FailedGrowthLookupLeavesCurrentStateAndCheckpointUnchanged()
    {
        bool fail = false;
        int writes = 0;
        var progress = CreateProgress(_ => writes++, load: (id, levels) =>
            fail ? throw new KeyNotFoundException("Missing level") : LoadCharacter(id, levels));
        EnterGrowthContent(progress, StartingLevels, StageContent.Shop, 20);
        var before = progress.Current;
        var saved = progress.Saved;
        var beforeWrites = writes;
        fail = true;

        var result = progress.ChangeStatLevel(CharacterStat.MaxHp, 1);
        Assert.That(result.Status, Is.EqualTo(StatLevelChangeStatus.LookupFailed));
        Assert.That(result.Error, Is.TypeOf<KeyNotFoundException>());
        Assert.That((result.PreviousLevel, result.NewLevel, result.AppliedDelta), Is.EqualTo(((int?)1, (int?)1, 0)));
        Assert.That(progress.Current, Is.SameAs(before));
        Assert.That(progress.Saved, Is.SameAs(saved));
        Assert.That(progress.NeedsSave, Is.False);
        Assert.That(writes, Is.EqualTo(beforeWrites));
    }

    [Test]
    public void FailedGrowthSaveRetriesTheSameCandidateAndPublishesOnlyOnce()
    {
        bool fail = false;
        int writes = 0;
        RunCheckpoint written = null;
        var progress = CreateProgress(candidate =>
        {
            writes++;
            written = candidate;
            if (fail) throw new IOException("Injected write error");
        });
        EnterGrowthContent(progress, StartingLevels, StageContent.Shop, 20);
        var before = progress.Current;
        var saved = progress.Saved;
        var beforeWrites = writes;
        fail = true;

        var result = progress.ChangeStatLevel(CharacterStat.MaxHp, 1);
        var pending = written;
        Assert.That(result.Status, Is.EqualTo(StatLevelChangeStatus.SaveFailed));
        Assert.That(result.Error, Is.TypeOf<IOException>());
        Assert.That((result.PreviousLevel, result.NewLevel, result.AppliedDelta), Is.EqualTo(((int?)1, (int?)1, 0)));
        Assert.That(progress.Current, Is.SameAs(before));
        Assert.That(progress.Saved, Is.SameAs(saved));
        Assert.That(progress.NeedsSave, Is.True);
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.SavePending));
        Assert.That(writes, Is.EqualTo(beforeWrites + 1));

        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(written, Is.SameAs(pending));
        Assert.That(progress.Current.StatLevels, Is.EqualTo(new CharacterStatLevels(2, 1, 1)));
        Assert.That(Stats(progress.Current), Is.EqualTo((45f, 75f, 50f, 10f)));
        Assert.That(progress.Retry(), Is.False);
        Assert.That(writes, Is.EqualTo(beforeWrites + 2));
    }

    // 이벤트 골드와 노드 완료는 한 번에 저장되어, 저장 전 상태로 재개하면 효과가 없고 저장 후에는 다시 반영되지 않습니다.
    [TestCase(-15, InitialGold - 15)]
    [TestCase(20, InitialGold + 20)]
    [TestCase(-100, 0)]
    [TestCase(1000, MaxGold)]
    [TestCase(0, InitialGold)]
    public void EventCompletionSavesGoldAndCompletionTogetherOnce(int delta, int expected)
    {
        var writes = new System.Collections.Generic.List<RunCheckpoint>();
        var progress = CreateProgress(writes.Add);
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        int before = writes.Count;
        var stale = new RunContentTicket(ticket.RunId, "previous", ticket.NodeId, ticket.NodeType);

        Assert.That(progress.CompleteEvent(stale, delta), Is.False);
        Assert.That(progress.Current.Gold, Is.EqualTo(InitialGold));
        Assert.That(progress.CompleteEvent(ticket, delta), Is.True);
        Assert.That(writes.Count, Is.EqualTo(before + 1), "Gold and completion are one write.");
        Assert.That(writes.Last().gold, Is.EqualTo(expected));
        Assert.That(writes.Last().phase, Is.EqualTo(RunPhase.Map));
        Assert.That(progress.Current.Gold, Is.EqualTo(expected));
        Assert.That(progress.Current.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));

        Assert.That(progress.CompleteEvent(ticket, delta), Is.False, "A repeated completion has no second effect.");
        Assert.That(progress.Current.Gold, Is.EqualTo(expected));
        Assert.That(writes.Count, Is.EqualTo(before + 1));
    }

    [Test]
    public void EventCompletionSaveFailureKeepsStateAndRetriesTheSameCandidate()
    {
        bool fail = false;
        var progress = CreateProgress(_ => { if (fail) throw new IOException("Injected event save failure."); });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var before = progress.Current;
        fail = true;
        Assert.Throws<IOException>(() => progress.CompleteEvent(before.Content, -10));
        Assert.That(progress.Current, Is.SameAs(before));
        Assert.That(progress.CompleteEvent(before.Content, -10), Is.False);
        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(progress.Current.Gold, Is.EqualTo(InitialGold - 10));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Map));
    }

    [Test]
    public void EventCompletionAppliesHpCostAndRejectsALethalCost()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        Assert.That(progress.CompleteEvent(ticket, 0, -37), Is.False, "The choice check keeps at least 1 HP.");
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Event));
        Assert.That(progress.CompleteEvent(ticket, -10, -10), Is.True);
        Assert.That(progress.Saved.hp, Is.EqualTo(27f));
        Assert.That(progress.Saved.gold, Is.EqualTo(InitialGold - 10));
    }

    [Test]
    public void EventCompletionHealingNeverExceedsMaxHp()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        Assert.That(progress.CompleteEvent(progress.Current.Content, 0, 1000), Is.True);
        Assert.That(progress.Saved.hp, Is.EqualTo(progress.Saved.maxHp));
    }

    [Test]
    public void EventWeaponIsEquippedAsARewardWithGoldAndCompletionInOneWrite()
    {
        var writes = new List<RunCheckpoint>();
        var progress = CreateProgress(writes.Add);
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        int slot = 0;
        var replaced = progress.Saved.slots[slot].skillId;
        int before = writes.Count;

        Assert.That(progress.CompleteEvent(ticket, -10, 0, "EVENT_WEAPON", RunSkillData.StorageSlots), Is.False, "Invalid slot.");
        Assert.That(writes.Count, Is.EqualTo(before));
        Assert.That(progress.CompleteEvent(ticket, -10, -10, "EVENT_WEAPON", slot), Is.True);
        Assert.That(writes.Count, Is.EqualTo(before + 1));
        var saved = progress.Saved;
        Assert.That(saved.slots[slot].skillId, Is.EqualTo("EVENT_WEAPON"));
        Assert.That(saved.slots[slot].source, Is.EqualTo(SkillAcquisition.BattleReward));
        Assert.That(saved.slots[slot].instanceId, Is.GreaterThan(saved.slots.Where((_, i) => i != slot).Max(s => s.instanceId)));
        Assert.That(saved.acquiredRewards, Does.Contain("EVENT_WEAPON"));
        if (!RunSkillData.IsStartingWeapon(replaced)) Assert.That(saved.acquiredRewards, Does.Contain(replaced));
        Assert.That(saved.gold, Is.EqualTo(InitialGold - 10));
        Assert.That(saved.hp, Is.EqualTo(27f));
        Assert.That(saved.phase, Is.EqualTo(RunPhase.Map));
        // 획득 기록(acquiredRewards)에 남아 다음 보상 추첨에서 제외됩니다.
    }

    [Test]
    public void EventStatLevelUpUsesTheLevelTableAndAddsTheGainedHp()
    {
        var writes = new List<RunCheckpoint>();
        var progress = CreateProgress(writes.Add);
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        var expected = LoadCharacter("pc_hero", new CharacterStatLevels(2, 1, 1));
        float previousMaxHp = progress.Saved.maxHp;
        Assert.That(expected.MaxHp, Is.GreaterThan(previousMaxHp));
        int before = writes.Count;
        Assert.That(progress.CompleteEvent(ticket, -10, statLevelUp: CharacterStat.MaxHp), Is.True);
        Assert.That(writes.Count, Is.EqualTo(before + 1), "Gold, level and completion are one write.");
        Assert.That(progress.Saved.StatLevels, Is.EqualTo(new CharacterStatLevels(2, 1, 1)));
        Assert.That(progress.Saved.maxHp, Is.EqualTo(expected.MaxHp));
        Assert.That(progress.Saved.hp, Is.EqualTo(37f + (expected.MaxHp - previousMaxHp)),
            "Event growth adds the gained maximum HP to the current HP, like a shop purchase.");
        Assert.That(progress.Saved.gold, Is.EqualTo(InitialGold - 10));
        Assert.That(progress.Current.Character.MaxHp, Is.EqualTo(expected.MaxHp));
    }

    [Test]
    public void EventStatLevelUpAtTheCapStillCompletesWithoutChange()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 100).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        var capped = progress.Saved;
        Assert.That(progress.CompleteEvent(ticket, 0, statLevelUp: CharacterStat.MaxHp), Is.True);
        Assert.That(progress.Saved.maxHpLevel, Is.EqualTo(capped.maxHpLevel));
        Assert.That(progress.Saved.maxHp, Is.EqualTo(capped.maxHp));
        Assert.That(progress.Saved.phase, Is.EqualTo(RunPhase.Map));
    }

    // 상점과 공유하는 레벨 변경(ApplyStatLevel)이 이벤트에서도 고른 능력치만 바꾸는지 확인합니다.
    [TestCase(CharacterStat.MaxStamina)]
    [TestCase(CharacterStat.StaminaRegen)]
    public void EventStatLevelUpRaisesOnlyTheSelectedStaminaStat(CharacterStat stat)
    {
        var progress = CreateProgress(_ => { });
        var initial = new CharacterStatLevels(2, 3, 4);
        EnterGrowthContent(progress, initial, StageContent.Event, 45f);
        var before = progress.Saved;
        var levels = new CharacterStatLevels(2, stat == CharacterStat.MaxStamina ? 4 : 3, stat == CharacterStat.StaminaRegen ? 5 : 4);
        var expected = LoadCharacter("pc_hero", levels);

        Assert.That(progress.CompleteEvent(progress.Current.Content, 0, statLevelUp: stat), Is.True);
        Assert.That(progress.Saved.StatLevels, Is.EqualTo(levels));
        Assert.That(progress.Saved.maxStamina, Is.EqualTo(stat == CharacterStat.MaxStamina ? expected.MaxStamina : before.maxStamina));
        Assert.That(progress.Saved.staminaRegen,
            Is.EqualTo(stat == CharacterStat.StaminaRegen ? expected.StaminaRegenPerSec : before.staminaRegen));
        Assert.That((progress.Saved.hp, progress.Saved.maxHp), Is.EqualTo((before.hp, before.maxHp)));
    }

    // 상점과 공유하는 교체 기록 규칙(RecordReplacedWeapon): 상점 무기는 기록하지 않고, 이미 기록된 무기는 중복하지 않습니다.
    [TestCase(0)]
    [TestCase(1)]
    public void EventWeaponSkipsAReplacedShopWeaponAndDoesNotDuplicateTheHistory(int slot)
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var saved = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
        saved.slots[0].skillId = "A";
        saved.slots[0].source = SkillAcquisition.BattleReward;
        saved.slots[1].skillId = "SHOP_W";
        saved.slots[1].source = SkillAcquisition.Shop;
        saved.acquiredRewards = new List<string> { "A" };
        progress.Restore(saved);

        Assert.That(progress.CompleteEvent(progress.Current.Content, 0, 0, "EVENT_WEAPON", slot), Is.True);
        Assert.That(progress.Saved.slots[slot].skillId, Is.EqualTo("EVENT_WEAPON"));
        Assert.That(progress.Saved.acquiredRewards, Is.EqualTo(new[] { "A", "EVENT_WEAPON" }));
    }

    [Test]
    public void EventResultIsSavedOnceSurvivesRestoreAndClearsOnCompletion()
    {
        var writes = new List<RunCheckpoint>();
        var progress = CreateProgress(writes.Add);
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        int before = writes.Count;

        Assert.That(progress.RecordEventResult(ticket, "M_EV_S_01", -12, "EVENT_WEAPON"), Is.True);
        Assert.That(writes.Count, Is.EqualTo(before + 1));
        Assert.That(progress.RecordEventResult(ticket, "M_EV_S_01", -12, "EVENT_WEAPON"), Is.True, "Same result is not rewritten.");
        Assert.That(progress.RecordEventResult(ticket, "M_EV_S_03", 0, null), Is.False, "A saved result cannot change.");
        Assert.That(writes.Count, Is.EqualTo(before + 1));
        Assert.That(progress.Current.Gold, Is.EqualTo(InitialGold), "Recording does not apply effects.");

        var json = UnityEngine.JsonUtility.ToJson(progress.Saved);
        var restored = CreateProgress(_ => { });
        restored.Restore(UnityEngine.JsonUtility.FromJson<RunCheckpoint>(json));
        Assert.That((restored.Saved.eventResultId, restored.Saved.eventResultGold, restored.Saved.eventResultWeapon),
            Is.EqualTo(("M_EV_S_01", -12, "EVENT_WEAPON")));

        Assert.That(progress.CompleteEvent(ticket, -12), Is.True);
        Assert.That(progress.Saved.eventResultId, Is.Null.Or.Empty);
        Assert.That(progress.Saved.eventResultWeapon, Is.Null.Or.Empty);
        Assert.That(progress.Saved.eventResultGold, Is.Zero);
    }

    [Test]
    public void EventResultOutsideAnEventIsRejectedOnRestore()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Shop, 37);
        var broken = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
        broken.eventResultId = "M_EV_S_01";
        Assert.Throws<InvalidDataException>(() => CreateProgress(_ => { }).Restore(broken));
    }

    [Test]
    public void EventBattleUsesANormalMonsterAndTheNormalBattleReward()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        Assert.That(progress.RecordEventResult(ticket, "M_EV_S_02", 0, null), Is.True);
        Assert.That(progress.StartEventBattle(ticket), Is.True);

        var saved = progress.Saved;
        Assert.That(saved.phase, Is.EqualTo(RunPhase.Battle));
        Assert.That(saved.nodeType, Is.EqualTo(StageContent.Event), "The node keeps its identity.");
        Assert.That(saved.Ticket, Is.EqualTo(ticket));
        Assert.That(saved.entryHp, Is.EqualTo(37f));
        Assert.That(saved.eventResultId, Is.Null.Or.Empty);
        var normal = saved.monsterPools.Find(pool => pool.battleType == MonsterBattleType.NORMAL);
        Assert.That(normal.original, Does.Contain(new MonsterPoolEntry(saved.monsterId, saved.monsterLevel)));
        Assert.That(progress.BattleStart().Ticket, Is.EqualTo(ticket));
        Assert.That(progress.StartEventBattle(ticket), Is.False, "Already in battle.");

        Assert.That(progress.ApplyBattleResult(new BattleResult(ticket, true, 30)), Is.True);
        Assert.That(progress.Saved.phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(progress.Saved.rewardGoldRuleId, Is.EqualTo($"fixture-{progress.Saved.Floor}-{StageContent.Battle}"));
        Assert.That(progress.Complete(RunPhase.Reward, ticket), Is.True);
        Assert.That(progress.Saved.phase, Is.EqualTo(RunPhase.Map));
        Assert.That(progress.Current.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
        Assert.That(progress.Current.Character.CurrentHp, Is.EqualTo(30f));
    }

    [Test]
    public void EventBattleDefeatEndsTheRun()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var ticket = progress.Current.Content;
        Assert.That(progress.StartEventBattle(ticket), Is.True);
        Assert.That(progress.ApplyBattleResult(new BattleResult(ticket, false, 0)), Is.True);
        Assert.That(progress.Saved.phase, Is.EqualTo(RunPhase.Ended));
        Assert.That(progress.Saved.outcome, Is.EqualTo(RunOutcome.Defeat));
    }

    [Test]
    public void EventCompletionIsRejectedOutsideTheEventPhase()
    {
        var progress = CreateProgress(_ => { });
        EnterGrowthContent(progress, StartingLevels, StageContent.Shop, 37);
        Assert.That(progress.CompleteEvent(progress.Current.Content, 10), Is.False);
        Assert.That(progress.Current.Gold, Is.EqualTo(InitialGold));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Shop));
    }

    [TestCase(10, InitialGold + 10)]
    [TestCase(0, InitialGold)]
    public void GoldSaveRetriesTheSameCandidateAndKeepsPublicStateUntilCommit(int delta, int expected)
    {
        bool fail = false;
        RunCheckpoint failedCandidate = null;
        var progress = CreateProgress(candidate =>
        {
            if (fail)
            {
                failedCandidate = candidate;
                throw new IOException("Injected gold save failure.");
            }
            if (failedCandidate != null) Assert.That(candidate, Is.SameAs(failedCandidate));
        });
        EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
        var before = progress.Current;
        var saved = progress.Saved;
        Assert.That(before.Gold, Is.EqualTo(InitialGold));
        fail = true;

        var result = progress.ChangeGold(before.Content, delta);
        Assert.That(result.Status, Is.EqualTo(RunGoldChangeStatus.SaveFailed));
        Assert.That(result.Change, Is.Null);
        Assert.That(progress.HasPendingGoldChange, Is.True);
        Assert.That(progress.Current, Is.SameAs(before));
        Assert.That(progress.Saved, Is.SameAs(saved));
        Assert.That(progress.ChangeGold(before.Content, delta).Status, Is.EqualTo(RunGoldChangeStatus.SavePending));

        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(progress.Retry(), Is.False);
        Assert.That(progress.HasPendingGoldChange, Is.False);
        Assert.That(progress.Current.Gold, Is.EqualTo(expected));
        Assert.That(progress.Current.Content, Is.EqualTo(before.Content));
        Assert.That(progress.Current.StatLevels, Is.EqualTo(before.StatLevels));
        Assert.That(Stats(progress.Current), Is.EqualTo(Stats(before)));

        var restored = CreateProgress(_ => { });
        restored.Restore(progress.Saved);
        Assert.That(restored.Current.Gold, Is.EqualTo(expected));
    }

    [TestCase(-1)]
    [TestCase(MaxGold + 1)]
    public void InvalidInitialGoldFailsBeforeMapPreparation(int initialGold)
    {
        var progress = CreateProgress(_ => Assert.Fail("Invalid gold reached the save."));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            progress.Start("pc_hero", StartingLevels, initialGold, new[] { "A" },
                () => throw new AssertionException("Invalid gold reached map generation."), null, null));
        Assert.That(progress.Current, Is.Null);
    }

    [Test]
    public void LoweredGoldCapBlocksPrimaryAndKeepsBothFiles()
    {
        InTestStore((directory, store) =>
        {
            var progress = CreateProgress(store.Save);
            EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
            var run = progress.Current;
            Assert.That(progress.ChangeGold(run.Content, MaxGold).Status, Is.EqualTo(RunGoldChangeStatus.Applied));
            string path = Path.Combine(directory, run.RunId + ".json");
            string primary = File.ReadAllText(path);
            string backup = File.ReadAllText(path + ".bak");
            var lowered = new RunSaveStore(RestoreStage, LoadCharacter, MaxGold - 1, catalog.ValidateEncounterMonster);

            Assert.Throws<RunGoldLimitException>(() => lowered.LoadLatest());
            Assert.That(File.ReadAllText(path), Is.EqualTo(primary));
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo(backup));
            Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
            Assert.That(store.LoadLatest().gold, Is.EqualTo(MaxGold));
        });
    }

    [Test]
    public void SaveAndRestoreKeepGrownLevelsSnapshotsAndExistingProgress()
    {
        InTestStore((_, store) =>
        {
            var progress = CreateProgress(store.Save);
            EnterGrowthContent(progress, new CharacterStatLevels(1, 2, 3), StageContent.Event, 37);
            Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 2).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
            var before = progress.Current;
            var snapshot = store.Load(before.RunId);
            snapshot.maxStamina = 63; // Model a save made with earlier balance data.
            snapshot.staminaRegen = 17;
            snapshot.gold = 12;
            snapshot.slots[0].enhancementLevel = 2;
            snapshot.slots[0].combinationId = "combo";
            store.Save(snapshot);

            var restored = CreateProgress(store.Save);
            restored.Restore(store.Load(before.RunId));
            Assert.That(restored.Current.StatLevels, Is.EqualTo(new CharacterStatLevels(3, 2, 3)));
            Assert.That(Stats(restored.Current), Is.EqualTo((37f, 100f, 63f, 17f)));
            Assert.That(restored.Current.CompletedNodeIds, Is.EqualTo(before.CompletedNodeIds));
            Assert.That(restored.Current.Content, Is.EqualTo(before.Content));
            Assert.That(restored.Current.Phase, Is.EqualTo(RunPhase.Event));
            Assert.That(restored.Current.Gold, Is.EqualTo(12));
            Assert.That(restored.Current.Slots[0].EnhancementLevel, Is.EqualTo(2));
            Assert.That(restored.Current.Slots[0].CombinationId, Is.EqualTo("combo"));
            Assert.That(restored.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
            Assert.That(Stats(restored.Current), Is.EqualTo((37f, 125f, 63f, 17f)));
        });
    }

    [Test]
    public void LoweredCapsKeepTheLatestCheckpointAndLimitNewGrowth()
    {
        var original = catalog;
        catalog = UnityEngine.Object.Instantiate(original);
        try
        {
            InTestStore((directory, store) =>
            {
                var progress = CreateProgress(store.Save);
                EnterGrowthContent(progress, StartingLevels, StageContent.Event, 37);
                Assert.That(progress.ChangeStatLevel(CharacterStat.MaxHp, 4).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
                Assert.That(progress.ChangeStatLevel(CharacterStat.MaxStamina, 4).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
                var before = progress.Current;
                var path = Path.Combine(directory, before.RunId + ".json");
                var primary = File.ReadAllText(path);
                var backup = File.ReadAllText(path + ".bak");

                var config = new SerializedObject(catalog);
                config.FindProperty("maxHpLevel").intValue = 4;
                config.FindProperty("maxStaminaLevel").intValue = 4;
                config.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<ArgumentOutOfRangeException>(() => catalog.LoadCharacter(before.Character.CharacterId, before.StatLevels));

                var checkpoint = store.LoadLatest(out var quarantined);
                var restored = CreateProgress(store.Save);
                restored.Restore(checkpoint);
                Assert.That(quarantined, Is.False);
                Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
                Assert.That(restored.Current.Content, Is.EqualTo(before.Content));
                Assert.That(restored.Current.StatLevels, Is.EqualTo(new CharacterStatLevels(5, 5, 1)));
                Assert.That(Stats(restored.Current), Is.EqualTo(Stats(before)));
                Assert.That(restored.ChangeStatLevel(CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.AtMaximum));
                Assert.That(File.ReadAllText(path), Is.EqualTo(primary));
                Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo(backup));

                Assert.That(restored.ChangeStatLevel(CharacterStat.MaxStamina, -1).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
                Assert.That(restored.ChangeStatLevel(CharacterStat.MaxStamina, 1).Status, Is.EqualTo(StatLevelChangeStatus.AtMaximum));
                Assert.That(store.Load(before.RunId).StatLevels, Is.EqualTo(new CharacterStatLevels(5, 4, 1)));
                Assert.That(Stats(restored.Current), Is.EqualTo((37f, 150f, 80f, 10f)));
            });
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(catalog);
            catalog = original;
        }
    }

    [TestCase("pc_hero", 0)]
    [TestCase("pc_hero", 6)]
    [TestCase("pc_hidden", 1)]
    [TestCase("unknown", 1)]
    public void RestoreRejectsMissingOutOfRangeOrUnknownSavedStats(string id, int hpLevel)
    {
        var progress = CreateProgress(_ => { });
        Start(progress);
        var snapshot = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
        snapshot.characterId = id;
        snapshot.maxHpLevel = hpLevel;
        var before = progress.Current;
        Assert.Throws<InvalidDataException>(() => progress.Restore(snapshot));
        Assert.That(progress.Current, Is.SameAs(before));
    }

    [Test]
    public void OmittedLevelFieldDeserializesAsInvalid()
    {
        var progress = CreateProgress(_ => { });
        Start(progress);
        var json = UnityEngine.JsonUtility.ToJson(progress.Saved).Replace(",\"staminaRegenLevel\":1", "");
        var snapshot = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(json);
        Assert.That(snapshot.staminaRegenLevel, Is.Zero);
        Assert.Throws<InvalidDataException>(() => progress.Restore(snapshot));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UnsupportedVersionIsPreservedAndDoesNotFallBackToADifferentVersion(bool oldPrimary)
    {
        InTestStore((directory, store) =>
        {
            var progress = CreateProgress(store.Save);
            Start(progress);
            var id = progress.Current.RunId;
            var path = Path.Combine(directory, id + ".json");
            var oldPath = oldPrimary ? path : path + ".bak";
            if (oldPrimary) File.Move(path, path + ".bak");
            else File.WriteAllText(path, "damaged");
            new AtomicCheckpoint<LegacyCheckpoint>(oldPath, _ => { }).Save(new LegacyCheckpoint { version = 99, runId = id });
            var original = File.ReadAllText(oldPath);

            var error = Assert.Throws<UnsupportedRunSaveVersionException>(() => store.LoadLatest());
            Assert.That(error.Version, Is.EqualTo(99));
            Assert.That(File.ReadAllText(oldPath), Is.EqualTo(original));
            Assert.That(File.Exists(path), Is.True);
            Assert.That(File.Exists(path + ".bak"), Is.True);
            Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
        });
    }

    [Test]
    public void CurrentPrimaryTakesPriorityOverAnUnsupportedBackup()
    {
        InTestStore((directory, store) =>
        {
            var progress = CreateProgress(store.Save);
            Start(progress, new CharacterStatLevels(1, 2, 3));
            var id = progress.Current.RunId;
            var backup = Path.Combine(directory, id + ".json.bak");
            new AtomicCheckpoint<LegacyCheckpoint>(backup, _ => { }).Save(new LegacyCheckpoint { version = 99, runId = id });
            var original = File.ReadAllText(backup);

            Assert.That(store.LoadLatest().StatLevels, Is.EqualTo(progress.Current.StatLevels));
            Assert.That(File.ReadAllText(backup), Is.EqualTo(original));
        });
    }

    [TestCase(1)]
    [TestCase(2)]
    public void LegacyCheckpointsAreRejectedAndNeverRewritten(int version)
    {
        InTestStore((directory, store) =>
        {
            var old = new LegacyCheckpoint { runId = Guid.NewGuid().ToString("N"), version = version };
            string path = Path.Combine(directory, old.runId + ".json");
            new AtomicCheckpoint<LegacyCheckpoint>(path, _ => { }).Save(old);
            var bytes = File.ReadAllBytes(path);

            Assert.That(Assert.Throws<UnsupportedRunSaveVersionException>(() => store.LoadLatest()).Version, Is.EqualTo(version));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        });
    }

    [Test]
    public void ShopGrowthChargesAnExactBalanceInOneCheckpointAndIncreasesCurrentHp()
    {
        int writes = 0;
        var progress = CreateProgress(_ => writes++, shop: MakeShop());
        Start(progress, destination: StageContent.Shop, initialGold: 100);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        Assert.That(progress.ApplyBattleResult(new BattleResult(progress.Current.Content, true, 35)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, progress.Current.Content), Is.True);
        Assert.That(progress.Enter(progress.Current.StageId, 2, 1), Is.True);
        var ticket = progress.Current.Content;
        int before = writes;

        Assert.That(progress.BuyShopStat(ticket, CharacterStat.MaxHp, 99).Status, Is.Not.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.MaxHp, 100).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(writes, Is.EqualTo(before + 1));
        Assert.That((progress.Current.Gold, progress.Current.Character.CurrentHp, progress.Current.Character.MaxHp),
            Is.EqualTo((0, 60f, 75f)));
        Assert.That(progress.Current.Phase, Is.EqualTo(RunPhase.Shop));
        Assert.That(progress.GetShopStock(ticket).purchasedStat, Is.EqualTo(CharacterStat.MaxHp));
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.StaminaRegen, 100).Status,
            Is.Not.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(writes, Is.EqualTo(before + 1));
    }

    [Test]
    public void ShopAllowsTwoStatPurchasesPerShopThenRejectsTheThird()
    {
        // 초기 골드 상한이 100이므로 스텟 가격을 30으로 두어 세 번째 구매도 골드는 충분하게 만듭니다.
        const int price = 30;
        var progress = CreateProgress(_ => { }, shop: MakeShop(price));
        Start(progress, destination: StageContent.Shop, initialGold: 100);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        Assert.That(progress.ApplyBattleResult(new BattleResult(progress.Current.Content, true, 35)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, progress.Current.Content), Is.True);
        Assert.That(progress.Enter(progress.Current.StageId, 2, 1), Is.True);
        var ticket = progress.Current.Content;
        int gold = progress.Saved.gold;
        Assert.That(gold, Is.GreaterThanOrEqualTo(price * 3));

        Assert.That(progress.BuyShopStat(ticket, CharacterStat.MaxHp, price).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(progress.GetShopStock(ticket).CanBuyStat, Is.True);
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.StaminaRegen, price).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(progress.GetShopStock(ticket).StatPurchaseCount, Is.EqualTo(ShopStock.MaxStatPurchases));
        Assert.That(progress.GetShopStock(ticket).CanBuyStat, Is.False);
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.MaxStamina, price).Status,
            Is.Not.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(progress.Saved.gold, Is.EqualTo(gold - price * 2));
    }

    [Test]
    public void ShopStockFromAnOlderSaveCountsOnePurchase()
    {
        var legacy = new ShopStock { statPurchased = true, purchasedStat = CharacterStat.MaxHp };
        Assert.That(legacy.StatPurchaseCount, Is.EqualTo(1));
        Assert.That(legacy.CanBuyStat, Is.True);
    }

    [Test]
    public void ShopGrowthRejectsCappedStatWithoutConsumingThePurchase()
    {
        var progress = CreateProgress(_ => { }, shop: MakeShop());
        var cap = catalog.GetMaxCharacterStatLevels();
        EnterGrowthContent(progress, cap, StageContent.Shop, 35, initialGold: 100);
        var ticket = progress.Current.Content;
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.MaxHp, 100).Status, Is.EqualTo(StatLevelChangeStatus.AtMaximum));
        Assert.That(progress.GetShopStock(ticket).statPurchased, Is.False);
        Assert.That(progress.Saved.gold, Is.EqualTo(100));
    }

    [TestCase(10, 50, 1.5f, 60, 90, 62)]
    [TestCase(20, 100, 1.5f, 120, 180, 122)]
    [TestCase(30, 200, 2f, 340, 460, 342)]
    public void ShopPricesIncludeBothEndpointsAndRoundHalvesUp(int variance, int amount, float multiplier,
        int min, int max, int oneAboveMin)
    {
        var price = new ShopPrice { amount = amount, variance = variance };
        Assert.That(price.Roll(multiplier, new EdgeRandom(0)), Is.EqualTo(min));
        Assert.That(price.Roll(multiplier, new EdgeRandom(2 * variance)), Is.EqualTo(max));
        Assert.That(price.Roll(multiplier, new EdgeRandom(1)), Is.EqualTo(oneAboveMin));
    }

    [Test]
    public void RestoringAShopWithNoTablesCreatesOneTableAndStockAndReusesTheFailedCandidate()
    {
        var old = CreateProgress(_ => { });
        EnterGrowthContent(old, StartingLevels, StageContent.Shop, 35);
        bool fail = true;
        RunCheckpoint attempted = null;
        var progress = CreateProgress(candidate =>
        {
            attempted = candidate;
            if (fail) throw new IOException("Injected write error");
        }, shop: MakeShop());
        progress.Restore(old.Saved);
        var restored = progress.Saved;
        Assert.That(progress.NeedsShopPreparation, Is.True);
        Assert.Throws<IOException>(() => progress.PrepareRestoredShop());
        var candidate = attempted;
        Assert.That(progress.Saved, Is.SameAs(restored));
        Assert.That(progress.PrepareRestoredShop(), Is.False);
        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(progress.Saved, Is.SameAs(candidate));
        Assert.That(progress.NeedsShopPreparation, Is.False);
        Assert.That(progress.Saved.shopFloors, Has.Count.EqualTo(1));
        Assert.That(progress.GetShopStock(progress.Current.Content).weapons.Select(weapon => weapon.skillId).Distinct().Count(),
            Is.EqualTo(3));
    }

    [Test]
    public void ShopInstancesAreInvisibleToBattleRollAndHistoryUntilTheSameIdIsEarnedInBattle()
    {
        bool fail = false;
        RunCheckpoint attempted = null;
        var progress = CreateProgress(candidate =>
        {
            attempted = candidate;
            if (fail) throw new IOException("Injected write error");
        }, shop: MakeShop());
        Start(progress, destination: StageContent.Shop, initialGold: 100);
        var legacy = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(UnityEngine.JsonUtility.ToJson(progress.Saved));
        legacy.slots[0].source = SkillAcquisition.Legacy;
        legacy.slots[1].skillId = "SECOND";
        progress.Restore(legacy);
        Assert.That(progress.Enter(progress.Current.StageId, 1, 1), Is.True);
        Assert.That(progress.ApplyBattleResult(new BattleResult(progress.Current.Content, true, 35)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, progress.Current.Content), Is.True);
        Assert.That(progress.Enter(progress.Current.StageId, 2, 1), Is.True);
        var before = progress.Saved;
        var ticket = before.Ticket;
        var offer = progress.GetShopStock(ticket).weapons.First();
        Assert.That(progress.BuyShopWeapon(ticket, offer.skillId, offer.price + 1, 0), Is.False);
        Assert.That(progress.BuyShopWeapon(ticket, offer.skillId, offer.price, 29), Is.False);
        fail = true;
        Assert.Throws<IOException>(() => progress.BuyShopWeapon(ticket, offer.skillId, offer.price, 0));
        var failed = attempted;
        Assert.That(progress.Saved, Is.SameAs(before));
        Assert.That(progress.GetShopStock(ticket).weapons.First().sold, Is.False);
        Assert.That(progress.BuyShopWeapon(ticket, offer.skillId, offer.price, 0), Is.False);
        fail = false;
        Assert.That(progress.Retry(), Is.True);
        Assert.That(progress.Saved, Is.SameAs(failed));
        Assert.That(progress.GetShopStock(ticket).weapons.First().sold, Is.True);
        Assert.That(progress.BuyShopWeapon(ticket, offer.skillId, offer.price, 1), Is.False);
        Assert.That(progress.Saved.acquiredRewards, Is.EqualTo(new[] { "A" }));

        var subOffer = progress.GetShopStock(ticket).weapons[1];
        int subSlot = RunSkillData.SubIndex(0, 0);
        Assert.That(progress.BuyShopWeapon(ticket, subOffer.skillId, subOffer.price, subSlot), Is.True);
        var after = progress.Saved.RewardSnapshot();
        var rewardBefore = RollAll(before.RewardSnapshot());
        var rewardAfter = RollAll(after);
        Assert.That(rewardAfter.groups[0].choices, Is.EqualTo(rewardBefore.groups[0].choices));
        Assert.That(rewardAfter.groups[0].choices, Does.Contain(offer.skillId));
        Assert.That(rewardAfter.groups[0].choices, Does.Not.Contain("A"));

        after.pending = rewardAfter;
        NodeRewardRules.Select(after, offer.skillId, 1);
        NodeRewardRules.Complete(after);
        Assert.That(after.acquired, Does.Contain(offer.skillId));
        Assert.That(after.acquired, Does.Not.Contain(subOffer.skillId));

        NodeReward RollAll(RewardRun run) => NodeRewardRules.Roll(run, "next-battle",
            new GoldRule { id = "B", floor = 1, sequenceType = "battle_normal" }, run.hp,
            new[] { new WeaponRule { floor = 1, nodeType = 1, pool = "P", choices = 8 } },
            new[] { "A", "SECOND", "W1", "W2", "W3", "W4", "W5" }
                .Select(id => new WeaponCandidate { pool = "P", skill = id, weight = 1 }), new Random(123));
    }

    [Test]
    public void CatalogKeepsShopAliasesOutOfBattleDropsAndCopiesCarrotResources()
    {
        var reward = RewardCatalog.Load();
        var shop = ShopCatalog.Load();
        var progress = CreateProgress(_ => { }, shop: shop.CreateRules(GoldCatalog.Load(), new Random(1)));
        Start(progress, destination: StageContent.Shop);
        var floor = progress.Saved.shopFloors.Single();
        Assert.That(floor.table.Select(row => row.skillId), Is.EquivalentTo(reward.entries
            .Where(row => row.pool == "POOL_F1_BASE" && !row.needsUnlock).Select(row => row.skill)));
        Assert.That(floor.table.Sum(row => row.weight), Is.EqualTo(100).Within(1e-9));
        Assert.That(reward.entries.Any(row => row.skill.StartsWith("SK_SHOP_TMP_", StringComparison.Ordinal)), Is.False);

        const string aliasId = "SK_SHOP_TMP_F2_01";
        var catalog = reward.startingLoadout.Catalog;
        Assert.That(catalog.TryGetSkill(aliasId, out var alias), Is.True);
        Assert.That(catalog.TryGetSkill("SK_CARROT", out var carrot), Is.True);
        Assert.That(alias.DisplayName, Is.EqualTo("tmp_2층 기본 드랍_1"));
        Assert.That((alias.AttackPower, alias.InitialDurability, alias.LaneId, alias.MaxCooldownSec, alias.StaminaCost, alias.ProjectileId),
            Is.EqualTo((carrot.AttackPower, carrot.InitialDurability, carrot.LaneId, carrot.MaxCooldownSec, carrot.StaminaCost, carrot.ProjectileId)));
        Assert.That(reward.skillArt.TryGetResource(aliasId, out var aliasArt), Is.True);
        Assert.That(reward.skillArt.TryGetResource("SK_CARROT", out var carrotArt), Is.True);
        Assert.That((aliasArt.ProjectileSprite, aliasArt.SkillCastSoundId, aliasArt.SkillCastEffectId),
            Is.EqualTo((carrotArt.ProjectileSprite, carrotArt.SkillCastSoundId, carrotArt.SkillCastEffectId)));
    }

    [Test]
    public void ShopUnlocksAreSnapshottedAtStartAndTwoNodesShareOnlyTheFloorTable()
    {
        var graph = new Dictionary<(int row, int col), HashSet<(int row, int col)>>
        {
            [(1, 1)] = new() { (2, 1) },
            [(1, 2)] = new() { (2, 1) },
            [(2, 1)] = new()
        };
        var stage = new StageSaveData { stageId = Guid.NewGuid().ToString("N") };
        foreach (var point in graph.Keys)
            stage.content.Add(new StageSavedContent { row = point.row, col = point.col, type = StageContent.Shop });
        var candidates = new[]
        {
            new ShopCandidate { floor = 1, skillId = "UNLOCKED", rarity = ShopRarity.Rare, needsUnlock = true },
            new ShopCandidate { floor = 1, skillId = "LOCKED", rarity = ShopRarity.Legendary, needsUnlock = true },
            new ShopCandidate { floor = 1, skillId = "SK_RUSTYDAGGER", rarity = ShopRarity.Normal }
        };
        var prices = Enumerable.Repeat(new ShopPrice { amount = 10 }, 3).ToArray();
        var rules = new ShopRules(candidates, prices, prices, _ => 1, new Random(17));
        var progress = new RunProgress(_ => { }, snapshot => StageStartSelection.Restore(graph, snapshot),
            _ => 0, Pools.Find, catalog.ValidateEncounterMonster, catalog.GetMaxCharacterStatLevels, LoadCharacter, MaxGold, FixtureBattleGold, rules);
        var unlocks = new List<string> { "UNLOCKED" };
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        Assert.That(progress.Start("pc_hero", StartingLevels, 100, new[] { "SK_RUSTYDAGGER" },
            () => stage, theme, regions, unlockedSkills: unlocks), Is.True);
        unlocks.Add("LOCKED");
        Assert.That(progress.Saved.initialUnlocks, Is.EqualTo(new[] { "UNLOCKED" }));
        var table = progress.Saved.shopFloors.Single();
        Assert.That(table.table.Select(row => (row.skillId, row.weight)), Is.EqualTo(new[] { ("UNLOCKED", 100d) }));

        Assert.That(progress.Enter(stage.stageId, 1, 1), Is.True);
        var first = progress.Current.Content;
        var offer = progress.GetShopStock(first).weapons.Single();
        Assert.That(progress.BuyShopWeapon(first, offer.skillId, offer.price, RunSkillData.SubIndex(0, 0)), Is.False);
        Assert.That(progress.BuyShopWeapon(first, offer.skillId, offer.price, 0), Is.True);
        Assert.That(progress.Complete(RunPhase.Shop, first), Is.True);
        Assert.That(progress.Enter(stage.stageId, 2, 1), Is.True);
        var second = progress.Current.Content;
        Assert.That(progress.GetShopStock(second).weapons.Single().skillId, Is.EqualTo(offer.skillId));
        Assert.That(progress.GetShopStock(second).weapons.Single().sold, Is.False);
        Assert.That(progress.Saved.shops.Single(stock => stock.nodeId == first.NodeId).weapons.Single().sold, Is.True);
        Assert.That(progress.Saved.shopFloors.Single(), Is.SameAs(table));
    }

    [Test]
    public void ShopTableSplitsOddsEvenlyBetweenSourcePoolFloors()
    {
        var candidates = new List<ShopCandidate>();
        for (int floor = 1; floor <= 3; floor++)
            for (int source = 1; source <= floor; source++)
                for (int index = 0; index < source + 1; index++)
                    candidates.Add(new ShopCandidate { floor = floor, sourceFloor = source, skillId = $"F{floor}S{source}_{index}",
                        rarity = (ShopRarity)source });
        var prices = Enumerable.Repeat(new ShopPrice { amount = 10 }, 3).ToArray();
        var rules = new ShopRules(candidates.ToArray(), prices, prices, _ => 1, new Random(5));
        var noUnlocks = new List<string>();
        foreach (var (floor, share) in new[] { (1, 100d), (2, 50d), (3, 100d / 3) })
        {
            var table = rules.CreateFloor(floor, noUnlocks);
            Assert.That(table.table.Sum(row => row.weight), Is.EqualTo(100).Within(1e-9));
            var bySource = table.table.GroupBy(row => (int)row.rarity).ToDictionary(group => group.Key, group => group.Sum(row => row.weight));
            Assert.That(bySource.Keys, Is.EquivalentTo(Enumerable.Range(1, floor)));
            Assert.That(bySource.Values, Has.All.EqualTo(share).Within(1e-9));
        }
    }

    [Test]
    public void ShopWithNoWeaponCandidatesStillSellsStats()
    {
        var prices = Enumerable.Repeat(new ShopPrice { amount = 100 }, 3).ToArray();
        var rules = new ShopRules(Array.Empty<ShopCandidate>(), prices, prices, _ => 1, new Random(17));
        var progress = CreateProgress(_ => { }, shop: rules);
        EnterGrowthContent(progress, StartingLevels, StageContent.Shop, 35, initialGold: 100);
        var ticket = progress.Current.Content;
        Assert.That(progress.GetShopStock(ticket).weapons, Is.Empty);
        Assert.That(progress.BuyShopStat(ticket, CharacterStat.StaminaRegen, 100).Status,
            Is.EqualTo(StatLevelChangeStatus.Applied));
        Assert.That(progress.Saved.gold, Is.Zero);
    }

    private sealed class EdgeRandom : Random
    {
        private readonly int offset;
        public EdgeRandom(int offset) => this.offset = offset;
        public override int Next(int minValue, int maxValue) => Math.Min(minValue + offset, maxValue - 1);
    }

    private static ShopRules MakeShop(int statPrice = 100)
    {
        var rows = Enumerable.Range(1, 5).Select(index => new ShopCandidate
        {
            floor = 1, skillId = $"W{index}", rarity = (ShopRarity)Math.Max(1, index - 2)
        }).ToArray();
        return new ShopRules(rows, new[] { 10, 20, 30 }.Select(value => new ShopPrice { amount = value }).ToArray(),
            Enumerable.Repeat(new ShopPrice { amount = statPrice }, 3).ToArray(), _ => 1, new Random(123));
    }

    [Serializable]
    private sealed class LegacyCheckpoint
    {
        public int version = 1;
        public string runId;
        public int level = 1;
        public string characterId, themeId;
        public string[] regionIds;
        public List<StageSaveData> stages;
        public List<RunSavedSlot> slots;
        public RunPhase phase;
        public float hp, maxHp, maxStamina, staminaRegen;
        public int gold;
    }

    [Test]
    public void DeletingARunRemovesAllThreeFilesAndLeavesOtherRuns()
    {
        InTestStore((directory, store) =>
        {
            string runId = Guid.NewGuid().ToString("N");
            Assert.DoesNotThrow(() => store.Delete(runId));
            var paths = WriteSaveFiles(directory, runId);
            var other = WriteSaveFiles(directory, Guid.NewGuid().ToString("N"));

            store.Delete(runId);

            Assert.That(paths.Any(File.Exists), Is.False);
            Assert.That(other.All(File.Exists), Is.True);
            Assert.DoesNotThrow(() => store.Delete(runId));
            Assert.Throws<ArgumentException>(() => store.Delete("../outside"));
        });
    }

    // 파일 순서는 .tmp → .bak → 본 파일이며, 잠긴 파일에서 멈춥니다. 삭제 전 해금 확인(런 읽기)에서
    // 잠긴 파일을 만나면 그보다 앞서 아무것도 지우지 않고 멈출 수 있지만, 잠긴 파일과 그 뒤 파일은 항상 남습니다.
    [Test]
    public void DeleteFailureStopsBeforeLaterFilesAndCanBeRetried([Values(0, 1, 2)] int locked)
    {
        InTestStore((directory, store) =>
        {
            string runId = Guid.NewGuid().ToString("N");
            var paths = WriteSaveFiles(directory, runId);
            using (File.Open(paths[locked], FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Catch<IOException>(() => store.Delete(runId));
            for (int i = locked; i < paths.Length; i++)
                Assert.That(File.Exists(paths[i]), Is.True, paths[i]);

            store.Delete(runId);
            Assert.That(paths.Any(File.Exists), Is.False);
        });
    }

    [Test]
    public void DeletingABuildRunKeepsTheTestSaveWithTheSameId()
    {
        InTestStore((directory, store) =>
        {
            string runId = Guid.NewGuid().ToString("N");
            var build = WriteSaveFiles(directory, runId);
            var test = WriteSaveFiles(Path.Combine(directory, "Test"), runId);

            store.Delete(runId);
            Assert.That(build.Any(File.Exists), Is.False);
            Assert.That(test.All(File.Exists), Is.True);

            build = WriteSaveFiles(directory, runId);
            new RunSaveStore(RestoreStage, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster, RunMode.Test)
                .Delete(runId);
            Assert.That(test.Any(File.Exists), Is.False);
            Assert.That(build.All(File.Exists), Is.True);
        });
    }

    private static string[] WriteSaveFiles(string directory, string runId)
    {
        Directory.CreateDirectory(directory);
        var paths = new[] { ".json.tmp", ".json.bak", ".json" }
            .Select(suffix => Path.Combine(directory, runId + suffix)).ToArray();
        foreach (var path in paths) File.WriteAllText(path, "fixture");
        return paths;
    }

    private void InTestStore(Action<string, RunSaveStore> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "RunStore_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        try { test(directory, new RunSaveStore(RestoreStage, LoadCharacter, MaxGold, catalog.ValidateEncounterMonster)); }
        finally
        {
            RunSaveStore.TestDirectoryOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static (float hp, float maxHp, float maxStamina, float regen) Stats(RunData run) =>
        (run.Character.CurrentHp, run.Character.MaxHp, run.Character.MaxStamina, run.Character.StaminaRegenPerSec);

    private static void EnterGrowthContent(RunProgress progress, CharacterStatLevels levels, StageContent content, float hp,
        int initialGold = InitialGold)
    {
        Start(progress, levels, content, initialGold);
        var stage = progress.Current.StageId;
        Assert.That(progress.Enter(stage, 1, 1), Is.True);
        var battle = progress.BattleStart();
        Assert.That(progress.ApplyBattleResult(new BattleResult(battle.Ticket, true, hp)), Is.True);
        Assert.That(progress.Complete(RunPhase.Reward, battle.Ticket), Is.True);
        Assert.That(progress.Enter(stage, 2, 1), Is.True);
    }

    private CharacterData LoadCharacter(string id, CharacterStatLevels levels) => catalog.LoadRunCharacter(id, levels);

    private RunProgress CreateProgress(Action<RunCheckpoint> write, Func<int, int> next = null,
        Func<string, CharacterStatLevels, CharacterData> load = null,
        Func<int, StageContent, (string RuleId, int Amount)> roll = null, ShopRules shop = null) =>
        new(write, RestoreStage, next ?? (_ => 0), Pools.Find, catalog.ValidateEncounterMonster, catalog.GetMaxCharacterStatLevels, load ?? LoadCharacter,
            MaxGold, roll ?? FixtureBattleGold, shop);

    private static (string RuleId, int Amount) FixtureBattleGold(int floor, StageContent node) =>
        ($"fixture-{floor}-{node}", BattleRewardAmount);

    private static void Start(RunProgress progress, CharacterStatLevels? levels = null,
        StageContent destination = StageContent.Battle, int initialGold = InitialGold)
    {
        var stage = new StageSaveData { stageId = Guid.NewGuid().ToString("N") };
        foreach (var point in Graph.Keys)
            stage.content.Add(new StageSavedContent
            {
                row = point.row,
                col = point.col,
                type = point.row == 2 ? destination : StageContent.Battle
            });
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        Assert.That(progress.Start("pc_hero", levels ?? StartingLevels, initialGold, new[] { "A", "A" },
            () => stage, theme, regions), Is.True);
    }

    private static StageStartSelection RestoreStage(StageSaveData stage) => StageStartSelection.Restore(Graph, stage);

    private static readonly Dictionary<(int row, int col), HashSet<(int row, int col)>> Graph = new()
    {
        [(1, 1)] = new() { (2, 1) },
        [(1, 2)] = new() { (2, 1) },
        [(2, 1)] = new()
    };
}
