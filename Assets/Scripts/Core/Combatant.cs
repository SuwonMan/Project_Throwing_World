using System;

namespace ThrowingWorld.Core
{
    public sealed class Combatant
    {
        public string Id { get; }
        public float MaxHp { get; }
        public float CurrentHp { get; }
        public float MaxStamina { get; }
        public float CurrentStamina { get; }
        public float StaminaRegenPerSec { get; }

        public Combatant(string id, float maxHp, float currentHp, float maxStamina, float staminaRegenPerSec)
        {
            Validate(id, maxHp, currentHp, maxStamina, staminaRegenPerSec);
            Id = id;
            MaxHp = maxHp;
            CurrentHp = currentHp;
            MaxStamina = maxStamina;
            CurrentStamina = maxStamina;
            StaminaRegenPerSec = staminaRegenPerSec;
        }

        public static void Validate(string id, float maxHp, float currentHp, float maxStamina, float regen)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Combatant ID is required.", nameof(id));
            if (!IsFinite(maxHp) || maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            if (!IsFinite(currentHp) || currentHp < 0 || currentHp > maxHp) throw new ArgumentOutOfRangeException(nameof(currentHp));
            if (!IsFinite(maxStamina) || maxStamina <= 0) throw new ArgumentOutOfRangeException(nameof(maxStamina));
            if (!IsFinite(regen) || regen < 0) throw new ArgumentOutOfRangeException(nameof(regen));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
