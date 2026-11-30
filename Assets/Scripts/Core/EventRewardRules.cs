using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    // 이벤트 결과 하나를 보상 표(GoldDrop / WeaponDropRule의 node_type 2)로 바꿉니다.
    // 골드 종류(EARN/SPENT/ELITE)와 무기 지급 여부는 결과 데이터가 정하고, 금액과 무기는 표에서 뽑습니다.
    public static class EventRewardRules
    {
        public const int EventNodeType = 2;
        // GoldDrop.csv의 sequence_type입니다. ELITE(battle_event)도 무기 표에서는 node_type 2로 조회됩니다.
        public const string EventSequence = "event";

        // 빈 종류는 골드 변화가 없는 결과입니다.
        public static string GoldRuleId(int floor, string kind) =>
            string.IsNullOrWhiteSpace(kind) ? null : $"GD_F{floor}_EVENT_{kind.Trim()}";

        // 선택지를 그릴 때 금액을 한 번 뽑습니다. 표시한 금액이 그대로 결과와 지급에 쓰여야 합니다.
        public static int RollGold(GoldRule rule, Random random)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            return checked(rule.amount + random.Next(-rule.variance, rule.variance + 1));
        }

        // 이미 뽑은 금액을 변동폭 0인 같은 규칙으로 고정합니다. CanAfford도 이 금액 기준이 됩니다.
        public static GoldRule Fixed(GoldRule rule, int amount)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (amount < rule.amount - rule.variance || amount > rule.amount + rule.variance)
                throw new ArgumentOutOfRangeException(nameof(amount));
            return new GoldRule { id = rule.id, floor = rule.floor, sequenceType = rule.sequenceType, amount = amount, variance = 0 };
        }

        // 확정된 결과가 런 골드에 더할 값입니다. SPENT는 선택지에 보여 준 금액(PaidGold) 그대로,
        // EARN은 earnRule로 한 번 뽑습니다. 전투 결과(ELITE)의 골드는 전투 승리 후 지급이므로 0입니다.
        public static int ResultGold(EventSession session, GoldRule earnRule, Random random)
        {
            if (session?.Result == null) throw new InvalidOperationException("Choose a result first.");
            var result = session.Result;
            if (result.IsBattle) return 0;
            if (result.SpendsGold)
                return session.PaidGold ?? throw new InvalidOperationException("Spending result has no rolled cost.");
            if (result.goldDrop == EventResult.EarnGold)
                return RollGold(earnRule ?? throw new ArgumentNullException(nameof(earnRule)), random);
            return 0;
        }

        // gold가 null이면 골드 0으로 무기만 뽑습니다. weapon이 false면 무기 규칙을 적용하지 않습니다.
        public static NodeReward Roll(RewardRun run, string node, int floor, GoldRule gold, bool weapon,
            IEnumerable<WeaponRule> rules, IEnumerable<WeaponCandidate> entries, Random random)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (gold == null) gold = new GoldRule { id = "", floor = floor, sequenceType = EventSequence };
            if (gold.floor != floor || gold.WeaponNodeType != EventNodeType)
                throw new ArgumentException("Gold rule does not belong to this event floor.");
            var reward = NodeRewardRules.Roll(run, node, gold, run.hp,
                weapon ? rules : Array.Empty<WeaponRule>(), entries, random);
            run.pending = reward;
            return reward;
        }
    }
}
