using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;

// 계층이 오를 때마다 메인 슬롯이 하나씩 늘어나고(1계층 3 / 2계층 4 / 3계층 5), 늘어난 칸은 빈 칸입니다.
// 메인 교체로 상단/중단/하단 중 한 라인의 스킬이 0개가 되는지 판정합니다.
public sealed partial class RunProgressTests
{
    [TestCase(1, 3)]
    [TestCase(2, 4)]
    [TestCase(3, 5)]
    public void MainSlotCountFollowsTheFloor(int floor, int expected) =>
        Assert.That(RunSkillData.MainSlotsForFloor(floor), Is.EqualTo(expected));

    [Test]
    public void EachNewFloorAddsOneEmptyMainSlotThatCanBeEquipped()
    {
        var progress = CreateBossProgress();
        var (theme, regions) = RunStageRules.ChooseTheme(_ => 0);
        Assert.That(progress.Start("pc_hero", StartingLevels, InitialGold, new[] { "A", "B", "C" }, BossStage, theme, regions,
            floorLimit: RunStageRules.FloorCount), Is.True);
        Assert.That(progress.Saved.slots.Count, Is.EqualTo(3));

        for (int floor = 2; floor <= RunStageRules.FloorCount; floor++)
        {
            Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
            EnterNextFloor(progress);
            var slots = progress.Saved.slots;
            Assert.That(slots.Count, Is.EqualTo(RunSkillData.MainSlotsForFloor(floor)), $"floor {floor}");
            Assert.That(slots.Take(3).Select(slot => slot.skillId), Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(slots.Skip(3).All(slot => slot.skillId == string.Empty && slot.instanceId == 0), Is.True);

            var loadout = progress.Saved.RewardSnapshot();
            Assert.That(loadout.mainSlots, Is.EqualTo(slots.Count));
            Assert.That(loadout.CanEquip(slots.Count - 1), Is.True, "The new main slot accepts a weapon.");
            Assert.That(loadout.CanEquip(RunSkillData.SubIndex(slots.Count - 1, 0)), Is.False, "An empty main has no subs.");
            Assert.DoesNotThrow(() => CreateBossProgress().Restore(progress.Saved));
        }
    }

    [Test]
    public void EmptyMainSlotsMustHaveNoInstanceAndARunNeedsOneEquippedMain()
    {
        var progress = CreateBossProgress();
        StartBossRun(progress, floorLimit: 2);
        Assert.That(progress.Complete(RunPhase.Reward, ClearFloorUntilBoss(progress)), Is.True);
        EnterNextFloor(progress);

        var badInstance = Clone(progress.Saved);
        badInstance.slots[badInstance.slots.Count - 1].instanceId = 99;
        Assert.Throws<System.IO.InvalidDataException>(() => CreateBossProgress().Restore(badInstance));

        var allEmpty = Clone(progress.Saved);
        foreach (var slot in allEmpty.slots) { slot.skillId = string.Empty; slot.instanceId = 0; }
        Assert.Throws<System.IO.InvalidDataException>(() => CreateBossProgress().Restore(allEmpty));
    }

    [Test]
    public void SwapWarnsOnlyForLanesThatBecomeEmpty()
    {
        // 상단·중단·하단이 하나씩 있을 때 하단을 상단으로 바꾸면 하단이 비게 됩니다.
        Assert.That(RunSkillData.LanesEmptiedBySwap(new[] { 1, 2, 3 }, new[] { 1, 2, 1 }), Is.EqualTo(new[] { 3 }));
        // 같은 라인이 하나 더 남아 있으면 경고하지 않습니다.
        Assert.That(RunSkillData.LanesEmptiedBySwap(new[] { 1, 2, 3, 3 }, new[] { 1, 2, 3, 1 }), Is.Empty);
        // 빈 칸에 장착하면 라인이 줄지 않습니다.
        Assert.That(RunSkillData.LanesEmptiedBySwap(new[] { 1, 2, 3 }, new[] { 1, 2, 3, 2 }), Is.Empty);
        // 원래 없던 라인은 "0개가 되는" 경우가 아니므로 경고하지 않습니다.
        Assert.That(RunSkillData.LanesEmptiedBySwap(new[] { 1, 1, 2 }, new[] { 1, 1, 1 }), Is.EqualTo(new[] { 2 }));
        Assert.That(RunSkillData.LanesEmptiedBySwap(new[] { 1, 1, 1 }, new[] { 1, 1, 2 }), Is.Empty);
    }

    [Test]
    public void EquipScreenFindsTheLaneEmptiedByReplacingAMainWithTheRealCatalog()
    {
        var rewards = UnityEditor.AssetDatabase.LoadAssetAtPath<ThrowingWorld.Unity.RewardCatalog>(
            ThrowingWorld.Editor.StageEventResultPreview.RewardCatalogPath);
        var skills = rewards.startingLoadout.Catalog;
        // 시작 무기: 녹슨 단검(하단 3) / 녹슨 검(중단 2) / 낡은 곤봉(상단 1), 4번째는 2계층에서 생긴 빈 칸입니다.
        var loadout = new RunSkillData { mainSlots = 4, subSlots = 4 };
        loadout.Equip(0, "SK_RUSTYDAGGER");
        loadout.Equip(1, "SK_RUSTYSWORD");
        loadout.Equip(2, "SK_OLDCLUB");

        // 하단 단검을 상단 철근으로 바꾸면 하단이 0개가 됩니다.
        Assert.That(ThrowingWorld.Unity.EquipmentSelectionView.LanesEmptiedByEquip(loadout, 0, "SK_REBAR", skills),
            Is.EqualTo(new[] { 3 }));
        Assert.That(ThrowingWorld.Unity.EquipmentSelectionView.LaneName(3), Is.EqualTo("하단"));
        // 같은 하단 당근으로 바꾸거나, 빈 칸·서브 칸에 장착하면 경고하지 않습니다.
        Assert.That(ThrowingWorld.Unity.EquipmentSelectionView.LanesEmptiedByEquip(loadout, 0, "SK_CARROT", skills), Is.Empty);
        Assert.That(ThrowingWorld.Unity.EquipmentSelectionView.LanesEmptiedByEquip(loadout, 3, "SK_REBAR", skills), Is.Empty);
        Assert.That(ThrowingWorld.Unity.EquipmentSelectionView.LanesEmptiedByEquip(loadout, RunSkillData.SubIndex(0, 0),
            "SK_REBAR", skills), Is.Empty);
    }
}
