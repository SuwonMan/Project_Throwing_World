using System;

namespace ThrowingWorld.Core
{
    // 투사체끼리 부딪혀 내구도가 깎인 비율만큼 명중 피해를 줄입니다. 플레이어와 몬스터에 같은 규칙을 씁니다.
    public static class ProjectileDamage
    {
        public static float Calculate(int attackPower, int initialDurability, int currentDurability)
        {
            if (attackPower < 0) throw new ArgumentOutOfRangeException(nameof(attackPower));
            if (initialDurability <= 0) return attackPower;
            int remaining = Math.Clamp(currentDurability, 0, initialDurability);
            return attackPower * (float)remaining / initialDurability;
        }
    }
}
