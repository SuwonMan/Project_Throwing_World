using System;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;

namespace ThrowingWorld.Tests
{
    public sealed class MonsterSkillPatternTests
    {
        private sealed class FixedRandom : Random
        {
            public double Roll;
            public bool ChooseMaximum;
            public override double NextDouble() => Roll;
            public override int Next(int min, int max) => ChooseMaximum ? max - 1 : min;
        }

        [TestCase("pat_kinggob_a", 0.7, 2, 0.6, 3)]
        [TestCase("pat_kinggob_a", 0.95, 3, 0.61, 2)]
        [TestCase("pat_troll_a", 0.7, 2, 0.4, 1)]
        [TestCase("pat_troll_a", 0.2, 0, 0.75, 2)]
        public void ImportedPatternsUseInitialThenSuccessfulSlotRow(string id, double first, int a, double next, int b)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<MonsterPatternCatalog>("Assets/Data/Generated/MonsterPatternCatalog.asset");
            var pattern = catalog.Patterns.Single(p => p.Id == id);
            var random = new FixedRandom { Roll = first };
            var rules = pattern.CreateDecisions(random);
            var owner = new Combatant("test", 1, 1, 10, 0);
            var skills = new SkillManager(owner, pattern.Slots.Select(s => new SkillSlotSettings(0, 0)).ToArray());
            skills.StartBattle(0);
            var interval = pattern.MinSelectionIntervalFrames / 30d;
            rules.Tick(interval / 2, owner, skills, _ => throw new AssertionException("Early selection"));
            rules.Tick(interval / 2, owner, skills, _ => true);
            Assert.That(rules.LastSuccess, Is.EqualTo(a));
            random.Roll = next;
            rules.Tick(interval, owner, skills, _ => true);
            Assert.That(rules.LastSuccess, Is.EqualTo(b));
        }

        [TestCase(false, 30)]
        [TestCase(true, 120)]
        public void IntervalUsesInclusiveFramesAndLowStaminaCancelsPendingChoice(bool maximum, int frames)
        {
            var pattern = AssetDatabase.LoadAssetAtPath<MonsterPatternCatalog>("Assets/Data/Generated/MonsterPatternCatalog.asset")
                .Patterns.Single(p => p.Id == "pat_gob_a");
            var rules = pattern.CreateDecisions(new FixedRandom { ChooseMaximum = maximum });
            var owner = new Combatant("test", 1, 1, 10, 1);
            var skills = new SkillManager(owner, pattern.Slots.Select(_ => new SkillSlotSettings(0, 0)).ToArray());
            skills.StartBattle(0);
            bool Unexpected(int _) => throw new AssertionException("Early selection");
            rules.Tick((frames - 1) / 30d, owner, skills, Unexpected);
            owner.TrySpendStamina(8);
            rules.Tick(1 / 30d, owner, skills, Unexpected);
            Assert.That(rules.Recovering);
            owner.TickRegen(2);
            rules.Tick(1, owner, skills, Unexpected);
            Assert.That(rules.Recovering, Is.False);
            rules.Tick((frames - 1) / 30d, owner, skills, Unexpected);
            rules.Tick(1 / 30d, owner, skills, _ => true);
            Assert.That(rules.LastSuccess, Is.Zero);
        }

        [Test]
        public void FailedSelectionWaitsAndRecoveryExitStartsAFullInterval()
        {
            var owner = new Combatant("test", 1, 1, 10, 1);
            var skills = new SkillManager(owner, new[] { new SkillSlotSettings(8, 1), new SkillSlotSettings(11, 1) });
            skills.StartBattle(0);
            var rules = new MonsterSkillPattern(new[] { 1f, 1f }, new float[,] { { 0, 1 }, { 1, 0 } },
                0.2f, 0.4f, () => 1, () => 0);
            int attempts = 0;
            bool Use(int i)
            {
                attempts++;
                return skills.TryUseSkill(i + 1, attempts, () => attempts != 1) == SkillUseResult.Success;
            }
            rules.Tick(1, owner, skills, Use);
            Assert.That(attempts, Is.Zero);
            skills.TickCooldowns(1, 1);
            rules.Tick(1, owner, skills, Use);
            Assert.That(attempts, Is.EqualTo(1));
            Assert.That(rules.LastSuccess, Is.EqualTo(-1));
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(owner.CurrentStamina, Is.EqualTo(10));
            rules.Tick(1, owner, skills, Use);
            Assert.That(rules.LastSuccess, Is.Zero);
            Assert.That(rules.Recovering);
            owner.TickRegen(1);
            rules.Tick(1, owner, skills, Use);
            Assert.That(rules.Recovering);
            owner.TickRegen(1);
            skills.TickCooldowns(2, 3);
            rules.Tick(2, owner, skills, Use);
            Assert.That(rules.Recovering, Is.False);
            rules.Tick(0.9, owner, skills, Use);
            Assert.That(attempts, Is.EqualTo(2));
            rules.Tick(0.1, owner, skills, Use);
            Assert.That(attempts, Is.EqualTo(3));
            Assert.That(rules.LastSuccess, Is.Zero);
            Assert.That(skills.GetRemainingCooldown(2), Is.Zero);
            Assert.That(owner.CurrentStamina, Is.EqualTo(4));
        }
    }
}
