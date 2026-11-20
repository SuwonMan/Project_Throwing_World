using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Editor
{
    internal static class SkillCsvReader
    {
        private const string IdColumn = "skill_id";
        private const string NameColumn = "skillI_name";
        private const string AttackColumn = "skill_atk";
        private const string DurabilityColumn = "skill_durability";
        private const string LaneColumn = "skill_lane";
        private const string CooldownColumn = "skill_cooldown";
        private const string CostColumn = "skill_cost";

        public static SkillDefinition[] ReadFiles(string masterPath, string statusPath)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var masterIds = new List<string>();
            foreach (var (line, values) in ReadRecords(masterPath, (IdColumn, "string"), (NameColumn, "string")))
            {
                var id = values[0];
                if (!names.TryAdd(id, values[1]))
                    throw Error(masterPath, line, IdColumn, $"Duplicate ID '{id}'.");
                masterIds.Add(id);
            }

            var definitions = new Dictionary<string, SkillDefinition>(StringComparer.Ordinal);
            foreach (var (line, values) in ReadRecords(statusPath,
                (IdColumn, "string"), (AttackColumn, "int"), (DurabilityColumn, "int"),
                (LaneColumn, "int"), (CooldownColumn, "float"), (CostColumn, "float")))
            {
                var id = values[0];
                if (definitions.ContainsKey(id))
                    throw Error(statusPath, line, IdColumn, $"Duplicate ID '{id}'.");
                if (!names.TryGetValue(id, out var name))
                    throw Error(statusPath, line, IdColumn, $"ID '{id}' is missing from {Path.GetFileName(masterPath)}.");

                var attackPower = ReadInt(statusPath, line, AttackColumn, values[1], 0, int.MaxValue);
                var durability = ReadInt(statusPath, line, DurabilityColumn, values[2], 1, int.MaxValue);
                var laneId = ReadInt(statusPath, line, LaneColumn, values[3], 1, 3);
                var cooldown = ReadNonNegativeFloat(statusPath, line, CooldownColumn, values[4]);
                var cost = ReadNonNegativeFloat(statusPath, line, CostColumn, values[5]);
                definitions.Add(id, new SkillDefinition(id, name, attackPower, durability, laneId, cooldown, cost));
            }

            var skills = new SkillDefinition[masterIds.Count];
            for (var i = 0; i < masterIds.Count; i++)
            {
                var id = masterIds[i];
                if (!definitions.TryGetValue(id, out skills[i]))
                    throw new FormatException($"{Path.GetFileName(statusPath)}: missing {IdColumn} '{id}' from {Path.GetFileName(masterPath)}.");
            }

            return skills;
        }

        private static IEnumerable<(int Line, string[] Values)> ReadRecords(
            string path, params (string Name, string Type)[] requiredColumns)
        {
            List<(int Line, List<string> Fields)> rows;
            try
            {
                rows = CsvFileReader.ReadRows(CsvFileReader.ReadText(path));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is DecoderFallbackException || ex is FormatException)
            {
                throw new FormatException($"{Path.GetFileName(path)}: {ex.Message}", ex);
            }

            if (rows.Count < 3)
                throw new FormatException($"{Path.GetFileName(path)}: expected header, description and type rows on lines 1–3.");

            var header = rows[0].Fields;
            var types = rows[2].Fields;
            var indices = new int[requiredColumns.Length];
            for (var i = 0; i < requiredColumns.Length; i++)
            {
                var (name, type) = requiredColumns[i];
                var columnIndex = header.IndexOf(name);
                if (columnIndex < 0)
                    throw Error(path, rows[0].Line, name, "Missing required header.");
                if (columnIndex != header.LastIndexOf(name))
                    throw Error(path, rows[0].Line, name, "Duplicate header.");
                if (columnIndex >= types.Count || types[columnIndex] != type)
                    throw Error(path, rows[2].Line, name, $"Expected declared type '{type}'.");
                indices[i] = columnIndex;
            }

            for (var rowIndex = 3; rowIndex < rows.Count; rowIndex++)
            {
                var (line, fields) = rows[rowIndex];
                if (fields.Count == 1 && string.IsNullOrWhiteSpace(fields[0]))
                    continue;

                var values = new string[indices.Length];
                for (var i = 0; i < indices.Length; i++)
                {
                    var columnIndex = indices[i];
                    if (columnIndex >= fields.Count || string.IsNullOrWhiteSpace(fields[columnIndex]))
                        throw Error(path, line, requiredColumns[i].Name, "Missing required value.");
                    values[i] = fields[columnIndex];
                }

                yield return (line, values);
            }
        }

        private static int ReadInt(string path, int line, string column, string value, int min, int max)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                number < min || number > max)
                throw Error(path, line, column, $"Expected an integer from {min} to {max}, got '{value}'.");

            return number;
        }

        private static float ReadNonNegativeFloat(string path, int line, string column, string value)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                float.IsNaN(number) || float.IsInfinity(number) || number < 0f)
                throw Error(path, line, column, $"Expected a finite non-negative number, got '{value}'.");

            return number;
        }

        private static FormatException Error(string path, int line, string column, string reason)
            => new FormatException($"{Path.GetFileName(path)} line {line}, column '{column}': {reason}");
    }
}
