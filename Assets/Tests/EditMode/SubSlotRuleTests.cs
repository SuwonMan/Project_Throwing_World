using System;
using NUnit.Framework;
using ThrowingWorld.Core;

// 서브 슬롯 칸 수(메인 등급별 3/4/5)와 서브 반영률(0.7) 규칙을 확인합니다.
public sealed class SubSlotRuleTests
{
    private Func<string, int> previous;

    [SetUp] public void SetUp() => previous = RunSkillData.RarityOf;
    [TearDown] public void TearDown() => RunSkillData.RarityOf = previous;

    [TestCase(1, 3)]
    [TestCase(2, 4)]
    [TestCase(3, 5)]
    public void SubSlotCountFollowsMainRarity(int rarity, int expected)
    {
        RunSkillData.RarityOf = id => rarity;
        var run = new RunSkillData { mainSlots = 3, subSlots = 4 };
        run.Equip(0, "SK_TEST");
        Assert.That(run.SubSlotsFor("SK_TEST"), Is.EqualTo(expected));
        for (int sub = 0; sub < RunSkillData.MaxSubSlots; sub++)
            Assert.That(run.CanEquip(RunSkillData.SubIndex(0, sub)), Is.EqualTo(sub < expected), $"sub {sub}");
    }

    [Test]
    public void UnknownRarityKeepsTheConfiguredSubSlotCount()
    {
        RunSkillData.RarityOf = id => 0;
        var run = new RunSkillData { mainSlots = 3, subSlots = 4 };
        run.Equip(0, "SK_TEST");
        Assert.That(run.SubSlotsFor("SK_TEST"), Is.EqualTo(4));
    }

    [TestCase(20, 14)]
    [TestCase(40, 28)]
    [TestCase(80, 56)]
    [TestCase(10, 7)]
    [TestCase(22, 15)]
    public void SubStatsAreReflectedAtSeventyPercent(int value, int expected) =>
        Assert.That(RunSkillData.ReflectSub(value), Is.EqualTo(expected));
}
