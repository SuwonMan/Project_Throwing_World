using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 런의 상점·이벤트 화면 오른쪽 위에 일시정지 버튼을 둡니다(2026-12-03 사용자 결정).
    /// 전투와 같은 버튼·볼륨 창(제목 "일시 정지", BGM·SFX 막대, 계속하기)을 쓰지만, 멈출 전투가 없으므로 시간은 그대로 두고
    /// 창의 어두운 배경이 화면 입력을 막습니다. GameManager를 고치지 않도록 씬 로드에서 스스로 붙습니다(BgmDirector와 같은 방식).
    /// </summary>
    public sealed class ScreenPauseButton : MonoBehaviour
    {
        private StageMapPopupHost popups;
        private GameObject buttonRoot;
        private GameObject popupRoot;

        // 도메인 리로드가 꺼져 있어도 구독이 겹치지 않도록 먼저 뺍니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!BgmDirector.ReplacesScreen(mode) || GameManager.Instance == null) return;
            var screen = BgmDirector.ScreenFor(scene.name);
            if (screen != BgmScreen.Shop && screen != BgmScreen.Event) return;
            var go = new GameObject("Screen Pause");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<ScreenPauseButton>().Build(scene);
        }

        private void Build(Scene scene)
        {
            buttonRoot = BattlePauseControl.CreateButtonRoot(scene, "Screen Pause Button", null, out var parent);
            BattlePauseControl.AddPauseButton(parent, Open);
            popups = BattlePauseControl.CreatePopupHost(scene, "Screen Pause Popup", out popupRoot);
        }

        private void Open()
        {
            AudioVolume.Save();
            BattlePauseControl.OpenPausePopup(popups);
        }

        // 볼륨을 바꾼 뒤 홈으로 나가 앱이 종료돼도 값이 남도록 저장합니다.
        private void OnApplicationPause(bool paused)
        {
            if (paused) AudioVolume.Save();
        }

        private void OnDestroy()
        {
            if (buttonRoot != null) Destroy(buttonRoot);
            if (popupRoot != null) Destroy(popupRoot);
        }
    }
}
