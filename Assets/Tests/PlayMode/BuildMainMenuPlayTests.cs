#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 빌드 메인 화면 테스트입니다. 저장 격리와 도우미는 RunIntegrationPlayTests의 것을 함께 씁니다.
public sealed partial class RunIntegrationPlayTests
{
    private static BuildMainView Menu => Object.FindAnyObjectByType<BuildMainView>();
    private static MainMenuPopup Popup => Object.FindAnyObjectByType<MainMenuPopup>();
    private static readonly string[] MenuButtons = { "New Game", "Continue", "Settings", "Quit" };

    [UnityTest]
    public IEnumerator MenuSelectsOnFirstClickAndRunsOnSecondClick()
    {
        yield return LoadMenu();
        AssertScales(null);
        Assert.That(EventSystem.current.currentSelectedGameObject, Is.Null);
        Assert.That(ButtonNamed("Continue").interactable, Is.False);

        Click(ButtonNamed("Quit"));
        AssertScales("Quit");
        Assert.That(Popup, Is.Null);

        // 비활성 버튼과 배경 입력, EventSystem 선택 해제는 115% 선택을 바꾸지 않습니다.
        PointerClick(ButtonNamed("Continue").gameObject);
        PointerClick(ButtonNamed("Continue").gameObject);
        PointerClick(GameObject.Find("Background"));
        EventSystem.current.SetSelectedGameObject(null);
        AssertScales("Quit");

        Click(ButtonNamed("New Game"));
        AssertScales("New Game");
        Click(ButtonNamed("Quit"));
        AssertScales("Quit");
        Assert.That(Popup, Is.Null);
        Click(ButtonNamed("Quit"));
        Assert.That(Popup.IsOpen, Is.True);
        AssertBody(BuildMainView.QuitMessage);
        AssertScales(null);
    }

    [UnityTest]
    public IEnumerator SubmitNeverRunsMenuOrPopupButtons()
    {
        yield return LoadMenu();
        foreach (var name in MenuButtons)
        {
            var button = ButtonNamed(name);
            Assert.That(button.navigation.mode, Is.EqualTo(Navigation.Mode.None), name);
            Assert.That(button.transition, Is.EqualTo(Selectable.Transition.None), name);
        }
        Click(ButtonNamed("Quit"));
        Submit(ButtonNamed("Quit"));
        Assert.That(Popup, Is.Null);

        ClickTwice("Quit");
        int quits = 0;
        Menu.QuitHandler = () => quits++;
        Submit(ButtonNamed("PopupRight"));
        Submit(ButtonNamed("PopupLeft"));
        Assert.That(Popup.IsOpen, Is.True);
        Assert.That(quits, Is.Zero);
    }

