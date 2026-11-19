namespace ThrowingWorld.Core
{
    // Effective runtime data. Current HP comes from the caller's run/save state, never the CSV master.
    public sealed class CharacterData
    {
        public string CharacterId { get; }
        public float MaxHp { get; }
        public float CurrentHp { get; }
        public float MaxStamina { get; }
        public float StaminaRegenPerSec { get; }

        public CharacterData(string characterId, float maxHp, float currentHp, float maxStamina, float staminaRegenPerSec)
        {
            Combatant.Validate(characterId, maxHp, currentHp, maxStamina, staminaRegenPerSec);
            CharacterId = characterId;
            MaxHp = maxHp;
            CurrentHp = currentHp;
            MaxStamina = maxStamina;
            StaminaRegenPerSec = staminaRegenPerSec;
        }

        public Combatant CreateCombatant() => new Combatant(CharacterId, MaxHp, CurrentHp, MaxStamina, StaminaRegenPerSec);
    }
}
