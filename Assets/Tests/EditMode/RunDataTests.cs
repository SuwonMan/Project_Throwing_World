using NUnit.Framework;
using ThrowingWorld.Core;

public class RunDataTests
{
    [Test]
    public void DuplicateSkillsAndBattleResultsBelongToOneRun()
    {
        var initial = new CharacterData("hero", 50, 50, 50, 10);
        var ids = new[] { "A", "A", "B" };
        var run = new RunData(initial, 1, ids);
        Assert.AreNotSame(run.Slots[0], run.Slots[1]);
        Assert.AreNotEqual(run.Slots[0].InstanceId, run.Slots[1].InstanceId);
        run.ApplyBattleResult(true, 20);
        Assert.IsTrue(run.IsActive);
        Assert.AreEqual(20, run.Character.CurrentHp);
        run.ApplyBattleResult(false, 0);
        Assert.IsFalse(run.IsActive);
        Assert.AreEqual(0, run.Character.CurrentHp);
        Assert.Throws<System.InvalidOperationException>(() => run.ApplyBattleResult(true, 20));
        var next = new RunData(initial, 1, ids);
        Assert.AreEqual(50, next.Character.CurrentHp);
        Assert.IsNull(next.LastVictory);
        Assert.AreNotSame(next.Slots[0], run.Slots[0]);
    }
}
