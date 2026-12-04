using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public sealed class TutorialRunner
    {
        private readonly IReadOnlyList<TutorialStep> steps;
        private bool[] satisfied = new bool[0];
        private int index = -1;
        private bool running;

        public TutorialStep Current { get; private set; }
        public bool IsCompleted { get; private set; }

        public event Action<TutorialStep> StepEntered;
        public event Action Completed;

        public TutorialRunner(IReadOnlyList<TutorialStep> steps)
        {
            if (steps == null || steps.Count == 0)
                throw new ArgumentException("Tutorial needs at least one step", nameof(steps));
            for (var i = 1; i < steps.Count; i++)
            {
                if (steps[i].Order <= steps[i - 1].Order)
                    throw new ArgumentException("Step order must be strictly ascending", nameof(steps));
            }

            this.steps = steps;
        }

        public void Start()
        {
            if (running || IsCompleted) return;
            running = true;
            Enter(0);
        }

        public bool Notify(TutorialSignal signal)
        {
            if (!running) return false;

            var completion = Current.Completion;
            var matched = false;
            for (var i = 0; i < completion.Count; i++)
            {
                if (satisfied[i] || !completion[i].Matches(signal)) continue;
                satisfied[i] = true;
                matched = true;
                break;
            }

            if (!matched) return false;

            for (var i = 0; i < satisfied.Length; i++)
            {
                if (!satisfied[i]) return true;
            }

            Advance();
            return true;
        }

        public void Abort()
        {
            running = false;
            Current = null;
        }

        private void Advance()
        {
            if (index + 1 < steps.Count)
            {
                Enter(index + 1);
                return;
            }

            running = false;
            IsCompleted = true;
            Current = null;
            Completed?.Invoke();
        }

        private void Enter(int newIndex)
        {
            index = newIndex;
            Current = steps[newIndex];
            satisfied = new bool[Current.Completion.Count];
            StepEntered?.Invoke(Current);
        }
    }
}
