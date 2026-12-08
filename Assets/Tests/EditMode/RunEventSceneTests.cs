using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Tests.EditMode
{
    // 빌드·튜토리얼 런은 중간 씬 없이 이벤트 화면 씬(CommonEvent)을 바로 불러옵니다.
    // 중간 씬을 거치면 화면이 뜨기 전에 와이프가 걷혀 빈 배경이 보였습니다(2026-12-07).
    public sealed class RunEventSceneTests
    {
        [Test]
        public void BuildAndTutorialRunsLoadTheEventScreenDirectly()
        {
            Assert.That(RunScenes.Build.Event, Is.EqualTo(RunEventEntry.EventSceneName));
            Assert.That(RunScenes.Tutorial.Event, Is.EqualTo(RunEventEntry.EventSceneName));
            Assert.That(RunScenes.Test.Event, Is.EqualTo(GameManager.EventScene), "에디터 테스트 런은 그대로입니다.");
        }

        [Test]
        public void EventScreenSceneHasTheRunConnectionAndItsOwnEventSystem()
        {
            var path = RunScenes.BuildPath(RunScenes.Build.Event);
            // 에디터에 이미 열어 둔 씬은 그대로 두고, 이 테스트가 연 경우에만 닫습니다.
            bool openedHere = !SceneManager.GetSceneByPath(path).isLoaded;
            var scene = openedHere
                ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive)
                : SceneManager.GetSceneByPath(path);
            try
            {
                var roots = scene.GetRootGameObjects();
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<RunEventEntry>(true)).Count(), Is.EqualTo(1),
                    "Run Tools/Throwing World/Events/Connect Run Event Scene.");
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<EventSystem>(true)).Count(), Is.EqualTo(1));
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void BuildListHasTheEventScreenAndNotTheReplacedScenes()
        {
            var enabled = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            Assert.That(enabled, Does.Contain(RunScenes.BuildPath(RunEventEntry.EventSceneName)));
            Assert.That(enabled, Does.Not.Contain("Assets/Scenes/RunBuild/BuildRunEvent.unity"));
            Assert.That(enabled, Does.Not.Contain("Assets/Scenes/Tutorial/TutorialEvent.unity"));
        }
    }
}
