using System;
using System.Collections.Generic;
using NUnit.Framework;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Tests
{
    public sealed class TutorialStageMapTests
    {
        private static readonly StageContent[] Nodes =
            { StageContent.Battle, StageContent.Event, StageContent.Shop, StageContent.Battle };

        [Test]
        public void TutorialScenesPlayTheSameMusicAsRunScenes()
        {
            var tutorial = ThrowingWorld.Unity.RunScenes.Tutorial;
            var build = ThrowingWorld.Unity.RunScenes.Build;
            foreach (var (scene, run) in new[]
                     {
                         (tutorial.Map, build.Map), (tutorial.Battle, build.Battle), (tutorial.Shop, build.Shop),
                         (tutorial.Event, build.Event), (tutorial.Intermission, build.Intermission)
                     })
                Assert.That(ThrowingWorld.Unity.BgmDirector.ScreenFor(scene),
                    Is.EqualTo(ThrowingWorld.Unity.BgmDirector.ScreenFor(run)), scene);
        }

        [Test]
        public void NodesAreVisitedOnlyInOrder()
        {
            var data = TutorialStageMap.Create("stage", Nodes, "Main-003");
            var selection = TutorialStageMap.Restore(data);

            for (int row = 1; row <= Nodes.Length; row++)
            {
                Assert.That(selection.CanSelect((row, 3)), Is.True, $"row {row}");
                if (row < Nodes.Length) Assert.That(selection.CanSelect((row + 1, 3)), Is.False);
                selection.TrySelect((row, 3));
                selection.TryRequestConfirmation();
                selection.TryConfirmSaved((row, 3));
                selection.TryBeginContent((row, 3));
                Assert.That(selection.TryCompleteSaved((row, 3)), Is.True);
            }

            Assert.That(selection.IsFinished, Is.False, "보스 노드가 없습니다.");
            Assert.That(data.events, Has.Count.EqualTo(1));
            Assert.That(data.events[0].row, Is.EqualTo(2));
            Assert.That(data.events[0].eventId, Is.EqualTo("Main-003"));
        }

        [Test]
        public void SingleStartIsRefusedWhenTheMapBranches()
        {
            var graph = new Dictionary<(int row, int col), HashSet<(int row, int col)>>
            {
                { (1, 3), new HashSet<(int row, int col)> { (2, 2), (2, 4) } },
                { (2, 2), new HashSet<(int row, int col)>() },
                { (2, 4), new HashSet<(int row, int col)>() }
            };

            Assert.Throws<ArgumentException>(() => new StageStartSelection(graph));
        }

        [Test]
        public void SingleStartNodeListIsStillRefused()
        {
            Assert.Throws<ArgumentException>(() => new StageStartSelection(new[] { (1, 3) }));
        }
    }
}
