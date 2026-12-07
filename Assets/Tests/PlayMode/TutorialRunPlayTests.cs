#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 안내 없이 실제 화면의 버튼으로 튜토리얼 고정 지도를 지납니다. 전투 승리는 개발용 즉시 처치 버튼을 씁니다.
public sealed class TutorialRunPlayTests
{
    private string saveRoot;
    private readonly List<(Object asset, string json)> patched = new();

    private static GameManager Manager => GameManager.Instance;

    // 일반 게임의 상점 가격·골드 수급량 밸런스 수정을 흉내 냅니다. 메모리에서만 바꾸고 테스트가 끝나면 되돌립니다.
    private void ApplyBalancePatch()
    {
        var rewards = RewardCatalog.Load();
        Remember(rewards);
        foreach (var rule in rewards.gold) rule.amount += 500;

        var shop = ShopCatalog.Load();
        Remember(shop);
        var serialized = new SerializedObject(shop);
        foreach (var name in new[] { "weaponPrices", "statPrices" })
        {
            var prices = serialized.FindProperty(name);
            for (int i = 0; i < prices.arraySize; i++)
                prices.GetArrayElementAtIndex(i).FindPropertyRelative("amount").intValue += 999;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // 튜토리얼이 고르는 "건드리지 않고 떠난다" 결과에도 골드 수급이 붙는 경우입니다.
        var events = AssetDatabase.LoadAssetAtPath<StageEventCatalog>("Assets/Data/CommonEvents/StageEventCatalog.asset");
        Remember(events);
        events.Find("M_EV_03").data.FindResult("M_EV_S_13").goldDrop = EventResult.EarnGold;
    }

    private void Remember(Object asset) => patched.Add((asset, EditorJsonUtility.ToJson(asset)));

    [SetUp]
    public void IsolateSaves()
    {
        saveRoot = Path.Combine(Path.GetTempPath(), "TutorialRun_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = saveRoot;
    }

    [UnityTearDown]
    public IEnumerator CleanUp()
    {
        if (TutorialDirector.Current != null) Object.Destroy(TutorialDirector.Current.gameObject);
        if (Manager != null) Object.Destroy(Manager.gameObject);
        // 씬을 넘어 남는 전환 연출(ScreenWipe)이 덮이거나 걷히는 중이면 다음 테스트의 입력 판정을 가리므로 함께 지웁니다.
        if (Object.FindAnyObjectByType<ScreenWipe>() is { } wipe) Object.Destroy(wipe.gameObject);
        yield return null;
        foreach (var (asset, json) in patched) EditorJsonUtility.FromJsonOverwrite(json, asset);
        patched.Clear();
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
        File.Delete(saveRoot + "TutorialCompleted.txt");
    }

    [UnityTest]
    public IEnumerator FixedPathRunsToTheEndWithoutWritingARunSave()
    {
        ApplyBalancePatch();
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        TutorialDirector.LaunchTest(guided: false);

        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Tutorial));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(50));
        Assert.That(Manager.CurrentRun.Slots.Select(s => s.SkillId),
            Is.EqualTo(new[] { "SK_RUSTYDAGGER", "SK_RUSTYSWORD", "SK_OLDCLUB" }));

