using System;

namespace ThrowingWorld.Core
{
    [Serializable]
    public sealed class EventPresentationData
    {
        public string eventId, savedEventId, title, introduction;
        public EventChoicePresentation[] choices;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(savedEventId) ||
                string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(introduction) || choices == null || choices.Length != 4)
                throw new ArgumentException("Incomplete common event presentation.");
            var ids = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < choices.Length; i++)
            {
                var c = choices[i];
                if (c == null || c.number != i + 1 || string.IsNullOrWhiteSpace(c.text) || c.results == null || c.results.Length == 0)
                    throw new ArgumentException("Invalid event choice.");
                double sum = 0;
                foreach (var r in c.results)
                {
                    if (r == null || string.IsNullOrWhiteSpace(r.scriptId) || !ids.Add(r.scriptId) ||
                        string.IsNullOrWhiteSpace(r.text) || string.IsNullOrWhiteSpace(r.portrait) ||
                        double.IsNaN(r.probability) || double.IsInfinity(r.probability) || r.probability <= 0 || r.probability > 1)
                        throw new ArgumentException("Invalid event result.");
                    sum += r.probability;
                }
                if (Math.Abs(sum - 1) > 0.000001) throw new ArgumentException("Event probabilities must sum to one.");
            }
        }
    }

    [Serializable] public sealed class EventChoicePresentation
    {
        public int number;
        public string text;
        public EventResultPresentation[] results;

        // Selection only: this never spends resources, grants rewards or starts combat.
        public EventResultPresentation Pick(double sample)
        {
            if (double.IsNaN(sample) || sample < 0 || sample >= 1) throw new ArgumentOutOfRangeException(nameof(sample));
            double total = 0;
            foreach (var r in results) { total += r.probability; if (sample < total) return r; }
            throw new InvalidOperationException("Invalid result probabilities.");
        }
    }

    [Serializable] public sealed class EventResultPresentation
    {
        public string scriptId, text, portrait, sequenceType;
        public double probability;
    }
}
