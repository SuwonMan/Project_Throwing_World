using System;
using System.Collections.Generic;
using NUnit.Framework;
using ThrowingWorld.Core;

public sealed class EventRewardRulesTests
{
    private static readonly WeaponRule[] Rules =
    {
        new WeaponRule { id = "DR_F1_M1_BASE", floor = 1, nodeType = 1, order = 1, pool = "P1", choices = 1, fallback = "SK_CARROT" },
        new WeaponRule { id = "DR_F1_M2_BASE", floor = 1, nodeType = 2, order = 1, pool = "P1", choices = 1, fallback = "SK_CARROT" },
    };
    private static readonly WeaponCandidate[] Entries =
    {
        new WeaponCandidate { pool = "P1", skill = "SK_RADISH", weight = 1 },
        new WeaponCandidate { pool = "P1", skill = "SK_POTATO", weight = 1 },
    };
    private static readonly GoldRule Spent = new GoldRule { id = "GD_F1_EVENT_SPENT", floor = 1, sequenceType = "event", amount = -10, variance = 5 };
    private static readonly GoldRule Earn = new GoldRule { id = "GD_F1_EVENT_EARN", floor = 1, sequenceType = "event", amount = 20, variance = 5 };

    private static RewardRun Run(int gold) => new RewardRun { gold = gold, hp = 100, capacity = 25, weapons = new List<string> { "SK_CARROT" } };

    [Test]
    public void ResultSequenceTypeIsJudgedInOnePlace()
    {
        Assert.That(new EventResult { sequenceType = "무기획득" }.IsWeapon, Is.True);
        Assert.That(new EventResult { sequenceType = "무기 획득" }.IsWeapon, Is.True);
        Assert.That(new EventResult { sequenceType = "전투" }.IsBattle, Is.True);
        Assert.That(new EventResult { sequenceType = "전투" }.IsWeapon, Is.False);
        Assert.That(new EventResult { sequenceType = "골드획득" }.IsBattle, Is.False);
        Assert.That(new EventResult { sequenceType = null }.IsWeapon, Is.False);
    }

    [Test]
    public void GoldRuleIdFollowsRewardTableNaming()
    {
        Assert.That(EventRewardRules.GoldRuleId(2, "SPENT"), Is.EqualTo("GD_F2_EVENT_SPENT"));
        Assert.That(EventRewardRules.GoldRuleId(1, " "), Is.Null);
        Assert.That(EventRewardRules.GoldRuleId(1, null), Is.Null);
    }

    [Test]
    public void WeaponOnlyResultUsesEventWeaponRuleWithoutGold()
    {
        var run = Run(0);
        var reward = EventRewardRules.Roll(run, "n", 1, null, true, Rules, Entries, new Random(1));
        Assert.That(reward.gold, Is.Zero);
        Assert.That(reward.groups.Count, Is.EqualTo(1));
        Assert.That(reward.groups[0].rule, Is.EqualTo("DR_F1_M2_BASE"));
        Assert.That(new[] { "SK_RADISH", "SK_POTATO" }, Does.Contain(reward.groups[0].choices[0]));
        Assert.That(run.pending, Is.SameAs(reward));
    }

    [Test]
    public void SpendWithWeaponStaysInTableRangeAndAppliesOnComplete()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var run = Run(50);
            var reward = EventRewardRules.Roll(run, "n", 1, Spent, true, Rules, Entries, new Random(seed));
            Assert.That(reward.gold, Is.InRange(-15, -5));
            Assert.That(reward.groups.Count, Is.EqualTo(1));
            NodeRewardRules.Select(run, reward.groups[0].choices[0], -1);
            NodeRewardRules.Complete(run);
            Assert.That(run.gold, Is.EqualTo(50 + reward.gold));
            Assert.That(run.weapons.Count, Is.EqualTo(2));
        }
    }

    [Test]
    public void GoldOnlyResultHasNoWeaponGroup()
    {
        var run = Run(0);
        var reward = EventRewardRules.Roll(run, "n", 1, Earn, false, Rules, Entries, new Random(3));
        Assert.That(reward.groups, Is.Empty);
        Assert.That(reward.gold, Is.InRange(15, 25));
        NodeRewardRules.Complete(run);
        Assert.That(run.gold, Is.EqualTo(reward.gold));
    }

    [Test]
    public void SpendingBeyondEntryGoldIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() =>
            EventRewardRules.Roll(Run(14), "n", 1, Spent, false, Rules, Entries, new Random(0)));
        Assert.DoesNotThrow(() => EventRewardRules.Roll(Run(15), "n", 1, Spent, false, Rules, Entries, new Random(0)));
    }

    [Test]
    public void DrawnCostIsFixedForResultAndAffordability()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            int amount = EventRewardRules.RollGold(Spent, new Random(seed));
            Assert.That(amount, Is.InRange(-15, -5));
            var rule = EventRewardRules.Fixed(Spent, amount);
            Assert.That(rule.CanAfford(-amount), Is.True);
            Assert.That(rule.CanAfford(-amount - 1), Is.False);
            var reward = EventRewardRules.Roll(Run(-amount), "n", 1, rule, false, Rules, Entries, new Random(seed + 1));
            Assert.That(reward.gold, Is.EqualTo(amount), "Displayed cost must be the paid cost.");
            Assert.That(reward.goldRule, Is.EqualTo("GD_F1_EVENT_SPENT"));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => EventRewardRules.Fixed(Spent, -16));
        Assert.Throws<ArgumentOutOfRangeException>(() => EventRewardRules.Fixed(Spent, -4));
    }

    [Test]
    public void GoldRuleFromAnotherFloorOrNodeTypeIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            EventRewardRules.Roll(Run(50), "n", 2, Spent, false, Rules, Entries, new Random(0)));
        var normal = new GoldRule { id = "GD_F1_NORMAL", floor = 1, sequenceType = "battle_normal", amount = 10, variance = 5 };
        Assert.Throws<ArgumentException>(() =>
            EventRewardRules.Roll(Run(50), "n", 1, normal, false, Rules, Entries, new Random(0)));
    }
}
