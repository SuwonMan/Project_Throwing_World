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
        public static readonly RunScenes Build = new("BuildRun", "BuildRunMap", "BuildRunBattle", "BuildRunShop",
            "BuildRunEvent", "BuildRunIntermission", "BuildRun");
        public static readonly RunScenes Test = new(GameManager.Lobby, GameManager.MapScene, GameManager.Arena,
            GameManager.ShopScene, GameManager.EventScene, GameManager.Intermission, GameManager.Main);
        // 튜토리얼 런은 빌드 런 씬의 사본을 따로 씁니다. 끝나면 빌드의 메인 화면으로 돌아갑니다.
        public static readonly RunScenes Tutorial = new("BuildRun", "TutorialMap", "TutorialBattle", "TutorialShop",
            "TutorialEvent", "TutorialIntermission", "BuildRun");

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
