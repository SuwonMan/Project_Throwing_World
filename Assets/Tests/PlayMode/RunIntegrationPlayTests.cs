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

public sealed partial class RunIntegrationPlayTests
{
    private string directory;
    private string saveRoot;
    private UnityEngine.Random.State randomState;
    private static GameManager Manager => GameManager.Instance;
    private static BattleSessionInitializer Battle => Object.FindAnyObjectByType<BattleSessionInitializer>();
    private static Button Next => ButtonNamed("Next");
    private static ScrollRect MapScroll => GameObject.Find("MapScrollView").GetComponent<ScrollRect>();

    [SetUp]
    public void IsolateSaves()
    {
        saveRoot = Path.Combine(Path.GetTempPath(), "RunIntegration_" + Guid.NewGuid().ToString("N"));
        directory = Path.Combine(saveRoot, "Test");
        RunSaveStore.TestDirectoryOverride = saveRoot;
        // 새 게임이 튜토리얼 없이 시작하도록 완료 기록을 둡니다.
        TutorialRecord.MarkCompleted();
        randomState = UnityEngine.Random.state;
        UnityEngine.Random.InitState(4813);
    }

    [UnityTearDown]
    public IEnumerator CleanUp()
    {
        if (Manager != null) Object.Destroy(Manager.gameObject);
        // 씬을 넘어 남는 전환 연출(ScreenWipe)이 덮이거나 걷히는 중이면 다음 테스트의 입력 판정을 가리므로 함께 지웁니다.
        if (Object.FindAnyObjectByType<ScreenWipe>() is { } wipe) Object.Destroy(wipe.gameObject);
        yield return null;
        UnityEngine.Random.state = randomState;
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
        File.Delete(saveRoot + "TutorialCompleted.txt");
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
        new AtomicCheckpoint<RunCheckpoint>(path, _ => { }).Save(new RunCheckpoint { version = 2, runId = runId });
        string original = File.ReadAllText(path);

        yield return Load(GameManager.Lobby);
        StringAssert.Contains("지원하지 않는 런 저장 버전(2)", Manager.RunLoadMessage);
        StringAssert.Contains("새 런을 시작하세요", GameObject.Find("Run Data").GetComponent<Text>().text);
        Assert.That(ButtonNamed("Resume Run").interactable, Is.False);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        Assert.That(Manager.CanRetryRunLoad, Is.False);
        Assert.That(Manager.ForceLandThemeForTesting, Is.True);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(runId));
        Assert.That(Manager.CurrentRun.ThemeId, Is.EqualTo("land"));
        Assert.That(Manager.CurrentRun.RegionId, Is.EqualTo("PLANE"));
        Assert.That(MakeStore().LoadLatest().version, Is.EqualTo(RunCheckpoint.CurrentVersion));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
    }

    [UnityTest]
    public IEnumerator RetiredMonsterSaveShowsCompatibilityMessageAndOffersNewRun()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        var store = MakeStore();
        var catalog = LoadCatalog();
        var progress = new RunProgress(store.Save, StageRestore(), _ => 0, MonsterPoolCatalog.Load().Find, catalog.ValidateEncounterMonster,
            catalog.GetMaxCharacterStatLevels, LoadCharacter, LoadGold().MaxGold, (_, _) => ("fixture", 12));
        progress.Restore(fixture);
        Assert.That(progress.Enter(fixture.Stage.stageId, node.row, node.col), Is.True);
        var retired = store.Load(fixture.runId);
        retired.monsterId = "mon_gob_001";
        store.Save(retired);
        var path = Path.Combine(directory, fixture.runId + ".json");
        var original = File.ReadAllText(path);

        yield return Load(GameManager.Lobby);
        StringAssert.Contains("호환되지 않는 런 저장", Manager.RunLoadMessage);
        StringAssert.Contains(retired.monsterId, Manager.RunLoadMessage);
        Assert.That(ButtonNamed("Resume Run").interactable, Is.False);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(fixture.runId));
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
            Manager.ConfigureRun(custom, LoadGold(), PrepareStage, StageRestore(), panel, RunMode.Test);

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
        manager.ConfigureRun(LoadCatalog(), LoadGold(), PrepareStage, StageRestore(), null, RunMode.Test);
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
    public IEnumerator GoldChangeValidatesTheContentAndCommitsWithoutReentering(
        [Values(StageContent.Shop, StageContent.Event)] StageContent kind,
        [Values(false, true)] bool clampToZeroChange)
    {
        var (fixture, node) = SeedMap(1, kind, clampToZeroChange ? LoadGold().MaxGold : null);
        yield return Load(GameManager.Lobby);
        Manager.ResumeFullRun();
        yield return WaitForScene(GameManager.MapScene);
        var oldScene = SceneManager.GetActiveScene();
        var label = GameObject.Find("Run Gold").GetComponent<Text>();
        Assert.That(label.text, Is.EqualTo(MapGoldText(fixture.gold)));
        Assert.That(Manager.ChangeGold(default, oldScene, 7).Status, Is.EqualTo(RunGoldChangeStatus.InvalidPhase));

        bool shop = kind == StageContent.Shop;
        int entries = 0;
        if (shop) Manager.ShopEntryRequested += _ => entries++;
        else Manager.EventEntryRequested += _ => entries++;
        EnterNode(node);
        yield return WaitForScene(shop ? GameManager.ShopScene : GameManager.EventScene);

        var before = Manager.CurrentRun;
        var scene = SceneManager.GetActiveScene();
        var ticket = before.Content;
        var staleTicket = new RunContentTicket(ticket.RunId, "previous", ticket.NodeId, ticket.NodeType);
        Assert.That(Manager.ChangeGold(staleTicket, scene, 7).Status, Is.EqualTo(RunGoldChangeStatus.InvalidContent));
        Assert.That(Manager.ChangeGold(ticket, oldScene, 7).Status, Is.EqualTo(RunGoldChangeStatus.InvalidContent));
        Assert.That(Manager.CurrentRun, Is.SameAs(before));

        int notifications = 0;
        int statNotifications = 0;
        Manager.RunGoldChanged += run =>
        {
            Assert.That(run, Is.SameAs(Manager.CurrentRun));
            notifications++;
        };
        Manager.RunStatsChanged += _ => statNotifications++;
        string path = Path.Combine(directory, fixture.runId + ".json");
        string original = File.ReadAllText(path);
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.That(Manager.ChangeGold(ticket, scene, 7).Status, Is.EqualTo(RunGoldChangeStatus.SaveFailed));
            Assert.That(Manager.ChangeGold(ticket, scene, 7).Status, Is.EqualTo(RunGoldChangeStatus.SavePending));
            Assert.That(Manager.CurrentRun, Is.SameAs(before));
            Assert.That(notifications, Is.Zero);
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        }

        Manager.Retry();
        yield return null;
        int saved = (int)Math.Min((long)fixture.gold + 7, LoadGold().MaxGold);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(saved));
        Assert.That(MakeStore().Load(fixture.runId).gold, Is.EqualTo(saved));
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(entries, Is.EqualTo(1));
        Assert.That(notifications, Is.EqualTo(1));

        var direct = Manager.ChangeGold(ticket, scene, -3);
        Assert.That(direct.Status, Is.EqualTo(RunGoldChangeStatus.Applied));
        Assert.That(direct.Change.Value.ActualDelta, Is.EqualTo(-3));
        saved -= 3;
        yield return null;
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(entries, Is.EqualTo(1));
        Assert.That(notifications, Is.EqualTo(2));
        Assert.That(statNotifications, Is.Zero);
        if (shop) Manager.CompleteShop(ticket);
        else Manager.CompleteEvent(ticket);
        yield return WaitForScene(GameManager.MapScene);

        AssertMapGold(saved);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        AssertMapGold(saved);
    }

    [UnityTest]
    public IEnumerator MapGoldRefreshesOnActivationAndUnsubscribesBetweenActivations()
    {
        yield return Load(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        int initialGold = LoadCatalog().GetInitialCharacterGold(Manager.CurrentRun.Character.CharacterId);
        var label = AssertMapGold(initialGold);
        var view = label.GetComponent<MapGoldView>();
        Assert.That(label.raycastTarget, Is.False);
        // 기획서 7.2.4 확정 UI안: 골드 아이콘과 금액이 HUD 우측 버튼 그룹 왼쪽에 붙고, 금액 오른쪽 끝을 고정합니다.
        var group = (RectTransform)label.transform.parent;
        Assert.That(group.name, Is.EqualTo("GoldGroup"));
        Assert.That(group.parent.name, Is.EqualTo("StageMapHud"));
        Assert.That(group.anchorMin, Is.EqualTo(new Vector2(1, 1)));
        Assert.That(group.pivot, Is.EqualTo(new Vector2(1, 0.5f)));
        Assert.That(group.anchoredPosition, Is.EqualTo(new Vector2(-280, -60)), "Gold ends 32 left of the status button.");
        Assert.That(label.fontSize, Is.EqualTo(40));
        var coin = group.Find("Coin").GetComponent<Image>();
        Assert.That(coin.rectTransform.sizeDelta, Is.EqualTo(new Vector2(52, 52)));
        Assert.That(coin.raycastTarget, Is.False);
        Assert.That(-coin.rectTransform.anchoredPosition.x, Is.EqualTo(label.preferredWidth + 16f).Within(.5f), "16 between the coin and the amount.");
        Assert.That(Object.FindObjectsByType<MapGoldView>(FindObjectsSortMode.None), Has.Length.EqualTo(1));

        var goldChanged = typeof(GameManager).GetField(nameof(GameManager.RunGoldChanged), BindingFlags.Instance | BindingFlags.NonPublic);
        int Subscriptions() => (goldChanged.GetValue(Manager) as Delegate)?.GetInvocationList().Count(handler => ReferenceEquals(handler.Target, view)) ?? 0;
        Assert.That(Subscriptions(), Is.EqualTo(1));
        // HUD 안에서는 HUD 배경을 쓰므로 기존 배경판은 숨기고, 동전은 라벨과 함께 숨고 보입니다.
        Assert.That(Object.FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(image => image.name == "Run Gold Plate").All(image => !image.isActiveAndEnabled), Is.True);
        Assert.That(coin.enabled, Is.True);
        for (var i = 0; i < 2; i++)
        {
            view.gameObject.SetActive(false);
            Assert.That(Subscriptions(), Is.Zero);
            Assert.That(coin.enabled, Is.False, "The coin hides with the label.");
            label.text = "stale";
            view.gameObject.SetActive(true);
            Assert.That(label.text, Is.EqualTo(MapGoldText(initialGold)));
            Assert.That(Subscriptions(), Is.EqualTo(1));
            Assert.That(coin.enabled, Is.True);
        }
        Object.Destroy(view.gameObject);
        yield return null;
        yield return null;
        Assert.That(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Any(t => t.name == "Run Gold Plate"), Is.False, "Destroying the label removes its plate.");
    }

    [UnityTest]
    public IEnumerator StandaloneMapHidesTheGoldLabelWithoutARun()
    {
        var mapSave = Type.GetType("StageSaveSession, Assembly-CSharp", true)
            .GetField("TestDirectoryOverride", BindingFlags.Public | BindingFlags.Static);
        var previous = mapSave.GetValue(null);
        mapSave.SetValue(null, Path.Combine(directory, "StandaloneMap"));
        try
        {
            yield return Load(GameManager.MapScene);
            Assert.That(Manager == null, Is.True);
            Assert.That(GameObject.Find("Run Gold").GetComponent<Text>().enabled, Is.False);
            Assert.That(GameObject.Find("StageStartControls"), Is.Null, "Entry is a second tap; no footer controls.");
            Assert.That(GameObject.Find("Run Gold Plate").GetComponentsInChildren<Image>().All(image => !image.enabled), Is.True,
                "The gold plate hides with the label.");
        }
        finally { mapSave.SetValue(null, previous); }
    }

    [UnityTest]
    public IEnumerator SavedGoldOverTheCurrentCapIsExplainedInTheLobby()
    {
        var (fixture, _) = SeedMap(1, StageContent.Battle, LoadGold().MaxGold);
        string path = Path.Combine(directory, fixture.runId + ".json");
        var original = File.ReadAllBytes(path);
        yield return Load(GameManager.Lobby);

        var gold = ScriptableObject.CreateInstance<GoldCatalog>();
        try
        {
            gold.SetImportedData(fixture.gold - 1, "fixture", new[] { new GoldValue("fixture", 1, 1, 1) });
            Manager.ConfigureRun(LoadCatalog(), gold, PrepareStage, StageRestore(), null, RunMode.Test);
            StringAssert.Contains($"저장 골드 {fixture.gold}", Manager.RunLoadMessage);
            StringAssert.Contains($"현재 상한 {fixture.gold - 1}", GameObject.Find("Run Data").GetComponent<Text>().text);
            Assert.That(Manager.CanResume, Is.False);
            Assert.That(Manager.CanStartFullRun, Is.False);
            Assert.That(Manager.CanRetryRunLoad, Is.True);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            Assert.That(Directory.Exists(Path.Combine(directory, "Corrupt")), Is.False);
        }
        finally { Object.Destroy(gold); }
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
        AssertMapGold(LoadCatalog().GetInitialCharacterGold(run.Character.CharacterId));
        Assert.That(run.Floor, Is.EqualTo(1));
        var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Resources/RewardCatalog.asset");
        CollectionAssert.AreEqual(catalog.NewRunWeapons(), run.Slots.Select(slot => slot.SkillId));
        Assert.That(run.Slots[0].InstanceId, Is.Not.EqualTo(run.Slots[2].InstanceId));
        var initial = Manager.GetStageSnapshot();
        var route = initial.routes.FirstOrDefault(item =>
            initial.content.Any(node => node.row == 2 && node.col == item.columns[1] && node.type == StageContent.Battle));
        Assert.That(route, Is.Not.Null, "The test seed needs adjacent battle nodes.");
        var start = FindNode(initial, 1, route.columns[0]);
        // 수평 지도(기획서 7.2.8·7.2.9): 새 런은 가장 왼쪽, 드래그 판정은 Canvas 기준 10px입니다.
        Assert.That(MapScroll.horizontal, Is.True);
        Assert.That(MapScroll.vertical, Is.False);
        Assert.That(MapScroll.content.rect.width, Is.EqualTo(2920f).Within(.5f));
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(0f).Within(.001f));
        Assert.That(EventSystem.current.pixelDragThreshold,
            Is.EqualTo(Mathf.Max(1, Mathf.RoundToInt(10f * MapScroll.GetComponentInParent<Canvas>().rootCanvas.scaleFactor))));
        // 상단 HUD(기획서 7.2.3): 현재 런의 계층·지역과 체력을 표시하고, 연결 전 버튼은 비활성입니다.
        AssertMapHud(Manager.CurrentRun, "1계층 : 잔잔한 평원");
        // 지도 팝업 호스트(기획서 7.2.6): 고정 UI 맨 위에 있고, 열고 닫아도 스크롤 위치가 그대로입니다.
        var popups = Object.FindAnyObjectByType<StageMapPopupHost>(FindObjectsInactive.Include);
        Assert.That(popups, Is.Not.Null);
        Assert.That(popups.transform.parent.name, Is.EqualTo("StageMapFixedUI"));
        MapScroll.horizontalNormalizedPosition = .3f;
        Assert.That(popups.Open(slot => { }), Is.True);
        Assert.That(popups.HandleBack(), Is.True, "Back closes the popup first.");
        Assert.That(popups.IsOpen, Is.False);
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(.3f).Within(.001f));
        // 상태창(기획서 7.2.5): HUD 버튼이 장착 화면을 조회 모드로 열고, 장착 데이터는 바뀌지 않습니다.
        var weaponsBefore = Manager.CurrentRun.Slots.Select(slot => slot.SkillId).ToArray();
        Click(GameObject.Find("StatusButton").GetComponent<Button>());
        Assert.That(popups.IsOpen, Is.True);
        var status = Object.FindAnyObjectByType<RunLoadoutStatusView>();
        Assert.That(status, Is.Not.Null);
        Assert.That(status.transform.IsChildOf(popups.Slot), Is.True);
        Assert.That(GameObject.Find("장착하기"), Is.Null, "No equip button in the status window.");
        Click(ButtonNamed("메인 1"));
        yield return null;
        Assert.That(GameObject.Find("장착하기"), Is.Null);
        Click(ButtonNamed("닫기"));
        Assert.That(popups.IsOpen, Is.False, "One X closes the status window and the popup.");
        CollectionAssert.AreEqual(weaponsBefore, Manager.CurrentRun.Slots.Select(slot => slot.SkillId).ToArray());
        yield return null;
        // 환경 설정: 상태창과 같은 지도 위 팝업으로 열리고, X 한 번으로 지도로 돌아옵니다(세부 항목은 미정).
        Click(GameObject.Find("SettingsButton").GetComponent<Button>());
        Assert.That(popups.IsOpen, Is.True);
        var settings = Object.FindAnyObjectByType<MapSettingsView>();
        Assert.That(settings, Is.Not.Null);
        Assert.That(settings.transform.IsChildOf(popups.Slot), Is.True);
        Click(GameObject.Find("SettingsButton").GetComponent<Button>());
        Assert.That(Object.FindObjectsByType<MapSettingsView>(FindObjectsSortMode.None).Length, Is.EqualTo(1), "Only one popup at a time.");
        Click(ButtonNamed("닫기"));
        Assert.That(popups.IsOpen, Is.False);
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(.3f).Within(.001f), "The map is unchanged.");
        yield return null;
        MapScroll.horizontalNormalizedPosition = .12f;
        MapScroll.velocity = new Vector2(1000f, 0f);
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
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(run.Gold));
        // 저장 필드는 가로 값을 기록하지만, 복귀 위치는 저장값이 아니라 완료 노드 기준으로 계산합니다(C3).
        Assert.That(progress.mapScrollPosition, Is.EqualTo(.12f).Within(.001f));
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(ExpectedReturnScroll(1)).Within(.001f));
        AssertNextNodesClearTheLegend();

        MapScroll.horizontalNormalizedPosition = .25f;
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
        Assert.That(Manager.GetStageSnapshot().mapScrollPosition, Is.EqualTo(.25f).Within(.001f));
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(ExpectedReturnScroll(2)).Within(.001f));
        AssertNextNodesClearTheLegend();
        AssertMapHud(Manager.CurrentRun, "1계층 : 잔잔한 평원");
        Assert.That(GameObject.Find("HpValue").GetComponent<Text>().text, Is.EqualTo("23 / " + Math.Round(Manager.CurrentRun.Character.MaxHp, MidpointRounding.AwayFromZero).ToString("0")),
            "The HUD shows the HP carried back from the battle.");
    }

    private static void AssertMapHud(RunData run, string floorText)
    {
        Assert.That(GameObject.Find("FloorInfo").GetComponent<Text>().text, Is.EqualTo(floorText));
        string hp = $"{Math.Round(run.Character.CurrentHp, MidpointRounding.AwayFromZero):0} / {Math.Round(run.Character.MaxHp, MidpointRounding.AwayFromZero):0}";
        Assert.That(GameObject.Find("HpValue").GetComponent<Text>().text, Is.EqualTo(hp));
        Assert.That(GameObject.Find("SettingsButton").GetComponent<Button>().interactable, Is.True, "The settings popup is connected.");
        Assert.That(GameObject.Find("StatusButton").GetComponent<Button>().interactable, Is.True, "The status popup is connected.");
    }

    // 기획서 7.2.8: 지도 복귀 시 다음 선택 가능 노드는 화면 안에 있고 범례에 가려지지 않습니다.
    private static void AssertNextNodesClearTheLegend()
    {
        Canvas.ForceUpdateCanvases();
        var legend = (RectTransform)GameObject.Find("StageMapLegend").transform.Find("Panel");
        var corners = new Vector3[4];
        legend.GetWorldCorners(corners);
        float legendLeft = corners[0].x;
        MapScroll.viewport.GetWorldCorners(corners);
        float viewLeft = corners[0].x;
        var next = MapScroll.content.GetComponentsInChildren<Button>().Where(button => button.interactable).ToArray();
        Assert.That(next, Is.Not.Empty);
        foreach (var node in next)
        {
            ((RectTransform)node.transform).GetWorldCorners(corners);
            Assert.That(corners[2].x, Is.LessThanOrEqualTo(legendLeft + .5f), node.name + " is hidden behind the legend.");
            Assert.That(corners[0].x, Is.GreaterThanOrEqualTo(viewLeft - .5f), node.name + " is off the left edge.");
        }
    }

    // 기획서 7.2.8: S = clamp(X노드 − V/3, 0, Smax). 실제 Viewport·Content 너비로 계산한 정규화 값입니다.
    private static float ExpectedReturnScroll(int completedRow)
    {
        Canvas.ForceUpdateCanvases();
        float viewport = MapScroll.viewport.rect.width;
        float max = Mathf.Max(0f, MapScroll.content.rect.width - viewport);
        float target = Mathf.Clamp(220f + (completedRow - 1) * 280f - viewport / 3f, 0f, max);
        return max > 0f ? target / max : 0f;
    }

    [UnityTest]
    public IEnumerator RestartReplaysOnlyPendingBattleAndRestoresSavedRewardWithoutACombatSession()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        MapScroll.horizontalNormalizedPosition = .14f;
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
        var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Resources/RewardCatalog.asset");
        Click(ButtonNamed(catalog.entries.First(entry => entry.skill == skillId).displayName));
        SelectFirstEquipmentSubSlot();
        Click(ButtonNamed("장착하기"));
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
        Assert.That(MapScroll.horizontalNormalizedPosition, Is.EqualTo(ExpectedReturnScroll(node.row)).Within(.001f));
    }

    [UnityTest]
    public IEnumerator BattleGoldClaimRetriesAndResumesWithoutPayingTwice([Values] bool startAtCap)
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle, startAtCap ? LoadGold().MaxGold : null);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        var previousScene = SceneManager.GetActiveScene();
        Win(Battle, 39);
        var rolled = Manager.CurrentRun.GoldReward.Value;
        var rule = RewardCatalog.Load().FindBattleGold(1, StageContent.Battle);
        Assert.That(rolled.RuleId, Is.EqualTo(rule.id));
        Assert.That(rolled.Amount, Is.InRange(rule.amount - rule.variance, rule.amount + rule.variance));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold));
        var savedReward = MakeStore().Load(fixture.runId);
        Assert.That(savedReward.rewardGold, Is.EqualTo(rolled.Amount));
        Assert.That(savedReward.rewardGoldTaken, Is.False);

        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Battle.Manager, Is.Null);
        var scene = SceneManager.GetActiveScene();
        var run = Manager.CurrentRun;
        Assert.That(run.Content, Is.EqualTo(savedReward.Ticket));
        Assert.That(run.GoldReward.Value.Amount, Is.EqualTo(rolled.Amount));
        Assert.That(Manager.TakeBattleGold(run.Content, previousScene).Status, Is.EqualTo(RunGoldChangeStatus.InvalidContent));
        int notifications = 0;
        Manager.RunGoldChanged += _ => notifications++;
        string path = Path.Combine(directory, run.RunId + ".json");
        var previous = File.ReadAllBytes(path);
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("IOException"));
            Click(ButtonNamed($"골드 +{rolled.Amount}"));
            Assert.That(ButtonNamed("저장 실패 · 다시 시도").interactable, Is.True);
            Assert.That(Manager.CurrentRun, Is.SameAs(run));
            Assert.That(Manager.CurrentRun.GoldReward.Value.Taken, Is.False);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(previous));
            Assert.That(notifications, Is.Zero);
        }

        Click(ButtonNamed("저장 실패 · 다시 시도"));
        yield return null;
        int expected = (int)Math.Min((long)fixture.gold + rolled.Amount, LoadGold().MaxGold);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));
        Assert.That(Manager.CurrentRun.GoldReward.Value.Taken, Is.True);
        Assert.That(Manager.TakeBattleGold(run.Content, scene).Status, Is.EqualTo(RunGoldChangeStatus.RewardAlreadyTaken));
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(notifications, Is.EqualTo(1));
        savedReward = MakeStore().Load(run.RunId);
        Assert.That(savedReward.gold, Is.EqualTo(expected));
        Assert.That(savedReward.rewardGoldTaken, Is.True);

        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.GoldReward.Value.Taken, Is.True);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));
        Assert.That(GameObject.Find($"골드 +{rolled.Amount}"), Is.Null);
        SkipReward();
        yield return WaitForScene(GameManager.MapScene);
        AssertMapGold(expected);
        Assert.That(Manager.CurrentRun.CompletedNodeIds, Contains.Item(run.Content.NodeId));
    }

    [UnityTest]
    public IEnumerator CheckpointWithoutPreparedGoldIsSavedByTheRewardScreen()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        var store = MakeStore();
        var progress = new RunProgress(store.Save, StageRestore(), _ => 0,
            MonsterPoolCatalog.Load().Find, LoadCatalog().ValidateEncounterMonster,
            LoadCatalog().GetMaxCharacterStatLevels, LoadCharacter, LoadGold().MaxGold, (_, _) => ("fixture", 12));
        progress.Restore(fixture);
        Assert.That(progress.Enter(fixture.Stage.stageId, node.row, node.col), Is.True);
        Assert.That(progress.ApplyBattleResult(new BattleResult(progress.Current.Content, true, 30)), Is.True);
        var old = store.Load(fixture.runId);
        old.rewardGoldRuleId = null;
        old.rewardGold = 0;
        store.Save(old);

        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Battle.Manager, Is.Null);
        var rolled = Manager.CurrentRun.GoldReward.Value;
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(30));
        var upgraded = store.Load(fixture.runId);
        Assert.That(upgraded.version, Is.EqualTo(RunCheckpoint.CurrentVersion));
        Assert.That(upgraded.rewardGoldRuleId, Is.EqualTo(rolled.RuleId));
        Assert.That(upgraded.rewardGold, Is.EqualTo(rolled.Amount));
        Assert.That(ButtonNamed($"골드 +{rolled.Amount}").interactable, Is.True);

        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.GoldReward.Value.Amount, Is.EqualTo(rolled.Amount));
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
            // 지도 → 전투는 와이프로 화면을 다 덮은 뒤에 씬 로드를 시작합니다(ScreenWipe).
            float deadline = Time.realtimeSinceStartup + 5;
            while (failingApi.Attempts == 0)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for the arena load attempt");
                yield return null;
            }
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
            Assert.That(MonsterPoolCatalog.Load().Find("PLANE", MonsterBattleType.NORMAL).Items,
                Contains.Item(new MonsterPoolEntry(checkpoint.monsterId, checkpoint.monsterLevel)));
            var pool = Manager.CurrentRun.GetMonsterPool(MonsterBattleType.NORMAL).Value;
            Assert.That(pool.Remaining, Has.Count.EqualTo(pool.Original.Count - 1));
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            Assert.That(Battle.Monster.State.MaxHp, Is.EqualTo(catalog.LoadMonster(checkpoint.monsterId, checkpoint.monsterLevel).MaxHp));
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
    public IEnumerator ShopResumesSameNodeAndExitCompletesOnce()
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
        var shopNext = ShopButton("상점 나가기");
        Click(shopNext);
        shopNext.onClick.Invoke();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold));

    }

    // 실제 시간으로 재탭 대기(0.3초)를 확인합니다. 다른 테스트의 EnterNode는 대기 시간을 끄고 진입합니다.
    [UnityTest]
    public IEnumerator RetapWithinTheEntryDelayIsIgnoredAndALaterRetapEntersOnce()
    {
        var (fixture, _) = SeedMap(1, StageContent.Battle);
        var starts = fixture.Stage.content.Where(node => node.row == 1).OrderBy(node => node.col).ToArray();
        Assert.That(starts, Has.Length.EqualTo(2));
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);

        var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
        var view = Object.FindFirstObjectByType(viewType);
        Assert.That((float)viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view),
            Is.EqualTo(0.3f).Within(0.0001f));
        int requests = 0;
        Action<int, int> count = (_, _) => requests++;
        viewType.GetEvent("ConfirmationRequested").AddEventHandler(view, count);
        var first = ButtonNamed($"StartNode_R1_C{starts[0].col}");
        var second = ButtonNamed($"StartNode_R1_C{starts[1].col}");

        Click(first);
        yield return new WaitForSecondsRealtime(0.35f);
        // 선택을 바꾸면 대기 시간이 다시 시작되므로, 바꾼 직후의 재탭과 연타는 무시됩니다.
        Click(second);
        Click(second);
        Click(second);
        Assert.That(requests, Is.Zero, "A re-tap within the entry delay must not enter.");
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));

        yield return new WaitForSecondsRealtime(0.35f);
        Click(second);
        Assert.That(requests, Is.EqualTo(1), "A re-tap after the delay enters exactly once.");
        Assert.That(second.interactable, Is.False, "The requested entry locks further taps.");
        yield return WaitForScene(GameManager.Arena);
        Assert.That(requests, Is.EqualTo(1));
        Assert.That(Manager.CurrentRun.Content.NodeId, Does.EndWith($":1,{starts[1].col}"));
    }

    [UnityTest] public IEnumerator FloorOneBossWaitsForConfirmation() => WinBoss(1);
    [UnityTest] public IEnumerator FloorTwoBossWaitsForConfirmation() => WinBoss(2);
    [UnityTest] public IEnumerator FloorThreeBossEndsInSuccess() => WinBoss(3);

    // 테스트 도구: 테스트 런 로비의 Layer Reset은 확인 후 테스트 런 저장과 해금을 보관 폴더로 옮겨 1계층부터 다시 시작하게 합니다.
    [UnityTest]
    public IEnumerator LayerResetInTheTestLobbyArchivesTheTestRunAndItsUnlocks()
    {
        var (buildRun, _) = SeedMap(2, StageContent.Battle, mode: RunMode.Build);
        Assert.That(MakeStore(RunMode.Build).LoadUnlockedFloor(), Is.EqualTo(2));
        SeedMap(2, StageContent.Battle);
        Assert.That(MakeStore().LoadUnlockedFloor(), Is.EqualTo(2), "The seeded run cleared the first floor boss.");
        yield return Load(GameManager.Lobby);
        Assert.That(Manager.CanResume, Is.True);

        var reset = ButtonNamed("Layer Reset");
        Assert.That(reset.GetComponentInChildren<Text>().text, Is.EqualTo("Layer Reset"));
        Click(reset);
        Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("초기화"));
        Assert.That(MakeStore().LoadUnlockedFloor(), Is.EqualTo(2), "Nothing changes before confirming.");
        Click(Next);
        yield return null;

        Assert.That(MakeStore().LoadUnlockedFloor(), Is.EqualTo(1));
        Assert.That(MakeStore().LoadLatest(), Is.Null);
        Assert.That(Manager.CanResume, Is.False);
        Assert.That(ButtonNamed("Run Start").interactable, Is.True);
        Assert.That(MakeStore(RunMode.Build).LoadLatest().runId, Is.EqualTo(buildRun.runId), "The build run save stays.");
        Assert.That(MakeStore(RunMode.Build).LoadUnlockedFloor(), Is.EqualTo(2), "The build unlock stays.");

        // 로비 밖(지도)에서는 초기화할 수 없습니다.
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CanResetLayerUnlocks, Is.False);
        Manager.AskToResetLayerUnlocks();
        Assert.That(GameObject.Find("Run Overlay"), Is.Null, "No confirm dialog opens outside the lobby.");
        Assert.That(MakeStore().LoadLatest(), Is.Not.Null, "The new run is not archived.");
    }

    // 계층 해금: 해금된 가장 깊은 계층의 보스를 잡으면 보상 뒤 해금 안내로 런이 끝나고, 새 런은 다음 계층까지 들어갑니다.
    [UnityTest] public IEnumerator FirstFloorBossUnlocksTheSecondFloorForTheNextRun() => WinBossAtTheLimit(1);
    [UnityTest] public IEnumerator SecondFloorBossUnlocksTheFinalFloorForTheNextRun() => WinBossAtTheLimit(2);

    private static IEnumerator WinBossAtTheLimit(int floor)
    {
        var (fixture, node) = SeedMap(floor, StageContent.Boss);
        fixture.floorLimit = floor;
        MakeStore().Save(fixture);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        Win(Battle, 19);
        Assert.That(Object.FindAnyObjectByType<RunRewardPopup>(), Is.Not.Null, "The boss reward comes first.");
        SkipReward();
        yield return WaitForScene(GameManager.Intermission);

        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Ended));
        Assert.That(Manager.CurrentRun.Outcome, Is.EqualTo(RunOutcome.Success));
        Assert.That(Manager.CurrentRun.UnlockedFloor, Is.EqualTo(floor + 1));
        Assert.That(GameObject.Find("Run Message").GetComponent<Text>().text, Is.EqualTo(floor + 1 == RunStageRules.FloorCount
            ? "최종 계층이 해금되었습니다!\n지금부터 3계층에 진입할 수 있게 되었습니다."
            : "2계층이 해금되었습니다!\n지금부터 2계층에 진입할 수 있게 되었습니다."));
        Assert.That(MakeStore().LoadUnlockedFloor(), Is.EqualTo(floor + 1));
        Assert.That(MakeStore(RunMode.Build).LoadUnlockedFloor(), Is.EqualTo(1), "Unlocks are kept per mode.");

        yield return ClickWhenReady(Next);
        yield return WaitForScene(GameManager.Main);
        Click(Next);
        yield return WaitForScene(GameManager.Lobby);
        Click(ButtonNamed("Run Start"));
        yield return WaitForScene(GameManager.MapScene);
        var next = MakeStore().LoadLatest();
        Assert.That(next.runId, Is.Not.EqualTo(fixture.runId));
        Assert.That(next.Floor, Is.EqualTo(1), "Every run starts on the first floor.");
        Assert.That(next.floorLimit, Is.EqualTo(floor + 1), "The new run may enter the unlocked floor.");
    }

    private static IEnumerator WinBoss(int floor)
    {
        var (fixture, node) = SeedMap(floor, StageContent.Boss);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.Content.NodeType, Is.EqualTo(StageContent.Boss));
        var bossSave = MakeStore().Load(fixture.runId);
        Assert.That(bossSave.monsterLevel, Is.EqualTo(1));
        Assert.That(Battle.Monster.UnitId, Is.EqualTo(bossSave.monsterId));
        if (floor == 1)
            Assert.That(MonsterPoolCatalog.Load().Find("PLANE", MonsterBattleType.BOSS).Items,
                Contains.Item(new MonsterPoolEntry(bossSave.monsterId, bossSave.monsterLevel)));
        else
        {
            // 2층(협곡)은 풀에 등록된 보스, 3층(화산)은 아직 풀이 비어 기본 몬스터입니다.
            if (floor == 2)
                Assert.That(MonsterPoolCatalog.Load().Find("VALLEY", MonsterBattleType.BOSS).Items,
                    Contains.Item(new MonsterPoolEntry(bossSave.monsterId, bossSave.monsterLevel)));
            else
                Assert.That(bossSave.monsterId, Is.EqualTo(RunStageRules.DefaultMonsterId));
            var panel = GameObject.Find("Background Panel").GetComponent<RawImage>();
            Assert.That(panel.texture.name, Is.EqualTo(floor == 2 ? "PANEL_VALLEY" : "PANEL_VALCANO"));
        }
        int expected = fixture.gold;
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
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));

        if (floor == RunStageRules.FloorCount)
        {
            Assert.That(Manager.CurrentRun.Outcome, Is.EqualTo(RunOutcome.Success));
            Click(Next);
            yield return WaitForScene(GameManager.Main);
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Main));
            Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));
            Click(Next);
            yield return WaitForScene(GameManager.Lobby);
            Click(ButtonNamed("Run Start"));
            yield return WaitForScene(GameManager.MapScene);
            AssertMapGold(LoadCatalog().GetInitialCharacterGold(Manager.CurrentRun.Character.CharacterId));
            yield break;
        }

        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.NextFloor));
        Assert.That(Next.GetComponentInChildren<Text>().text, Is.EqualTo("진입"));
        yield return ClickWhenReady(Next);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Floor, Is.EqualTo(floor + 1));
        var floorShop = MakeStore().Load(fixture.runId).shopFloors.Single(snapshot => snapshot.floor == floor + 1);
        Assert.That(floorShop.table.Sum(row => row.weight), Is.EqualTo(100).Within(1e-9));
        Assert.That(floorShop.table.Select(row => row.rarity).Distinct().OrderBy(rarity => rarity),
            Is.EqualTo(Enumerable.Range(1, floor + 1).Select(grade => (ShopRarity)grade)));
        AssertMapGold(expected);
        Assert.That(Manager.CurrentRun.RegionId, Is.EqualTo(fixture.regionIds[floor]));
        Assert.That(Manager.CurrentRun.StageId, Is.Not.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(19));
        var nextStage = Manager.GetStageSnapshot();
        Assert.That(nextStage.completed, Is.Empty);
        Assert.That(RunCheckpoint.NodeId(Manager.CurrentRun.StageId, 9, 0),
            Is.Not.EqualTo(RunCheckpoint.NodeId(fixture.Stage.stageId, 9, 0)));
        var defaultMonster = new MonsterPoolEntry(RunStageRules.DefaultMonsterId, RunStageRules.DefaultMonsterLevel);
        foreach (var type in Enum.GetValues(typeof(MonsterBattleType)).Cast<MonsterBattleType>())
        {
            var pool = Manager.CurrentRun.GetMonsterPool(type).Value;
            Assert.That(pool.PoolId, Is.EqualTo($"{Manager.CurrentRun.RegionId}_{type}"));
            // 풀이 채워진 지역은 CSV 구성, 비어 있는 지역은 기본 몬스터 1종입니다.
            var configured = MonsterPoolCatalog.Load().Find(Manager.CurrentRun.RegionId, type);
            var expectedPool = configured.Items != null && configured.Items.Count > 0
                ? configured.Items.ToArray() : new[] { defaultMonster };
            Assert.That(pool.Original, Is.EqualTo(expectedPool));
            Assert.That(pool.Remaining, Is.EqualTo(pool.Original));
        }
        var normalPool = Manager.CurrentRun.GetMonsterPool(MonsterBattleType.NORMAL).Value.Original;
        yield return WaitForFloorIntro();
        EnterNode(FindNode(nextStage, 1, nextStage.routes[0].columns[0]));
        yield return WaitForScene(GameManager.Arena);
        Assert.That(normalPool.Select(entry => entry.MonsterId), Contains.Item(Battle.Monster.UnitId));
        Assert.That(Manager.CurrentRun.GetMonsterPool(MonsterBattleType.NORMAL).Value.Remaining.Count,
            Is.EqualTo(normalPool.Count - 1));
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

    // 이벤트 노드: 지도 생성 때 저장한 이벤트를 CommonEvent 화면으로 띄우고, 재개해도 같은 이벤트이며,
    // 결과 확인 시 같은 노드를 한 번만 완료합니다. (1단계: 골드·HP 효과는 아직 반영하지 않음)
    [UnityTest]
    public IEnumerator EventTestShowsSavedEventResumesAndCompletesTheSameNodeOnce()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        string expected = fixture.Stage.events.Single(e => e.row == node.row && e.col == node.col).eventId;
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        var ticket = Manager.CurrentRun.Content;
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        Assert.That(entry.EventId, Is.EqualTo(expected));
        Assert.That(entry.Events.Session.Data.savedEventId, Is.EqualTo(expected));
        Assert.That(GameObject.Find("Next"), Is.Null, "The placeholder panel is replaced by the event screen.");
        Assert.That(Object.FindObjectsByType<RunEventEntry>(FindObjectsSortMode.None), Has.Length.EqualTo(1),
            "The additively loaded event scene must not keep a second connection.");
        Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        Assert.That(Manager.GetStageSnapshot().completed.Count, Is.EqualTo(node.row - 1));

        yield return Resume();
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        entry = Object.FindAnyObjectByType<RunEventEntry>();
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(entry.EventId, Is.EqualTo(expected));

        yield return LeaveEvent(entry);
        yield return WaitForScene(GameManager.MapScene);

        Assert.That(Manager.CurrentRun.StageId, Is.EqualTo(fixture.Stage.stageId));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(fixture.hp));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold));
    }

    // 결과의 골드 변화는 결과 확인 때 노드 완료와 함께 한 번 저장되고, 재개해도 다시 반영되지 않습니다.
    [UnityTest]
    public IEnumerator EventResultGoldIsSavedWithCompletionOnce()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        var session = entry.Events.Session;
        int choice = Array.FindIndex(session.Data.choices, c => c.results.All(r => !r.IsBattle && !string.IsNullOrEmpty(r.goldDrop)));
        if (choice < 0 || !session.CanChoose(choice))
            choice = Array.FindIndex(session.Data.choices, c => c.results.All(r => !r.IsBattle));
        Assert.That(session.CanChoose(choice), Is.True);
        entry.Events.View.SelectChoice(choice);
        int delta = entry.ResultGold;
        int expected = Mathf.Clamp(fixture.gold + delta, 0, LoadGold().MaxGold);
        if (session.Result.SpendsGold) Assert.That(delta, Is.EqualTo(session.PaidGold));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(fixture.gold), "Nothing is applied before confirmation.");
        entry.Events.View.Interact();
        entry.Events.View.Interact();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));
        Assert.That(MakeStore().Load(fixture.runId).gold, Is.EqualTo(expected));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));

        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected), "Resuming does not apply the event again.");
    }

    // 무기 결과: 결과창에 추첨한 무기가 보이고, 확인 후 장착 칸을 고르면 무기·골드·체력·완료가 한 번에 저장됩니다.
    [UnityTest]
    public IEnumerator EventWeaponIsEquippedFromTheEquipmentScreenAndSavedOnce()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        var session = entry.Events.Session;
        // 세 공통 이벤트 모두 비용 없이 무기만 주는 선택지가 있습니다(M_EV_S_03 50%는 제외하고 결과가 전부 무기인 선택지).
        int choice = Array.FindIndex(session.Data.choices, c => c.results.All(r => r.IsWeapon) && session.CanChoose(Array.IndexOf(session.Data.choices, c)));
        Assert.That(choice, Is.GreaterThanOrEqualTo(0));
        entry.Events.View.SelectChoice(choice);
        var weapon = entry.ResultWeapon;
        Assert.That(weapon, Is.Not.Null.And.Not.Empty);
        Assert.That(entry.Events.View.DisplayedWeaponId, Is.EqualTo(weapon));
        int gold = Mathf.Clamp(fixture.gold + entry.ResultGold, 0, LoadGold().MaxGold);
        float hp = fixture.hp - entry.ResultHpCost;

        entry.Events.View.Interact();
        Assert.That(entry.Equipment.gameObject.activeSelf, Is.True);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row - 1), "Nothing is saved before a slot is chosen.");
        entry.Equipment.Choose(0);
        entry.Equipment.Choose(0);
        yield return WaitForScene(GameManager.MapScene);

        var saved = MakeStore().Load(fixture.runId);
        Assert.That(saved.slots[0].skillId, Is.EqualTo(weapon));
        Assert.That(saved.acquiredRewards, Does.Contain(weapon));
        Assert.That(saved.gold, Is.EqualTo(gold));
        Assert.That(saved.hp, Is.EqualTo(hp));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
    }

    // 장착 화면의 X는 확인창을 연다. 취소하면 장착 화면으로 돌아가고, 확인하면 무기 없이 골드·체력과 완료만 저장한다.
    [UnityTest]
    public IEnumerator EventWeaponCloseAsksBeforeDecliningAndKeepsTheLoadout()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        var slotsBefore = fixture.slots.Select(slot => slot.skillId).ToArray();
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        var session = entry.Events.Session;
        int choice = Array.FindIndex(session.Data.choices, c => c.results.All(r => r.IsWeapon) && session.CanChoose(Array.IndexOf(session.Data.choices, c)));
        entry.Events.View.SelectChoice(choice);
        var weapon = entry.ResultWeapon;
        int gold = Mathf.Clamp(fixture.gold + entry.ResultGold, 0, LoadGold().MaxGold);
        float hp = fixture.hp - entry.ResultHpCost;
        entry.Events.View.Interact();

        Button EquipmentButton(string name) => entry.Equipment.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name)
            ?? throw new AssertionException("Missing button " + name);
        Click(EquipmentButton("닫기"));
        Assert.That(entry.Equipment.IsWarningShown, Is.True);
        Click(EquipmentButton("취소"));
        Assert.That(entry.Equipment.IsWarningShown, Is.False);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Event), "Cancel keeps the event open.");
        Click(EquipmentButton("닫기"));
        Click(EquipmentButton("받지 않기 확인"));
        yield return WaitForScene(GameManager.MapScene);

        var saved = MakeStore().Load(fixture.runId);
        Assert.That(saved.slots.Select(slot => slot.skillId), Is.EqualTo(slotsBefore));
        Assert.That(saved.acquiredRewards ?? new System.Collections.Generic.List<string>(), Does.Not.Contain(weapon));
        Assert.That(saved.gold, Is.EqualTo(gold));
        Assert.That(saved.hp, Is.EqualTo(hp));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
    }

    // 결과가 정해지면 바로 저장되고, 결과 확인 전에 재개하면 선택 화면 대신 같은 결과·금액·무기가 다시 보입니다.
    [UnityTest]
    public IEnumerator EventResumeBeforeConfirmationShowsTheSameResult()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        var session = entry.Events.Session;
        int choice = Array.FindIndex(session.Data.choices, c => c.results.All(r => !r.IsBattle) && session.CanChoose(Array.IndexOf(session.Data.choices, c)));
        entry.Events.View.SelectChoice(choice);
        string resultId = session.Result.scriptId;
        int gold = entry.ResultGold;
        string weapon = entry.ResultWeapon;
        var saved = MakeStore().Load(fixture.runId);
        Assert.That((saved.eventResultId, saved.eventResultGold, saved.eventResultWeapon ?? ""), Is.EqualTo((resultId, gold, weapon ?? "")));
        Assert.That(saved.gold, Is.EqualTo(fixture.gold), "Only the result is saved before confirmation.");

        yield return Resume();
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        entry = Object.FindAnyObjectByType<RunEventEntry>();
        Assert.That(entry.RestoredResult, Is.True);
        Assert.That(entry.Events.View.CurrentResultId, Is.EqualTo(resultId));
        Assert.That(entry.ResultGold, Is.EqualTo(gold));
        Assert.That(entry.ResultWeapon ?? "", Is.EqualTo(weapon ?? ""));
        Assert.That(MakeStore().Load(fixture.runId).eventResultId, Is.EqualTo(resultId));

        entry.Events.View.Interact();
        if (!string.IsNullOrEmpty(weapon)) entry.Equipment.Choose(0);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(Mathf.Clamp(fixture.gold + gold, 0, LoadGold().MaxGold)));
        Assert.That(MakeStore().Load(fixture.runId).eventResultId, Is.Null.Or.Empty);
    }

    // 전투 결과는 같은 노드의 일반 전투로 이어지고, 승리하면 일반 전투 보상을 거쳐 지도로 돌아갑니다.
    [UnityTest]
    public IEnumerator EventBattleResultContinuesAsANormalBattle()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        var ticket = Manager.CurrentRun.Content;
        // 전투 결과는 M_EV_01(수상한 행상인)의 위협 선택지에만 있으므로 그 이벤트와 결과를 직접 엽니다.
        entry.Events.Begin("M_EV_01");
        entry.Events.ShowResult("M_EV_S_02");
        Assert.That(MakeStore().Load(fixture.runId).eventResultId, Is.EqualTo("M_EV_S_02"));
        entry.Events.View.Interact();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Battle));
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));

        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Battle), "Resume returns to the same battle.");
        Win(Battle, 20);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Reward));
        SkipReward();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(20f));
    }

    // 능력치가 오르는 이벤트의 확인 저장이 실패해도, 재시도가 성공하면 지도로 이동합니다.
    [UnityTest]
    public IEnumerator EventStatResultSaveRetryRoutesToTheMap()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        // 최대 체력 레벨 +1 결과(M_EV_S_10, 비용 없음)를 직접 엽니다.
        entry.Events.Begin("M_EV_03");
        entry.Events.ShowResult("M_EV_S_10");
        Assert.That(entry.ResultStat, Is.EqualTo(CharacterStat.MaxHp));
        int level = Manager.CurrentRun.StatLevels.MaxHpLevel;

        string path = Path.Combine(directory, fixture.runId + ".json");
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            entry.Events.View.Interact();
            Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Event), "The failed write keeps the event open.");
        }
        Manager.Retry();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(Manager.CurrentRun.StatLevels.MaxHpLevel, Is.EqualTo(level + 1));
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
    }

    // 이벤트 배정이 없는 예전 저장도 이벤트 노드에 들어갈 수 있고, 재개해도 같은 이벤트가 나옵니다.
    [UnityTest]
    public IEnumerator LegacySaveWithoutEventAssignmentsOpensAStableEvent()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event);
        fixture.Stage.events.Clear();
        MakeStore().Save(fixture);
        string expected = StagePrototypeEvents.FallbackFor(fixture.Stage.stageId, node.row, node.col);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        Assert.That(Object.FindAnyObjectByType<RunEventEntry>().EventId, Is.EqualTo(expected));

        yield return Resume();
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        Assert.That(entry.EventId, Is.EqualTo(expected));
        yield return LeaveEvent(entry);
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Count, Is.EqualTo(node.row));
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

    [UnityTest]
    public IEnumerator RealShopStatPurchaseBlocksBackgroundRetriesAndRestoresTheLimit()
    {
        var (fixture, node) = SeedMap(1, StageContent.Shop, 100, hp: 35);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        var ticket = Manager.CurrentRun.Content;
        var scene = SceneManager.GetActiveScene();
        // 가격표가 바뀌어도 "1번 사면 골드가 0"이 되도록 골드를 최대 HP 가격과 같게 맞춥니다.
        int price = Manager.GetShopStock(ticket).hpPrice;
        Assert.That(Manager.TrySetTestShopGold(ticket, scene, price), Is.True);
        var before = Manager.CurrentRun;
        Click(ShopButton("능력치 상점"));
        Assert.That(ShopButton("최대 HP").IsInteractable(), Is.True);
        var hpCard = ShopButton("최대 HP");
        Click(hpCard);
        StringAssert.Contains($"{price:N0} 골드", ShopLabel("결제액"));
        Assert.That(ShopButton("최대 HP").IsInteractable(), Is.False);
        yield return null;
        AssertShopBlocked("최대 HP");
        ShopButton("상점 나가기").onClick.Invoke();
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Shop));
        Click(ShopButton("취소"));
        Assert.That(Manager.CurrentRun, Is.SameAs(before));
        Assert.That(Manager.GetShopStock(ticket).statPurchased, Is.False);

        Click(ShopButton("최대 HP"));
        string path = Path.Combine(directory, fixture.runId + ".json");
        string original = File.ReadAllText(path);
        int committed = 0;
        Manager.RunStatsChanged += _ => committed++;
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var confirm = ShopButton("확인");
            Click(confirm);
            confirm.onClick.Invoke();
            Assert.That(Manager.BuyShopStat(ticket, scene, CharacterStat.MaxHp, price), Is.False);
            Assert.That(Manager.CurrentRun, Is.SameAs(before));
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
            Assert.That(committed, Is.Zero);
        }
        Click(Next);
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Shop));
        Assert.That(committed, Is.EqualTo(1));
        Assert.That((Manager.CurrentRun.Gold, Manager.CurrentRun.Character.CurrentHp, Manager.CurrentRun.Character.MaxHp),
            Is.EqualTo((0, 60f, 75f)));
        StringAssert.Contains("Lv. 1 → 2", ShopLabel("Lv. 1 → 2"));
        Click(ShopButton("팝업 닫기"));

        yield return Resume();
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Click(ShopButton("능력치 상점"));
        Assert.That(ShopButton("최대 HP").IsInteractable(), Is.False);
        // 상점당 2번까지 살 수 있으므로, 1번 산 뒤 골드가 0이면 세 카드 모두 "골드 부족"으로 보입니다.
        Assert.That(ShopButton("최대 HP").GetComponentsInChildren<Text>().Any(label => label.text == "골드 부족"), Is.True);
        Assert.That(ShopButton("최대 스태미나").GetComponentsInChildren<Text>()
            .Any(label => label.text == "골드 부족"), Is.True);
        Assert.That(ShopButton("스태미나 회복").GetComponentsInChildren<Text>()
            .Any(label => label.text == "골드 부족"), Is.True);
        Click(ShopButton("상점 나가기"));
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(ticket.NodeId));
        AssertMapGold(0);
    }

    [UnityTest]
    public IEnumerator RealShopCarrotAliasesResumeAndMatchTheNextBattleProjectile()
    {
        var (fixture, node) = SeedMap(3, StageContent.Shop, 1000, legacyShopData: true, needsNextBattle: true);
        // 무작위 상품 중 비싼 레전더리 조합도 다음 전투에서 쓸 수 있도록 스태미나를 최대 레벨로 둡니다.
        fixture.maxStaminaLevel = LoadCatalog().GetMaxCharacterStatLevels().MaxStaminaLevel;
        fixture.maxStamina = LoadCharacter(fixture.characterId,
            new CharacterStatLevels(fixture.maxHpLevel, fixture.maxStaminaLevel, fixture.staminaRegenLevel)).MaxStamina;
        MakeStore().Save(fixture);
        var route = fixture.Stage.routes.First(item =>
            item.columns[node.row - 1] == node.col &&
            fixture.Stage.completed.All(step => item.columns[step.row - 1] == step.col) &&
            FindNode(fixture.Stage, node.row + 1, item.columns[node.row]).type == StageContent.Battle);
        var nextBattle = FindNode(fixture.Stage, node.row + 1, route.columns[node.row]);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(MakeStore().Load(fixture.runId).shopFloors.Single().floor, Is.EqualTo(3));
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        var ticket = Manager.CurrentRun.Content;
        var stock = Manager.GetShopStock(ticket);
        var initialOffers = stock.weapons.Select(offer => (offer.skillId, offer.price)).ToArray();
        Assert.That(stock.weapons.Select(offer => offer.skillId).Distinct().Count(), Is.EqualTo(3));
        // 3층 상점은 1+2+3층 드랍 풀을 후보로 쓰므로 임시 스킬만 나오지 않습니다.
        var table = MakeStore().Load(fixture.runId).shopFloors.Single().table;
        Assert.That(table.Sum(row => row.weight), Is.EqualTo(100).Within(1e-9));
        Assert.That(table.Select(row => row.rarity).Distinct().OrderBy(rarity => rarity),
            Is.EqualTo(new[] { ShopRarity.Normal, ShopRarity.Rare, ShopRarity.Legendary }));
        Assert.That(stock.weapons.All(offer => table.Any(row => row.skillId == offer.skillId)), Is.True);

        var rewards = RewardCatalog.Load();
        var skills = rewards.startingLoadout.Catalog;
        var carrot = rewards.skillArt.GetProjectileSpriteOrDefault("SK_CARROT");
        Click(ShopButton("무기 상점"));
        Click(ShopButton("뒤로"));
        Click(ShopButton("무기 상점"));
        Assert.That(Manager.GetShopStock(ticket).weapons.Select(item => (item.skillId, item.price)), Is.EqualTo(initialOffers));
        if (initialOffers[0].skillId.StartsWith("SK_SHOP_TMP_", StringComparison.Ordinal))
            Assert.That(ShopButton(initialOffers[0].skillId).GetComponentsInChildren<Image>().Any(image => image.sprite == carrot), Is.True);
        PreviewOffer(initialOffers[0].skillId);
        yield return null;
        AssertShopBlocked(initialOffers[0].skillId);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000));
        Click(ShopButton("닫기"));
        Click(ShopButton("닫기"));
        Assert.That(Manager.GetShopStock(ticket).weapons[0].sold, Is.False);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000));
        PreviewOffer(initialOffers[0].skillId);
        yield return Resume();
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(Manager.CurrentRun.Content, Is.EqualTo(ticket));
        Assert.That(Manager.GetShopStock(ticket).weapons.Select(item => (item.skillId, item.price)), Is.EqualTo(initialOffers));
        Assert.That(Manager.GetShopStock(ticket).weapons.All(item => !item.sold), Is.True);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000));

        Click(ShopButton("무기 상점"));
        PreviewOffer(initialOffers[0].skillId);
        var mainConfirm = ShopButton("장착하기");
        string path = Path.Combine(directory, fixture.runId + ".json");
        string original = File.ReadAllText(path);
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Click(mainConfirm);
            mainConfirm.onClick.Invoke();
            Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000));
            Assert.That(Manager.GetShopStock(ticket).weapons[0].sold, Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        }
        Manager.Retry();
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000 - initialOffers[0].price));
        Assert.That(ShopButton(initialOffers[0].skillId).IsInteractable(), Is.False);
        Assert.That(Manager.GetShopStock(ticket).weapons.Count(offer => offer.sold), Is.EqualTo(1));

        Click(ShopButton(initialOffers[1].skillId));
        Click(ShopButton("확인"));
        SelectFirstEquipmentSubSlot();
        Click(ShopButton("장착하기"));
        int subIndex = RunSkillData.SubIndex(0, 0);
        var bought = MakeStore().Load(fixture.runId);
        Assert.That(bought.slots[0].source, Is.EqualTo(SkillAcquisition.Shop));
        Assert.That(bought.subs.Single().source, Is.EqualTo(SkillAcquisition.Shop));
        Assert.That(bought.subs.Single().skillId, Is.EqualTo(initialOffers[1].skillId));

        yield return Resume();
        yield return WaitForScene(GameManager.ShopScene);
        Assert.That(Manager.GetShopStock(ticket).weapons.Count(offer => offer.sold), Is.EqualTo(2));
        Click(ShopButton("무기 상점"));
        var loadout = bought.RewardSnapshot();
        var current = SkillCombination.Resolve(loadout, 0, skills, rewards.projectiles);
        var expected = SkillCombination.Resolve(loadout, 0, skills, rewards.projectiles, 0, initialOffers[2].skillId);
        PreviewOffer(initialOffers[2].skillId);
        var comparison = GameObject.Find("Equipment").transform.Find("Info").GetComponentsInChildren<Text>()
            .Select(label => label.text).ToArray();
        Assert.That(comparison.Skip(1).Take(8), Is.EqualTo(new[]
        {
            "공격력", $"{current.AttackPower:0.##} → {expected.AttackPower:0.##}",
            "내구도", $"{current.InitialDurability:0.##} → {expected.InitialDurability:0.##}",
            "쿨타임", $"{SkillTiers.Label(SkillTiers.Cooldown(current.MaxCooldownSec))} → {SkillTiers.Label(SkillTiers.Cooldown(expected.MaxCooldownSec))}",
            "코스트", $"{current.StaminaCost:0.##} → {expected.StaminaCost:0.##}"
        }));
        Click(ShopButton("장착하기"));
        // 상품은 무작위라 메인을 다른 라인 무기로 바꾸면 "라인 스킬 0개" 경고가 뜰 수 있습니다. 뜨면 그대로 장착합니다.
        ConfirmShopLaneWarning();
        Assert.That(MakeStore().Load(fixture.runId).RewardSnapshot().At(subIndex), Is.EqualTo(initialOffers[1].skillId));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(1000 - initialOffers.Sum(item => item.price)));
        Click(ShopButton("상점 나가기"));
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(nextBattle);
        yield return WaitForScene(GameManager.Arena);
        var first = Object.FindObjectsByType<BattleSkillButton>(FindObjectsSortMode.None)
            .Single(button => button.transform.Find("SlotNumber").GetComponent<Text>().text == "1");
        var iconCatalog = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(
            "Assets/Data/Generated/SkillResourceCatalog.asset");
        Assert.That(iconCatalog.TryGetResource(expected.Id, out var iconResource), Is.True);
        var firstIcon = first.transform.Find("SkillIcon").GetComponent<Image>();
        Assert.That(firstIcon.enabled, Is.True);
        Assert.That(firstIcon.sprite, Is.SameAs(iconResource.ProjectileSprite));
        Assert.That(first.transform.Find("SkillName").GetComponent<Text>().enabled, Is.False);
        var deadline = Time.realtimeSinceStartup + 8;
        while (Battle.CharacterSkills.GetRemainingCooldown(1) > 0f)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline);
            yield return null;
        }
        float stamina = Battle.Character.State.CurrentStamina;
        Assert.That(Battle.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.Success));
        var projectile = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
            .Single(shot => shot.Owner == Battle.Character);
        Assert.That(projectile.SkillId, Is.EqualTo(expected.Id));
        Assert.That((projectile.AttackPower, projectile.InitialDurability, projectile.LaneId, projectile.ProjectileId),
            Is.EqualTo((expected.AttackPower, expected.InitialDurability, expected.LaneId, expected.ProjectileId)));
        Assert.That(comparison[9], Is.EqualTo("도착"));
        Assert.That(comparison[10], Does.EndWith($"→ {SkillTiers.Label(SkillTiers.Arrival(projectile.ArrivalTime))}"));
        // 3층 상점 상품은 무작위입니다. 임시 상점 스킬이 뽑히면 당근 별칭까지 확인합니다.
        var aliased = expected.Id.StartsWith("SK_SHOP_TMP_", StringComparison.Ordinal);
        if (aliased) Assert.That(projectile.ProjectileId, Is.EqualTo("PR_CARROT"));
        Assert.That(projectile.GetComponentInChildren<SpriteRenderer>().sprite,
            Is.EqualTo(aliased ? carrot : iconResource.ProjectileSprite));
        Assert.That(stamina - Battle.Character.State.CurrentStamina, Is.EqualTo(expected.StaminaCost).Within(.001f));
        Assert.That(Battle.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(expected.MaxCooldownSec).Within(.001f));

        Win(Battle, 33);
        SkipReward();
        yield return WaitForScene(GameManager.MapScene);
        // 상점에서 산 상품은 획득 보상에 남지 않습니다. 교체돼 기록된 시드 장착과 같은 무작위 상품은 제외합니다.
        Assert.That(MakeStore().Load(fixture.runId).acquiredRewards.Intersect(initialOffers.Select(item => item.skillId))
            .Except(fixture.slots.Select(slot => slot.skillId)), Is.Empty);
    }

    [UnityTest]
    public IEnumerator TestRunInstantDefeatCreatesOneNormalBattleReward()
    {
        var (fixture, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(RunScenes.Test.Map);
        EnterNode(node);
        yield return WaitForScene(RunScenes.Test.Battle);
        var before = Manager.CurrentRun;
        var defeat = ButtonNamed("몬스터 즉시 처치");
        Assert.That(Manager.HasRunTestTools, Is.True);
        Assert.That(Battle.Monster.State.CurrentHp, Is.GreaterThan(0));
        Click(defeat);
        var stored = MakeStore().Load(fixture.runId);
        Assert.That(stored.phase, Is.EqualTo(RunPhase.Reward));
        Assert.That(stored.Ticket, Is.EqualTo(before.Content));
        Assert.That(stored.hp, Is.EqualTo(before.Character.CurrentHp));
        Assert.That(stored.gold, Is.EqualTo(before.Gold));
        Assert.That(stored.rewardGoldRuleId, Is.Not.Empty);
        Assert.That(stored.pendingReward.groups, Is.Not.Empty);
        Assert.That(GameObject.Find("몬스터 즉시 처치"), Is.Null);
        defeat.onClick.Invoke();
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(before.Gold));
        SkipReward();
        yield return WaitForScene(RunScenes.Test.Map);
        Assert.That(Manager.CurrentRun.CompletedNodeIds.Last(), Is.EqualTo(stored.Ticket.NodeId));
    }

    [UnityTest]
    public IEnumerator TestShopGoldAssignsExactValuesRetriesAndStaysInItsOwnSave()
    {
        var (fixture, node) = SeedMap(1, StageContent.Shop, 50);
        var buildCopy = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(fixture));
        buildCopy.gold = 125;
        MakeStore(RunMode.Build).Save(buildCopy);
        yield return Resume();
        yield return WaitForScene(RunScenes.Test.Map);
        EnterNode(node);
        yield return WaitForScene(RunScenes.Test.Shop);
        var ticket = Manager.CurrentRun.Content;
        var scene = SceneManager.GetActiveScene();
        var offers = Manager.GetShopStock(ticket).weapons.Select(offer => (offer.skillId, offer.price)).ToArray();

        Click(ShopButton("테스트 골드"));
        var input = GameObject.Find("테스트 골드 입력").GetComponent<InputField>();
        Assert.That(input.text, Is.EqualTo("50"));
        input.text = "-1";
        Click(ShopButton("적용"));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(50));
        Assert.That(input.gameObject.activeInHierarchy, Is.True);

        input.text = "0";
        string path = Path.Combine(directory, fixture.runId + ".json");
        string before = File.ReadAllText(path);
        using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Click(ShopButton("적용"));
            Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(50));
            Assert.That(File.ReadAllText(path), Is.EqualTo(before));
        }
        Click(Next);
        Assert.That(Manager.CurrentRun.Gold, Is.Zero);
        Assert.That(GameObject.Find("테스트 골드 입력"), Is.Null);

        int cap = LoadGold().MaxGold;
        Click(ShopButton("테스트 골드"));
        input = GameObject.Find("테스트 골드 입력").GetComponent<InputField>();
        input.text = cap.ToString();
        Click(ShopButton("적용"));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(cap));
        Assert.That(Manager.TrySetTestShopGold(default, scene, 1), Is.False);
        Assert.That(Manager.TrySetTestShopGold(ticket, scene, cap + 1), Is.False);
        Assert.That(MakeStore(RunMode.Build).Load(fixture.runId).gold, Is.EqualTo(125));

        yield return Resume();
        yield return WaitForScene(RunScenes.Test.Shop);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(cap));
        Assert.That(Manager.GetShopStock(ticket).weapons.Select(offer => (offer.skillId, offer.price)), Is.EqualTo(offers));
        yield return Resume(RunMode.Build);
        yield return WaitForScene(RunScenes.Build.Map);
        AssertMapGold(125);
    }

    [UnityTest]
    public IEnumerator BuildRunUsesClonedScenesAndKeepsTestControlsHidden()
    {
        var build = RunScenes.Build;
        Assert.That(EditorBuildSettings.scenes.First(scene => scene.enabled).path,
            Is.EqualTo(RunScenes.BuildFolder + build.Lobby + ".unity"));
        Assert.That(EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == RunScenes.TestPath(RunScenes.Test.Lobby)),
            Is.False);
        Assert.That(EditorBuildSettings.scenes.Select(scene => scene.path), Is.Unique);
        Assert.That(EditorBuildSettings.scenes.Any(scene => scene.path.EndsWith("/BuildRunMain.unity")), Is.False);
        Assert.That(build.InBuildOrder(), Is.Unique.And.Length.EqualTo(6));
        Assert.That(RunScenes.Test.InBuildOrder(), Has.Length.EqualTo(7));
        var (fixture, node) = SeedMap(1, StageContent.Shop, 100, needsNextBattle: true, mode: RunMode.Build);
        var route = fixture.Stage.routes.First(item =>
            item.columns[node.row - 1] == node.col &&
            fixture.Stage.completed.All(step => item.columns[step.row - 1] == step.col) &&
            FindNode(fixture.Stage, node.row + 1, item.columns[node.row]).type == StageContent.Battle);
        var next = FindNode(fixture.Stage, node.row + 1, route.columns[node.row]);
        yield return Resume(RunMode.Build);
        yield return WaitForScene(build.Map);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Build));
        Assert.That(Manager.HasRunTestTools, Is.False);
        EnterNode(node);
        yield return WaitForScene(build.Shop);
        var run = Manager.CurrentRun;
        Assert.That(GameObject.Find("테스트 골드"), Is.Null);
        Assert.That(Manager.TrySetTestShopGold(run.Content, SceneManager.GetActiveScene(), 321), Is.False);
        int goldBefore = run.Gold;
        int hpPrice = Manager.GetShopStock(run.Content).hpPrice;
        Click(ShopButton("능력치 상점"));
        Click(ShopButton("최대 HP"));
        Click(ShopButton("확인"));
        Click(ShopButton("팝업 닫기"));
        Assert.That(MakeStore(RunMode.Build).Load(run.RunId).gold, Is.EqualTo(goldBefore - hpPrice));
        Click(ShopButton("상점 나가기"));
        yield return WaitForScene(build.Map);
        EnterNode(next);
        yield return WaitForScene(build.Battle);
        Assert.That(Battle.Manager, Is.Not.Null);
        Assert.That(GameObject.Find("몬스터 즉시 처치"), Is.Null);
        var presentation = AssetDatabase.LoadAssetAtPath<BattlePresentation>("Assets/Data/Generated/BattlePresentation.asset");
        var camera = Camera.main;
        var groundY = 1f - (float)presentation.GroundY / presentation.ReferenceResolution.y;
        Physics2D.SyncTransforms();
        Assert.That(camera.WorldToViewportPoint(Battle.Character.GetComponent<BoxCollider2D>().bounds.min).y,
            Is.EqualTo(groundY).Within(0.0001f));
        Assert.That(camera.WorldToViewportPoint(Battle.Monster.GetComponent<BoxCollider2D>().bounds.min).y,
            Is.EqualTo(groundY).Within(0.0001f));
        AssertFixedHitboxes(Battle);
        var firstBattle = Battle;
        yield return Resume(RunMode.Build);
        yield return WaitForScene(build.Battle);
        Assert.That(Battle, Is.Not.SameAs(firstBattle));
        Assert.That(Battle.Manager, Is.Not.Null);
        AssertFixedHitboxes(Battle);
        Battle.Character.State.SetCurrentHp(0);
        Battle.Events.PublishDeath(Battle.Character.UnitId);
        yield return WaitForScene(build.Intermission);
        Click(Next);
        yield return WaitForScene(build.Main);
        Assert.That(Object.FindAnyObjectByType<BuildMainView>(), Is.Not.Null);
        Assert.That(Object.FindAnyObjectByType<RunPrototypePanel>(), Is.Null);
        Assert.That(GameObject.Find("Battle Test Start"), Is.Null);
        Assert.That(ButtonNamed("Continue").interactable, Is.False);
        Assert.That(Manager.CurrentRun.Outcome, Is.EqualTo(RunOutcome.Defeat));
    }

    [UnityTest]
    public IEnumerator BuildEventShowsTheSavedEventAndReturnsToTheMap()
    {
        var (fixture, node) = SeedMap(1, StageContent.Event, mode: RunMode.Build);
        string expected = fixture.Stage.events.Single(e => e.row == node.row && e.col == node.col).eventId;
        yield return Resume(RunMode.Build);
        yield return WaitForScene(RunScenes.Build.Map);
        EnterNode(node);
        yield return WaitForScene(RunScenes.Build.Event);
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Event));
        yield return WaitForEvent();
        var entry = Object.FindAnyObjectByType<RunEventEntry>();
        Assert.That(entry.EventId, Is.EqualTo(expected));
        Assert.That(GameObject.Find("Next"), Is.Null);
        Assert.That(entry.Events.gameObject.scene, Is.EqualTo(SceneManager.GetActiveScene()),
            "The event screen is the loaded scene itself, not an additive one.");
        Assert.That(UnityEngine.EventSystems.EventSystem.current, Is.Not.Null, "Touch input stays available.");
        Assert.That(UnityEngine.EventSystems.EventSystem.current.isActiveAndEnabled, Is.True);
        yield return LeaveEvent(entry);
        yield return WaitForScene(RunScenes.Build.Map);
    }

    private static void AssertFixedHitboxes(BattleSessionInitializer session)
    {
        Physics2D.SyncTransforms();
        foreach (var view in new[] { session.Character, session.Monster })
        {
            var slot = view.transform.parent.position;
            var bounds = view.GetComponent<BoxCollider2D>().bounds;
            Assert.That(bounds.size.x, Is.EqualTo(1f).Within(0.0001f), view.name);
            Assert.That(bounds.size.y, Is.EqualTo(2f).Within(0.0001f), view.name);
            Assert.That(bounds.center.x, Is.EqualTo(slot.x).Within(0.0001f), view.name);
            Assert.That(bounds.min.y, Is.EqualTo(slot.y).Within(0.0001f), view.name);
        }
    }

    private static Button ShopButton(string name) =>
        Object.FindObjectsByType<RunShopView>(FindObjectsSortMode.None).Single().GetComponentsInChildren<Button>()
            .Single(button => button.name == name);

    private static void ConfirmShopLaneWarning()
    {
        var warning = Object.FindObjectsByType<RunShopView>(FindObjectsSortMode.None).Single().GetComponentsInChildren<Button>()
            .SingleOrDefault(button => button.name == "라인 경고 장착");
        if (warning != null) Click(warning);
    }

    private static string ShopLabel(string prefix) =>
        Object.FindObjectsByType<RunShopView>(FindObjectsSortMode.None).Single().GetComponentsInChildren<Text>()
            .First(label => label.text.StartsWith(prefix, StringComparison.Ordinal)).text;

    private static void PreviewOffer(string id)
    {
        Click(ShopButton(id));
        Click(ShopButton("확인"));
        Click(ShopButton("메인 1"));
    }

    private static void SelectFirstEquipmentSubSlot()
    {
        var equipment = GameObject.Find("Equipment");
        Assert.That(equipment, Is.Not.Null);
        Click(equipment.GetComponentsInChildren<Button>().First(button => button.name == "Sub"));
        Click(ButtonNamed("메인 1의 서브 1"));
    }

    private static void AssertShopBlocked(string buttonName)
    {
        Canvas.ForceUpdateCanvases();
        var button = ShopButton(buttonName);
        var rect = (RectTransform)button.transform;
        Assert.That(rect.rect.size.x, Is.GreaterThan(0));
        Assert.That(rect.rect.size.y, Is.GreaterThan(0));
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
        };
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.That(hits, Is.Not.Empty,
            $"Screen {Screen.width}×{Screen.height} safe area {Screen.safeArea} pointer {pointer.position} canvas {button.GetComponentInParent<Canvas>().pixelRect}");
        Assert.That(hits[0].gameObject.transform.IsChildOf(button.transform), Is.False);
        Assert.That(button.IsInteractable(), Is.False);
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

    private static StageSaveData PrepareStage()
    {
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var prepare = (Func<TextAsset, StageSaveData>)generator.GetMethod("PrepareRunStage", BindingFlags.Public | BindingFlags.Static)
            .CreateDelegate(typeof(Func<TextAsset, StageSaveData>));
        var fallback = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv");
        return prepare(fallback);
    }

    private static (RunCheckpoint checkpoint, StageSavedContent target) SeedMap(int floor, StageContent type, int? gold = null,
        float hp = 42, bool legacyShopData = false, bool needsNextBattle = false, RunMode mode = RunMode.Test)
    {
        var catalog = LoadCatalog();
        // 저장된 장착 에셋은 수동 테스트로 바뀔 수 있으므로 시드 장착은 여기서 고정합니다.
        var seedSkills = new[] { "SK_RADISH", "SK_POTATO", "SK_RADISH", "SK_POTLID", "SK_CARROT" };
        var levels = catalog.GetInitialCharacterStatLevels("pc_hero");
        var hero = catalog.LoadCharacter("pc_hero", levels, hp);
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
            gold = gold ?? catalog.GetInitialCharacterGold(hero.CharacterId),
            themeId = theme,
            regionIds = regions
        };
        for (int slotId = 1; slotId <= seedSkills.Length; slotId++)
            checkpoint.slots.Add(new RunSavedSlot { skillId = seedSkills[slotId - 1], instanceId = slotId });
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
            if (needsNextBattle)
                route = stage.routes.Select(item => item.columns).First(columns =>
                    Enumerable.Range(1, columns.Length - 1).Any(row =>
                        FindNode(stage, row, columns[row - 1]).type == type &&
                        FindNode(stage, row + 1, columns[row]).type == StageContent.Battle));
            target = type == StageContent.Boss ? FindNode(stage, 9, 0) :
                Enumerable.Range(1, route.Length).Select(row => FindNode(stage, row, route[row - 1]))
                    .First(node => node.type == type && (!needsNextBattle ||
                        (node.row < route.Length && FindNode(stage, node.row + 1, route[node.row]).type == StageContent.Battle)));
            MarkPrefix(stage, route, target.row - 1);
        }

        checkpoint.monsterPools = RunStageRules.CreateMonsterPools(checkpoint.Stage.stageId, checkpoint.RegionId,
            MonsterPoolCatalog.Load().Find, catalog.ValidateEncounterMonster);
        var restore = StageRestore();
        var goldCatalog = LoadGold();
        var store = new RunSaveStore(restore, LoadCharacter, goldCatalog.MaxGold, catalog.ValidateEncounterMonster, mode: mode);
        if (legacyShopData)
            store.Save(checkpoint);
        else
        {
            var progress = new RunProgress(store.Save, restore, _ => 0, MonsterPoolCatalog.Load().Find, catalog.ValidateEncounterMonster, catalog.GetMaxCharacterStatLevels,
                LoadCharacter, goldCatalog.MaxGold, (_, _) => ("fixture", 12),
                ShopCatalog.Load().CreateRules(goldCatalog, new System.Random(17)));
            progress.Restore(checkpoint);
            Assert.That(progress.PrepareRestoredShop(), Is.True);
            checkpoint = progress.Saved;
        }
        return (checkpoint, target);
    }

    private static CombatantCatalog LoadCatalog() =>
        AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");

    private static CharacterData LoadCharacter(string id, CharacterStatLevels levels) => LoadCatalog().LoadRunCharacter(id, levels);

    private static GoldCatalog LoadGold() => GoldCatalog.Load();

    private static RunSaveStore MakeStore(RunMode mode = RunMode.Test) =>
        new(StageRestore(), LoadCharacter, LoadGold().MaxGold, LoadCatalog().ValidateEncounterMonster, mode: mode);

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
        // 첫 탭은 선택, 같은 노드를 다시 누르면 진입합니다. 오입력 방지 대기 시간은 테스트에서 끕니다.
        var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
        viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(UnityEngine.Object.FindFirstObjectByType(viewType), 0f);
        Click(ButtonNamed(name));
        Click(ButtonNamed(name));
    }

    // 원형 전환으로 계층 지도에 들어오면 보스 → 시작 노드 연출이 끝날 때까지 노드를 누를 수 없습니다(StageStartSelectionView).
    private static IEnumerator WaitForFloorIntro()
    {
        var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
        var introPlaying = viewType.GetProperty("IntroPlaying", BindingFlags.Public | BindingFlags.Instance);
        var view = UnityEngine.Object.FindFirstObjectByType(viewType);
        Assert.That(view, Is.Not.Null, "StageStartSelectionView");
        float deadline = Time.realtimeSinceStartup + 15;
        // 연출은 원이 다 열릴 때까지(ScreenWipe.Active) 기다렸다가 진행하므로 둘 다 끝날 때까지 기다립니다.
        while (ScreenWipe.Active || (bool)introPlaying.GetValue(view))
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for the floor intro");
            yield return null;
        }
    }

    private static Text AssertMapGold(int expected)
    {
        var label = GameObject.Find("Run Gold").GetComponent<Text>();
        Assert.That(label.enabled, Is.True);
        Assert.That(label.text, Is.EqualTo(MapGoldText(expected)));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(expected));
        return label;
    }

    // 기획서 7.2.4: HUD 골드는 아이콘 옆에 실제 골드를 천 단위 쉼표로 표시합니다.
    private static string MapGoldText(int gold) => gold.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);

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

    // 계층 클리어 씬은 클리어 그림 연출(RunClearBackdrop) 동안 패널의 CanvasGroup이 입력을 막습니다. 버튼이 실제로 눌릴 때까지 기다렸다가 누릅니다.
    private static IEnumerator ClickWhenReady(Button button)
    {
        float deadline = Time.realtimeSinceStartup + RunClearBackdrop.TotalSeconds + 5;
        while (!button.IsInteractable())
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + button.name + " to accept input");
            yield return null;
        }
        Click(button);
    }

    private static IEnumerator Resume(RunMode mode = RunMode.Test)
    {
        if (Manager != null) Object.Destroy(Manager.gameObject);
        yield return null;
        yield return Load(mode == RunMode.Test ? RunScenes.Test.Lobby : RunScenes.Build.Lobby);
        // 빌드 메인 화면은 첫 입력이 선택, 둘째 입력이 실행입니다.
        if (mode == RunMode.Build) ClickTwice("Continue");
        else Click(ButtonNamed("Resume Run"));
    }

    private static void ClickTwice(string name)
    {
        var button = ButtonNamed(name);
        Click(button);
        Click(button);
    }

    private static IEnumerator Load(string scene)
    {
        yield return RunScenes.LoadAsync(scene);
        yield return null;
    }

    private static IEnumerator WaitForEvent()
    {
        float deadline = Time.realtimeSinceStartup + 15;
        RunEventEntry entry;
        while ((entry = Object.FindAnyObjectByType<RunEventEntry>()) == null || entry.Events == null || entry.Events.Session == null)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for the event screen");
            yield return null;
        }
        yield return null;
    }

    // 모든 공통 이벤트의 4번 선택지는 비용 없이 떠나는 결과 하나뿐입니다. 결과 확인을 두 번 눌러도 한 번만 완료합니다.
    private static IEnumerator LeaveEvent(RunEventEntry entry)
    {
        var view = entry.Events.View;
        view.SelectChoice(3);
        Assert.That(entry.Events.Session.Result, Is.Not.Null);
        view.Interact();
        view.Interact();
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
