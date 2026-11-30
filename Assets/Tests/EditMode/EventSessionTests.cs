using System;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;

public sealed class EventSessionTests
{
    private static readonly GoldRule Spent = new GoldRule { id = "GD_F1_EVENT_SPENT", floor = 1, sequenceType = "event", amount = -10, variance = 5 };

    private static EventResult R(string id, double p = 1, string type = "None") =>
        new EventResult { scriptId = id, text = id, portrait = "normal", probability = p, sequenceType = type };

    private static EventData Data() => new EventData
    {
        eventId = "E", savedEventId = "Main-E", title = "t", introduction = "i",
        choices = new[]
        {
            new EventChoice { number = 1, text = "pay", results = new[] { R("pay", 1, "무기획득") } },
            new EventChoice { number = 2, text = "mixed", results = new[] { R("mixPay", .5), R("mixFree", .5, "전투") } },
            new EventChoice { number = 3, text = "free", results = new[] { R("free") } },
            new EventChoice { number = 4, text = "leave", results = new[] { R("leave") } },
        }
    };

    private static GoldRule CostRule(EventResult r) => r.scriptId == "pay" || r.scriptId == "mixPay" ? Spent : null;

    private static EventSession New(int gold, int seed = 1) => new EventSession(Data(), 1, gold, CostRule, new Random(seed));

    [Test]
    public void HpCostChoicesNeedAtLeastOneHpLeftAndIgnoreHpWhenUnset()
    {
        var data = Data();
        data.choices[2].results[0].hpCost = 10;
        var s = new EventSession(data, 1, 50, CostRule, new Random(1));
        Assert.That(s.ChoiceHpCost(2), Is.EqualTo(10));
        Assert.That(s.ChoiceHpCost(3), Is.Zero);
        Assert.That(s.CanChoose(2), Is.True, "Without an entry HP (editor preview) HP is not checked.");
        s.SetEntryHp(11);
        Assert.That(s.CanChoose(2), Is.True);
        s.SetEntryHp(10);
        Assert.That(s.CanChoose(2), Is.False);
        Assert.That(s.CanChoose(3), Is.True);
        // 체력이 1 미만이어도 비용 없는 선택지(떠나기)는 고를 수 있어 이벤트를 끝낼 수 있습니다.
        s.SetEntryHp(0.5f);
        Assert.That(s.CanChoose(2), Is.False);
        Assert.That(s.CanChoose(3), Is.True);
        Assert.Throws<InvalidOperationException>(() => s.Choose(2, 0));
        s.Choose(3, 0);
        Assert.Throws<InvalidOperationException>(() => s.SetEntryHp(50));
    }

    [Test]
    public void ResultGoldUsesTheShownCostRollsEarnOnceAndSkipsBattleGold()
    {
        var earn = new GoldRule { id = "GD_F1_EVENT_EARN", floor = 1, sequenceType = "event", amount = 20, variance = 5 };
        var data = Data();
        data.choices[0].results[0].goldDrop = EventResult.SpentGold;
        data.choices[1].results[0].goldDrop = EventResult.SpentGold;
        data.choices[1].results[1].goldDrop = "ELITE";
        data.choices[2].results[0].goldDrop = EventResult.EarnGold;
        Func<EventResult, GoldRule> cost = r => r.SpendsGold ? Spent : null;
        for (int seed = 0; seed < 20; seed++)
        {
            var paying = new EventSession(data, 1, 50, cost, new Random(seed));
            int shown = paying.ChoiceCost(0).Value;
            paying.Choose(0, 0);
            Assert.That(EventRewardRules.ResultGold(paying, earn, new Random(seed)), Is.EqualTo(shown));

            var battle = new EventSession(data, 1, 50, cost, new Random(seed));
            battle.Choose(1, .9);
            Assert.That(battle.Result.IsBattle, Is.True);
            Assert.That(EventRewardRules.ResultGold(battle, earn, new Random(seed)), Is.Zero);

            var earning = new EventSession(data, 1, 50, cost, new Random(seed));
            earning.Choose(2, 0);
            Assert.That(EventRewardRules.ResultGold(earning, earn, new Random(seed)), Is.InRange(15, 25));

            var leaving = new EventSession(data, 1, 50, cost, new Random(seed));
            leaving.Choose(3, 0);
            Assert.That(EventRewardRules.ResultGold(leaving, earn, new Random(seed)), Is.Zero);
        }
        Assert.Throws<InvalidOperationException>(() => EventRewardRules.ResultGold(New(50), earn, new Random(1)));
    }

