using System;

namespace ThrowingWorld.Core
{
    public sealed class Combatant
    {
        private const double RegenBoundaryTolerance = 0.000001d;

        private readonly double regenIntervalSec;
        private double regenElapsedSec;

        public string Id { get; }
        public float MaxHp { get; }
        public float CurrentHp { get; private set; }
        // 피해로 내려갈 수 있는 가장 낮은 체력입니다. 0이면 제한이 없습니다.
        public float DamageFloor { get; private set; }
        public float MaxStamina { get; }
        public float CurrentStamina { get; private set; }
        public float StaminaRegenPerSec { get; }

        public event Action<Combatant> HpChanged;
        public event Action<Combatant> StaminaChanged;

        public Combatant(string id, float maxHp, float currentHp, float maxStamina, float staminaRegenPerSec)
        {
            Validate(id, maxHp, currentHp, maxStamina, staminaRegenPerSec);
            Id = id;
            MaxHp = maxHp;
            CurrentHp = currentHp;
            MaxStamina = maxStamina;
            CurrentStamina = maxStamina;
            StaminaRegenPerSec = staminaRegenPerSec;
            if (staminaRegenPerSec > 0f)
            {
                // Match the precision of the timestep inputs while supporting very small positive rates.
                var interval = 1f / staminaRegenPerSec;
                regenIntervalSec = IsFinite(interval) ? interval : 1d / staminaRegenPerSec;
            }
        }

        public void ApplyDamage(float amount)
        {
            if (!IsFinite(amount) || amount < 0f) throw new ArgumentOutOfRangeException(nameof(amount));
            // 이미 바닥보다 낮은 체력은 피해로 올라가지 않습니다.
            SetCurrentHp(Math.Max(Math.Min(DamageFloor, CurrentHp), CurrentHp - amount));
        }

        public void SetDamageFloor(float value)
        {
            ValidateCurrentHp(value, MaxHp, nameof(value));
            DamageFloor = value;
        }

        public void SetCurrentHp(float value)
        {
            ValidateCurrentHp(value, MaxHp, nameof(value));
            if (CurrentHp == value) return;

            CurrentHp = value;
            HpChanged?.Invoke(this);
        }

        public bool TrySpendStamina(float cost)
        {
            if (!IsFinite(cost) || cost < 0f || CurrentStamina < cost) return false;

            SetCurrentStamina(CurrentStamina - cost);
            return true;
        }

        public void TickRegen(float deltaTime)
        {
            if (regenIntervalSec == 0d || CurrentHp <= 0f || CurrentStamina >= MaxStamina ||
                !IsFinite(deltaTime) || deltaTime <= 0f)
                return;

            regenElapsedSec += deltaTime;
            // A fixed clock can round a nominal interval slightly below its boundary.
            var recovered = Math.Floor(regenElapsedSec / regenIntervalSec + RegenBoundaryTolerance);
            if (recovered < 1d) return;

            regenElapsedSec = Math.Max(0d, regenElapsedSec - recovered * regenIntervalSec);
            SetCurrentStamina((float)Math.Min(MaxStamina, CurrentStamina + recovered));
        }

        private void SetCurrentStamina(float value)
        {
            if (value >= MaxStamina) regenElapsedSec = 0d;
            if (CurrentStamina == value) return;

            CurrentStamina = value;
            StaminaChanged?.Invoke(this);
        }

        public static void Validate(string id, float maxHp, float currentHp, float maxStamina, float regen)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Combatant ID is required.", nameof(id));
            if (!IsFinite(maxHp) || maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            ValidateCurrentHp(currentHp, maxHp, nameof(currentHp));
            if (!IsFinite(maxStamina) || maxStamina <= 0) throw new ArgumentOutOfRangeException(nameof(maxStamina));
            if (!IsFinite(regen) || regen < 0) throw new ArgumentOutOfRangeException(nameof(regen));
        }

        private static void ValidateCurrentHp(float value, float maximum, string parameterName)
        {
            if (!IsFinite(value) || value < 0f || value > maximum)
                throw new ArgumentOutOfRangeException(parameterName);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
