using System;
using System.Collections.Generic;
using NUnit.Framework;
using ThrowingWorld.Core;

namespace ThrowingWorld.Tests
{
    public sealed class TutorialRunnerTests
    {
        [Test]
        public void StartEntersTheFirstStepAndRaisesStepEntered()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "tap"), Step("b", 2, "tap") });
            var entered = new List<string>();
            runner.StepEntered += s => entered.Add(s.Id);

            Assert.That(runner.Current, Is.Null);
            runner.Start();

            Assert.That(runner.Current.Id, Is.EqualTo("a"));
            Assert.That(entered, Is.EqualTo(new[] { "a" }));
            Assert.That(runner.IsCompleted, Is.False);
        }

        [Test]
        public void TapAdvancesAndMismatchedKindOrArgIsIgnored()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "skill_used:1"), Step("b", 2, "tap") });
            runner.Start();

            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.SkillUsed, "2")), Is.False);
            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.Tap)), Is.False);
            Assert.That(runner.Current.Id, Is.EqualTo("a"));

            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.SkillUsed, "1")), Is.True);
            Assert.That(runner.Current.Id, Is.EqualTo("b"));
        }

        [TestCase(TutorialSignalKind.EnemyHit, TutorialSignalKind.StaminaReady)]
        [TestCase(TutorialSignalKind.StaminaReady, TutorialSignalKind.EnemyHit)]
        public void CompoundCompletionNeedsBothSignalsInEitherOrder(
            TutorialSignalKind first, TutorialSignalKind second)
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "enemy_hit+stamina_ready"), Step("b", 2, "tap") });
            runner.Start();

            Assert.That(runner.Notify(new TutorialSignal(first)), Is.True);
            Assert.That(runner.Current.Id, Is.EqualTo("a"));
            Assert.That(runner.Notify(new TutorialSignal(first)), Is.False);
            Assert.That(runner.Current.Id, Is.EqualTo("a"));

            Assert.That(runner.Notify(new TutorialSignal(second)), Is.True);
            Assert.That(runner.Current.Id, Is.EqualTo("b"));
        }

        [Test]
        public void SignalsFromEarlierStepsDoNotPreSatisfyTheNextStep()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "tap"), Step("b", 2, "stamina_ready") });
            runner.Start();

            runner.Notify(new TutorialSignal(TutorialSignalKind.StaminaReady));
            runner.Notify(new TutorialSignal(TutorialSignalKind.Tap));

            Assert.That(runner.Current.Id, Is.EqualTo("b"));
        }

        [Test]
        public void NotifyInsideStepEnteredAppliesToTheNewStep()
        {
            var runner = new TutorialRunner(new[]
            {
                Step("a", 1, "tap"), Step("b", 2, "stamina_ready"), Step("c", 3, "tap")
            });
            runner.StepEntered += s =>
            {
                if (s.Id == "b") runner.Notify(new TutorialSignal(TutorialSignalKind.StaminaReady));
            };
            runner.Start();

            runner.Notify(new TutorialSignal(TutorialSignalKind.Tap));

            Assert.That(runner.Current.Id, Is.EqualTo("c"));
        }

        [Test]
        public void CompletedFiresOnceAfterTheLastStepAndLaterSignalsAreIgnored()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "tap") });
            var completed = 0;
            runner.Completed += () => completed++;
            runner.Start();

            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.Tap)), Is.True);
            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.Tap)), Is.False);

            Assert.That(completed, Is.EqualTo(1));
            Assert.That(runner.IsCompleted, Is.True);
            Assert.That(runner.Current, Is.Null);
        }

        [Test]
        public void NotifyBeforeStartIsIgnored()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "tap") });

            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.Tap)), Is.False);
            Assert.That(runner.Current, Is.Null);
            Assert.That(runner.IsCompleted, Is.False);
        }

        [Test]
        public void AbortStopsWithoutRaisingCompleted()
        {
            var runner = new TutorialRunner(new[] { Step("a", 1, "tap"), Step("b", 2, "tap") });
            var completed = 0;
            runner.Completed += () => completed++;
            runner.Start();

            runner.Abort();

            Assert.That(runner.Current, Is.Null);
            Assert.That(runner.IsCompleted, Is.False);
            Assert.That(runner.Notify(new TutorialSignal(TutorialSignalKind.Tap)), Is.False);
            Assert.That(completed, Is.EqualTo(0));
        }

        [Test]
        public void ConstructorRejectsEmptyOrNonAscendingOrder()
        {
            Assert.Throws<ArgumentException>(() => new TutorialRunner(new TutorialStep[0]));
            Assert.Throws<ArgumentException>(() =>
                new TutorialRunner(new[] { Step("a", 2, "tap"), Step("b", 2, "tap") }));
            Assert.Throws<ArgumentException>(() =>
                new TutorialRunner(new[] { Step("a", 3, "tap"), Step("b", 1, "tap") }));
        }

        [Test]
        public void ParserAcceptsAllDocumentedValuesAndRejectsUnknown()
        {
            Assert.That(TutorialStepParser.ParseTime("keep"), Is.EqualTo(TutorialTimeMode.Keep));
            Assert.That(TutorialStepParser.ParseTime("pause"), Is.EqualTo(TutorialTimeMode.Pause));
            Assert.That(TutorialStepParser.ParseTime("run"), Is.EqualTo(TutorialTimeMode.Run));
            Assert.Throws<FormatException>(() => TutorialStepParser.ParseTime("Pause"));
            Assert.Throws<FormatException>(() => TutorialStepParser.ParseTime(""));

            var single = TutorialStepParser.ParseCompletion("skill_used:2");
            Assert.That(single, Has.Length.EqualTo(1));
            Assert.That(single[0].Kind, Is.EqualTo(TutorialSignalKind.SkillUsed));
            Assert.That(single[0].Arg, Is.EqualTo("2"));

            var compound = TutorialStepParser.ParseCompletion("enemy_hit+stamina_ready");
            Assert.That(compound, Has.Length.EqualTo(2));
            Assert.That(compound[0].Kind, Is.EqualTo(TutorialSignalKind.EnemyHit));
            Assert.That(compound[1].Kind, Is.EqualTo(TutorialSignalKind.StaminaReady));

            foreach (var ok in new[]
            {
                "tap", "battle_won", "reward_card_chosen", "equip_slot_chosen:5",
                "equip_confirmed", "reward_claimed", "skill_used:1"
            })
                Assert.DoesNotThrow(() => TutorialStepParser.ParseCompletion(ok), ok);

            foreach (var bad in new[] { "skill_used", "skill_used:9", "skill_used:0", "jump", "tap+", "", "tap:1" })
                Assert.Throws<FormatException>(() => TutorialStepParser.ParseCompletion(bad), bad);

            Assert.That(TutorialStepParser.ParseAction("fire_enemy"), Is.EqualTo(TutorialEntryAction.FireEnemy));
            Assert.That(TutorialStepParser.ParseAction("show_reward"), Is.EqualTo(TutorialEntryAction.ShowReward));
            Assert.That(TutorialStepParser.ParseAction("none"), Is.EqualTo(TutorialEntryAction.None));
            Assert.That(TutorialStepParser.ParseAction(""), Is.EqualTo(TutorialEntryAction.None));
            Assert.Throws<FormatException>(() => TutorialStepParser.ParseAction("explode"));
        }

        [Test]
        public void RequirementWithEmptyArgMatchesAnyArg()
        {
            var requirement = new TutorialRequirement(TutorialSignalKind.SkillUsed, "");

            Assert.That(requirement.Matches(new TutorialSignal(TutorialSignalKind.SkillUsed, "3")), Is.True);
            Assert.That(requirement.Matches(new TutorialSignal(TutorialSignalKind.Tap)), Is.False);
        }

        private static TutorialStep Step(string id, int order, string completion)
        {
            return new TutorialStep(id, order, "", "", "", TutorialTimeMode.Keep, "",
                TutorialStepParser.ParseCompletion(completion), TutorialEntryAction.None, 0f);
        }
    }
}
