using NUnit.Framework;
using ThrowingWorld.Core;

public class RunDataTests
{
    [Test]
    public void DuplicateSkillsAndBattleResultsBelongToOneRun()
    {
        var initial = new CharacterData("hero", 50, 50, 50, 10);
        var ids = new[] { "A", "A", "B" };
        var levels = new CharacterStatLevels(2, 4, 3);
        const int initialGold = 35;
        var run = new RunData(initial, levels, ids, initialGold);
        Assert.AreNotSame(run.Slots[0], run.Slots[1]);
        Assert.AreNotEqual(run.Slots[0].InstanceId, run.Slots[1].InstanceId);
        run.ApplyBattleResult(true, 20);
        Assert.IsTrue(run.IsActive);
        Assert.AreEqual(20, run.Character.CurrentHp);
        Assert.AreEqual(levels, run.StatLevels);
        run.ApplyBattleResult(false, 0);
        Assert.IsFalse(run.IsActive);
        Assert.AreEqual(0, run.Character.CurrentHp);
        Assert.Throws<System.InvalidOperationException>(() => run.ApplyBattleResult(true, 20));
        Assert.AreEqual(initialGold, run.Gold);
        var next = new RunData(initial, levels, ids, initialGold);
        Assert.AreEqual(initialGold, next.Gold);
        Assert.AreEqual(50, next.Character.CurrentHp);
        Assert.IsNull(next.LastVictory);
        Assert.AreNotSame(next.Slots[0], run.Slots[0]);
    }
}
