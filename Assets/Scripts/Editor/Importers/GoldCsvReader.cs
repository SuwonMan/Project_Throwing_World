using System;
using System.Collections.Generic;
using System.Globalization;
using ThrowingWorld.Unity;
using static ThrowingWorld.Editor.CsvTableLayout;

namespace ThrowingWorld.Editor
{
    public static class GoldCsvReader
    {
        private const string Config = "gold_config";
        private const string Value = "gold_value";

        public static (int MaxGold, string ValueId, GoldValue[] Values) ReadFile(string path)
        {
            try { return Parse(CsvFileReader.ReadText(path)); }
            catch (FormatException error) { throw new FormatException($"{path}: {error.Message}", error); }
        }

        public static (int MaxGold, string ValueId, GoldValue[] Values) Parse(string text)
        {
            var rows = CsvFileReader.ReadRows(text);
            var layout = new CsvTableLayout(rows, "Gold");
            var config = layout.FindTable(Config);
            var value = layout.FindTable(Value);
            layout.ValidateTable(Config, config, new[] { "max_gold", "gold_value_id" }, new[] { "int", "string" });
            layout.ValidateTable(Value, value, new[] { "gold_value_id", "value_1f", "value_2f", "value_3f" },
                new[] { "string", "float", "float", "float" });

            int? maxGold = null;
            string valueId = null;
            var values = new List<GoldValue>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (line, fields) in rows)
            {
                layout.ValidateRow(fields, line, "Gold");
                if (line <= rows[2].Line) continue;

                if (HasRecord(fields, config, 2))
                {
                    var context = $"{Config} row {line}";
                    if (maxGold.HasValue) throw new FormatException($"{context}: expected exactly one record.");
                    var maximum = Cell(fields, config);
                    if (!int.TryParse(maximum, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit) || limit < 0)
                        throw new FormatException($"{context}: max_gold '{maximum}' must be a nonnegative integer.");
                    maxGold = limit;
                    valueId = ReadId(fields, config + 1, context);
                }

                if (HasRecord(fields, value, 4))
                {
                    var context = $"{Value} row {line}";
                    var id = ReadId(fields, value, context);
                    if (!ids.Add(id)) throw new FormatException($"{context}: duplicate gold_value_id '{id}'.");
                    values.Add(new GoldValue(id, ReadValue(fields, value + 1, "value_1f", context),
                        ReadValue(fields, value + 2, "value_2f", context), ReadValue(fields, value + 3, "value_3f", context)));
                }
            }

            if (!maxGold.HasValue) throw new FormatException($"{Config}: missing required record.");
            if (values.Count == 0) throw new FormatException($"{Value}: missing required record.");
            if (!ids.Contains(valueId)) throw new FormatException($"{Config}: unknown gold_value_id '{valueId}'.");
            return (maxGold.Value, valueId, values.ToArray());
        }

        private static string ReadId(List<string> fields, int column, string context)
        {
            var id = Cell(fields, column);
            if (string.IsNullOrWhiteSpace(id)) throw new FormatException($"{context}: missing gold_value_id.");
            return id;
        }

        private static float ReadValue(List<string> fields, int column, string field, string context)
        {
            var text = Cell(fields, column);
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
                throw new FormatException($"{context}: {field} '{text}' must be a finite number.");
            return value;
        }
    }
}
