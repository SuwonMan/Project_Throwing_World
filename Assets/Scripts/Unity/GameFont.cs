using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 게임 전체 글꼴(PF스타더스트)을 한 곳에서 관리합니다. 글꼴 파일: Assets/Resources/Fonts/PFStardust.ttf
    // - 씬이 열릴 때 그 씬의 모든 Text에 자동으로 입힙니다. (꺼져 있는 오브젝트 포함)
    // - 코드로 Text를 새로 만들거나 프리팹을 복제(Instantiate)할 때는 GameFont.Apply(오브젝트)를 불러 주세요.
    public static class GameFont
    {
        private const string ResourcePath = "Fonts/PFStardust";
        private static Font font;
        private static bool searched;

        // 글꼴 파일이 없으면 null을 돌려주고, 그때는 기존 글꼴을 그대로 씁니다.
        public static Font Current
        {
            get
            {
                if (font == null && !searched)
                {
                    searched = true;
                    font = Resources.Load<Font>(ResourcePath);
                    if (font == null) Debug.LogWarning($"게임 글꼴을 찾지 못했습니다: Resources/{ResourcePath}");
                }
                return font;
            }
        }

        public static void Apply(GameObject root)
        {
            var target = Current;
            if (target == null || root == null) return;
            foreach (var text in root.GetComponentsInChildren<Text>(true))
                if (text.font != target) text.font = target;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            // -=를 먼저 하는 이유: 에디터 설정에 따라 Play를 다시 눌러도 이 함수가 중복 등록되지 않게 하기 위함입니다.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects()) Apply(root);
        }
    }
}
