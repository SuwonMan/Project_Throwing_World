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
    public IEnumerator UnsupportedRunOffersNewRunAndKeepsTheOriginalFile()
    {
        var runId = Guid.NewGuid().ToString("N");
        string path = Path.Combine(directory, runId + ".json");
        new AtomicCheckpoint<RunCheckpoint>(path, _ => { }).Save(new RunCheckpoint { version = 1, runId = runId });
        string original = File.ReadAllText(path);

        yield return Load(GameManager.Lobby);
        StringAssert.Contains("지원하지 않는 런 저장 버전(1)", Manager.RunLoadMessage);
        StringAssert.Contains("새 런을 시작하세요", GameObject.Find("Run Data").GetComponent<Text>().text);
        Assert.That(ButtonNamed("Resume Run").interactable, Is.False);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        Assert.That(Manager.CanRetryRunLoad, Is.False);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(runId));
        Assert.That(MakeStore().LoadLatest().version, Is.EqualTo(RunCheckpoint.CurrentVersion));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
    }

    [UnityTest]
    public IEnumerator BothStartPathsUseMixedCatalogInitialLevelsAndResumeKeepsTheSavedLevels()
    {
        yield return Load(GameManager.Lobby);
        var custom = Object.Instantiate(LoadCatalog());
        try
        {
            var catalogData = new SerializedObject(custom);
            var hero = catalogData.FindProperty("charactors").GetArrayElementAtIndex(0);
            Assert.That(hero.FindPropertyRelative("id").stringValue, Is.EqualTo("pc_hero"));
            hero.FindPropertyRelative("initialMaxStaminaLevel").intValue = 2;
            hero.FindPropertyRelative("initialStaminaRegenLevel").intValue = 3;
            catalogData.ApplyModifiedPropertiesWithoutUndo();

            var view = new SerializedObject(Object.FindAnyObjectByType<RunTestView>());
            view.FindProperty("catalog").objectReferenceValue = custom;
            view.ApplyModifiedPropertiesWithoutUndo();
            var panel = (RunPrototypePanel)view.FindProperty("prototypePanel").objectReferenceValue;
            Manager.ConfigureRun(custom, PrepareStage, StageRestore(), panel, useTestContentScenes: true);

            Click(ButtonNamed("Battle Test Start"));
            AssertMixedStart(Manager.CurrentRun);
            Click(ButtonNamed("Run Start"));
            yield return WaitForScene(GameManager.MapScene);
            AssertMixedStart(Manager.CurrentRun);
            var runId = Manager.CurrentRun.RunId;

            // The reloaded lobby uses the original catalog and its different initial levels.
            yield return Resume();
            yield return WaitForScene(GameManager.MapScene);
            Assert.That(Manager.CurrentRun.RunId, Is.EqualTo(runId));
            AssertMixedStart(Manager.CurrentRun);

            var stage = Manager.GetStageSnapshot();
            EnterNode(FindNode(stage, 1, stage.routes[0].columns[0]));
            yield return WaitForScene(GameManager.Arena);
            Assert.That(Battle.Character.State.CurrentHp, Is.EqualTo(50f));
            Assert.That(Battle.Character.State.MaxStamina, Is.EqualTo(60f));
            Assert.That(Battle.Character.State.CurrentStamina, Is.EqualTo(60f));
            Assert.That(Battle.Character.State.StaminaRegenPerSec, Is.EqualTo(14f));
        }
        finally { Object.Destroy(custom); }

        static void AssertMixedStart(RunData run)
        {
            Assert.That(run.StatLevels, Is.EqualTo(new CharacterStatLevels(1, 2, 3)));
            Assert.That(run.Character.MaxHp, Is.EqualTo(50f));
            Assert.That(run.Character.CurrentHp, Is.EqualTo(50f));
            Assert.That(run.Character.MaxStamina, Is.EqualTo(60f));
            Assert.That(run.Character.StaminaRegenPerSec, Is.EqualTo(14f));
        }
    }

    [UnityTest]
    public IEnumerator CleanContentScenesNotifyTheirControllerAndCompleteWithTheCurrentTicket(
        [Values(StageContent.Shop, StageContent.Event)] StageContent kind)
    {
        var (fixture, node) = SeedMap(1, kind);
        yield return Load(GameManager.Lobby);
        var manager = Manager;
        manager.ConfigureRun(LoadCatalog(), PrepareStage, StageRestore(), null);
        manager.ResumeFullRun();
        yield return WaitForScene(GameManager.MapScene);

        bool shop = kind == StageContent.Shop;
        RunContentTicket? entered = null;
        if (shop) manager.ShopEntryRequested += ticket => entered = ticket;
        else manager.EventEntryRequested += ticket => entered = ticket;
        EnterNode(node);
        var sceneName = shop ? GameManager.ShopScene : GameManager.EventScene;
        yield return WaitForScene(sceneName);

        Assert.That(entered.HasValue, Is.True);
        var active = manager.CurrentRun;
        var ticket = entered.Value;
        var firstScene = SceneManager.GetActiveScene();
        Assert.That(ticket, Is.EqualTo(active.Content));
        Assert.That(ticket.NodeType, Is.EqualTo(kind));
        Assert.That(RunPrototypePanel.Find(SceneManager.GetActiveScene()), Is.Null);
        Assert.That(GameObject.Find("Run Stat Test"), Is.Null);
        Assert.That(GameObject.Find("Next"), Is.Null);
        Assert.That(Object.FindFirstObjectByType<EventSystem>(), Is.Not.Null);
        Assert.That(Object.FindFirstObjectByType<Canvas>(), Is.Not.Null);

        Assert.That(manager.ChangeStatLevel(ticket, firstScene, CharacterStat.MaxHp, 1).Status, Is.EqualTo(StatLevelChangeStatus.Applied));
        var expectedHp = shop ? 67f : 42f;
        Assert.That((manager.CurrentRun.Character.CurrentHp, manager.CurrentRun.Character.MaxHp),
            Is.EqualTo((expectedHp, 75f)));
        var saved = MakeStore().Load(fixture.runId);
        Assert.That((saved.hp, saved.maxHp), Is.EqualTo((expectedHp, 75f)));

        entered = null;
        manager.ResumeFullRun();
        yield return WaitForScene(sceneName, firstScene);
        var reopened = SceneManager.GetActiveScene();
        Assert.That(entered, Is.EqualTo(ticket));
        var path = Path.Combine(directory, fixture.runId + ".json");
        var primary = File.ReadAllText(path);
        var backup = File.ReadAllText(path + ".bak");
        var before = manager.CurrentRun;
        int notifications = 0;
        manager.RunStatsChanged += _ => notifications++;
        var previousNode = new RunContentTicket(ticket.RunId, ticket.SessionId, before.CompletedNodeIds.Last(), ticket.NodeType);
        Assert.That(manager.ChangeStatLevel(previousNode, reopened, CharacterStat.MaxHp, 1).Status,
            Is.EqualTo(StatLevelChangeStatus.InvalidContent));
        Assert.That(manager.ChangeStatLevel(ticket, firstScene, CharacterStat.MaxHp, 1).Status,
            Is.EqualTo(StatLevelChangeStatus.InvalidContent));
        Assert.That(manager.CurrentRun, Is.SameAs(before));
        Assert.That(notifications, Is.Zero);
        Assert.That(File.ReadAllText(path), Is.EqualTo(primary));
        Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo(backup));

        var previous = new RunContentTicket(ticket.RunId, "previous", ticket.NodeId, ticket.NodeType);
        if (shop) manager.CompleteShop(previous);
        else manager.CompleteEvent(previous);
        Assert.That(manager.CurrentRun.Content, Is.EqualTo(ticket));
        if (shop) manager.CompleteShop(ticket);
        else manager.CompleteEvent(ticket);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
    }

    [UnityTest]
    public IEnumerator MissingContentControllerOffersRecoveryWithoutChangingTheCheckpoint(
        [Values(StageContent.Shop, StageContent.Event)] StageContent kind)
    {
        var (fixture, node) = SeedMap(1, kind);
        var path = Path.Combine(directory, fixture.runId + ".json");
        var mapSave = File.ReadAllText(path);
        bool shop = kind == StageContent.Shop;
        var sceneName = shop ? GameManager.ShopScene : GameManager.EventScene;
        yield return Load(GameManager.Lobby);
        UseActualContentScenes();
        Manager.ResumeFullRun();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(sceneName);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(File.ReadAllText(path), Is.EqualTo(mapSave));
        Assert.That(File.Exists(path + ".bak"), Is.False);
        Assert.That(Manager.CanChangeStatLevels, Is.False);
        StringAssert.Contains(sceneName, StatText("Run Message"));
        Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("다시 시도"));
        var firstScene = SceneManager.GetActiveScene();
        Click(Next);
        yield return WaitForScene(sceneName, firstScene);
        Assert.That(File.ReadAllText(path), Is.EqualTo(mapSave));
        Assert.That(ButtonNamed("Secondary").GetComponentInChildren<Text>().text, Is.EqualTo("지도로"));
        Click(ButtonNamed("Secondary"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));

        // Seed a checkpoint from a run that could previously enter this content.
        var progress = new RunProgress(MakeStore().Save, StageRestore(), _ => 0,
            LoadCatalog().GetMaxCharacterStatLevels, LoadCharacter);
        progress.Restore(fixture);
        Assert.That(progress.Enter(fixture.Stage.stageId, node.row, node.col), Is.True);
        var contentSave = File.ReadAllText(path);

        yield return Load(GameManager.Lobby);
        UseActualContentScenes();
        Manager.ResumeFullRun();
        yield return WaitForScene(sceneName);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(progress.Saved.Ticket));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));
        Assert.That(File.ReadAllText(path), Is.EqualTo(contentSave));
        Assert.That(ButtonNamed("Secondary").GetComponentInChildren<Text>().text, Is.EqualTo("메인으로"));
        Click(ButtonNamed("Secondary"));
        yield return WaitForScene(GameManager.Main);
        Assert.That(File.ReadAllText(path), Is.EqualTo(contentSave));
        Click(Next);
        yield return WaitForScene(GameManager.Lobby);
        UseActualContentScenes();
        Manager.ResumeFullRun();
        yield return WaitForScene(sceneName);

        RunContentTicket? entered = null;
        if (shop) Manager.ShopEntryRequested += ticket => entered = ticket;
        else Manager.EventEntryRequested += ticket => entered = ticket;
        var failedScene = SceneManager.GetActiveScene();
        Click(Next);
        yield return WaitForScene(sceneName, failedScene);
        Assert.That(entered, Is.EqualTo(progress.Saved.Ticket));
        Assert.That(File.ReadAllText(path), Is.EqualTo(contentSave));
        if (shop) Manager.CompleteShop(entered.Value);
        else Manager.CompleteEvent(entered.Value);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(progress.Saved.Ticket.NodeId));
    }

    [UnityTest]
    public IEnumerator ShopGrowthSaveRetryKeepsTheContentSessionAndNotifiesOnlyOnCommit()
    {
        var (fixture, node) = SeedMap(1, StageContent.Shop);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopTestScene);
        var before = Manager.CurrentRun;
        var scene = SceneManager.GetActiveScene();
        int notifications = 0;
        Manager.RunStatsChanged += _ => notifications++;
        string path = Path.Combine(directory, fixture.runId + ".json");
        string original = File.ReadAllText(path);
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Click(StatButton(CharacterStat.MaxStamina, +1));
            StringAssert.Contains("Save failed", StatText("Run Stat Result"));
            Assert.That(StatButton(CharacterStat.MaxStamina, +1).interactable, Is.False);
            StatButton(CharacterStat.MaxStamina, +1).onClick.Invoke();
            Assert.That(Manager.CurrentRun, Is.SameAs(before));
            Assert.That(notifications, Is.Zero);
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
            Assert.That(Manager.ChangeStatLevel(before.Content, scene, CharacterStat.MaxStamina, 1).Status,
                Is.EqualTo(StatLevelChangeStatus.SavePending));
        }

        Manager.Retry();
        yield return null;
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(before.Content));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(before.Character.CurrentHp));
        Assert.That(Manager.CurrentRun.Character.MaxStamina, Is.EqualTo(60f));
        Assert.That(Manager.CurrentRun.StatLevels, Is.EqualTo(new CharacterStatLevels(1, 2, 1)));
        StringAssert.Contains("Applied", StatText("Run Stat Result"));
        Assert.That(notifications, Is.EqualTo(1));
        Assert.That(Manager.ChangeStatLevel(before.Content, scene, CharacterStat.MaxStamina, 0).Status,
            Is.EqualTo(StatLevelChangeStatus.ZeroDelta));
        Assert.That(notifications, Is.EqualTo(1));
        Assert.That(MakeStore().Load(fixture.runId).StatLevels, Is.EqualTo(Manager.CurrentRun.StatLevels));

        yield return Resume();
        yield return WaitForScene(GameManager.ShopTestScene);
        Assert.That(Manager.CurrentRun.StatLevels, Is.EqualTo(new CharacterStatLevels(1, 2, 1)));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(before.Content));
        StringAssert.Contains("Max stamina  Lv. 2 / 5    60", StatText("Run Stat MaxStamina"));
    }

    [UnityTest]
    public IEnumerator NewRunGrowthButtonsFeedTwoBattlesAndRestoreDamageAndProgress()
    {
        yield return Load(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        var initial = Manager.CurrentRun;
        var stage = Manager.GetStageSnapshot();
        var boss = FindNode(stage, 9, 0);
        var route = stage.routes
            .Select(r => r.columns.Select((column, index) => FindNode(stage, index + 1, column)).Append(boss).ToArray())
            .First(nodes => nodes.SkipWhile(IsBattle).Skip(1).Count(IsBattle) >= 2);
        var grown = new CharacterStatLevels(2, 3, 4);
        bool changed = false;
        float postGrowthHp = 42f;
        int grownBattles = 0;
        foreach (var node in route)
        {
            EnterNode(node);
            if (!IsBattle(node))
            {
                yield return WaitForScene(node.type == StageContent.Shop ? GameManager.ShopTestScene : GameManager.EventTestScene);
                StringAssert.Contains($"Phase: {node.type}", StatText("Run Stat Summary"));
                if (!changed)
                {
                    var increaseHp = StatButton(CharacterStat.MaxHp, +1);
                    Assert.That(StatButton(CharacterStat.MaxHp, -1).interactable, Is.False);
                    AssertGrowthLayout(increaseHp);
                    Click(increaseHp);
                    postGrowthHp = node.type == StageContent.Shop ? 67f : 42f;
                    AssertStats(Manager.CurrentRun, new CharacterStatLevels(2, 1, 1), postGrowthHp, 75f, 50f, 10f);

                    var increaseStamina = StatButton(CharacterStat.MaxStamina, +1);
                    for (int i = 0; i < 4; i++) Click(increaseStamina);
                    Assert.That(increaseStamina.interactable, Is.False);
                    increaseStamina.onClick.Invoke();
                    AssertStats(Manager.CurrentRun, new CharacterStatLevels(2, 5, 1), postGrowthHp, 75f, 90f, 10f);
                    Assert.That(Manager.ChangeStatLevel(Manager.CurrentRun.Content, SceneManager.GetActiveScene(), CharacterStat.MaxStamina, 1).Status,
                        Is.EqualTo(StatLevelChangeStatus.AtMaximum));
                    Click(StatButton(CharacterStat.MaxStamina, -1));
                    Click(StatButton(CharacterStat.MaxStamina, -1));
                    for (int i = 0; i < 3; i++) Click(StatButton(CharacterStat.StaminaRegen, +1));
                    AssertStats(Manager.CurrentRun, grown, postGrowthHp, 75f, 70f, 16f);
                    StringAssert.Contains("Max HP  Lv. 2 / 5    75", StatText("Run Stat MaxHp"));
                    StringAssert.Contains("Max stamina  Lv. 3 / 5    70", StatText("Run Stat MaxStamina"));
                    StringAssert.Contains("Stamina regen  Lv. 4 / 5    16/s", StatText("Run Stat StaminaRegen"));
                    Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(initial.Gold));
                    changed = true;
                }
                Click(Next);
                yield return WaitForScene(GameManager.MapScene);
                continue;
            }

            yield return WaitForScene(GameManager.Arena);
            if (!changed)
            {
                Win(Battle, 42f);
                Click(Next);
                yield return WaitForScene(GameManager.MapScene);
                continue;
            }

            var expectedHp = grownBattles == 0 ? postGrowthHp : 31f;
            var player = Battle.Character.State;
            Assert.That((player.CurrentHp, player.MaxHp, player.CurrentStamina, player.MaxStamina, player.StaminaRegenPerSec),
                Is.EqualTo((expectedHp, 75f, 70f, 70f, 16f)));
            Assert.That(Manager.ChangeStatLevel(Manager.CurrentRun.Content, SceneManager.GetActiveScene(), CharacterStat.MaxHp, 1).Status,
                Is.EqualTo(StatLevelChangeStatus.InvalidPhase));
            if (grownBattles++ == 1) break;

            Win(Battle, 31f);
            AssertStats(Manager.CurrentRun, grown, 31f, 75f, 70f, 16f);
            Assert.That(GameObject.Find("Run Stat Test"), Is.Null);
            Click(Next);
            yield return WaitForScene(GameManager.MapScene);
            var completed = Manager.CurrentRun.CompletedNodeIds;
            yield return Resume();
            yield return WaitForScene(GameManager.MapScene);
            Assert.That(Manager.CurrentRun.CompletedNodeIds, Is.EqualTo(completed));
            AssertStats(Manager.CurrentRun, grown, 31f, 75f, 70f, 16f);
        }
        Assert.That(grownBattles, Is.EqualTo(2));
        Assert.That(Manager.CurrentRun.Slots.Select(slot => slot.InstanceId),
            Is.EqualTo(initial.Slots.Select(slot => slot.InstanceId)));

        Battle.Character.State.SetCurrentHp(0);
        Battle.Events.PublishDeath(Battle.Character.UnitId);
        yield return WaitForScene(GameManager.Intermission);
        Click(Next);
        yield return WaitForScene(GameManager.Main);
        Click(Next);
        yield return WaitForScene(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(initial.RunId));
        AssertStats(Manager.CurrentRun, initial.StatLevels, 50f, 50f, 50f, 10f);
    }

    private static bool IsBattle(StageSavedContent node) => node.type is StageContent.Battle or StageContent.Boss;

    private static void AssertStats(RunData run, CharacterStatLevels levels, float hp, float maxHp, float stamina, float regen)
    {
        Assert.That(run.StatLevels, Is.EqualTo(levels));
        Assert.That((run.Character.CurrentHp, run.Character.MaxHp, run.Character.MaxStamina, run.Character.StaminaRegenPerSec),
            Is.EqualTo((hp, maxHp, stamina, regen)));
    }

    private static Button StatButton(CharacterStat stat, int delta) => ButtonNamed($"Run Stat {stat} {(delta > 0 ? "+1" : "-1")}");
    private static string StatText(string name) => GameObject.Find(name).GetComponent<Text>().text;

    private static void AssertGrowthLayout(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var panel = (RectTransform)GameObject.Find("Run Stat Test").transform;
        var corners = new Vector3[4];
        var nextCorners = new Vector3[4];
        panel.GetWorldCorners(corners);
        ((RectTransform)Next.transform).GetWorldCorners(nextCorners);
        Assert.That(corners[0].y, Is.GreaterThan(nextCorners[2].y), "Growth controls cover the continue button.");
        foreach (var label in panel.GetComponentsInChildren<Text>())
        {
            var rectSize = label.rectTransform.rect.size;
            var settings = label.GetGenerationSettings(rectSize);
            var clipped = new TextGenerator();
            Assert.That(clipped.Populate(label.text, settings), Is.True, label.name);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            var full = new TextGenerator();
            Assert.That(full.Populate(label.text, settings), Is.True, label.name);
            Assert.That(clipped.characterCountVisible, Is.EqualTo(full.characterCountVisible), label.name);
        }
        var rect = (RectTransform)button.transform;
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
        };
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.That(hits[0].gameObject, Is.SameAs(button.gameObject));
    }

    [UnityTest]
    public IEnumerator StartMapVictoryAndNextBattleCarryHpAndKeepDuplicateCooldownsIndependent()
    {
        yield return Load(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);

        var run = Manager.CurrentRun;
        Assert.That(run.Character.CharacterId, Is.EqualTo("pc_hero"));
        Assert.That(run.StatLevels, Is.EqualTo(LoadCatalog().GetInitialCharacterStatLevels("pc_hero")));
        Assert.That(run.Floor, Is.EqualTo(1));
        Assert.That(run.Slots[0].SkillId, Is.EqualTo(run.Slots[2].SkillId));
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
        Assert.That(first.CharacterSkills.GetRemainingCooldown(1),
            Is.EqualTo(first.CharacterSkills.GetRemainingCooldown(3)).Within(.01f));

        yield return new WaitUntil(() => first.CharacterSkills.GetRemainingCooldown(1) == 0f);
        Assert.That(first.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.Success));
        Assert.That(first.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0));
        Assert.That(first.CharacterSkills.GetRemainingCooldown(3), Is.Zero);
        Win(first, 29);
        first.Character.State.SetCurrentHp(0);
        first.Events.PublishDeath(first.Character.UnitId);
        Assert.That(first.TryUseCharacterSkill(3), Is.EqualTo(SkillUseResult.BattleInactive));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(firstTicket));

        var next = Next;
        Click(next);
        next.onClick.Invoke();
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
        Assert.That(Battle.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(1.3f));
        Assert.That(Battle.CharacterSkills.GetRemainingCooldown(3), Is.GreaterThan(1.3f));
        Assert.That(Manager.CurrentRun.Content.SessionId, Is.Not.EqualTo(firstTicket.SessionId));
        Win(Battle, 23);
        Click(Next);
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
        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Battle.Manager, Is.Null);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(17));
        Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("다음"));
        Click(Next);
        yield return WaitForScene(GameManager.MapScene);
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
        yield return WaitForScene(GameManager.ShopTestScene);
        var ticket = Manager.CurrentRun.Content;
        yield return Resume();
        yield return WaitForScene(GameManager.ShopTestScene);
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
        Click(Next);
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
        yield return WaitForScene(GameManager.EventTestScene);
        var ticket = Manager.CurrentRun.Content;
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));
        StringAssert.Contains("Phase: Event", StatText("Run Stat Summary"));
        Click(StatButton(CharacterStat.StaminaRegen, +1));
        StringAssert.Contains("Stamina regen  Lv. 2 / 5    12/s", StatText("Run Stat StaminaRegen"));
        Assert.That(Manager.CurrentRun.Character.StaminaRegenPerSec, Is.EqualTo(12f));

        yield return Resume();
        yield return WaitForScene(GameManager.EventTestScene);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        StringAssert.Contains("Stamina regen  Lv. 2 / 5    12/s", StatText("Run Stat StaminaRegen"));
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
        yield return WaitForScene(GameManager.EventTestScene);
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

    private static void Win(BattleSessionInitializer session, float hp)
    {
        session.Character.State.SetCurrentHp(hp);
        session.Monster.State.SetCurrentHp(0);
        session.Events.PublishDeath(session.Monster.UnitId);
    }

    private static StageSaveData PrepareStage()
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var prepare = (Func<TextAsset, StageSaveData>)generator.GetMethod("PrepareRunStage", BindingFlags.Public | BindingFlags.Static)
            .CreateDelegate(typeof(Func<TextAsset, StageSaveData>));
        var fallback = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv");
        return prepare(fallback);
    }

    private static (RunCheckpoint checkpoint, StageSavedContent target) SeedMap(int floor, StageContent type)
    {
        var catalog = LoadCatalog();
        var loadout = AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>("Assets/Data/Generated/SampleCharacterSkillLoadout.asset");
        var levels = catalog.GetInitialCharacterStatLevels("pc_hero");
        var hero = catalog.LoadCharacter("pc_hero", levels, 42);
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        var checkpoint = new RunCheckpoint
        {
            runId = Guid.NewGuid().ToString("N"),
            characterId = hero.CharacterId,
            maxHpLevel = levels.MaxHpLevel,
            maxStaminaLevel = levels.MaxStaminaLevel,
            staminaRegenLevel = levels.StaminaRegenLevel,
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
            var stage = PrepareStage();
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
        RunProgress.Validate(checkpoint, restore, LoadCharacter);
        new RunSaveStore(restore, LoadCharacter).Save(checkpoint);
        return (checkpoint, target);
    }

    private static CombatantCatalog LoadCatalog() =>
        AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");

    private static CharacterData LoadCharacter(string id, CharacterStatLevels levels) => LoadCatalog().LoadRunCharacter(id, levels);

    private static RunSaveStore MakeStore() => new(StageRestore(), LoadCharacter);

    private static void UseActualContentScenes()
    {
        var view = new SerializedObject(Object.FindAnyObjectByType<RunTestView>());
        var panel = (RunPrototypePanel)view.FindProperty("prototypePanel").objectReferenceValue;
        Manager.ConfigureRun(LoadCatalog(), PrepareStage, StageRestore(), panel);
    }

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

    private static IEnumerator WaitForScene(string scene, Scene previous = default)
    {
        float deadline = Time.realtimeSinceStartup + 15;
        while (SceneManager.GetActiveScene().name != scene || SceneManager.GetActiveScene() == previous)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + scene);
            yield return null;
        }
        yield return null;
    }
}
#endif
