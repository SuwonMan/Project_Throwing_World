namespace ThrowingWorld.Core
{
    public readonly struct CharacterStatLevels
    {
        public int MaxHpLevel { get; }
        public int MaxStaminaLevel { get; }
        public int StaminaRegenLevel { get; }

        public CharacterStatLevels(int maxHpLevel, int maxStaminaLevel, int staminaRegenLevel)
        {
            MaxHpLevel = maxHpLevel;
            MaxStaminaLevel = maxStaminaLevel;
            StaminaRegenLevel = staminaRegenLevel;
        }

        public int? GetLevel(CharacterStat stat) => stat switch
        {
            CharacterStat.MaxHp => MaxHpLevel,
            CharacterStat.MaxStamina => MaxStaminaLevel,
            CharacterStat.StaminaRegen => StaminaRegenLevel,
            _ => null
        };
    }
}
