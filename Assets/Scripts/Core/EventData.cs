using System;

namespace ThrowingWorld.Core
{
    [Serializable]
    public sealed class EventData
    {
        public string eventId, savedEventId, title, introduction;
        public EventChoice[] choices;

        // script_id로 이 이벤트의 결과를 찾습니다. 없으면 null. 결과 조회는 여기 한 곳에서만 합니다.
        public EventResult FindResult(string scriptId)
        {
            if (choices == null) return null;
            foreach (var c in choices)
                if (c?.results != null)
                    foreach (var r in c.results)
                        if (r != null && r.scriptId == scriptId) return r;
            return null;
        }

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

    [Serializable] public sealed class EventChoice
    {
        public int number;
        public string text;
        public EventResult[] results;

        // Selection only: this never spends resources, grants rewards or starts combat.
        public EventResult Pick(double sample)
        {
            if (double.IsNaN(sample) || sample < 0 || sample >= 1) throw new ArgumentOutOfRangeException(nameof(sample));
            double total = 0;
            foreach (var r in results) { total += r.probability; if (sample < total) return r; }
            throw new InvalidOperationException("Invalid result probabilities.");
        }
    }

    [Serializable] public sealed class EventResult
    {
        public string scriptId, text, portrait, sequenceType;
        public double probability;
        // PreviewChanges.csv gold_drop: EARN / SPENT / ELITE, 골드 변화가 없으면 빈 값입니다.
        public string goldDrop;
        public bool SpendsGold => goldDrop == SpentGold;
        public const string SpentGold = "SPENT";
        public const string EarnGold = "EARN";
        // PreviewChanges.csv choice_cost "현재 체력 -N": 선택할 때 내는 현재 체력(양수 N). 없으면 0.
        public int hpCost;
        // PreviewChanges.csv stat_level_up: 레벨을 1 올릴 능력치(max_hp / max_stamina / stamina_regen). 없으면 빈 값.
        public string statLevelUp;
        public CharacterStat? StatLevelUp => ParseStat(statLevelUp);

        public static CharacterStat? ParseStat(string id) => id?.Trim() switch
        {
            null or "" => null,
            "max_hp" => CharacterStat.MaxHp,
            "max_stamina" => CharacterStat.MaxStamina,
            "stamina_regen" => CharacterStat.StaminaRegen,
            _ => throw new ArgumentException("Unknown stat_level_up: " + id)
        };

        // Results.csv sequence_type 판정은 여기 한 곳에서만 합니다. (CSV에 "무기 획득"처럼 공백이 섞일 수 있음)
        public bool IsBattle => Normalized == "전투";
        public bool IsWeapon => Normalized == "무기획득";
        private string Normalized => sequenceType?.Replace(" ", "") ?? "";
    }
}
