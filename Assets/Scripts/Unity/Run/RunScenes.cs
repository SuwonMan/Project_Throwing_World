using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace ThrowingWorld.Unity
{
    public enum RunMode { Build, Test, Tutorial }

    public sealed class RunScenes
    {
        // 빌드는 첫 화면인 BuildRun이 로비와 메인 화면을 겸합니다.
        // 빌드·튜토리얼의 이벤트는 중간 씬 없이 이벤트 화면 씬을 바로 불러옵니다.
        public static readonly RunScenes Build = new("BuildRun", "BuildRunMap", "BuildRunBattle", "BuildRunShop",
            RunEventEntry.EventSceneName, "BuildRunIntermission", "BuildRun");
        public static readonly RunScenes Test = new(GameManager.Lobby, GameManager.MapScene, GameManager.Arena,
            GameManager.ShopScene, GameManager.EventScene, GameManager.Intermission, GameManager.Main);
        // 튜토리얼 런은 빌드 런 씬의 사본을 따로 씁니다. 끝나면 빌드의 메인 화면으로 돌아갑니다.
        public static readonly RunScenes Tutorial = new("BuildRun", "TutorialMap", "TutorialBattle", "TutorialShop",
            RunEventEntry.EventSceneName, "TutorialIntermission", "BuildRun");

        public string Lobby { get; }
        public string Map { get; }
        public string Battle { get; }
        public string Shop { get; }
        public string Event { get; }
        public string Intermission { get; }
        public string Main { get; }

        private RunScenes(string lobby, string map, string battle, string shop, string runEvent, string intermission, string main)
        {
            Lobby = lobby;
            Map = map;
            Battle = battle;
            Shop = shop;
            Event = runEvent;
            Intermission = intermission;
            Main = main;
        }

        public string[] InBuildOrder() =>
            new[] { Lobby, Map, Battle, Shop, Event, Intermission, Main }.Distinct().ToArray();

#if UNITY_EDITOR
        public const string BuildFolder = "Assets/Scenes/RunBuild/";

        // 빌드 씬 세트의 에셋 경로입니다. 이벤트 화면 씬만 RunBuild 폴더 밖에 있습니다.
        public static string BuildPath(string scene) => scene == RunEventEntry.EventSceneName
            ? $"Assets/Scenes/{scene}.unity"
            : BuildFolder + scene + ".unity";

        public static string TestPath(string scene) => scene switch
        {
            GameManager.Arena or GameManager.ShopScene or GameManager.EventScene => $"Assets/Scenes/{scene}.unity",
            GameManager.Lobby or GameManager.MapScene or GameManager.Intermission or GameManager.Main =>
                $"Assets/Scenes/Tests/{scene}.unity",
            _ => null
        };
#endif

        public static AsyncOperation LoadAsync(string scene)
        {
#if UNITY_EDITOR
            if (!Application.CanStreamedLevelBeLoaded(scene) && TestPath(scene) is { } path)
                return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            return SceneManager.LoadSceneAsync(scene);
        }
    }
}
