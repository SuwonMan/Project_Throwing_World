using System;
using System.Collections.Generic;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    /// <summary>
    /// 튜토리얼 런의 씬 사본, 빌드 설정, 이미지 임포트 설정, 데이터 에셋을 준비합니다. 다시 실행해도 기존 씬은 덮어쓰지 않습니다.
    /// </summary>
    public static class TutorialRunSetup
    {
        public const string SceneFolder = "Assets/Scenes/Tutorial";
        private const string PendingKey = "ThrowingWorld.TutorialRunTest.Pending";

        private static readonly string[] SpritePaths =
        {
            "Assets/Resources/TutorialPortraits/mystery.png",
            "Assets/Resources/TutorialUI/finger.png",
            "Assets/Resources/TutorialUI/lane_guide.png"
        };

        public static IEnumerable<(string source, string target)> ScenePaths()
        {
            var build = RunScenes.Build;
            var tutorial = RunScenes.Tutorial;
            foreach (var (from, to) in new[]
                     {
                         (build.Map, tutorial.Map), (build.Battle, tutorial.Battle), (build.Shop, tutorial.Shop),
                         (build.Event, tutorial.Event), (build.Intermission, tutorial.Intermission)
                     })
                yield return (RunScenes.BuildFolder + from + ".unity", $"{SceneFolder}/{to}.unity");
        }

        [MenuItem("Tools/Throwing World/Setup Tutorial Run")]
        public static void Setup()
        {
            if (!AssetDatabase.IsValidFolder(SceneFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "Tutorial");
            foreach (var (source, target) in ScenePaths())
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null) continue;
                if (!AssetDatabase.CopyAsset(source, target))
                    throw new InvalidOperationException($"Could not copy {source} to {target}.");
            }

            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (var (_, target) in ScenePaths())
                if (!scenes.Exists(scene => scene.path == target)) scenes.Add(new EditorBuildSettingsScene(target, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            foreach (var path in SpritePaths) ImportSprite(path);
            TutorialRunImporter.Import();
            AssetDatabase.SaveAssets();
        }

        private static void ImportSprite(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException("Missing tutorial image: " + path);
            // 손가락 커서는 큰 그림을 줄여 쓰고, 나머지는 픽셀 그림입니다.
            var filter = path.EndsWith("finger.png", StringComparison.Ordinal) ? FilterMode.Bilinear : FilterMode.Point;
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single &&
                !importer.mipmapEnabled && importer.filterMode == filter &&
                importer.textureCompression == TextureImporterCompression.Uncompressed) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = filter;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        [MenuItem("Tools/Throwing World/Run Tutorial Run Test")]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                Launch();
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try { Setup(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                return;
            }
            SessionState.SetBool(PendingKey, true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void Register()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseBool(PendingKey);
                SceneManager.sceneLoaded -= LaunchOnLobby;
                return;
            }
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            Launch();
        }

        private static void Launch()
        {
            SceneManager.sceneLoaded -= LaunchOnLobby;
            SceneManager.sceneLoaded += LaunchOnLobby;
            EditorSceneManager.LoadSceneAsyncInPlayMode(RunScenes.BuildFolder + RunScenes.Build.Lobby + ".unity",
                new LoadSceneParameters(LoadSceneMode.Single));
        }

        private static void LaunchOnLobby(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != RunScenes.Build.Lobby) return;
            SceneManager.sceneLoaded -= LaunchOnLobby;
            TutorialDirector.Launch();
        }
    }
}
