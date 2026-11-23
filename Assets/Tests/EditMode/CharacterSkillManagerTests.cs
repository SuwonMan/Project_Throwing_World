using NUnit.Framework;
using ThrowingWorld.Core;

namespace ThrowingWorld.Tests
{
    public sealed class CharacterSkillManagerTests
    {
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(2.60001f)]
        public void InvalidOrUnaffordableCostLeavesStaminaUnchanged(float cost)
        {
            var owner = CreateOwner(2.6f);
            Assert.That(owner.TrySpendStamina(cost), Is.False);
            Assert.That(owner.CurrentStamina, Is.EqualTo(2.6f));
        }

        [Test]
        public void ExactFractionalCostResetsOnlyTheUsedSlotAndSkipsItsUseFrame()
        {
            var owner = CreateOwner(2.6f);
            var skills = new CharacterSkillManager(owner, new[]
            {
                new SkillSlotSettings(2.6f, 3f), new SkillSlotSettings(1f, 4f),
                new SkillSlotSettings(0f, 0f)
            });

            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(skills.TryUseSkill(1, 10), Is.EqualTo(SkillUseResult.BattleInactive));
            skills.StartBattle(10);
            Assert.That(skills.TryUseSkill(1, 10), Is.EqualTo(SkillUseResult.Cooldown));
            skills.TickCooldowns(1f, 10);
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            skills.TickCooldowns(3f, 11);

            Assert.That(skills.TryUseSkill(1, 12), Is.EqualTo(SkillUseResult.Success));
            Assert.That(owner.CurrentStamina, Is.Zero);
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(skills.GetRemainingCooldown(2), Is.EqualTo(1f));
            Assert.That(skills.GetRemainingCooldown(3), Is.Zero);
            skills.TickCooldowns(0.75f, 12);
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(skills.GetRemainingCooldown(2), Is.EqualTo(0.25f));
            skills.TickCooldowns(10f, 13);
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(skills.TryUseSkill(1, 13), Is.EqualTo(SkillUseResult.InsufficientStamina));
            Assert.That(skills.IsInputReady(1), Is.True);
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(owner.CurrentStamina, Is.Zero);
            Assert.That(skills.TryUseSkill(3, 13), Is.EqualTo(SkillUseResult.Success));
            Assert.That(skills.GetRemainingCooldown(3), Is.Zero);
        }

        [Test]
        public void SameFrameRequestsUseTheUpdatedStaminaAndEachSlotsOwnCooldown()
        {
            var owner = CreateOwner(5f);
            var repeatedSkill = new SkillSlotSettings(2.6f, 1f);
            var skills = new CharacterSkillManager(owner, new[] { repeatedSkill, repeatedSkill });
            skills.StartBattle(1);
            skills.TickCooldowns(1f, 2);

            Assert.That(skills.TryUseSkill(1, 3), Is.EqualTo(SkillUseResult.Success));
            Assert.That(skills.TryUseSkill(2, 3), Is.EqualTo(SkillUseResult.InsufficientStamina));
            Assert.That(skills.TryUseSkill(2, 3), Is.EqualTo(SkillUseResult.InsufficientStamina));
            Assert.That(owner.CurrentStamina, Is.EqualTo(5f - 2.6f));
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(1f));
            Assert.That(skills.GetRemainingCooldown(2), Is.Zero);
            Assert.That(skills.IsInputReady(2), Is.True);
        }

        [Test]
        public void PausedEndedDeadAndInvalidRequestsDoNotSpendStamina()
        {
            var settings = new[] { new SkillSlotSettings(2f, 3f), new SkillSlotSettings(2f, 0f) };
            var owner = CreateOwner(5f);
            var skills = new CharacterSkillManager(owner, settings);
            skills.StartBattle(1);
            Assert.That(skills.TryUseSkill(0, 1), Is.EqualTo(SkillUseResult.InvalidSlot));
            Assert.That(skills.TryUseSkill(3, 1), Is.EqualTo(SkillUseResult.InvalidSlot));
            skills.SetPaused(true, 2);
            skills.TickCooldowns(1f, 2);
            Assert.That(skills.TryUseSkill(2, 2), Is.EqualTo(SkillUseResult.BattleInactive));
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            skills.SetPaused(false, 3);
            skills.TickCooldowns(1f, 3);
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            skills.MarkOwnerDefeated();
            Assert.That(skills.TryUseSkill(2, 3), Is.EqualTo(SkillUseResult.OwnerDead));
            skills.Stop();
            skills.StartBattle(4);
            skills.TickCooldowns(10f, 4);
            Assert.That(skills.TryUseSkill(2, 4), Is.EqualTo(SkillUseResult.BattleInactive));
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(owner.CurrentStamina, Is.EqualTo(5f));

            var alreadyDead = new CharacterSkillManager(new Combatant("dead", 1f, 0f, 5f, 0f), settings);
            alreadyDead.StartBattle(1);
            Assert.That(alreadyDead.TryUseSkill(2, 1), Is.EqualTo(SkillUseResult.OwnerDead));
        }

        [Test]
        public void ResourceNotificationSeesCommittedSkillAndCannotReenterRequest()
        {
            var owner = CreateOwner(5f);
            var skills = new CharacterSkillManager(owner, new[]
            {
                new SkillSlotSettings(2f, 1f), new SkillSlotSettings(2f, 0f)
            });
            skills.StartBattle(1);
            skills.TickCooldowns(1f, 2);

            var notifications = 0;
            owner.StaminaChanged += state =>
            {
                notifications++;
                Assert.That(state, Is.SameAs(owner));
                Assert.That(state.CurrentStamina, Is.EqualTo(3f));
                Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(1f));
                Assert.That(skills.TryUseSkill(2, 3), Is.EqualTo(SkillUseResult.RequestInProgress));
            };

            Assert.That(skills.TryUseSkill(1, 3), Is.EqualTo(SkillUseResult.Success));
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(skills.GetRemainingCooldown(2), Is.Zero);
        }

        [Test]
        public void FailedPreparationLeavesTheSlotAndStaminaUnchanged()
        {
            var owner = CreateOwner(5f);
            var skills = new CharacterSkillManager(owner, new[] { new SkillSlotSettings(2f, 1f) });
            skills.StartBattle(1);
            skills.TickCooldowns(1f, 2);

            Assert.That(skills.TryUseSkill(1, 3, () =>
            {
                Assert.That(skills.TryUseSkill(1, 3), Is.EqualTo(SkillUseResult.RequestInProgress));
                return false;
            }), Is.EqualTo(SkillUseResult.ProjectileUnavailable));
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(owner.CurrentStamina, Is.EqualTo(5f));
            Assert.That(skills.TryUseSkill(1, 3), Is.EqualTo(SkillUseResult.Success));
        }

        private static Combatant CreateOwner(float stamina) => new("hero", 1f, 1f, stamina, 0f);
    }
}
