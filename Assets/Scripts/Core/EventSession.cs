using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    // 이벤트 하나를 진행하는 동안의 상태입니다. 선택지 비용 추첨, 선택 가능 판정, 결과 확정, 완료를 한 곳에서 관리합니다.
    // 자원 차감·보상 지급은 하지 않습니다. 확정된 결과와 지불 금액(PaidGold)을 바깥(보상·런)에 알려 주기만 합니다.
    public sealed class EventSession
    {
        private readonly int?[] choiceCosts;
        private readonly GoldRule[] choiceRules;
        private readonly bool[] costShownOnChoice;
        private readonly Dictionary<string, int> resultCosts = new Dictionary<string, int>();

        public EventData Data { get; }
        public int Floor { get; }
        public int EntryGold { get; private set; }
        // 선택 시점의 현재 체력. 체력 비용이 있는 선택지는 내고 나서 1 이상 남을 때만 고를 수 있습니다.
        // 설정하지 않으면(에디터 미리보기) 체력 조건을 보지 않습니다.
        public float EntryHp { get; private set; } = float.PositiveInfinity;
        public EventResult Result { get; private set; }
        public bool IsCompleted { get; private set; }

        // costRule: 선택 시점에 골드를 내는 결과(예: GD_Fx_EVENT_SPENT)에 해당 규칙을, 아니면 null을 돌려줍니다.
        public EventSession(EventData data, int floor, int entryGold, Func<EventResult, GoldRule> costRule, Random random)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            if (random == null) throw new ArgumentNullException(nameof(random));
            data.Validate();
            Floor = floor;
            EntryGold = entryGold;
            choiceCosts = new int?[data.choices.Length];
            choiceRules = new GoldRule[data.choices.Length];
            costShownOnChoice = new bool[data.choices.Length];
            for (int i = 0; i < data.choices.Length; i++)
            {
                var choice = data.choices[i];
                GoldRule rule = null;
                int paying = 0;
                foreach (var r in choice.results)
                {
                    var current = costRule?.Invoke(r);
                    if (current == null) continue;
                    if (rule != null && rule.id != current.id)
                        throw new InvalidOperationException("One choice cannot use two different cost rules.");
                    rule = current;
                    paying++;
                }
                if (rule == null) continue;
                // 한 선택지의 비용은 한 번만 뽑아 그 선택지의 모든 지불 결과에 같은 금액을 씁니다.
                int amount = EventRewardRules.RollGold(rule, random);
                choiceCosts[i] = amount;
                choiceRules[i] = rule;
                costShownOnChoice[i] = paying == choice.results.Length;
                foreach (var r in choice.results)
                    if (costRule(r) != null) resultCosts[r.scriptId] = amount;
            }
        }

        // 선택 시점에 확정된 골드 비용(음수). 비용이 없는 선택지는 null입니다.
        public int? ChoiceCost(int index) => choiceCosts[Index(index)];

        // 모든 결과가 비용을 내는 선택지만 버튼에 금액을 표시합니다. 일부 결과만 내는 경우 조건부라 표시하지 않습니다.
        public bool IsCostShownOnChoice(int index) => costShownOnChoice[Index(index)];

        // 선택 가능 여부는 표시 금액이 아니라 규칙의 최대 지출(기준 - 변동폭)로 판정합니다.
        // RunBattleIntegration.md: GoldRule.CanAfford 기준, 예) 1층 GD_F1_EVENT_SPENT는 15골드부터 선택 가능.
        public bool CanChoose(int index)
        {
            var rule = choiceRules[Index(index)];
            int hpCost = ChoiceHpCost(index);
            // 체력 비용이 있는 선택지만 "내고 나서 1 이상"을 봅니다. 비용 없는 선택지(떠나기 등)는 체력과 무관합니다.
            return Result == null && !IsCompleted && (rule == null || rule.CanAfford(EntryGold)) &&
                (hpCost == 0 || EntryHp - hpCost >= 1);
        }

        // 선택지의 체력 비용입니다. 결과마다 다르면 가장 큰 값을 기준으로 판정합니다.
        public int ChoiceHpCost(int index)
        {
            int cost = 0;
            foreach (var r in Data.choices[Index(index)].results) cost = Math.Max(cost, r.hpCost);
            return cost;
        }

        public void SetEntryHp(float hp)
        {
            if (Result != null || IsCompleted) throw new InvalidOperationException("Entry HP is fixed after a result.");
            if (float.IsNaN(hp)) throw new ArgumentOutOfRangeException(nameof(hp));
            EntryHp = hp;
        }

        // 확정된 결과가 낼 골드(음수) 또는 null.
        public int? PaidGold => Result != null && resultCosts.TryGetValue(Result.scriptId, out int amount) ? amount : (int?)null;

        public int? CostOf(EventResult result) =>
            result != null && resultCosts.TryGetValue(result.scriptId, out int amount) ? amount : (int?)null;

        // 입장 골드가 바뀌어도 이미 뽑은 비용은 유지하고 선택 가능 판정만 달라집니다.
        public void SetEntryGold(int gold)
        {
            if (Result != null || IsCompleted) throw new InvalidOperationException("Entry gold is fixed after a result.");
            EntryGold = gold;
        }

        // sample은 [0,1) 난수입니다. 결과는 한 번만 정해집니다.
        public EventResult Choose(int index, double sample)
        {
            if (!CanChoose(index)) throw new InvalidOperationException("Choice is not available.");
            Result = Data.choices[index].Pick(sample);
            return Result;
        }

        // 에디터 미리보기 전용: 확률과 관계없이 특정 결과를 표시해 확인할 때 씁니다.
        public EventResult ForceResult(string scriptId)
        {
            if (IsCompleted) throw new InvalidOperationException("Event already completed.");
            return Result = Data.FindResult(scriptId) ?? throw new ArgumentException("Result does not belong to this event.");
        }

        public void Complete()
        {
            if (Result == null) throw new InvalidOperationException("Choose a result first.");
            IsCompleted = true;
        }

        private int Index(int index)
        {
            if (index < 0 || index >= choiceCosts.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return index;
        }
    }
}
