using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Editor
{
    internal static class ProjectileCsvReader
    {
        // Skill import validates source IDs, so it also works before either projectile SO exists.
        internal static HashSet<string> ReadIds(string path)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (line, values) in SkillCsvReader.ReadRecords(path, new[] { ("projectile_id", "string") }, true))
                AddId(ids, path, line, "projectile_id", values[0]);
            return ids;
        }

        internal static (ProjectileDefinition[] Definitions, List<(int Line, ProjectileResourceEntry Entry)> Resources)
            ReadFiles(string definitionPath, string resourcePath)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var definitions = new List<ProjectileDefinition>();
            var lines = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (line, values) in SkillCsvReader.ReadRecords(definitionPath, new[]
            {
                ("projectile_id", "string"), ("projectile_arrival_time", "float"), ("projectile_rotation_speed", "float")
            }, true))
            {
                AddId(ids, definitionPath, line, "projectile_id", values[0]);
                lines.Add(values[0], line);
                definitions.Add(new ProjectileDefinition(values[0],
                    ReadFloat(definitionPath, line, "projectile_arrival_time", values[1], false),
                    ReadFloat(definitionPath, line, "projectile_rotation_speed", values[2], true)));
            }

            var resourceIds = new HashSet<string>(StringComparer.Ordinal);
            var resources = new List<(int Line, ProjectileResourceEntry Entry)>();
            foreach (var (line, values) in SkillCsvReader.ReadRecords(resourcePath, new[]
            {
                ("projectile_Id", "string"), ("projectile_sprite_id", "string"), ("projectile_size", "float"),
                ("collision_effect_id", "string"), ("flight_sound_id", "string"), ("collision_sound_id", "string")
            }, true))
            {
                AddId(resourceIds, resourcePath, line, "projectile_Id", values[0]);
                if (!ids.Contains(values[0]))
                    throw Error(resourcePath, line, "projectile_Id", $"ID '{values[0]}' is missing from {Path.GetFileName(definitionPath)}.");
                if (string.IsNullOrWhiteSpace(values[1]))
                    throw Error(resourcePath, line, "projectile_sprite_id", $"Missing required ID '{values[1]}'.");
                resources.Add((line, new ProjectileResourceEntry(values[0], values[1],
                    ReadFloat(resourcePath, line, "projectile_size", values[2], false), values[3], values[4], values[5], null)));
            }

            foreach (var definition in definitions)
            {
                if (!resourceIds.Contains(definition.Id))
                    throw Error(definitionPath, lines[definition.Id], "projectile_id",
                        $"ID '{definition.Id}' has no resource row in {Path.GetFileName(resourcePath)}.");
            }
            return (definitions.ToArray(), resources);
        }

        private static void AddId(HashSet<string> ids, string path, int line, string column, string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw Error(path, line, column, $"Missing required ID '{id}'.");
            if (!ids.Add(id))
                throw Error(path, line, column, $"Duplicate ID '{id}'.");
        }

        private static float ReadFloat(string path, int line, string column, string value, bool allowZero)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                float.IsNaN(number) || float.IsInfinity(number) || (allowZero ? number < 0 : number <= 0))
                throw Error(path, line, column,
                    $"Expected a finite {(allowZero ? "non-negative" : "positive")} number, got '{value}'.");
            return number;
        }

        private static FormatException Error(string path, int line, string column, string reason)
            => new FormatException($"{Path.GetFileName(path)} line {line}, column '{column}': {reason}");
    }
}
