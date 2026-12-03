using System;
using System.Collections.Generic;
using System.Globalization;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using static ThrowingWorld.Editor.CsvTableLayout;

namespace ThrowingWorld.Editor
{
    public static class TutorialCsvReader
    {
        private const string Battle = "tutorial_battle";
        private const string Step = "tutorial_step";
        private const int BattleWidth = 13;
        private const int StepWidth = 11;

        private static readonly HashSet<string> TargetIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "", "player_stamina", "skill_slot_1", "skill_slot_2", "skill_slot_3", "reward_card_1",
            "equip_main_1", "equip_main_2", "equip_main_3", "equip_main_4", "equip_main_5",
            "equip_confirm", "reward_claim"
        };

        public static (TutorialBattleConfig Battle, TutorialStepRecord[] Steps) ReadFile(string path)
        {
            try { return Parse(CsvFileReader.ReadText(path)); }
            catch (FormatException error) { throw new FormatException($"{path}: {error.Message}", error); }
        }

        public static (TutorialBattleConfig Battle, TutorialStepRecord[] Steps) Parse(string text)
        {
            var rows = CsvFileReader.ReadRows(text);
            var layout = new CsvTableLayout(rows, "Tutorial");
            var battleStart = layout.FindTable(Battle);
            var stepStart = layout.FindTable(Step);
            layout.ValidateTable(Battle, battleStart,
                new[]
                {
                    "character_id", "monster_id", "monster_level", "character_max_hp", "character_max_stamina",
                    "character_stamina_recovery_per_sec", "monster_max_hp", "slot_1_skill_id", "slot_1_cooldown_sec",
                    "slot_2_skill_id", "slot_count", "monster_skill_id", "reward_skill_id"
                },
                new[] { "string", "string", "int", "int", "int", "float", "int", "string", "float", "string", "int", "string", "string" });
            layout.ValidateTable(Step, stepStart,
                new[]
                {
                    "step_id", "step_order", "speaker", "portrait_id", "text", "time_mode", "target_id",
                    "completion", "entry_action", "entry_arg", "entry_delay_sec"
                },
                new[] { "string", "int", "string", "string", "string", "string", "string", "string", "string", "string", "float" });

            TutorialBattleConfig battle = null;
            var steps = new List<TutorialStepRecord>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var previousOrder = int.MinValue;
            string lastCompletion = null;
            foreach (var (line, fields) in rows)
            {
                layout.ValidateRow(fields, line, "Tutorial");
                if (line <= rows[2].Line) continue;

                if (HasRecord(fields, battleStart, BattleWidth))
                {
                    var context = $"{Battle} row {line}";
                    if (battle != null) throw new FormatException($"{context}: expected exactly one record.");
                    battle = ReadBattle(fields, battleStart, context);
                }

                if (HasRecord(fields, stepStart, StepWidth))
                {
                    var context = $"{Step} row {line}";
                    var record = ReadStep(fields, stepStart, context);
                    if (!ids.Add(record.StepId)) throw new FormatException($"{context}: duplicate step_id '{record.StepId}'.");
                    if (steps.Count > 0 && record.StepOrder <= previousOrder)
                        throw new FormatException($"{context}: step_order {record.StepOrder} must be greater than the previous step_order {previousOrder}.");
                    previousOrder = record.StepOrder;
                    steps.Add(record);
                    lastCompletion = record.Completion;
                }
            }

            if (battle == null) throw new FormatException($"{Battle}: missing required record.");
            if (steps.Count == 0) throw new FormatException($"{Step}: missing required record.");
            var requirements = TutorialStepParser.ParseCompletion(lastCompletion);
            if (requirements.Length != 1 || requirements[0].Kind != TutorialSignalKind.RewardClaimed)
                throw new FormatException($"{Step}: the last step must complete with reward_claimed.");
            return (battle, steps.ToArray());
        }

        private static TutorialBattleConfig ReadBattle(List<string> fields, int start, string context)
        {
            return new TutorialBattleConfig(
                ReadText(fields, start, "character_id", context),
                ReadText(fields, start + 1, "monster_id", context),
                ReadInt(fields, start + 2, "monster_level", context, 1),
                ReadInt(fields, start + 3, "character_max_hp", context, 1),
                ReadInt(fields, start + 4, "character_max_stamina", context, 1),
                ReadFloat(fields, start + 5, "character_stamina_recovery_per_sec", context, false),
                ReadInt(fields, start + 6, "monster_max_hp", context, 1),
                ReadText(fields, start + 7, "slot_1_skill_id", context),
                ReadFloat(fields, start + 8, "slot_1_cooldown_sec", context, true),
                ReadText(fields, start + 9, "slot_2_skill_id", context),
                ReadInt(fields, start + 10, "slot_count", context, 2),
                ReadText(fields, start + 11, "monster_skill_id", context),
                ReadText(fields, start + 12, "reward_skill_id", context));
        }

        private static TutorialStepRecord ReadStep(List<string> fields, int start, string context)
        {
            var id = ReadText(fields, start, "step_id", context);
            var order = ReadInt(fields, start + 1, "step_order", context, int.MinValue);
            var time = Cell(fields, start + 5).Trim();
            var target = Cell(fields, start + 6).Trim();
            var completion = Cell(fields, start + 7).Trim();
            var action = Cell(fields, start + 8).Trim();
            var delay = ReadFloat(fields, start + 10, "entry_delay_sec", context, true);

            try
            {
                TutorialStepParser.ParseTime(time);
                TutorialStepParser.ParseCompletion(completion);
                TutorialStepParser.ParseAction(action);
            }
            catch (FormatException error) { throw new FormatException($"{context}: {error.Message}", error); }
            if (!TargetIds.Contains(target)) throw new FormatException($"{context}: unknown target_id '{target}'.");

            return new TutorialStepRecord(id, order, Cell(fields, start + 2).Trim(), Cell(fields, start + 3).Trim(),
                Cell(fields, start + 4).Trim(), time, target, completion, action, Cell(fields, start + 9).Trim(), delay);
        }

        private static string ReadText(List<string> fields, int column, string field, string context)
        {
            var text = Cell(fields, column).Trim();
            if (text.Length == 0) throw new FormatException($"{context}: missing {field}.");
            return text;
        }

        private static int ReadInt(List<string> fields, int column, string field, string context, int min)
        {
            var text = Cell(fields, column).Trim();
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < min)
                throw new FormatException($"{context}: {field} '{text}' must be an integer" +
                    (min == int.MinValue ? "." : $" of at least {min}."));
            return value;
        }

        private static float ReadFloat(List<string> fields, int column, string field, string context, bool allowZero)
        {
            var text = Cell(fields, column).Trim();
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                !float.IsFinite(value) || value < 0 || (!allowZero && value == 0))
                throw new FormatException($"{context}: {field} '{text}' must be a finite number " +
                    (allowZero ? "of at least 0." : "greater than 0."));
            return value;
        }
    }
}
