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
        // NextDouble() 호출 순서대로 값을 돌려준다. 호출 순서: 첫 주기 추첨 -> (슬롯 추첨 -> 다음 주기 추첨)을 반복.
        // 마지막 값은 이후 호출에도 반복된다. 주기는 min + draw * (max - min)이므로 draw 0은 최소, 1은 최대 주기다.
        private sealed class FixedRandom : Random
        {
            private readonly double[] draws;
            private int index;
            public FixedRandom(params double[] draws) => this.draws = draws;
            public override double NextDouble() => draws[Math.Min(index++, draws.Length - 1)];
        }

        private static MonsterPatternCatalog LoadCatalog() =>
            AssetDatabase.LoadAssetAtPath<MonsterPatternCatalog>("Assets/Data/Generated/MonsterPatternCatalog.asset");

        [TestCase("pat_kinggob_a", 0.7, 2, 0.6, 3)]
        [TestCase("pat_kinggob_a", 0.95, 3, 0.61, 2)]
        [TestCase("pat_troll_a", 0.7, 2, 0.4, 1)]
        [TestCase("pat_troll_a", 0.2, 0, 0.75, 2)]
        public void ImportedPatternsUseInitialThenSuccessfulSlotRow(string id, double first, int a, double next, int b)
        {
            var pattern = LoadCatalog().Patterns.Single(p => p.Id == id);
            var rules = pattern.CreateDecisions(new FixedRandom(0, first, 0, next, 0));
            var owner = new Combatant("test", 1, 1, 10, 0);
            var skills = new SkillManager(owner, pattern.Slots.Select(s => new SkillSlotSettings(0, 0)).ToArray());
            skills.StartBattle(0);
            double interval = pattern.MinSelectionIntervalSeconds;
            rules.Tick(interval / 2, owner, skills, _ => throw new AssertionException("Early selection"));
            rules.Tick(interval / 2, owner, skills, _ => true);
            Assert.That(rules.LastSuccess, Is.EqualTo(a));
            rules.Tick(interval, owner, skills, _ => true);
            Assert.That(rules.LastSuccess, Is.EqualTo(b));
        }

        [Test]
        public void OmittedFromStateRowsUseStartWeightsAndExplicitRowsOverrideThem()
        {
            var pattern = LoadCatalog().Patterns.Single(p => p.Id == "pat_devilsl_a");
            float[] Row(string previous) => pattern.Transitions.Where(t => t.PreviousSlotId == previous).Select(t => t.Weight).ToArray();
            Assert.That(pattern.Slots.Select(s => s.InitialWeight), Is.EqualTo(new[] { 40f, 10f, 40f, 10f }));
            Assert.That(Row("slot_01"), Is.EqualTo(new[] { 10f, 70f, 10f, 10f }));
            Assert.That(Row("slot_02"), Is.EqualTo(new[] { 40f, 10f, 40f, 10f }));
            Assert.That(Row("slot_03"), Is.EqualTo(new[] { 10f, 10f, 70f, 10f }));
            Assert.That(Row("slot_04"), Is.EqualTo(new[] { 40f, 10f, 40f, 10f }));
        }

        [Test]
        public void SixSlotPatternKeepsExplicitZerosAndStartFallbackRows()
        {
            var pattern = LoadCatalog().Patterns.Single(p => p.Id == "pat_gollem_a");
            float[] Row(string previous) => pattern.Transitions.Where(t => t.PreviousSlotId == previous).Select(t => t.Weight).ToArray();
            Assert.That(pattern.Slots.Count, Is.EqualTo(6));
            Assert.That(pattern.Slots.Select(s => s.InitialWeight), Is.EqualTo(new[] { 30f, 30f, 30f, 0f, 0f, 0f }));
            Assert.That(Row("slot_01"), Is.EqualTo(new[] { 0f, 0f, 0f, 0f, 50f, 50f }));
            Assert.That(Row("slot_02"), Is.EqualTo(new[] { 0f, 0f, 0f, 50f, 0f, 50f }));
            Assert.That(Row("slot_03"), Is.EqualTo(new[] { 0f, 0f, 0f, 50f, 50f, 0f }));
            foreach (var previous in new[] { "slot_04", "slot_05", "slot_06" })
                Assert.That(Row(previous), Is.EqualTo(new[] { 30f, 30f, 30f, 0f, 0f, 0f }), previous);
            Assert.That(pattern.Transitions.Count, Is.EqualTo(36));
        }

        [Test]
        public void ImportedPatternsUseSecondsAndZeroToOneRecoveryRatios()
        {
            var patterns = LoadCatalog().Patterns;
            // 스킬이 비어 있는 초안 패턴은 카탈로그에 들어가지 않는다.
            Assert.That(patterns.Count, Is.EqualTo(11));
            Assert.That(patterns.Select(p => p.Id), Has.None.Matches<string>(id =>
                id is "pat_lizardman_a" or "pat_devilsc_a" or "pat_vkobold_a" or "pat_lizardman_b" or "pat_vkobold_b" or "pat_sandworm_b"));
            foreach (var pattern in patterns)
            {
                Assert.That((pattern.MinSelectionIntervalSeconds, pattern.MaxSelectionIntervalSeconds), Is.EqualTo((1f, 4f)), pattern.Id);
                Assert.That((pattern.RecoveryEnterRatio, pattern.RecoveryExitRatio), Is.EqualTo((0.2f, 0.4f)), pattern.Id);
            }
        }

        [TestCase(0.0, 1.0)]
        [TestCase(1.0, 4.0)]
        public void IntervalUsesSecondsRangeAndLowStaminaCancelsPendingChoice(double draw, double seconds)
        {
            var pattern = LoadCatalog().Patterns.Single(p => p.Id == "pat_gob_a");
            Assert.That((pattern.MinSelectionIntervalSeconds, pattern.MaxSelectionIntervalSeconds), Is.EqualTo((1f, 4f)));
            // 첫 주기, 회복 복귀 후 새 주기, 마지막 슬롯 추첨(slot_01).
            var rules = pattern.CreateDecisions(new FixedRandom(draw, draw, 0));
            var owner = new Combatant("test", 1, 1, 10, 1);
            var skills = new SkillManager(owner, pattern.Slots.Select(_ => new SkillSlotSettings(0, 0)).ToArray());
            skills.StartBattle(0);
            const double tick = 1 / 30d;
            bool Unexpected(int _) => throw new AssertionException("Early selection");
            rules.Tick(seconds - tick, owner, skills, Unexpected);
            owner.TrySpendStamina(8);
            rules.Tick(tick, owner, skills, Unexpected);
            Assert.That(rules.Recovering);
            owner.TickRegen(2);
            rules.Tick(1, owner, skills, Unexpected);
            Assert.That(rules.Recovering, Is.False);
            rules.Tick(seconds - tick, owner, skills, Unexpected);
            rules.Tick(tick, owner, skills, _ => true);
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