        // 전투 1: 곤봉을 3번 칸에 장착합니다.
        yield return EnterNode("StartNode_R1_C3");
        yield return WaitForScene(RunScenes.Tutorial.Battle);
        yield return ClickWhenReady("몬스터 즉시 처치");
        yield return ClickWhenReady("전부 수령");
        yield return ClickWhenReady("메인 3");
        yield return ClickWhenReady("장착하기");
        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(150));
        Assert.That(Manager.CurrentRun.Slots[2].SkillId, Is.EqualTo("SK_CLUB"));

        // 이벤트: 정체불명의 유물을 건드리지 않고 떠납니다.
        yield return EnterNode("Node_R2_C3_Event");
        yield return WaitForScene(RunScenes.Tutorial.Event);
        RunEventEntry entry = null;
        yield return Until(() => (entry = Object.FindAnyObjectByType<RunEventEntry>()) != null &&
            entry.Events != null && entry.Events.Session != null, "event screen");
        Assert.That(entry.Events.Session.Data.eventId, Is.EqualTo("M_EV_03"));
        entry.Events.View.SelectChoice(3);
        yield return null;
        entry.Events.View.Interact();
        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Manager.CurrentRun.StatLevels.MaxHpLevel, Is.EqualTo(1));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(150), "이벤트 골드 수급은 튜토리얼에 반영하지 않습니다.");

        // 상점: 후라이팬을 곤봉의 서브에 조합하고 최대 체력을 삽니다.
        yield return EnterNode("Node_R3_C3_Shop");
        yield return WaitForScene(RunScenes.Tutorial.Shop);
        yield return Until(() => Find("무기 상점") != null, "shop screen");
        var stock = Manager.GetShopStock(Manager.CurrentRun.Content);
        Assert.That(stock.weapons.Select(w => (w.skillId, w.price)),
            Is.EqualTo(new[] { ("SK_FRYINGPAN", 50), ("SK_DAGGER", 50), ("SK_WOODLOG", 50) }));
        yield return ClickWhenReady("무기 상점");
        yield return ClickWhenReady("SK_FRYINGPAN");
        yield return ClickWhenReady("확인");
        yield return Until(() => Find("장착하기") != null, "equip screen");
        // "Sub" 버튼은 메인 칸마다 하나이며 가로 순서가 칸 순서입니다.
        var subs = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.name == "Sub")
            .OrderBy(b => b.transform.position.x).ToArray();
        Assert.That(subs.Select(b => b.interactable), Is.EqualTo(new[] { false, false, true }),
            "시작 무기에는 조합할 수 없습니다.");
        Click(subs[2]);
        yield return null;
        yield return ClickWhenReady("메인 3의 서브 1");
        yield return ClickWhenReady("장착하기");
        yield return Until(() => Manager.CurrentRun.Gold == 100, "weapon purchase");
        var loadout = (RewardRun)typeof(GameManager)
            .GetProperty("ShopLoadout", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Manager);
        Assert.That(loadout.At(RunSkillData.SubIndex(2, 0)), Is.EqualTo("SK_FRYINGPAN"));
        yield return ClickWhenReady("뒤로");
        yield return ClickWhenReady("능력치 상점");
        yield return ClickWhenReady("최대 HP");
        yield return ClickWhenReady("확인");
        yield return Until(() => Manager.CurrentRun.Gold == 0, "stat purchase");
        yield return ClickWhenReady("확인");

        // 일반 상점이 능력치를 여러 번 팔게 되어도 튜토리얼 상점은 골드가 남아 있어도 한 번만 팝니다.
        var shopScene = SceneManager.GetActiveScene();
        Manager.ChangeGold(Manager.CurrentRun.Content, shopScene, 500);
        yield return null;
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(500));
        Assert.That(Find("최대 스태미나").interactable, Is.False);
        Assert.That(Manager.BuyShopStat(Manager.CurrentRun.Content, shopScene, CharacterStat.MaxStamina, 100), Is.False);
        Assert.That(Manager.CurrentRun.StatLevels.MaxStaminaLevel, Is.EqualTo(1));
        Manager.ChangeGold(Manager.CurrentRun.Content, shopScene, -500);
        yield return null;

        yield return ClickWhenReady("상점 나가기");
        yield return WaitForScene(RunScenes.Tutorial.Map);

        // 전투 2: 보상까지 받으면 튜토리얼 런이 끝나고 메인 화면의 일반 모드로 돌아갑니다.
        yield return EnterNode("Node_R4_C3_Battle");
        yield return WaitForScene(RunScenes.Tutorial.Battle);
        yield return ClickWhenReady("몬스터 즉시 처치");
        yield return ClickWhenReady("전부 수령");
        yield return WaitForScene(RunScenes.Build.Lobby);
        yield return Until(() => Manager.Mode == RunMode.Build && TutorialDirector.Current == null, "main menu");

        Assert.That(TutorialDirector.LastRunCompleted, Is.True);
        Assert.That(Manager.CurrentRun, Is.Null);
        Assert.That(Manager.HasRunInProgress, Is.False);
        Assert.That(Directory.Exists(saveRoot) ? Directory.GetFiles(saveRoot, "*", SearchOption.AllDirectories) : new string[0],
            Is.Empty, "튜토리얼은 저장 파일을 만들지 않습니다.");
    }

    [UnityTest]
    public IEnumerator HeroCannotBeDefeatedAndTheRealSaveIsKept()
    {
        // 실제 런을 하나 만들어 둔 뒤 튜토리얼을 실행합니다.
        TutorialRecord.MarkCompleted();
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        yield return ClickWhenReady("New Game");
        yield return ClickWhenReady("New Game");
        yield return WaitForScene(RunScenes.Build.Map);
        var realRun = Manager.CurrentRun.RunId;
        var before = Snapshot();
        Assert.That(before, Is.Not.Empty);
        Object.Destroy(Manager.gameObject);
        yield return null;

        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        TutorialDirector.LaunchTest(guided: false);
        yield return WaitForScene(RunScenes.Tutorial.Map);
        yield return EnterNode("StartNode_R1_C3");
        yield return WaitForScene(RunScenes.Tutorial.Battle);
        BattleSessionInitializer battle = null;
        yield return Until(() => (battle = Object.FindAnyObjectByType<BattleSessionInitializer>()) != null &&
            battle.Manager != null, "battle");
        // 어떤 피해를 받아도 체력은 1에서 멈추고 전투가 이어집니다.
        var hero = battle.Character.State;
        hero.ApplyDamage(9999f);
        Assert.That(hero.CurrentHp, Is.EqualTo(1f));
        hero.ApplyDamage(9999f);
        yield return null;
        yield return null;

        Assert.That(hero.CurrentHp, Is.EqualTo(1f));
        Assert.That(Object.FindAnyObjectByType<BattleSessionInitializer>(), Is.SameAs(battle));
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Tutorial.Battle));
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Tutorial));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Battle));
        Assert.That(Snapshot(), Is.EqualTo(before), "실제 런 저장은 그대로입니다: " + realRun);

        // 체력 1로 이겨도 평소처럼 보상으로 이어집니다.
        yield return ClickWhenReady("몬스터 즉시 처치");
        yield return Until(() => Find("전부 수령") != null, "reward");
    }

    [UnityTest]
    public IEnumerator NewGameRepeatsTheTutorialUntilItIsCompleted()
    {
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Tutorial));

        // 도중에 종료하면 아무것도 남지 않고, 다음 새 게임에서 처음부터 다시 시작합니다.
        Object.Destroy(TutorialDirector.Current.gameObject);
        Object.Destroy(Manager.gameObject);
        yield return null;
        Assert.That(TutorialRecord.Completed, Is.False);
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Tutorial.Map);
    }

    [UnityTest]
    public IEnumerator CompletedTutorialIsSkippedByNewGame()
    {
        TutorialRecord.MarkCompleted();
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(TutorialDirector.Current == null, Is.True);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Build));
    }

    [UnityTest]
    public IEnumerator ExistingRunIsReplacedOnlyAfterTheTutorialEnds()
    {
        // 완료 기록이 없는 기존 플레이어: 진행 중인 런이 있습니다.
        TutorialRecord.MarkCompleted();
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Build.Map);
        var oldRun = Manager.CurrentRun.RunId;
        File.Delete(TutorialRecord.FilePath);
        var before = Snapshot();
        Object.Destroy(Manager.gameObject);
        yield return null;

        yield return OpenMenuAndStartNewGame();
        yield return ClickWhenReady("PopupRight");
        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Snapshot(), Is.EqualTo(before), "튜토리얼 중에는 기존 런을 지우지 않습니다.");

        // 안내의 마지막 단계가 끝났을 때와 같은 경로로 끝냅니다.
        yield return Until(() => (bool)typeof(GameManager).GetMethod("FinishTutorialRun",
            BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Manager, null), "tutorial end");
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(TutorialRecord.Completed, Is.True);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(oldRun));
        Assert.That(File.Exists(Path.Combine(saveRoot, oldRun + ".json")), Is.False);
    }

    [UnityTest]
    public IEnumerator ReplayReturnsToTheMenuAndKeepsTheRealRun()
    {
        TutorialRecord.MarkCompleted();
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Build.Map);
        var realRun = Manager.CurrentRun.RunId;
        File.Delete(TutorialRecord.FilePath);
        var before = Snapshot();
        Object.Destroy(Manager.gameObject);
        yield return null;

        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        BuildMainView menu = null;
        yield return Until(() => (menu = Object.FindAnyObjectByType<BuildMainView>()) != null && menu.CanReplayTutorial,
            "main menu");
        menu.ReplayTutorial();
        yield return WaitForScene(RunScenes.Tutorial.Map);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Tutorial));
        Assert.That(TutorialDirector.Current.Guide, Is.Not.Null);
        Assert.That(Manager.TutorialTestControls, Is.False);

        // 안내의 마지막 단계가 끝났을 때와 같은 경로로 끝냅니다.
        yield return Until(() => (bool)typeof(GameManager).GetMethod("FinishTutorialRun",
            BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Manager, null), "tutorial end");
        yield return WaitForScene(RunScenes.Build.Lobby);
        yield return Until(() => Manager.Mode == RunMode.Build && TutorialDirector.Current == null, "main menu");
        for (var i = 0; i < 5; i++) yield return null;

        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Build.Lobby), "새 런을 시작하지 않습니다.");
        Assert.That(Manager.RunInProgressId, Is.EqualTo(realRun));
        Assert.That(TutorialRecord.Completed, Is.True);
        File.Delete(TutorialRecord.FilePath);
        Assert.That(Snapshot(), Is.EqualTo(before), "실제 런 저장은 그대로입니다.");
    }

    [UnityTest]
    public IEnumerator DevTestRunStartsWhileTheBuildMenuIsOpen()
    {
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;

        yield return RunFromTestMenu();

        yield return AssertDevTestRunIsRunning();
    }

    [UnityTest]
    public IEnumerator DevTestRunReplacesTheBuildTutorialInProgress()
    {
        yield return OpenMenuAndStartNewGame();
        yield return WaitForScene(RunScenes.Tutorial.Map);
        var buildTutorial = TutorialDirector.Current;

        yield return RunFromTestMenu();

        yield return AssertDevTestRunIsRunning();
        Assert.That(TutorialDirector.Current, Is.Not.SameAs(buildTutorial));
        Assert.That(Object.FindObjectsByType<TutorialDirector>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        Assert.That(TutorialRecord.Completed, Is.False);
    }

    // 에디터 메뉴(Run Tutorial Run Test)와 같이 로비를 다시 열고 sceneLoaded에서 시작합니다.
    private static IEnumerator RunFromTestMenu()
    {
        UnityAction<Scene, LoadSceneMode> launch = null;
        launch = (scene, _) =>
        {
            if (scene.name != RunScenes.Build.Lobby) return;
            SceneManager.sceneLoaded -= launch;
            TutorialDirector.LaunchTest();
        };
        SceneManager.sceneLoaded += launch;
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
    }

    private static IEnumerator AssertDevTestRunIsRunning()
    {
        yield return WaitForScene(RunScenes.Tutorial.Map);
        for (var i = 0; i < 5; i++) yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Tutorial.Map));
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Tutorial));
        Assert.That(Manager.TutorialTestControls, Is.True);
        Assert.That(TutorialDirector.Current != null && TutorialDirector.Current.Started, Is.True);
    }

    // 메인 화면의 버튼은 선택한 뒤 다시 눌러 실행합니다.
    private static IEnumerator OpenMenuAndStartNewGame()
    {
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        yield return ClickWhenReady("New Game");
        yield return ClickWhenReady("New Game");
    }

    private string[] Snapshot() => Directory.GetFiles(saveRoot, "*", SearchOption.AllDirectories)
        .OrderBy(path => path, StringComparer.Ordinal)
        .Select(path => path + "\n" + File.ReadAllText(path)).ToArray();

    // 첫 탭은 선택, 같은 노드를 다시 누르면 진입합니다. 오입력 방지 대기 시간은 테스트에서 끕니다.
    private static IEnumerator EnterNode(string name)
    {
        yield return Until(() => Find(name) != null, name);
        var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
        viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(Object.FindFirstObjectByType(viewType), 0f);
        var button = Find(name);
        Click(button);
        Click(button);
    }

    private static Button Find(string name)
    {
        var go = GameObject.Find(name);
        return go != null && go.TryGetComponent<Button>(out var button) ? button : null;
    }

    private static IEnumerator ClickWhenReady(string name)
    {
        yield return Until(() => Find(name) is { interactable: true }, "button " + name);
        Click(Find(name));
        yield return null;
    }

    private static void Click(Button button)
    {
        Assert.That(button.interactable, Is.True, button.name);
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
    }

    private static IEnumerator Until(Func<bool> condition, string what)
    {
        float deadline = Time.realtimeSinceStartup + 15;
        while (!condition())
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + what);
            yield return null;
        }
    }

    private static IEnumerator WaitForScene(string scene)
    {
        yield return Until(() => SceneManager.GetActiveScene().name == scene, scene);
        yield return null;
    }
}
#endif
