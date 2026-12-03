#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// 런 전투 일시정지 버튼과 팝업을 실제 런 흐름에서 확인합니다(전투 일시정지 설계 문서).
public sealed partial class RunIntegrationPlayTests
{
    private static BattlePauseControl PauseControl => Battle.GetComponent<BattlePauseControl>();

    private static IEnumerator EnterRunBattle()
    {
        Time.timeScale = 1f;
        var (_, node) = SeedMap(1, StageContent.Battle);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.Arena);
        yield return null;
    }

    private static Button PopupButton(string name) =>
        Object.FindObjectsByType<MapSettingsView>(FindObjectsSortMode.None).Single()
            .GetComponentsInChildren<Button>(true).Single(b => b.name == name);

    private static int OpenPopups() => Object.FindObjectsByType<MapSettingsView>(FindObjectsSortMode.None).Length;

    [UnityTest]
    public IEnumerator PauseButtonFreezesTheBattleAndContinueResumes()
    {
        try
        {
            yield return EnterRunBattle();
            // 회복이 보이도록 스태미나를 먼저 씁니다.
            Assert.That(Battle.Character.State.TrySpendStamina(20f), Is.True);
            yield return null;

            Click(ButtonNamed("PauseButton"));
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Assert.That(PauseControl.State, Is.EqualTo(BattlePauseControl.PauseState.Paused));
            Assert.That(OpenPopups(), Is.EqualTo(1));
            // 이미 나고 있던 효과음까지 멈추고(전체 소리 정지), BGM만 예외로 계속 들립니다(리뷰 지적 2).
            Assert.That(AudioListener.pause, Is.True, "Sound effects already playing stop too.");
            Assert.That(BgmPlayer.Instance.GetComponent<AudioSource>().ignoreListenerPause, Is.True, "BGM keeps playing.");
            var view = Object.FindAnyObjectByType<MapSettingsView>();
            Assert.That(view.GetComponentsInChildren<Text>(true).Select(t => t.text), Has.Member(PausePopupUI.PauseTitle));

            float stamina = Battle.Character.State.CurrentStamina;
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(Battle.Character.State.CurrentStamina, Is.EqualTo(stamina), "Nothing regenerates while paused.");

            Click(PopupButton("계속하기"));
            yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(AudioListener.pause, Is.False);
            Assert.That(OpenPopups(), Is.Zero);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Battle.Character.State.CurrentStamina <= stamina && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Battle.Character.State.CurrentStamina, Is.GreaterThan(stamina), "The battle runs again.");
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    [UnityTest]
    // 일시정지 창에는 X가 없습니다(2026-12-03 사용자 결정). 뒤로 가기는 계속하기와 같이 재개합니다.
    public IEnumerator BackKeyAlsoResumesAndThereIsNoCloseButton()
    {
        try
        {
            yield return EnterRunBattle();
            Click(ButtonNamed("PauseButton"));
            var view = Object.FindAnyObjectByType<MapSettingsView>();
            Assert.That(view.GetComponentsInChildren<Button>(true).Any(b => b.name == "닫기"), Is.False);
            Assert.That(Object.FindAnyObjectByType<StageMapPopupHost>().HandleBack(), Is.True);
            yield return null;

            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(PauseControl.State, Is.EqualTo(BattlePauseControl.PauseState.Running));
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    [UnityTest]
    public IEnumerator OverlappingCloseRequestsResumeOnce()
    {
        try
        {
            yield return EnterRunBattle();
            Click(ButtonNamed("PauseButton"));
            var resume = PopupButton("계속하기");
            var host = Object.FindAnyObjectByType<StageMapPopupHost>();

            Assert.DoesNotThrow(() =>
            {
                resume.onClick.Invoke();
                resume.onClick.Invoke();
                host.HandleBack();
            });
            yield return null;

            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(PauseControl.State, Is.EqualTo(BattlePauseControl.PauseState.Running));
            Assert.That(OpenPopups(), Is.Zero);
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    [UnityTest]
    public IEnumerator AppBackgroundPausesOnlyWhileRunning()
    {
        try
        {
            yield return EnterRunBattle();
            var control = PauseControl;
            control.SendMessage("OnApplicationPause", true);
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Paused));
            control.SendMessage("OnApplicationPause", true);
            yield return null;
            Assert.That(OpenPopups(), Is.EqualTo(1), "A second background event opens nothing new.");

            Click(PopupButton("계속하기"));
            yield return null;
            Win(Battle, 20);
            yield return null;
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Ended));
            var button = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(b => b.name == "PauseButton");
            Assert.That(button.gameObject.activeInHierarchy, Is.False, "The pause button hides once the battle is decided.");

            control.SendMessage("OnApplicationPause", true);
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Ended));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    [UnityTest]
    public IEnumerator ReinitializingKeepsOneControl()
    {
        yield return EnterRunBattle();
        // 저장된 전투 단계에서 이어하기로 같은 전투에 다시 들어갑니다.
        yield return Resume();
        yield return WaitForScene(GameManager.Arena);
        yield return null;

        Assert.That(Object.FindObjectsByType<BattlePauseControl>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        Assert.That(Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Count(b => b.name == "PauseButton"), Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator LeavingWhilePausedRestoresTimeScale()
    {
        try
        {
            yield return EnterRunBattle();
            Click(ButtonNamed("PauseButton"));
            Assert.That(Time.timeScale, Is.EqualTo(0f));

            yield return Load(GameManager.MapScene);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(AudioListener.pause, Is.False);
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    // 팝업을 만들다 실패해도 전투가 멈춘 채 남지 않아야 합니다(최종 리뷰 I1).
    [UnityTest]
    public IEnumerator FailedPopupLeavesTheBattleRunning()
    {
        try
        {
            yield return EnterRunBattle();
            var control = PauseControl;
            var host = Object.FindAnyObjectByType<StageMapPopupHost>(FindObjectsInactive.Include);
            Object.DestroyImmediate(host.Slot.gameObject);

            Assert.That(() => control.Pause(), Throws.Exception);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(AudioListener.pause, Is.False, "Sound effects come back too.");
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Running));
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    // 멈춘 채 전투 결과가 정해져도 효과음 정지가 풀려야 합니다(PR 리뷰 테스트 보강).
    [UnityTest]
    public IEnumerator ResultWhilePausedReleasesTheSound()
    {
        try
        {
            yield return EnterRunBattle();
            var control = PauseControl;
            Click(ButtonNamed("PauseButton"));
            Assert.That(AudioListener.pause, Is.True);

            Win(Battle, 20);
            yield return null;
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Ended));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(AudioListener.pause, Is.False);
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    // 멈춘 채 같은 전투를 다시 초기화(Attach → Restart)해도 효과음 정지가 풀려야 합니다(PR 리뷰 테스트 보강).
    [UnityTest]
    public IEnumerator RestartWhilePausedReleasesTheSound()
    {
        try
        {
            yield return EnterRunBattle();
            var control = PauseControl;
            Click(ButtonNamed("PauseButton"));
            Assert.That(AudioListener.pause, Is.True);

            control.SendMessage("Restart");
            Assert.That(control.State, Is.EqualTo(BattlePauseControl.PauseState.Running));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(AudioListener.pause, Is.False);
            yield return null;
        }
        finally
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    // 상점·이벤트 화면에도 같은 자리에 일시정지 버튼이 있고, 같은 볼륨 창을 엽니다(2026-12-03 사용자 결정).
    // 전투가 없으므로 시간은 멈추지 않고, 어두운 배경이 화면 입력을 막습니다.
    [UnityTest]
    public IEnumerator ShopShowsThePauseButtonAndVolumePopup()
    {
        var (_, node) = SeedMap(1, StageContent.Shop);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        Assert.That(GameObject.Find("PauseButton"), Is.Null, "The map has its own settings button.");
        EnterNode(node);
        yield return WaitForScene(GameManager.ShopScene);
        yield return AssertPauseButtonOpensVolumePopup();
    }

    [UnityTest]
    public IEnumerator EventShowsThePauseButtonAndVolumePopup()
    {
        var (_, node) = SeedMap(1, StageContent.Event);
        yield return Resume();
        yield return WaitForScene(GameManager.MapScene);
        EnterNode(node);
        yield return WaitForScene(GameManager.EventScene);
        yield return WaitForEvent();
        yield return AssertPauseButtonOpensVolumePopup();
    }

    private static IEnumerator AssertPauseButtonOpensVolumePopup()
    {
        Assert.That(Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Count(b => b.name == "PauseButton"), Is.EqualTo(1));
        Click(ButtonNamed("PauseButton"));
        Assert.That(OpenPopups(), Is.EqualTo(1));
        var view = Object.FindAnyObjectByType<MapSettingsView>();
        Assert.That(view.GetComponentsInChildren<Text>(true).Select(t => t.text), Has.Member(PausePopupUI.PauseTitle));
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        Assert.That(AudioListener.pause, Is.False, "Shop and event screens do not stop sounds.");
        Click(PopupButton("계속하기"));
        yield return null;
        Assert.That(OpenPopups(), Is.Zero);
    }

    [UnityTest]
    public IEnumerator TestButtonSitsLeftOfPause()
    {
        yield return EnterRunBattle();
        Assume.That(Manager.HasRunTestTools, Is.True);
        var corners = new Vector3[4];
        ((RectTransform)ButtonNamed("몬스터 즉시 처치").transform).GetWorldCorners(corners);
        float testRight = corners[2].x;
        ((RectTransform)ButtonNamed("PauseButton").transform).GetWorldCorners(corners);
        float pauseLeft = corners[0].x;

        Assert.That(testRight, Is.LessThan(pauseLeft));
    }
}
#endif
