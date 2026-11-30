using System;
using System.Collections.Generic;
using System.Linq;

namespace ThrowingWorld.Core
{
    // 골드 표의 한 줄입니다. amount는 기준 금액, variance는 위아래로 달라질 수 있는 폭입니다.
    [Serializable] public class GoldRule
    {
        public string id;
        public string sequenceType;
        public int floor, amount, variance;

        // 무기 표는 기존 노드 종류를 사용하므로 골드 상황을 무기 조회 시에만 변환합니다.
        public int WeaponNodeType => sequenceType switch {
            "battle_normal" => 1, "event" => 2, "battle_event" => 2, "battle_boss" => 3,
            _ => throw new InvalidOperationException($"Unknown gold sequence: {sequenceType}")
        };
        // 예를 들어 기준이 -10이고 변동폭이 5이면 최대 15골드를 씁니다. 입장할 때 15골드가 있어야 선택할 수 있습니다.
        public bool CanAfford(int entryGold) => (long)entryGold + amount - variance >= 0;

        // The upper argument is exclusive, so include both endpoints of the variance.
        public int RollAmount(Func<int, int, int> next) => checked(amount + next(-variance, checked(variance + 1)));
    }

    // 무기를 언제, 어느 후보 목록(pool)에서, 몇 가지 보여 줄지 정하는 규칙입니다.
    [Serializable] public class WeaponRule
    {
        public string id, pool, fallback;
        public int floor, nodeType, order, choices;
        public bool repeatable;
    }

    // 추첨에 참여할 무기 한 개입니다. weight가 2인 무기는 1인 무기보다 한 번의 추첨에서 뽑힐 확률이 두 배입니다.
    [Serializable] public class WeaponCandidate
    {
        public string pool, skill, displayName;
        public double weight;
        public int attack, durability;
        public bool needsUnlock;
    }

    // 한 번에 보여 주는 선택지 묶음입니다. 보스의 기본 보상과 고유 보상은 각각 별도의 묶음입니다.
    [Serializable] public class RewardGroup
    {
        public string rule;
        public bool fallback;
        public List<string> choices = new List<string>();
        public string selected;
        // 교체할 칸의 번호는 0부터 셉니다. -1이면 빈자리에 추가합니다.
        public int replaceSlot = -1;
    }

    // 지도에서 한 지점(노드)을 마친 결과입니다. nextGroup은 다음에 선택할 묶음의 번호입니다.
    [Serializable] public class NodeReward
    {
        public string node, goldRule, sequenceType;
        public bool goldTaken;
        public int floor, nodeType, gold, nextGroup;
        public float hp;
        public List<RewardGroup> groups = new List<RewardGroup>();

        // 팝업에서 고른 값이 저장 성공 전에 원래 체크포인트를 바꾸지 않도록 복사합니다.
        public NodeReward Copy()
        {
            var copy = (NodeReward)MemberwiseClone();
            copy.groups = groups.ConvertAll(group => new RewardGroup {
                rule = group.rule, fallback = group.fallback, choices = new List<string>(group.choices),
                selected = group.selected, replaceSlot = group.replaceSlot
            });
            return copy;
        }
    }

