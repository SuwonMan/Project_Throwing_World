using System;

namespace ThrowingWorld.Core
{
    public sealed class MonsterSkillPattern
    {
        private readonly float[] initial;
        private readonly float[,] transitions;
        private readonly float enterRatio;
        private readonly float exitRatio;
        private readonly Func<double> nextInterval;
        private readonly Func<double> nextRoll;
        private double remaining;
        public int LastSuccess { get; private set; } = -1;
        public bool Recovering { get; private set; }

        public MonsterSkillPattern(float[] initial, float[,] transitions, float enterRatio, float exitRatio,
            Func<double> nextInterval, Func<double> nextRoll)
        {
            this.initial = initial;
            this.transitions = transitions;
            this.enterRatio = enterRatio;
            this.exitRatio = exitRatio;
            this.nextInterval = nextInterval;
            this.nextRoll = nextRoll;
            remaining = nextInterval();
        }

        public void Tick(double seconds, Combatant owner, CharacterSkillManager skills, Func<int, bool> tryUse)
        {
            var ratio = owner.CurrentStamina / owner.MaxStamina;
            if (Recovering)
            {
                if (ratio >= exitRatio)
                {
                    Recovering = false;
                    remaining = nextInterval();
                }
                return;
            }
            if (ratio <= enterRatio)
            {
                Recovering = true;
                return;
            }
            remaining -= seconds;
            if (remaining > 1e-7) return;

            double total = 0;
            for (int i = 0; i < initial.Length; i++)
                total += Weight(i, skills);
            if (total > 0)
            {
                var roll = nextRoll() * total;
                for (int i = 0; i < initial.Length; i++)
                {
                    roll -= Weight(i, skills);
                    if (roll >= 0) continue;
                    if (tryUse(i))
                    {
                        LastSuccess = i;
                        Recovering = owner.CurrentStamina / owner.MaxStamina <= enterRatio;
                    }
                    break;
                }
            }
            if (!Recovering) remaining = nextInterval();
        }

        private double Weight(int index, CharacterSkillManager skills) =>
            skills.IsInputReady(index + 1) ? Math.Max(0f, LastSuccess < 0 ? initial[index] : transitions[LastSuccess, index]) : 0d;
    }
}
