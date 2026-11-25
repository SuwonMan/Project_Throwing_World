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
        public CharacterStatLevels CharacterStatCaps { get; internal set; }
    }

    public static class CombatantCsvReader
    {
        private const string ConfigTable = "status_config";
        private static readonly string[] CharacterColumns =
            { "character_id", "name", "initial_level_max_hp", "initial_level_max_st", "initial_level_recovery_st" };
        private static readonly string[] MonsterColumns = { "monster_id", "name", "pattern_id" };
        private static readonly string[] ConfigColumns = { "max_level_max_hp", "max_level_max_st", "max_level_recovery_st" };

        public static CombatantTable ReadFile(string path, bool monster)
        {
            try
            {
                return Parse(CsvFileReader.ReadText(path), monster);
            }
            catch (FormatException ex)
            {
                throw new FormatException($"{path}: {ex.Message}", ex);
            }
        }

        public static CombatantTable Parse(string text, bool monster)
        {
            var rows = CsvFileReader.ReadRows(text);
            var kind = monster ? "monster" : "character";
            var statsTable = kind + "_status_by_level";
            if (rows.Count < 3) throw new FormatException($"{kind}: missing CSV table headers or types.");

            var titles = rows[0].Fields;
            var headers = rows[1].Fields;
            var types = rows[2].Fields;
            var definitionsStart = FindTable(titles, kind);
            var statsStart = FindTable(titles, statsTable);
            // Monster exports may include a status_config block. Monster lookup only uses single level rows.
            var configStart = monster ? titles.IndexOf(ConfigTable) : FindTable(titles, ConfigTable);

            var definitionColumns = monster ? MonsterColumns : CharacterColumns;
            var statsColumns = new[] { kind + "_id", "level", "max_hp", "max_stamina", "stamina_recovery_per_sec" };
            var tableColumns = new HashSet<int>();
            ValidateTable(kind, definitionsStart, definitionColumns,
                monster ? new[] { "string", "string", "string" } : new[] { "string", "string", "int", "int", "int" });
            ValidateTable(statsTable, statsStart, statsColumns, new[] { "string", "int", "int", "int", "float" });
            if (configStart >= 0)
            {
                if (monster)
                {
                    for (var i = 0; i < ConfigColumns.Length; i++)
                        tableColumns.Add(configStart + i);
                }
                else
                {
                    ValidateTable(ConfigTable, configStart, ConfigColumns, new[] { "int", "int", "int" });
                }
            }

            var result = new CombatantTable();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var levelsById = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            var hasConfig = false;
            foreach (var (line, fields) in rows)
            {
                for (var column = 0; column < fields.Count; column++)
                {
                    if (!tableColumns.Contains(column) && !string.IsNullOrWhiteSpace(fields[column]))
                        throw new FormatException($"{kind} row {line}: unexpected content outside a table at column {column + 1}.");
                }

                if (line <= rows[2].Line) continue;

                if (HasRecord(fields, definitionsStart, definitionColumns.Length))
                {
                    var id = Cell(fields, definitionsStart);
                    var context = $"{kind} row {line} [{id}]";
                    var name = Cell(fields, definitionsStart + 1);
                    if (string.IsNullOrWhiteSpace(id)) throw new FormatException($"{context}: missing ID.");
                    if (!ids.Add(id)) throw new FormatException($"{context}: duplicate ID.");
                    if (string.IsNullOrWhiteSpace(name)) throw new FormatException($"{context}: missing display name.");
                    var initialLevels = monster ? default : ReadStatLevels(fields, definitionsStart + 2, CharacterColumns, 2, context);
                    var pattern = monster ? Cell(fields, definitionsStart + 2) : "";
                    result.Definitions.Add(new CombatantDefinition(id, name, pattern, initialLevels));
                }

                if (HasRecord(fields, statsStart, statsColumns.Length))
                {
                    var id = Cell(fields, statsStart);
                    var context = $"{statsTable} row {line} [{id}]";
                    if (string.IsNullOrWhiteSpace(id)) throw new FormatException($"{context}: missing ID.");
                    var level = ReadPositiveInt(fields, statsStart + 1, "level", context);
                    context += $" level {level}";
                    var hp = ReadPositiveInt(fields, statsStart + 2, "max_hp", context);
                    var stamina = ReadPositiveInt(fields, statsStart + 3, "max_stamina", context);
                    var regenText = Cell(fields, statsStart + 4);
                    if (!float.TryParse(regenText, NumberStyles.Float, CultureInfo.InvariantCulture, out var regen))
                        throw new FormatException($"{context}: stamina_recovery_per_sec '{regenText}' must be numeric.");
                    try
                    {
                        Combatant.Validate(id, hp, hp, stamina, regen);
                    }
                    catch (ArgumentException ex)
                    {
                        throw new FormatException($"{context}: invalid stamina_recovery_per_sec '{regenText}'.", ex);
                    }

                    if (!levelsById.TryGetValue(id, out var levels))
                    {
                        levels = new HashSet<int>();
                        levelsById.Add(id, levels);
                    }

                    if (!levels.Add(level)) throw new FormatException($"{context}: duplicate ID/level.");
                    result.Levels.Add(new CombatantLevel(id, level, hp, stamina, regen));
                }

                if (!monster && HasRecord(fields, configStart, ConfigColumns.Length))
                {
                    var context = $"{ConfigTable} row {line}";
                    if (hasConfig) throw new FormatException($"{context}: expected exactly one record.");
                    result.CharacterStatCaps = ReadStatLevels(fields, configStart, ConfigColumns, 0, context);
                    hasConfig = true;
                }
            }

            if (!monster && !hasConfig) throw new FormatException($"{ConfigTable}: missing required record.");
            if (ids.Count == 0) throw new FormatException($"{kind}: empty definitions table.");
            if (monster && result.Levels.Count == 0) throw new FormatException($"{statsTable}: empty stats table.");
            foreach (var id in levelsById.Keys)
                if (!ids.Contains(id)) throw new FormatException($"{statsTable} [{id}]: unknown stat reference.");

            foreach (var definition in result.Definitions)
            {
                if (!monster)
                    ValidateInitialLevels(definition, result.CharacterStatCaps);

                if (!levelsById.TryGetValue(definition.Id, out var levels))
                {
                    result.Warnings.Add($"{statsTable} [{definition.Id}]: no level stats; this ID cannot be spawned.");
                    continue;
                }

                if (!monster)
                {
                    var context = $"{statsTable} [{definition.Id}]";
                    CheckCoverage(levels, result.CharacterStatCaps.MaxHpLevel, "max_hp", context);
                    CheckCoverage(levels, result.CharacterStatCaps.MaxStaminaLevel, "max_stamina", context);
                    CheckCoverage(levels, result.CharacterStatCaps.StaminaRegenLevel, "stamina_recovery_per_sec", context);
                }
            }

            return result;

            void ValidateTable(string table, int start, string[] columns, string[] expectedTypes)
            {
                for (var i = 0; i < columns.Length; i++)
                {
                    var column = start + i;
                    if (!tableColumns.Add(column) || (i > 0 && Cell(titles, column) != ""))
                        throw new FormatException($"{table}: overlapping tables at column {column + 1}.");
                    if (Cell(headers, column) != columns[i] || Cell(types, column) != expectedTypes[i])
                        throw new FormatException($"{table}: expected '{columns[i]}' of type '{expectedTypes[i]}' at column {column + 1}.");
                }
            }
        }

        private static int FindTable(List<string> titles, string name)
        {
            var start = titles.IndexOf(name);
            if (start < 0) throw new FormatException($"{name}: missing table.");
            if (start != titles.LastIndexOf(name)) throw new FormatException($"{name}: duplicate table.");
            return start;
        }

        private static string Cell(List<string> row, int column) => column < row.Count ? row[column] : "";

        private static bool HasRecord(List<string> row, int start, int width)
        {
            for (var i = 0; i < width; i++)
                if (!string.IsNullOrWhiteSpace(Cell(row, start + i))) return true;
            return false;
        }

        private static int ReadPositiveInt(List<string> row, int column, string field, string context)
        {
            var value = Cell(row, column);
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number < 1)
                throw new FormatException($"{context}: {field} '{value}' must be an integer of at least 1.");
            return number;
        }

        private static CharacterStatLevels ReadStatLevels(List<string> row, int start, string[] columns, int offset, string context)
        {
            return new CharacterStatLevels(
                ReadPositiveInt(row, start, columns[offset], context),
                ReadPositiveInt(row, start + 1, columns[offset + 1], context),
                ReadPositiveInt(row, start + 2, columns[offset + 2], context));
        }

        private static void ValidateInitialLevels(CombatantDefinition definition, CharacterStatLevels caps)
        {
            var initial = definition.InitialStatLevels;
            var context = $"character [{definition.Id}]";
            CheckInitialLevel(initial.MaxHpLevel, caps.MaxHpLevel, CharacterColumns[2], context);
            CheckInitialLevel(initial.MaxStaminaLevel, caps.MaxStaminaLevel, CharacterColumns[3], context);
            CheckInitialLevel(initial.StaminaRegenLevel, caps.StaminaRegenLevel, CharacterColumns[4], context);
        }

        private static void CheckInitialLevel(int level, int cap, string field, string context)
        {
            if (level > cap) throw new FormatException($"{context}: {field} {level} exceeds its cap of {cap}.");
        }

        private static void CheckCoverage(HashSet<int> levels, int cap, string stat, string context)
        {
            for (var i = 0; i < cap; i++)
            {
                var level = i + 1;
                if (!levels.Contains(level))
                    throw new FormatException($"{context}: missing {stat} at level {level} (cap {cap}).");
            }
        }
    }
}