    // 게임을 시작해서 끝낼 때까지 한 차례의 플레이를 ‘런’이라고 합니다. 이 객체에 한 런의 보상 진행 상황을 모읍니다.
    [Serializable] public class RewardRun : RunSkillData
    {
        public string session;
        public int gold, capacity;
        public float hp;
        // 이번 런에서 얻은 무기를 기억합니다. 장착 중인 무기를 교체해도 이 기록은 유지됩니다.
        public List<string> acquired = new List<string>();
        // 런 시작 때 해금한 무기 목록입니다. 이번 런에서 새로 해금된 무기는 다음 런부터 후보가 됩니다.
        public List<string> initialUnlocks = new List<string>();
        public List<int> shopEquipmentSlots = new List<int>();
        public List<string> completed = new List<string>();
        public NodeReward pending;

        internal void Equip(int slot, string id, SkillAcquisition source)
        {
            base.Equip(slot, id);
            if (source == SkillAcquisition.Shop) shopEquipmentSlots.Add(slot);
            else shopEquipmentSlots?.Remove(slot);
        }

        internal IEnumerable<string> RewardEquipment()
        {
            for (int i = 0; i < weapons.Count; i++)
                if (shopEquipmentSlots?.Contains(i) != true && !string.IsNullOrEmpty(weapons[i]))
                    yield return weapons[i];
        }

        public bool MigrateRetiredSkills()
        {
            bool changed = MigrateIds(weapons);
            changed |= MigrateIds(acquired);
            changed |= MigrateIds(initialUnlocks);
            return MigratePending(pending) || changed;
        }

        internal static bool MigratePending(NodeReward reward)
        {
            if (reward?.groups == null) return false;
            bool changed = false;
            foreach (var group in reward.groups)
            {
                if (MigrateIds(group.choices))
                {
                    // 기존 ID와 대체 ID가 한 선택지 묶음에 있었다면 카드 하나만 표시합니다.
                    group.choices = group.choices.Distinct().ToList();
                    changed = true;
                }
                var selected = CurrentSkillId(group.selected);
                if (selected == group.selected) continue;
                group.selected = selected;
                changed = true;
            }
            return changed;
        }
    }

    // 화면이나 저장 파일 없이도 계산할 수 있는 보상 규칙입니다. 순서는 추첨(Roll), 선택(Select), 수령(Complete)입니다.
    public static class NodeRewardRules
    {
        // 이번 노드에서 보여 줄 골드와 무기 후보를 정합니다. 화면을 다시 열면 앞서 뽑은 결과를 돌려줍니다.
        public static NodeReward Roll(RewardRun run, string node, GoldRule gold, float hp,
            IEnumerable<WeaponRule> rules, IEnumerable<WeaponCandidate> entries, Random random, int? savedGold = null)
        {
            if (string.IsNullOrEmpty(node) || run.completed.Contains(node))
                throw new InvalidOperationException("Invalid or completed node.");
            if (run.pending != null)
            {
                if (run.pending.node == node && run.pending.goldRule == gold.id) return run.pending;
                throw new InvalidOperationException("Another reward is pending.");
            }
            if (!gold.CanAfford(run.gold)) throw new InvalidOperationException("Insufficient gold.");
            // Random.Next는 끝 숫자를 제외하므로 +1을 해야 변동폭의 양 끝값이 모두 나옵니다.
            var reward = new NodeReward { node = node, floor = gold.floor, nodeType = gold.WeaponNodeType,
                goldRule = gold.id, sequenceType = gold.sequenceType, hp = hp, gold = savedGold ?? gold.RollAmount(random.Next) };
            // 현재 층과 노드 종류에 맞는 규칙만 보상 순서대로 실행합니다. 3층 보스에는 무기 규칙이 없어 골드 계산만 거칩니다.
            // 예전 저장 파일은 장착 무기의 획득 기록이 비어 있을 수 있어 두 목록을 함께 확인합니다.
            var owned = new HashSet<string>(run.acquired);
            owned.UnionWith(run.RewardEquipment());
            foreach (var rule in rules.Where(r => r.floor == gold.floor && r.nodeType == gold.WeaponNodeType).OrderBy(r => r.order))
            {
                var pool = entries.Where(e => e.pool == rule.pool && !RunSkillData.IsStartingWeapon(e.skill)
                    && !owned.Contains(e.skill)
                    && (!e.needsUnlock || run.initialUnlocks.Contains(e.skill))).ToList();
                var group = new RewardGroup { rule = rule.id, fallback = pool.Count == 0 };
                // 후보가 비면 지급 이력과 관계없이 표에 지정된 대체 무기를 표시합니다.
                if (group.fallback) group.choices.Add(rule.fallback);
                while (pool.Count > 0 && group.choices.Count < rule.choices)
                {
                    // 각 무기의 가중치만큼 구간을 나누고 숫자를 하나 뽑습니다. 앞 구간의 길이를 차례로 빼면 어느 무기의 구간인지 찾을 수 있습니다.
                    double roll = random.NextDouble() * pool.Sum(e => e.weight);
                    int index = 0;
                    while (index < pool.Count - 1 && roll >= pool[index].weight)
                        roll -= pool[index++].weight;
                    group.choices.Add(pool[index].skill);
                    // 방금 뽑은 무기를 이번 묶음의 후보에서 빼서 같은 선택지가 두 번 뜨지 않게 합니다.
                    pool.RemoveAt(index);
                }
                reward.groups.Add(group);
            }
            return reward;
        }

