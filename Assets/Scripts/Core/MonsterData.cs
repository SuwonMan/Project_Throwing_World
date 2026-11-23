namespace ThrowingWorld.Core
{
    public sealed class MonsterData
    {
        public string MonsterId { get; }
        public string PatternId { get; }
        public float MaxHp { get; }
        public float MaxStamina { get; }
        public float StaminaRegenPerSec { get; }

        public MonsterData(string monsterId, string patternId, float maxHp, float maxStamina, float staminaRegenPerSec)
        {
            Combatant.Validate(monsterId, maxHp, maxHp, maxStamina, staminaRegenPerSec);
            MonsterId = monsterId;
            PatternId = patternId;
            MaxHp = maxHp;
            MaxStamina = maxStamina;
            StaminaRegenPerSec = staminaRegenPerSec;
        }

        public Combatant CreateCombatant() => new Combatant(MonsterId, MaxHp, MaxHp, MaxStamina, StaminaRegenPerSec);
    }
}
