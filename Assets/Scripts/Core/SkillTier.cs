namespace ThrowingWorld.Core
{
    public enum SkillTier { Fast, Medium, Slow }

    // 쿨타임·도착 시간을 빠름/중간/느림 3단계로 나눕니다. 값이 작을수록 빠릅니다.
    // 구간은 skill_rarity 1 스킬 15종을 메인 1개 + 서브 0~4개로 조합했을 때 나올 수 있는
    // 평균값의 최솟값~최댓값을 3등분한 것입니다. (쿨타임 0.75~3.0초, 도착 시간 1.0~2.2초)
    // 새 등급 스킬이 추가되어 범위가 달라지면 아래 상수만 고칩니다.
    public static class SkillTiers
    {
        public const float CooldownFastMax = 1.5f, CooldownMediumMax = 2.25f;
        public const float ArrivalFastMax = 1.4f, ArrivalMediumMax = 1.8f;
        // 1.4처럼 소수 오차가 있는 경계값이 아래 구간에 들어가도록 두는 여유입니다.
        private const float Tolerance = 0.0001f;

        public static SkillTier Cooldown(float seconds) => Classify(seconds, CooldownFastMax, CooldownMediumMax);
        public static SkillTier Arrival(float seconds) => Classify(seconds, ArrivalFastMax, ArrivalMediumMax);

        public static string Label(SkillTier tier) =>
            tier == SkillTier.Fast ? "빠름" : tier == SkillTier.Medium ? "중간" : "느림";

        private static SkillTier Classify(float value, float fastMax, float mediumMax) =>
            value <= fastMax + Tolerance ? SkillTier.Fast :
            value <= mediumMax + Tolerance ? SkillTier.Medium : SkillTier.Slow;
    }
}
