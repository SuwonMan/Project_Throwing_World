using System;
using System.Collections.Generic;
using System.Globalization;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Editor
{
    public sealed class CombatantTable
    {
        public readonly List<CombatantDefinition> Definitions = new List<CombatantDefinition>();
        public readonly List<CombatantLevel> Levels = new List<CombatantLevel>();
        public readonly List<string> Warnings = new List<string>();
    }

    public static class CombatantCsvReader
    {
        public static CombatantTable ReadFile(string path, bool monster)
        {
            return Parse(CsvFileReader.ReadText(path), monster);
        }

        public static CombatantTable Parse(string text, bool monster)
        {
            var rows = CsvFileReader.ReadRows(text);
            var kind = monster ? "monster" : "character";
            if (rows.Count < 4) throw new FormatException(kind + ": missing table or data rows.");
            Require(rows[0].Fields, 0, kind);
            Require(rows[0].Fields, 4, kind + "_status_by_level");
            var headers = new[] { kind + "_id", "name", monster ? "pattern_id" : "", "", kind + "_id", "level", "max_hp", "max_stamina", "stamina_recovery_per_sec" };
            var types = new[] { "string", "string", monster ? "string" : "", "", "string", "int", "int", "int", "float" };
            for (var i = 0; i < headers.Length; i++) { Require(rows[1].Fields, i, headers[i]); Require(rows[2].Fields, i, types[i]); }
            var result = new CombatantTable();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var leveledIds = new HashSet<string>(StringComparer.Ordinal);
            for (var rowIndex = 3; rowIndex < rows.Count; rowIndex++)
            {
                var row = rows[rowIndex].Fields;
                if (row.TrueForAll(string.IsNullOrWhiteSpace)) continue;
                try
                {
                    if (row.Count != 9 || row[3].Length != 0 || (!monster && row[2].Length != 0)) throw new FormatException("Expected 9 columns and empty separator columns.");
                    if (row[0].Length > 0)
                    {
                        if (!ids.Add(row[0])) throw new FormatException("Duplicate ID: " + row[0]);
                        if (string.IsNullOrWhiteSpace(row[1])) throw new FormatException("Missing display name.");
                        result.Definitions.Add(new CombatantDefinition(row[0], row[1], monster ? row[2] : ""));
                    }
                    else if (row[1].Length > 0 || row[2].Length > 0) throw new FormatException("Definition has no ID.");
                    if (row[4].Length > 0)
                    {
                        var level = int.Parse(row[5], NumberStyles.Integer, CultureInfo.InvariantCulture);
                        var hp = int.Parse(row[6], NumberStyles.Integer, CultureInfo.InvariantCulture);
                        var stamina = int.Parse(row[7], NumberStyles.Integer, CultureInfo.InvariantCulture);
                        var regen = float.Parse(row[8], NumberStyles.Float, CultureInfo.InvariantCulture);
                        if (level < 1) throw new FormatException("Level must be positive.");
                        Combatant.Validate(row[4], hp, hp, stamina, regen);
                        if (!keys.Add(row[4] + "\n" + level)) throw new FormatException("Duplicate ID/level.");
                        leveledIds.Add(row[4]);
                        result.Levels.Add(new CombatantLevel(row[4], level, hp, stamina, regen));
                    }
                    else for (var i = 5; i < 9; i++) if (row[i].Length > 0) throw new FormatException("Stats have no ID.");
                }
                catch (Exception ex) when (ex is FormatException || ex is OverflowException || ex is ArgumentException)
                { throw new FormatException($"{kind} row {rowIndex + 1}: {ex.Message}", ex); }
            }
            if (ids.Count == 0 || result.Levels.Count == 0) throw new FormatException(kind + ": empty table.");
            foreach (var id in leveledIds) if (!ids.Contains(id)) throw new FormatException(kind + ": unknown stat reference " + id);
            foreach (var id in ids) if (!leveledIds.Contains(id)) result.Warnings.Add(id + ": no level stats; this ID cannot be spawned.");
            return result;
        }

        private static void Require(List<string> row, int column, string value)
        {
            if (row.Count != 9 || row[column] != value) throw new FormatException($"Invalid table schema at column {column + 1}; expected '{value}'.");
        }
    }
}
