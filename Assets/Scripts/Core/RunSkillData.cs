using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    [Serializable]
    public class RunSkillData
    {
        public const int MaxMainSlots = 5;
        public const int DefaultSubSlots = 4;
        // 서브 슬롯 칸 수는 메인 스킬 등급에 따라 노말 3 / 레어 4 / 레전더리 5입니다.
        public const int MaxSubSlots = 5;
        // 서브 스킬의 공격력·내구도는 이 비율만 합산합니다. 쿨타임·코스트·도착 시간은 평균이라 영향이 없습니다.
        public const float SubReflectRate = 0.7f;
        // 스킬 ID로 등급(1 노말 / 2 레어 / 3 레전더리)을 알려 주는 함수입니다. 스킬 카탈로그가 불러올 때 지정합니다.
        // 등급을 모르면(0) 예전처럼 subSlots 값을 그대로 씁니다.
        public static Func<string, int> RarityOf { get; set; }
        public const int StorageSlots = 30;
        public int mainSlots;
        public int subSlots;
        public List<string> weapons = new List<string>();

        // 이 세 무기는 런을 시작할 때 지급하므로 일반 보상 추첨에서는 제외합니다.
        public static IReadOnlyList<string> StartingWeapons { get; } =
            Array.AsReadOnly(new[] { "SK_RUSTYDAGGER", "SK_RUSTYSWORD", "SK_OLDCLUB" });

        // 11월 25일 표에서 삭제가 확정된 ID만 허용합니다. 다른 ID가 빠지면 가져오기를 중단합니다.
        public static string CurrentSkillId(string id) => id switch
        {
            "SK_SWEETPOTATO" => "SK_POTATO",
            "SK_REDCARROT" => "SK_CARROT",
            "SK_CASTIRONPAN" => "SK_FRYINGPAN",
            "SK_STOCKPOT" => "SK_COOKINGPOT",
            "SK_SPIKEDLOG" => "SK_SPIKEDCLUB",
            "SK_TREE" => "SK_WOODLOG",
            _ => id
        };

        public static bool IsRetiredSkill(string id) => CurrentSkillId(id) != id;

        // 장비 목록은 칸 번호가 중요하므로 같은 무기가 두 개가 되어도 각 칸을 유지합니다.
        internal static bool MigrateIds(List<string> ids)
        {
            if (ids == null) return false;
            bool changed = false;
            for (int i = 0; i < ids.Count; i++)
            {
                string current = CurrentSkillId(ids[i]);
                if (current == ids[i]) continue;
                ids[i] = current;
                changed = true;
            }
            return changed;
        }

        public static bool IsRetiredProjectile(string id) =>
            id != null && id.StartsWith("PR_", StringComparison.Ordinal) && IsRetiredSkill("SK_" + id.Substring(3));

        public static bool IsStartingWeapon(string skillId)
        {
            foreach (var id in StartingWeapons)
                if (id == skillId) return true;
            return false;
        }

        // 기존 저장의 0~24번을 보존하고 다섯 번째 서브만 뒤에 추가합니다.
        public static int SubIndex(int main, int sub) =>
            sub == DefaultSubSlots ? 25 + main : MaxMainSlots + main * DefaultSubSlots + sub;

        public static int SubSlotsForRarity(int rarity) => rarity switch { 1 => 3, 2 => 4, 3 => 5, _ => 0 };

        // 메인 슬롯 칸 수는 계층마다 하나씩 늘어납니다(1계층 3칸 / 2계층 4칸 / 3계층 5칸). 늘어난 칸은 빈 칸으로 시작합니다.
        public static int MainSlotsForFloor(int floor) => Math.Min(MaxMainSlots, Math.Max(3, floor + 2));

        // 스킬 라인은 1 상단 / 2 중단 / 3 하단입니다.
        public const int LaneCount = 3;

        // 메인 스킬 교체 전에 있던 라인 중 교체 후 하나도 남지 않는 라인을 작은 번호부터 돌려줍니다.
        // 인자는 빈 칸을 뺀 각 메인 스킬의 라인 번호입니다.
        public static List<int> LanesEmptiedBySwap(IEnumerable<int> lanesBefore, IEnumerable<int> lanesAfter)
        {
            var before = new HashSet<int>(lanesBefore);
            var after = new HashSet<int>(lanesAfter);
            var emptied = new List<int>();
            for (int lane = 1; lane <= LaneCount; lane++)
                if (before.Contains(lane) && !after.Contains(lane)) emptied.Add(lane);
            return emptied;
        }

        public int SubSlotsFor(string mainSkillId)
        {
            int count = string.IsNullOrEmpty(mainSkillId) ? 0 : SubSlotsForRarity(RarityOf?.Invoke(mainSkillId) ?? 0);
            return count > 0 ? count : subSlots;
        }

        public static int ReflectSub(int value) => (int)Math.Round(value * SubReflectRate, MidpointRounding.AwayFromZero);

        public string At(int slot) => slot >= 0 && slot < weapons.Count ? weapons[slot] : null;

        public bool CanEquip(int slot)
        {
            if (slot < 0 || slot >= StorageSlots) return false;
            if (slot < MaxMainSlots) return slot < mainSlots;
            for (int main = 0; main < mainSlots; main++)
                if (!string.IsNullOrEmpty(At(main)) && !IsStartingWeapon(At(main)))
                    for (int sub = 0, subs = SubSlotsFor(At(main)); sub < subs; sub++)
                        if (SubIndex(main, sub) == slot) return true;
            return false;
        }

        public void Equip(int slot, string id)
        {
            while (weapons.Count <= slot) weapons.Add(string.Empty);
            weapons[slot] = id;
        }
    }
}
