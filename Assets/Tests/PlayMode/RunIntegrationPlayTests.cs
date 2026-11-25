#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class RunIntegrationPlayTests
{
    private string directory;
    private UnityEngine.Random.State randomState;
    private static GameManager Manager => GameManager.Instance;
    private static BattleSessionInitializer Battle => Object.FindAnyObjectByType<BattleSessionInitializer>();
    private static Button Next => ButtonNamed("Next");
    private static ScrollRect MapScroll => GameObject.Find("MapScrollView").GetComponent<ScrollRect>();

    [SetUp]
    public void IsolateSaves()
    {
        directory = Path.Combine(Path.GetTempPath(), "RunIntegration_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = directory;
        randomState = UnityEngine.Random.state;
        UnityEngine.Random.InitState(4813);
    }

    [UnityTearDown]
    public IEnumerator CleanUp()
    {
        if (Manager != null) Object.Destroy(Manager.gameObject);
        yield return null;
        UnityEngine.Random.state = randomState;
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [UnityTest]
    public IEnumerator CorruptRunIsQuarantinedAndBothStartPathsRemainAvailable()
    {
        string runId = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, runId + ".json");
        File.WriteAllText(path, "damaged primary");
        File.WriteAllText(path + ".bak", "damaged backup");

        yield return Load(GameManager.Lobby);
        StringAssert.Contains("격리했습니다", GameObject.Find("Run Data").GetComponent<Text>().text);
        Assert.That(ButtonNamed("Resume Run").interactable, Is.False);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        var quarantined = Directory.GetFiles(Path.Combine(directory, "Corrupt"), runId + ".*", SearchOption.AllDirectories);
        Assert.That(quarantined.Select(File.ReadAllText), Is.EquivalentTo(new[] { "damaged primary", "damaged backup" }));

        Click(ButtonNamed("Battle Test Start"));
        Click(ButtonNamed("Enter Battle"));
        yield return WaitForScene(GameManager.Arena);
        var battle = Battle;
        battle.Character.State.SetCurrentHp(0);
        battle.Events.PublishDeath(battle.Character.UnitId);
        yield return WaitForScene(GameManager.Lobby);

        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(runId));
    }

    [UnityTest]
    public IEnumerator StartMapVictoryAndNextBattleCarryHpAndKeepSlotCooldownsIndependent()
    {
        yield return Load(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);

        var run = Manager.CurrentRun;
        Assert.That(run.Character.CharacterId, Is.EqualTo("pc_hero"));
        Assert.That(run.Level, Is.EqualTo(1));
        Assert.That(run.Floor, Is.EqualTo(1));
        var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Data/RewardCatalog.asset");
        CollectionAssert.AreEqual(catalog.NewRunWeapons(), run.Slots.Select(slot => slot.SkillId));
        Assert.That(run.Slots[0].InstanceId, Is.Not.EqualTo(run.Slots[2].InstanceId));
        var initial = Manager.GetStageSnapshot();
        var route = initial.routes.FirstOrDefault(item =>
            initial.content.Any(node => node.row == 2 && node.col == item.columns[1] && node.type == StageContent.Battle));
        Assert.That(route, Is.Not.Null, "The test seed needs adjacent battle nodes.");
        var start = FindNode(initial, 1, route.columns[0]);
        MapScroll.verticalNormalizedPosition = .12f;
        MapScroll.velocity = new Vector2(0f, 1000f);
        EnterNode(start);
        yield return WaitForScene(GameManager.Arena);

        var first = Battle;
        var firstTicket = Manager.CurrentRun.Content;
        Assert.That(first.Character.State.CurrentStamina, Is.EqualTo(run.Character.MaxStamina));
        var firstCooldown = first.CharacterSkills.GetRemainingCooldown(1);
        var thirdCooldown = first.CharacterSkills.GetRemainingCooldown(3);

        yield return new WaitUntil(() => first.CharacterSkills.GetRemainingCooldown(1) == 0f && first.CharacterSkills.GetRemainingCooldown(3) == 0f);
        Assert.That(first.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.Success));
        Assert.That(first.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0));
        Assert.That(first.CharacterSkills.GetRemainingCooldown(3), Is.Zero);
        Win(first, 29);
        first.Character.State.SetCurrentHp(0);
        first.Events.PublishDeath(first.Character.UnitId);
        Assert.That(first.TryUseCharacterSkill(3), Is.EqualTo(SkillUseResult.BattleInactive));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(firstTicket));

        var confirm = SkipReward();
        confirm.onClick.Invoke();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(run.StageId));
        var progress = Manager.GetStageSnapshot();
        CollectionAssert.AreEqual(initial.routes.Select(item => string.Join(",", item.columns)),
            progress.routes.Select(item => string.Join(",", item.columns)));
        Assert.That(progress.completed.Count, Is.EqualTo(1));
        Assert.That(Manager.CurrentRun.CompletedNodeIds, Is.EqualTo(new[] { firstTicket.NodeId }));
        Assert.That(progress.completed[0].col, Is.EqualTo(start.col));
        Assert.That(Manager.CurrentRun.Gold, Is.Zero);
        Assert.That(MapScroll.verticalNormalizedPosition, Is.EqualTo(.12f).Within(.001f));

        MapScroll.verticalNormalizedPosition = .25f;
        EnterNode(FindNode(progress, 2, route.columns[1]));
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Battle.Character.State.CurrentHp, Is.EqualTo(29));
        Assert.That(Battle.Character.State.CurrentStamina, Is.EqualTo(run.Character.MaxStamina));
        Assert.That(Battle.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(firstCooldown).Within(.15f));
        Assert.That(Battle.CharacterSkills.GetRemainingCooldown(3), Is.EqualTo(thirdCooldown).Within(.15f));
        Assert.That(Manager.CurrentRun.Content.SessionId, Is.Not.EqualTo(firstTicket.SessionId));
        Win(Battle, 23);
        SkipReward();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(MapScroll.verticalNormalizedPosition, Is.EqualTo(.25f).Within(.001f));
    }

    [UnityTest]
    public IEnumerator RestartReplaysOnlyPendingBattleAndRestoresSavedRewardWithoutACombatSession()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        MapScroll.verticalNormalizedPosition = .14f;
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        string enemy = Battle.Monster.UnitId;
        var ticket = Manager.CurrentRun.Content;
        Battle.Character.State.SetCurrentHp(11);
        Battle.Monster.State.SetCurrentHp(5);
        yield return Resume();
        yield return WaitForScene(GameManager.Arena);

        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(Battle.Monster.UnitId, Is.EqualTo(enemy));
        Assert.That(Battle.Monster.State.CurrentHp, Is.EqualTo(Battle.Monster.State.MaxHp));
        Assert.That(Battle.Character.State.CurrentHp, Is.EqualTo(fixture.hp));
        Assert.That(Battle.Character.State.CurrentStamina, Is.EqualTo(fixture.maxStamina));

        Win(Battle, 17);
        var store = MakeStore();
        var reward = store.Load(ticket.RunId).pendingReward;
        var card = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Single(button => button.name.StartsWith("골드 +"));
        Click(card);
        string skillId = reward.groups[0].choices[0];
        var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Data/RewardCatalog.asset");
        Click(ButtonNamed(catalog.entries.First(entry => entry.skill == skillId).displayName));
        Click(ButtonNamed("서브 1"));
        Click(ButtonNamed("1_2\n빈 슬롯"));
        Click(ButtonNamed("이 칸에 장착"));
        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Battle.Manager, Is.Null);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(17));
        var resumed = store.Load(ticket.RunId).pendingReward;
        CollectionAssert.AreEqual(reward.groups[0].choices, resumed.groups[0].choices);
        Assert.That(resumed.groups[0].selected, Is.EqualTo(skillId));
        Assert.That(resumed.nextGroup, Is.EqualTo(1));
        Assert.That(resumed.goldTaken, Is.True);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold + reward.gold));
        Click(ButtonNamed("수령 완료"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(store.Load(ticket.RunId).RewardSnapshot().At(RunSkillData.SubIndex(0, 0)), Is.EqualTo(skillId));
        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(1));
        Assert.That(MapScroll.verticalNormalizedPosition, Is.EqualTo(.14f).Within(.001f));
    }

    [UnityTest]
    public IEnumerator SaveFailureRetriesEntryAndSceneFailureRetriesOnlyTheLoad()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        string file = Path.Combine(directory, fixture.runId + ".json");
        string startingPayload = File.ReadAllText(file);

        using (File.Open(file + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            EnterNode(node);
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));
            Assert.That(File.ReadAllText(file), Is.EqualTo(startingPayload));
            Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("다시 시도"));
        }

        var originalApi = SceneManagerAPI.overrideAPI;
        var failingApi = new FailFirstArenaLoad();
        SceneManagerAPI.overrideAPI = failingApi;
        try
        {
            Click(Next);
            Assert.That(failingApi.Attempts, Is.EqualTo(1));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(GameManager.MapScene));
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Battle));
            var checkpoint = MakeStore().Load(fixture.runId);
            string committedPayload = File.ReadAllText(file);
            Assert.That(committedPayload, Is.Not.EqualTo(startingPayload));

            Click(Next);
            yield return WaitForScene(GameManager.Arena);
            Assert.That(failingApi.Attempts, Is.EqualTo(2));
            Assert.That(File.ReadAllText(file), Is.EqualTo(committedPayload));
            Assert.That(File.ReadAllText(file + ".bak"), Is.EqualTo(startingPayload));
            Assert.That(Manager.CurrentRun.Content, Is.EqualTo(checkpoint.Ticket));
            Assert.That(Battle.Monster.UnitId, Is.EqualTo(checkpoint.monsterId));
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            Assert.That(Battle.Monster.State.MaxHp, Is.EqualTo(catalog.LoadMonster(checkpoint.monsterId, 1).MaxHp));
        }
        finally { SceneManagerAPI.overrideAPI = originalApi; }
    }

    private sealed class FailFirstArenaLoad : SceneManagerAPI
    {
        public int Attempts { get; private set; }

        protected override AsyncOperation LoadSceneAsyncByNameOrIndex(string sceneName, int sceneBuildIndex,
            LoadSceneParameters parameters, bool mustCompleteNextFrame)
        {
            if (sceneName == GameManager.Arena && ++Attempts == 1)
                throw new IOException("Injected scene load error");
            return base.LoadSceneAsyncByNameOrIndex(sceneName, sceneBuildIndex, parameters, mustCompleteNextFrame);
        }
    }

    [UnityTest]
    public IEnumerator ShopResumesSameNodeAndStandaloneRewardCompletesOnce()
    {
        var (fixture, node) = SeedMap(1, StageContent.Shop);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        var ticket = Manager.CurrentRun.Content;
        yield return Resume();
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        var shopNext = Next;
        Click(shopNext);
        shopNext.onClick.Invoke();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row));
        Assert.That(Manager.CurrentRun.Gold, Is.Zero);

        yield return Load(GameManager.RewardScene);
        var panel = Object.FindAnyObjectByType<RunPrototypePanel>();
        var rewardNext = Next;
        int completions = 0;
        panel.CompletionRequested += () => completions++;
        Click(rewardNext);
        rewardNext.onClick.Invoke();
        Assert.That(completions, Is.EqualTo(1));
        Assert.That(panel.IsComplete, Is.True);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));
    }

    [UnityTest] public IEnumerator FloorOneBossWaitsForConfirmation() => WinBoss(1);
    [UnityTest] public IEnumerator FloorTwoBossWaitsForConfirmation() => WinBoss(2);
    [UnityTest] public IEnumerator FloorThreeBossEndsInSuccess() => WinBoss(3);

    private static IEnumerator WinBoss(int floor)
    {
        var (fixture, node) = SeedMap(floor, StageContent.Boss);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.Content.NodeType, Is.EqualTo(StageContent.Boss));
        Win(Battle, 19);
        if (floor < RunStageRules.FloorCount)
        {
            Assert.That(Object.FindAnyObjectByType<RunRewardPopup>(), Is.Not.Null);
            SkipReward();
        }
        else
        {
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Ended));
            Assert.That(Object.FindAnyObjectByType<RewardSelectionView>(), Is.Null);
        }
        yield return WaitForScene(GameManager.Intermission);
        Assert.That(Manager.GetStageSnapshot().completed.Last().row, Is.EqualTo(9));
        Assert.That(Manager.CurrentRun.Floor, Is.EqualTo(floor));

        if (floor == RunStageRules.FloorCount)
        {
            Assert.That(Manager.CurrentRun.Outcome, Is.EqualTo(RunOutcome.Success));
            Click(Next);
            yield return WaitForScene(GameManager.Main);
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Main));
            yield break;
        }

        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.NextFloor));
        Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("진입"));
        Click(Next);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Floor, Is.EqualTo(floor + 1));
        Assert.That(Manager.CurrentRun.RegionId, Is.EqualTo(fixture.regionIds[floor]));
        Assert.That(Manager.CurrentRun.StageId, Is.Not.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(19));
        Assert.That(Manager.GetStageSnapshot().completed, Is.Empty);
        Assert.That(RunCheckpoint.NodeId(Manager.CurrentRun.StageId, 9, 0),
            Is.Not.EqualTo(RunCheckpoint.NodeId(fixture.Stage.stageId, 9, 0)));
    }

    [UnityTest]
    public IEnumerator BothCombatantsDownIsDefeatRegardlessOfNotificationOrder([Values] bool monsterFirst)
    {
        var (_, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        var battle = Battle;
        battle.Character.State.SetCurrentHp(0);
        battle.Monster.State.SetCurrentHp(0);
        battle.Events.PublishDeath(monsterFirst ? battle.Monster.UnitId : battle.Character.UnitId);
        battle.Events.PublishDeath(monsterFirst ? battle.Character.UnitId : battle.Monster.UnitId);
        yield return WaitForScene(GameManager.Intermission);
        Assert.That(Manager.CurrentRun.Outcome, Is.EqualTo(RunOutcome.Defeat));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.Zero);
        Assert.That(GameObject.Find("Run Message").GetComponent<Text>().text, Is.EqualTo("런 패배"));
        Click(Next);
        yield return WaitForScene(GameManager.Main);
        Click(Next);
        yield return WaitForScene(GameManager.Lobby);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        Assert.That(ButtonNamed("Resume Run").interactable, Is.False);
    }

    [UnityTest]
    public IEnumerator EventTestResumesAndNextCompletesTheSameNodeOnce()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        var ticket = Manager.CurrentRun.Content;
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));

        yield return Resume();
        yield return WaitForScene(GameManager.EventScene);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        var next = Next;
        Assert.That(next.GetComponentInChildren<Text>().text, Is.EqualTo("다음"));
        Click(next);
        next.onClick.Invoke();
        yield return WaitForScene(GameManager.MapScene);

        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(fixture.hp));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold));
    }

    [UnityTest]
    public IEnumerator EventNodeRemainsPendingUntilItsOwnSessionCompletes()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        RunContentTicket? eventEntry = null;
        Manager.EventEntryRequested += ticket => eventEntry = ticket;
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        Assert.That(GameObject.Find("Next"), Is.Null);
        Assert.That(eventEntry.HasValue, Is.True);
        var entry = eventEntry.Value;
        Assert.That(entry.NodeType, Is.EqualTo(StageContent.Event));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));
        Manager.CompleteEvent(new RunContentTicket(entry.RunId, "previous", entry.NodeId, StageContent.Event));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Event));
        Manager.CompleteEvent(entry);
        Manager.CompleteEvent(entry);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row));
    }

    private static Button SkipReward()
    {
        Click(ButtonNamed("넘기기"));
        var confirm = ButtonNamed("넘기기 확인");
        Click(confirm);
        return confirm;
    }

    private static void Win(BattleSessionInitializer session, float hp)
    {
        session.Character.State.SetCurrentHp(hp);
        session.Monster.State.SetCurrentHp(0);
        session.Events.PublishDeath(session.Monster.UnitId);
    }

    private static (RunCheckpoint checkpoint, StageSavedContent target) SeedMap(int floor, StageContent type)
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var prepare = (Func<TextAsset, StageSaveData>)generator.GetMethod("PrepareRunStage", BindingFlags.Public | BindingFlags.Static)
            .CreateDelegate(typeof(Func<TextAsset, StageSaveData>));
        var fallback = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv");
        var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
        var loadout = AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>("Assets/Data/Generated/SampleCharacterSkillLoadout.asset");
        var hero = catalog.LoadCharacter("pc_hero", 1, 42);
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        var checkpoint = new RunCheckpoint
        {
            runId = Guid.NewGuid().ToString("N"),
            characterId = hero.CharacterId,
            level = 1,
            hp = hero.CurrentHp,
            maxHp = hero.MaxHp,
            maxStamina = hero.MaxStamina,
            staminaRegen = hero.StaminaRegenPerSec,
            themeId = theme,
            regionIds = regions
        };
        for (int slotId = 1; slotId <= loadout.SlotCount; slotId++)
            checkpoint.slots.Add(new RunSavedSlot { skillId = loadout.GetSkillId(slotId), instanceId = slotId });
        StageSavedContent target = null;
        for (int index = 1; index <= floor; index++)
        {
            var stage = prepare(fallback);
            stage.themeId = theme;
            stage.layer = index;
            checkpoint.stages.Add(stage);
            var route = stage.routes[0].columns;
            if (index != floor)
            {
                MarkPrefix(stage, route, route.Length);
                stage.completed.Add(new StageSavedCoordinate(9, 0));
                continue;
            }
            target = type == StageContent.Boss ? FindNode(stage, 9, 0) :
                Enumerable.Range(1, route.Length).Select(row => FindNode(stage, row, route[row - 1]))
                    .First(node => node.type == type);
            MarkPrefix(stage, route, target.row - 1);
        }

        var restore = StageRestore();
        RunProgress.Validate(checkpoint, restore);
        new RunSaveStore(restore).Save(checkpoint);
        return (checkpoint, target);
    }

    private static RunSaveStore MakeStore() => new(StageRestore());

    private static Func<StageSaveData, StageStartSelection> StageRestore()
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        return (Func<StageSaveData, StageStartSelection>)generator.GetMethod("RestoreRunStage", BindingFlags.Public | BindingFlags.Static)
            .CreateDelegate(typeof(Func<StageSaveData, StageStartSelection>));
    }

    private static void MarkPrefix(StageSaveData stage, int[] route, int count)
    {
        for (int i = 0; i < count; i++) stage.completed.Add(new StageSavedCoordinate(i + 1, route[i]));
    }

    private static StageSavedContent FindNode(StageSaveData stage, int row, int col) =>
        stage.content.Single(node => node.row == row && node.col == col);

    private static void EnterNode(StageSavedContent node)
    {
        string name = node.row == 1 ? $"StartNode_R1_C{node.col}" :
            node.row == 9 ? "Boss_R9" : $"Node_R{node.row}_C{node.col}_{node.type}";
        Click(ButtonNamed(name));
        Click(ButtonNamed("ConfirmMove"));
    }

    private static Button ButtonNamed(string name)
    {
        var go = GameObject.Find(name);
        Assert.That(go, Is.Not.Null, name);
        return go.GetComponent<Button>();
    }

    private static void Click(Button button)
    {
        Assert.That(button.interactable, Is.True, button.name);
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
    }

    private static IEnumerator Resume()
    {
        if (Manager != null) Object.Destroy(Manager.gameObject);
        yield return null;
        yield return Load(GameManager.Lobby);
        Click(ButtonNamed("Resume Run"));
    }

    private static IEnumerator Load(string scene)
    {
        yield return SceneManager.LoadSceneAsync(scene);
        yield return null;
    }

    private static IEnumerator WaitForScene(string scene)
    {
        float deadline = Time.realtimeSinceStartup + 15;
        while (SceneManager.GetActiveScene().name != scene)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + scene);
            yield return null;
        }
        yield return null;
    }
}
#endif
