using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    // 이벤트 결과 하나를 보상 표(GoldDrop / WeaponDropRule의 node_type 2)로 바꿉니다.
    // 골드 종류(EARN/SPENT/ELITE)와 무기 지급 여부는 결과 데이터가 정하고, 금액과 무기는 표에서 뽑습니다.
    public static class EventRewardRules
    {
        public const int EventNodeType = 2;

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
            return new GoldRule { id = rule.id, floor = rule.floor, nodeType = rule.nodeType, amount = amount, variance = 0 };
        }

        // gold가 null이면 골드 0으로 무기만 뽑습니다. weapon이 false면 무기 규칙을 적용하지 않습니다.
        public static NodeReward Roll(RewardRun run, string node, int floor, GoldRule gold, bool weapon,
            IEnumerable<WeaponRule> rules, IEnumerable<WeaponCandidate> entries, Random random)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (gold == null) gold = new GoldRule { id = "", floor = floor, nodeType = EventNodeType };
            if (gold.floor != floor || gold.nodeType != EventNodeType)
                throw new ArgumentException("Gold rule does not belong to this event floor.");
            var reward = NodeRewardRules.Roll(run, node, gold, run.hp,
                weapon ? rules : Array.Empty<WeaponRule>(), entries, random);
            run.pending = reward;
            return reward;
        }
    }
}
