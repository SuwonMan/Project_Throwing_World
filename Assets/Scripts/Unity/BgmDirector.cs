using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    // 씬 로드와 이벤트 결과를 BGM 요청으로 바꿉니다(BGM 설계 문서 6.3).
    // 곡을 고르는 규칙은 Core의 BgmRules, 재생은 BgmPlayer가 맡습니다.
    public static class BgmDirector
    {
        // 도메인 리로드가 꺼져 있어도 구독이 한 번만 남도록 해제 후 다시 등록합니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static BgmScreen ScreenFor(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return BgmScreen.Other;
            foreach (var scenes in new[] { RunScenes.Build, RunScenes.Test })
            {
                if (sceneName == scenes.Lobby || sceneName == scenes.Main) return BgmScreen.Title;
                if (sceneName == scenes.Map) return BgmScreen.Map;
                if (sceneName == scenes.Shop) return BgmScreen.Shop;
                if (sceneName == scenes.Event) return BgmScreen.Event;
                if (sceneName == scenes.Battle) return BgmScreen.Battle;
                if (sceneName == scenes.Intermission) return BgmScreen.Intermission;
            }
            return BgmScreen.Other;
        }

        // 런이 없거나 이전 방식(legacy) 런이면 타이틀 외 화면은 곡을 바꾸지 않습니다.
        public static BgmContext ContextFor(BgmScreen screen, RunData run, bool eventBattlePending)
        {
            if (run == null || run.RunId == null)
                return new BgmContext(screen == BgmScreen.Title ? BgmScreen.Title : BgmScreen.Other,
                    RunPhase.Main, 0, default, null, eventBattlePending);
            return new BgmContext(screen, run.Phase, run.Floor, run.Content.NodeType, run.MonsterId, eventBattlePending);
        }

        // 이벤트 화면이 결과까지 다 그린 뒤 부릅니다. 저장된 전투 결과로 다시 들어온 경우 곡 없이 정적을 유지합니다.
        public static void EventShown(bool battlePending) =>
            BgmPlayer.Request(BgmRules.Select(ContextFor(BgmScreen.Event, CurrentRun, battlePending)));

        // 이벤트 결과가 전투로 확정되는 순간 페이드 없이 곡을 끕니다.
        public static void EventBattleConfirmed() => BgmPlayer.Request(BgmCue.Silence);

        private static RunData CurrentRun => GameManager.Instance != null ? GameManager.Instance.CurrentRun : null;

        // 화면이 바뀐 로드인지입니다. 에디터에서 열린 씬으로 바로 Play하면 첫 씬은 Single이 아닌 내부 값(4)으로 들어오므로
        // Additive(이벤트 화면 위 CommonEvent 등)만 무시합니다.
        public static bool ReplacesScreen(LoadSceneMode mode) => mode != LoadSceneMode.Additive;

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!ReplacesScreen(mode)) return;
            BgmPlayer.ClearDuck();
            BgmPlayer.SetListenerFallback(HasEnabledListener(scene));

            var screen = ScreenFor(scene.name);
            if (screen == BgmScreen.Event) return; // RunEventEntry가 결과 복원까지 마친 뒤 EventShown으로 정합니다.
            BgmPlayer.Request(BgmRules.Select(ContextFor(screen, CurrentRun, false)));
        }

        private static bool HasEnabledListener(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var listener in root.GetComponentsInChildren<AudioListener>())
                if (listener.isActiveAndEnabled) return true;
            return false;
        }
    }
}
