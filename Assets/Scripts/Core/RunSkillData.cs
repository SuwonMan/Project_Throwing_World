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

        // 기존 저장의 0~24번을 보존하고 다섯 번째 서브만 뒤에 추가합니다.
        public static int SubIndex(int main, int sub) =>
            sub == DefaultSubSlots ? 25 + main : MaxMainSlots + main * DefaultSubSlots + sub;

        public string At(int slot) => slot >= 0 && slot < weapons.Count ? weapons[slot] : null;

        public bool CanEquip(int slot)
        {
            if (slot < 0 || slot >= StorageSlots) return false;
            if (slot < MaxMainSlots) return slot < mainSlots;
            for (int main = 0; main < mainSlots; main++)
                if (!string.IsNullOrEmpty(At(main)))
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