    [UnityTest]
    public IEnumerator QuitCancelReturnsAndConfirmCallsQuitOnceKeepingTheSave()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, mode: RunMode.Build);
        string path = BuildPathOf(fixture.runId);
        string original = File.ReadAllText(path);
        yield return LoadMenu();
        int quits = 0;
        Menu.QuitHandler = () => quits++;

        ClickTwice("Quit");
        Click(ButtonNamed("PopupLeft"));
        Assert.That(Popup, Is.Null);
        Assert.That(quits, Is.Zero);
        AssertScales(null);

        ClickTwice("Quit");
        var confirm = ButtonNamed("PopupRight");
        Click(confirm);
        PointerClick(confirm.gameObject);
        confirm.onClick.Invoke();
        ClickTwice("Quit");
        Click(ButtonNamed("PopupRight"));
        Assert.That(quits, Is.EqualTo(1));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [UnityTest]
    public IEnumerator BackOpensAndCancelsTheQuitPopup()
    {
        yield return LoadMenu();
        int quits = 0;
        Menu.QuitHandler = () => quits++;
        Click(ButtonNamed("New Game"));
        Menu.HandleBack();
        AssertScales(null);
        AssertBody(BuildMainView.QuitMessage);
        Menu.HandleBack();
        Assert.That(Popup, Is.Null);
        Assert.That(quits, Is.Zero);
    }

    // 설정은 지도·전투 일시정지와 같은 설정 창을 띄우며, 뒤로 가기는 창만 닫습니다(2026-12-04).
    [UnityTest]
    public IEnumerator SettingsOpensTheSharedWindowAndBackClosesOnlyIt()
    {
        yield return LoadMenu();
        Click(ButtonNamed("Settings"));
        AssertScales("Settings");
        Assert.That(Object.FindAnyObjectByType<MapSettingsView>(), Is.Null);
        Click(ButtonNamed("Settings"));
        yield return null;
        Assert.That(Object.FindAnyObjectByType<MapSettingsView>(), Is.Not.Null);
        Assert.That(Popup, Is.Null);
        Menu.HandleBack();
        yield return null;
        Assert.That(Object.FindAnyObjectByType<MapSettingsView>(), Is.Null);
        Assert.That(Popup, Is.Null, "Back closes the settings window instead of asking to quit.");
    }

    [UnityTest]
    public IEnumerator NewGameWithoutASaveStartsOnceAndIgnoresInputWhileLoading()
    {
        yield return LoadMenu();
        var loaded = new List<string>();
        void Record(Scene scene, LoadSceneMode mode) => loaded.Add(scene.name);
        SceneManager.sceneLoaded += Record;
        try
        {
            var button = ButtonNamed("New Game");
            Click(button);
            Click(button);
            Assert.That(Popup, Is.Null);
            var runId = Manager.CurrentRun.RunId;
            // 씬을 불러오는 동안의 입력과 뒤로가기는 무시합니다.
            Click(button);
            Click(button);
            ClickTwice("Quit");
            Menu.HandleBack();
            Assert.That(Popup, Is.Null);
            yield return WaitForScene(RunScenes.Build.Map);
            Assert.That(loaded, Is.EqualTo(new[] { RunScenes.Build.Map }));
            Assert.That(Manager.CurrentRun.RunId, Is.EqualTo(runId));
            Assert.That(SaveFiles(), Is.EqualTo(new[] { runId + ".json" }));
            Assert.That(MakeStore(RunMode.Build).LoadLatest().phase, Is.EqualTo(RunPhase.Map));
        }
        finally { SceneManager.sceneLoaded -= Record; }
    }

    [UnityTest]
    public IEnumerator CancellingTheResetKeepsTheRunAndContinueReturnsToIt()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, 77, mode: RunMode.Build);
        string path = BuildPathOf(fixture.runId);
        string original = File.ReadAllText(path);
        yield return LoadMenu();
        Assert.That(ButtonNamed("Continue").interactable, Is.True);

        ClickTwice("New Game");
        AssertBody(BuildMainView.ResetMessage);
        AssertScales(null);
        // 새로 켠 팝업은 한 번 그려진 뒤에 raycast 순서가 정해집니다.
        yield return null;
        Canvas.ForceUpdateCanvases();
        foreach (var name in MenuButtons)
        {
            AssertCoveredByPopup(ButtonNamed(name));
            PointerClick(ButtonNamed(name).gameObject);
            PointerClick(ButtonNamed(name).gameObject);
        }
        AssertScales(null);
        AssertBody(BuildMainView.ResetMessage);

        Click(ButtonNamed("PopupLeft"));
        Assert.That(Popup, Is.Null);
        Assert.That(Manager.RunInProgressId, Is.EqualTo(fixture.runId));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
        Assert.That(SaveFiles(), Is.EqualTo(new[] { fixture.runId + ".json" }));

        ClickTwice("Continue");
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(Manager.CurrentRun.RunId, Is.EqualTo(fixture.runId));
        AssertMapGold(77);
    }

    [UnityTest]
    public IEnumerator ConfirmingTheResetDeletesEveryFileAndTheNewRunSurvivesARestart()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, 77, mode: RunMode.Build);
        string path = BuildPathOf(fixture.runId);
        File.Copy(path, path + ".bak", true);
        File.WriteAllText(path + ".tmp", "unfinished");
        yield return LoadMenu();

        ClickTwice("New Game");
        var confirm = ButtonNamed("PopupRight");
        Click(confirm);
        var runId = Manager.CurrentRun.RunId;
        PointerClick(confirm.gameObject);
        confirm.onClick.Invoke();
        Assert.That(runId, Is.Not.EqualTo(fixture.runId));
        yield return WaitForScene(RunScenes.Build.Map);

        Assert.That(SaveFiles(), Is.EqualTo(new[] { runId + ".json" }));
        var hero = LoadCatalog().LoadRunCharacter("pc_hero", LoadCatalog().GetInitialCharacterStatLevels("pc_hero"));
        Assert.That(Manager.CurrentRun.Character.CurrentHp, Is.EqualTo(hero.MaxHp));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(LoadCatalog().GetInitialCharacterGold("pc_hero")));
        var saved = MakeStore(RunMode.Build).LoadLatest();
        Assert.That(saved.Floor, Is.EqualTo(1));
        Assert.That(saved.Stage.completed, Is.Empty);
        Assert.That(saved.SubSlotCount, Is.EqualTo(4));

        yield return Resume(RunMode.Build);
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(Manager.CurrentRun.RunId, Is.EqualTo(runId));
    }

    [UnityTest]
    public IEnumerator NewGameOverAnEndedRunSkipsTheWarningAndKeepsItsFile()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, mode: RunMode.Build);
        var ended = MakeStore(RunMode.Build).Load(fixture.runId);
        ended.phase = RunPhase.Ended;
        ended.outcome = RunOutcome.Abandoned;
        MakeStore(RunMode.Build).Save(ended);
        string original = File.ReadAllText(BuildPathOf(fixture.runId));
        yield return LoadMenu();
        Assert.That(ButtonNamed("Continue").interactable, Is.True);
        Assert.That(Manager.HasRunInProgress, Is.False);

        ClickTwice("New Game");
        Assert.That(Popup, Is.Null);
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(Manager.CurrentRun.RunId, Is.Not.EqualTo(fixture.runId));
        Assert.That(File.ReadAllText(BuildPathOf(fixture.runId)), Is.EqualTo(original));
    }

    [UnityTest]
    public IEnumerator DeleteFailureKeepsTheMenuAndRetryRemovesTheRemainingFiles()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, mode: RunMode.Build);
        string path = BuildPathOf(fixture.runId);
        File.Copy(path, path + ".bak", true);
        File.WriteAllText(path + ".tmp", "unfinished");
        yield return LoadMenu();

        using (File.Open(path + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
        {
            ClickTwice("New Game");
            Click(ButtonNamed("PopupRight"));
            AssertDeleteFailure();
            Click(ButtonNamed("PopupRight"));
            AssertDeleteFailure();
            Assert.That(File.Exists(path + ".tmp"), Is.False);
            Assert.That(File.Exists(path), Is.True);
        }
        Assert.That(File.Exists(path + ".bak"), Is.True);

        Click(ButtonNamed("PopupRight"));
        var runId = Manager.CurrentRun.RunId;
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(runId, Is.Not.EqualTo(fixture.runId));
        Assert.That(SaveFiles(), Is.EqualTo(new[] { runId + ".json" }));

        void AssertDeleteFailure()
        {
            AssertBody(GameManager.DeleteFailureMessage);
            Assert.That(GameObject.Find("PopupLeft"), Is.Null);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Build.Lobby));
            Assert.That(Object.FindAnyObjectByType<RunPrototypePanel>(), Is.Null);
            Assert.That(Manager.CanStartNewGame, Is.False);
            Assert.That(Manager.CanResume, Is.False);
            Menu.HandleBack();
            ClickTwice("Quit");
            AssertBody(GameManager.DeleteFailureMessage);
            Assert.That(SaveFiles().Any(name => !name.StartsWith(fixture.runId)), Is.False);
        }
    }

    [UnityTest]
    public IEnumerator FirstSaveFailureRetriesTheSameNewRunOnce()
    {
        yield return LoadMenu();
        // 저장 폴더 자리에 파일을 두면 최초 저장이 실패합니다.
        File.WriteAllText(saveRoot, "blocked");
        try
        {
            ClickTwice("New Game");
            AssertBody(GameManager.RunFailureMessage);
            var runId = Manager.CurrentRun?.RunId;
            Click(ButtonNamed("PopupRight"));
            AssertBody(GameManager.RunFailureMessage);
            Assert.That(Manager.CurrentRun?.RunId, Is.EqualTo(runId));
            Assert.That(Manager.CanStartNewGame, Is.False);
            Assert.That(Object.FindAnyObjectByType<RunPrototypePanel>(), Is.Null);
        }
        finally { File.Delete(saveRoot); }

        Click(ButtonNamed("PopupRight"));
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(SaveFiles(), Is.EqualTo(new[] { Manager.CurrentRun.RunId + ".json" }));
    }

    [UnityTest]
    public IEnumerator RetryAfterTheResetDoesNotDeleteAgain()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, mode: RunMode.Build);
        yield return LoadMenu();
        bool fail = true;
        Manager.ConfigureRun(LoadCatalog(), LoadGold(), () =>
        {
            if (!fail) return PrepareStage();
            fail = false;
            throw new System.InvalidOperationException("stage preparation failed");
        }, StageRestore(), null, RunMode.Build);

        ClickTwice("New Game");
        Click(ButtonNamed("PopupRight"));
        AssertBody(GameManager.RunFailureMessage);
        Assert.That(SaveFiles(), Is.Empty);
        // 삭제가 끝난 뒤 같은 이름의 파일을 두고, 재시도가 다시 지우지 않는지 확인합니다.
        File.WriteAllText(BuildPathOf(fixture.runId) + ".tmp", "sentinel");

        Click(ButtonNamed("PopupRight"));
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(File.ReadAllText(BuildPathOf(fixture.runId) + ".tmp"), Is.EqualTo("sentinel"));
        Assert.That(SaveFiles().Count(name => name.EndsWith(".json")), Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ReadFailureStaysUntilTheSaveCanBeReadAgain()
    {
        var (fixture, _) = SeedMap(1, StageContent.Shop, mode: RunMode.Build);
        using (File.Open(BuildPathOf(fixture.runId), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            yield return LoadMenu();
            string message = Manager.RunLoadMessage;
            AssertBody(message);
            Assert.That(ButtonNamed("PopupRight").GetComponentInChildren<Text>().text, Is.EqualTo("다시 읽기"));
            Menu.HandleBack();
            AssertBody(message);
            Click(ButtonNamed("PopupRight"));
            AssertBody(message);
            Assert.That(Manager.CanRetryRunLoad, Is.True);
        }
        Click(ButtonNamed("PopupRight"));
        Assert.That(Popup, Is.Null);
        Assert.That(ButtonNamed("Continue").interactable, Is.True);
        Assert.That(Manager.RunInProgressId, Is.EqualTo(fixture.runId));
    }

    [UnityTest]
    public IEnumerator UnsupportedAndCorruptSavesAreAnnouncedOncePerRead()
    {
        var runId = System.Guid.NewGuid().ToString("N");
        string path = BuildPathOf(runId);
        new AtomicCheckpoint<RunCheckpoint>(path, _ => { }).Save(new RunCheckpoint { version = 2, runId = runId });
        string original = File.ReadAllText(path);
        var corrupt = BuildPathOf(System.Guid.NewGuid().ToString("N"));
        File.WriteAllText(corrupt, "damaged");
        File.SetLastWriteTimeUtc(corrupt, System.DateTime.UtcNow.AddMinutes(1));

        yield return LoadMenu();
        StringAssert.Contains("격리했습니다", PopupBody());
        StringAssert.Contains("지원하지 않는 런 저장 버전(2)", PopupBody());
        Click(ButtonNamed("PopupRight"));
        Assert.That(Popup, Is.Null);
        Assert.That(ButtonNamed("Continue").interactable, Is.False);

        // 다시 읽으면 격리 알림은 사라지고 이번 읽기의 결과만 표시합니다.
        yield return LoadMenu();
        StringAssert.DoesNotContain("격리", PopupBody());
        StringAssert.Contains("지원하지 않는 런 저장 버전(2)", PopupBody());
        Click(ButtonNamed("PopupRight"));
        ClickTwice("New Game");
        Assert.That(Popup, Is.Null);
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [UnityTest]
    public IEnumerator ResettingTheBuildRunLeavesTheTestSaveAlone()
    {
        var (testRun, _) = SeedMap(1, StageContent.Shop);
        string testPath = Path.Combine(directory, testRun.runId + ".json");
        string original = File.ReadAllText(testPath);
        var buildCopy = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(testRun));
        MakeStore(RunMode.Build).Save(buildCopy);
        yield return LoadMenu();

        ClickTwice("New Game");
        Click(ButtonNamed("PopupRight"));
        yield return WaitForScene(RunScenes.Build.Map);
        Assert.That(File.Exists(BuildPathOf(testRun.runId)), Is.False);
        Assert.That(File.ReadAllText(testPath), Is.EqualTo(original));
    }

    [UnityTest]
    public IEnumerator SelectedButtonsAndPopupStayInsideTheSafeAreaWithoutOverlap()
    {
        yield return LoadMenu();
        var canvas = Menu.GetComponent<Canvas>();
        var safeArea = Menu.GetComponentInChildren<SafeAreaFitter>();
        Canvas.ForceUpdateCanvases();
        var bounds = ScreenRect((RectTransform)safeArea.transform);
        var logo = ScreenRect((RectTransform)GameObject.Find("Logo").transform);
        AssertInside(bounds, logo, "Logo");
        foreach (var name in MenuButtons)
        {
            var button = (RectTransform)Menu.transform.Find("SafeArea/" + name);
            button.localScale = Vector3.one * BuildMainView.SelectedScale;
            var large = ScreenRect(button);
            AssertInside(bounds, large, name);
            Assert.That(large.Overlaps(logo), Is.False, name);
            foreach (var other in MenuButtons.Where(other => other != name))
                Assert.That(large.Overlaps(ScreenRect((RectTransform)Menu.transform.Find("SafeArea/" + other))),
                    Is.False, name + " / " + other);
            button.localScale = Vector3.one;
        }
        ClickTwice("Quit");
        Canvas.ForceUpdateCanvases();
        AssertInside(bounds, ScreenRect((RectTransform)Popup.transform.Find("SafeArea/Board")), "Popup");
        Assert.That(canvas.GetComponent<CanvasScaler>().screenMatchMode,
            Is.EqualTo(CanvasScaler.ScreenMatchMode.Expand));
    }

    private IEnumerator LoadMenu()
    {
        if (Manager != null) Object.Destroy(Manager.gameObject);
        yield return null;
        yield return Load(RunScenes.Build.Lobby);
    }

    private string BuildPathOf(string runId)
    {
        Directory.CreateDirectory(saveRoot);
        return Path.Combine(saveRoot, runId + ".json");
    }

    // 빌드 저장 폴더의 최상위 파일만 봅니다. 테스트 저장은 하위 Test 폴더를 씁니다.
    private string[] SaveFiles() => Directory.Exists(saveRoot)
        ? Directory.GetFiles(saveRoot).Select(Path.GetFileName).OrderBy(name => name).ToArray()
        : new string[0];

    private static string PopupBody() => Popup.transform.Find("SafeArea/Board/Body").GetComponent<Text>().text;

    private static void AssertBody(string expected)
    {
        Assert.That(Popup, Is.Not.Null, expected);
        Assert.That(PopupBody(), Is.EqualTo(expected));
    }

    private static void AssertScales(string selected)
    {
        foreach (var name in MenuButtons)
            Assert.That(ButtonNamed(name).transform.localScale.x,
                Is.EqualTo(name == selected ? BuildMainView.SelectedScale : 1f).Within(0.0001f), name);
    }

    private static void PointerClick(GameObject target) =>
        ExecuteEvents.ExecuteHierarchy(target, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);

    private static void Submit(Button button) =>
        ExecuteEvents.Execute(button.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);

    private static void AssertCoveredByPopup(Button button)
    {
        var rect = (RectTransform)button.transform;
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.That(hits, Is.Not.Empty, button.name);
        Assert.That(hits[0].gameObject.transform.IsChildOf(Popup.transform), Is.True, button.name);
    }

    private static Rect ScreenRect(RectTransform rect)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
    }

    private static void AssertInside(Rect outer, Rect inner, string label) =>
        Assert.That(inner.xMin >= outer.xMin - 0.5f && inner.yMin >= outer.yMin - 0.5f &&
            inner.xMax <= outer.xMax + 0.5f && inner.yMax <= outer.yMax + 0.5f, Is.True,
            $"{label} {inner} is outside {outer}");
}
#endif