        // 플레이어가 고른 무기와 교체할 칸을 기록한 뒤 다음 묶음으로 넘어갑니다. 실제 지급은 Complete에서 합니다.
        public static void Select(RewardRun run, string skill, int replaceSlot)
        {
            var reward = run.pending ?? throw new InvalidOperationException("No reward.");
            var group = reward.groups[reward.nextGroup];
            if (!group.choices.Contains(skill)) throw new ArgumentException("Unknown choice.");
            // 앞선 묶음에서 고른 무기도 자리를 차지할 예정이므로 함께 계산합니다.
            bool full = run.weapons.Count + reward.nextGroup >= run.capacity;
            if (replaceSlot < -1 || replaceSlot >= run.capacity || (full && replaceSlot < 0))
                throw new ArgumentException("Choose a slot to replace.");
            if (run.mainSlots > 0 && !PreviewLoadout(run).CanEquip(replaceSlot))
                throw new ArgumentException("Choose an active slot with an equipped main skill.");
            group.selected = skill;
            group.replaceSlot = replaceSlot;
            reward.nextGroup++;
        }

        public static RunSkillData PreviewLoadout(RewardRun run)
        {
            var loadout = new RunSkillData {
                mainSlots = run.mainSlots, subSlots = run.subSlots,
                weapons = new List<string>(run.weapons)
            };
            var reward = run.pending;
            if (reward != null)
                foreach (var group in reward.groups.Take(reward.nextGroup))
                    loadout.Equip(group.replaceSlot < 0 ? loadout.weapons.Count : group.replaceSlot, group.selected);
            return loadout;
        }

        // 남은 선택지만 건너뛰고 이미 선택한 장비와 지출은 확정합니다.
        public static void SkipRemaining(RewardRun run, int maxGold = int.MaxValue)
        {
            var reward = run.pending ?? throw new InvalidOperationException("No reward.");
            reward.groups.RemoveRange(reward.nextGroup, reward.groups.Count - reward.nextGroup);
            if (!reward.goldTaken && reward.gold > 0) reward.gold = 0;
            Complete(run, maxGold);
        }

        // 잔액이 그대로여도 수령 완료를 기록합니다.
        public static bool TakeGold(RewardRun run, int maxGold)
        {
            var reward = run.pending ?? throw new InvalidOperationException("No reward.");
            if (reward.goldTaken) return false;
            run.gold = GoldRules.Calculate(run.gold, reward.gold, maxGold).After;
            reward.goldTaken = true;
            return true;
        }

        // 모든 묶음을 선택했을 때만 무기·골드·HP를 반영하고 노드를 완료합니다.
        public static void Complete(RewardRun run, int maxGold = int.MaxValue)
        {
            var reward = run.pending ?? throw new InvalidOperationException("No reward.");
            if (reward.nextGroup != reward.groups.Count) throw new InvalidOperationException("Select all rewards.");
            TakeGold(run, maxGold);
            // 교체로 슬롯에서 사라진 무기도 다음 전투의 일반 추첨에서 계속 제외합니다.
            foreach (var equipped in run.RewardEquipment())
                if (!run.acquired.Contains(equipped)) run.acquired.Add(equipped);
            foreach (var group in reward.groups)
            {
                if (group.replaceSlot < 0) run.weapons.Add(group.selected);
                else
                {
                    // 비어 있는 뒤쪽 칸을 직접 골랐다면 그 자리까지 빈 칸을 만든 뒤 장착합니다.
                    run.Equip(group.replaceSlot, group.selected, SkillAcquisition.BattleReward);
                }
                // 대체 보상도 획득 이력에 남깁니다. 풀이 비었을 때의 직접 지급은 이 기록을 검사하지 않습니다.
                if (!run.acquired.Contains(group.selected)) run.acquired.Add(group.selected);
            }
            run.hp = reward.hp;
            run.completed.Add(reward.node);
            run.pending = null;
        }
    }
}
