using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;

namespace ThrowingWorld.Tests.EditMode
{
    // 런 씬 전환 연출 판정(2026-12-07): 지도 ↔ 전투·상점·이벤트와 타이틀 ↔ 튜토리얼은 와이프, 나머지는 와이프가 아닙니다.
    public sealed class ScreenWipeTests
    {
        private static readonly RunScenes[] AllModes = { RunScenes.Build, RunScenes.Test, RunScenes.Tutorial };
        private static readonly RunScenes[] RealRunModes = { RunScenes.Build, RunScenes.Test };

        [TestCaseSource(nameof(AllModes))]
        public void UsesWipeBetweenMapAndNodeContent(RunScenes scenes)
        {
            foreach (var content in new[] { scenes.Battle, scenes.Shop, scenes.Event })
            {
                Assert.That(ScreenWipe.Uses(scenes, scenes.Map, content), Is.True, "map -> " + content);
                Assert.That(ScreenWipe.Uses(scenes, content, scenes.Map), Is.True, content + " -> map");
            }
        }

        // 결과가 전투인 이벤트는 지도를 거치지 않고 이벤트 씬에서 전투 씬으로 바로 갑니다. 그 이동에도 와이프를 씁니다.
        [TestCaseSource(nameof(AllModes))]
        public void UsesWipeWhenAnEventChoiceStartsABattle(RunScenes scenes)
        {
            Assert.That(ScreenWipe.Uses(scenes, scenes.Event, scenes.Battle), Is.True, "event -> battle");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Event, scenes.Shop), Is.False, "event -> shop is not a real move");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Shop, scenes.Battle), Is.False, "shop -> battle is not a real move");
        }

        [TestCaseSource(nameof(RealRunModes))]
        public void DoesNotUseWipeForOtherRunMoves(RunScenes scenes)
        {
            Assert.That(ScreenWipe.Uses(scenes, scenes.Lobby, scenes.Map), Is.False, "title -> map");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Lobby, scenes.Battle), Is.False, "title -> battle (resume)");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Map, scenes.Main), Is.False, "map -> title");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Intermission, scenes.Main), Is.False, "intermission -> title");
        }

        [TestCaseSource(nameof(AllModes))]
        public void DoesNotUseWipeInsideOrAroundIntermission(RunScenes scenes)
        {
            Assert.That(ScreenWipe.Uses(scenes, scenes.Battle, scenes.Intermission), Is.False, "boss -> intermission");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Intermission, scenes.Map), Is.False, "intermission -> map");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Battle, scenes.Battle), Is.False, "battle reload");
            Assert.That(ScreenWipe.Uses(scenes, scenes.Map, scenes.Map), Is.False, "map reload");
        }

        [Test]
        public void UsesWipeWhenEnteringOrLeavingTheTutorial()
        {
            var tutorial = RunScenes.Tutorial;
            Assert.That(ScreenWipe.Uses(tutorial, tutorial.Lobby, tutorial.Map), Is.True, "title -> tutorial map");
            foreach (var scene in new[] { tutorial.Map, tutorial.Battle, tutorial.Shop, tutorial.Event, tutorial.Intermission })
                Assert.That(ScreenWipe.Uses(tutorial, scene, tutorial.Lobby), Is.True, scene + " -> title");
            Assert.That(ScreenWipe.Uses(tutorial, tutorial.Lobby, tutorial.Lobby), Is.False, "title reload");
        }

        [Test]
        public void UsesWipeWhenTheTutorialOpensFromTheRunMap()
        {
            // 지도 설정 창에서 연 튜토리얼: 전환 시점에는 이미 튜토리얼 씬 세트이고, 출발은 실제 런의 지도입니다.
            Assert.That(ScreenWipe.Uses(RunScenes.Tutorial, RunScenes.Build.Map, RunScenes.Tutorial.Map), Is.True);
            // 돌아올 때 메인 화면 → 실제 런 지도는 빌드 씬 세트이며 와이프 판정이 아닙니다(덮인 상태를 그대로 이어 엽니다).
            Assert.That(ScreenWipe.Uses(RunScenes.Build, RunScenes.Build.Lobby, RunScenes.Build.Map), Is.False);
        }

        [Test]
        public void IgnoresMissingValues()
        {
            Assert.That(ScreenWipe.Uses(null, "a", "b"), Is.False);
            Assert.That(ScreenWipe.Uses(RunScenes.Build, null, RunScenes.Build.Map), Is.False);
            Assert.That(ScreenWipe.Uses(RunScenes.Build, RunScenes.Build.Map, ""), Is.False);
        }

        [Test]
        public void OpenRadiusReachesTheFarthestCorner()
        {
            var size = new Vector2(1920, 1080);
            Assert.That(ScreenWipe.OpenRadius(size / 2f, size), Is.EqualTo(Mathf.Sqrt(960 * 960 + 540 * 540)).Within(0.01f));
            Assert.That(ScreenWipe.OpenRadius(new Vector2(200, 100), size),
                Is.EqualTo(Mathf.Sqrt(1720 * 1720 + 980 * 980)).Within(0.01f));
        }
    }
}
