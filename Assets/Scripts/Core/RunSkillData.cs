using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    [Serializable]
    public class RunSkillData
    {
        public const int MaxMainSlots = 5;
        public const int DefaultSubSlots = 4;
        public const int StorageSlots = 30;
        public int mainSlots;
        public int subSlots;
        public List<string> weapons = new List<string>();

        // 이 세 무기는 런을 시작할 때 지급하므로 일반 보상 추첨에서는 제외합니다.
        public static IReadOnlyList<string> StartingWeapons { get; } =
            Array.AsReadOnly(new[] { "SK_RUSTYDAGGER", "SK_RUSTYSWORD", "SK_OLDCLUB" });

        // 11월 25일 표에서 삭제가 확정된 ID만 허용합니다. 다른 ID가 빠지면 가져오기를 중단합니다.
        public static bool IsRetiredSkill(string id) => id is
            "SK_SWEETPOTATO" or "SK_REDCARROT" or "SK_CASTIRONPAN" or
            "SK_STOCKPOT" or "SK_SPIKEDLOG" or "SK_TREE";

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

        public string At(int slot) => slot >= 0 && slot < weapons.Count ? weapons[slot] : null;

        public bool CanEquip(int slot)
        {
            if (slot < 0 || slot >= StorageSlots) return false;
            if (slot < MaxMainSlots) return slot < mainSlots;
            for (int main = 0; main < mainSlots; main++)
                if (!string.IsNullOrEmpty(At(main)) && !IsStartingWeapon(At(main)))
                    for (int sub = 0; sub < subSlots; sub++)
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