    [Test]
    public void CostsAreDrawnOncePerChoiceAndShownOnlyWhenUnconditional()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var s = New(50, seed);
            Assert.That(s.ChoiceCost(0), Is.InRange(-15, -5));
            Assert.That(s.ChoiceCost(1), Is.InRange(-15, -5));
            Assert.That(s.ChoiceCost(2), Is.Null);
            Assert.That(s.IsCostShownOnChoice(0), Is.True);
            Assert.That(s.IsCostShownOnChoice(1), Is.False, "Only one of two results pays.");
            Assert.That(s.ChoiceCost(0), Is.EqualTo(s.ChoiceCost(0)), "No reroll on read.");
        }
    }

    [Test]
    public void AffordabilityUsesMaximumSpendAndFollowsEntryGold()
    {
        // -10 ± 5 → 최대 지출 15. 표시 금액이 -5여도 14골드로는 선택할 수 없습니다.
        for (int seed = 0; seed < 30; seed++)
        {
            var low = New(14, seed);
            Assert.That(low.CanChoose(0), Is.False, "seed " + seed);
            Assert.That(low.CanChoose(1), Is.False, "Conditional spend also needs the maximum.");
            Assert.That(low.CanChoose(2), Is.True);
            Assert.That(New(15, seed).CanChoose(0), Is.True, "seed " + seed);
        }
        var s = New(0);
        int cost = s.ChoiceCost(0).Value;
        Assert.That(s.CanChoose(0), Is.False);
        s.SetEntryGold(14);
        Assert.That(s.CanChoose(0), Is.False);
        s.SetEntryGold(15);
        Assert.That(s.CanChoose(0), Is.True);
        Assert.That(s.ChoiceCost(0), Is.EqualTo(cost), "Changing gold never rerolls.");
        Assert.Throws<InvalidOperationException>(() => New(0).Choose(0, 0));
    }

    [Test]
    public void ChosenResultCarriesTheDisplayedCostAndIsFixed()
    {
        var s = New(50);
        int cost = s.ChoiceCost(0).Value;
        Assert.That(s.Choose(0, 0).scriptId, Is.EqualTo("pay"));
        Assert.That(s.PaidGold, Is.EqualTo(cost));
        Assert.That(s.CanChoose(2), Is.False, "A result is chosen only once.");
        Assert.Throws<InvalidOperationException>(() => s.Choose(2, 0));
        Assert.Throws<InvalidOperationException>(() => s.SetEntryGold(10));
    }

    [Test]
    public void ConditionalCostAppliesOnlyToPayingResult()
    {
        var pay = New(50); pay.Choose(1, 0.25);
        Assert.That(pay.Result.scriptId, Is.EqualTo("mixPay"));
        Assert.That(pay.PaidGold, Is.EqualTo(pay.ChoiceCost(1)));
        var free = New(50); free.Choose(1, 0.75);
        Assert.That(free.Result.IsBattle, Is.True);
        Assert.That(free.PaidGold, Is.Null);
    }

    [Test]
    public void CompletionRequiresResultAndForceIsLimitedToThisEvent()
    {
        var s = New(50);
        Assert.Throws<InvalidOperationException>(() => s.Complete());
        Assert.That(s.ForceResult("leave").scriptId, Is.EqualTo("leave"));
        Assert.Throws<ArgumentException>(() => s.ForceResult("other"));
        s.Complete();
        Assert.That(s.IsCompleted, Is.True);
        Assert.Throws<InvalidOperationException>(() => s.ForceResult("pay"));
    }

    [Test]
    public void FindResultLooksUpOnlyThisEvent()
    {
        var data = Data();
        Assert.That(data.FindResult("mixFree").IsBattle, Is.True);
        Assert.That(data.FindResult("other"), Is.Null);
        Assert.That(new EventData().FindResult("pay"), Is.Null);
    }

    [Test]
    public void RunEventEntryFindsTheSavedEventForTheTicketNode()
    {
        var stage = new StageSaveData { events = new System.Collections.Generic.List<StageSavedEvent>
        {
            new StageSavedEvent { row = 3, col = 2, eventId = "Main-002" },
            new StageSavedEvent { row = 5, col = 1, eventId = "Main-003" },
        } };
        Assert.That(RunEventEntry.FindEventId(stage, "L1:3,2"), Is.EqualTo("Main-002"));
        Assert.That(RunEventEntry.FindEventId(stage, "stage:with:colon:5,1"), Is.EqualTo("Main-003"));
        Assert.Throws<InvalidOperationException>(() => RunEventEntry.FindEventId(stage, "L1:4,4"));
        Assert.Throws<ArgumentException>(() => RunEventEntry.FindEventId(stage, "L1:bad"));
    }

    // 이벤트 배정이 생기기 전(main)에 만든 저장: 노드 위치로 항상 같은 공통 이벤트를 고릅니다.
    [Test]
    public void SavesWithoutEventAssignmentsUseAStableEventPerNode()
    {
        var legacy = new StageSaveData { stageId = "L1", events = new System.Collections.Generic.List<StageSavedEvent>() };
        var seen = new System.Collections.Generic.HashSet<string>();
        for (int row = 1; row <= 9; row++)
            for (int col = 0; col < 4; col++)
            {
                string id = RunEventEntry.FindEventId(legacy, $"L1:{row},{col}");
                Assert.That(id, Is.EqualTo(RunEventEntry.FindEventId(legacy, $"L1:{row},{col}")), "Same node, same event.");
                Assert.That(StagePrototypeEvents.Name(id), Is.Not.Empty);
                seen.Add(id);
            }
        Assert.That(seen.Count, Is.GreaterThan(1), "Different nodes are not all the same event.");
        Assert.That(RunEventEntry.FindEventId(new StageSaveData { stageId = "L1", events = null }, "L1:3,2"),
            Is.EqualTo(StagePrototypeEvents.FallbackFor("L1", 3, 2)));
    }

    [Test]
    public void TwoCostRulesInOneChoiceAreRejected()
    {
        var other = new GoldRule { id = "GD_F1_EVENT_OTHER", floor = 1, sequenceType = "event", amount = -5, variance = 0 };
        Assert.Throws<InvalidOperationException>(() => new EventSession(Data(), 1, 50,
            r => r.scriptId == "mixPay" ? Spent : r.scriptId == "mixFree" ? other : null, new Random(0)));
    }
}
