using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    // 통합 런의 이벤트 씬(테스트 RunEvent, 빌드·튜토리얼 CommonEvent)에 RunEventEntry를 한 번만 배치하고,
    // CommonEvent 씬을 Build Settings에 등록합니다. 다시 실행해도 중복으로 만들지 않습니다.
    // CommonEvent가 대신하는 이전 이벤트 씬은 파일을 남기고 빌드 목록에서만 뺍니다.
    // RunEventEntry가 EventEntryRequested를 구독하면 GameManager는 임시 "다음" 패널 대신 이 화면을 씁니다.
    public static class RunEventEntrySetup
    {
        public static string[] RunEventScenePaths => new[]
        {
            RunScenes.TestPath(RunScenes.Test.Event),
            RunScenes.BuildPath(RunScenes.Build.Event),
        };

        private static readonly string[] ReplacedScenePaths =
        {
            RunScenes.BuildFolder + "BuildRunEvent.unity",
            TutorialRunSetup.SceneFolder + "/TutorialEvent.unity",
        };

        [MenuItem("Tools/Throwing World/Events/Connect Run Event Scene")]
        public static void Connect()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var before = EditorSceneManager.GetSceneManagerSetup();
            var report = new System.Text.StringBuilder();
            foreach (var path in RunEventScenePaths)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                {
                    Debug.LogWarning($"{path} does not exist. Run Tools/Throwing World/Configure Run Integration Scenes first.");
                    report.Append(path).Append(": missing; ");
                    continue;
                }
                var scene = EditorSceneManager.OpenScene(path,
                    Application.isBatchMode ? OpenSceneMode.Single : OpenSceneMode.Additive);
                bool exists = scene.GetRootGameObjects().Any(root => root.GetComponentInChildren<RunEventEntry>(true) != null);
                if (!exists)
                {
                    var entry = new GameObject("RunEventEntry");
                    SceneManager.MoveGameObjectToScene(entry, scene);
                    entry.AddComponent<RunEventEntry>();
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                report.Append(path).Append(exists ? ": already present; " : ": added; ");
                if (!Application.isBatchMode && scene != SceneManager.GetActiveScene()) EditorSceneManager.CloseScene(scene, true);
            }
            if (!Application.isBatchMode && before.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(before);

            var scenes = EditorBuildSettings.scenes.ToList();
            var existing = scenes.FirstOrDefault(item => item.path == StageEventSetup.ScenePath);
            if (existing == null) scenes.Add(new EditorBuildSettingsScene(StageEventSetup.ScenePath, true));
            else existing.enabled = true;
            scenes.RemoveAll(item => ReplacedScenePaths.Contains(item.path));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log($"RunEventEntry — {report}{StageEventSetup.ScenePath} registered in Build Settings.");
        }
    }
}
