using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class MonsterPatternImporter
    {
        public const string AssetPath = "Assets/Data/Generated/MonsterPatternCatalog.asset";
        internal const string Master = "Assets/Data/Pattern_Master.csv";
        internal const string Weights = "Assets/Data/Pattern_Weight.csv";
        public const int MaxSlots = 12;

        private sealed class PatternRows
        {
            public int Min, Max;
            public float Enter, Exit;
            public readonly List<MonsterPatternSlot> Slots = new();
            public readonly List<(MonsterPatternTransition Value, string Context)> Transitions = new();
        }

        [MenuItem("Tools/Throwing World/Import Monster Pattern CSV")]
        public static void Import() => ImportFiles(Master, Weights);

        public static void ImportFiles(string masterPath, string weightPath)
        {
            var monsters = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true).Definitions;
            var prepared = Prepare(masterPath, weightPath, CombatantDataImporter.MonsterCsvPath, monsters);
            var assignments = monsters.ToDictionary(monster => monster.Id, monster => monster.PatternId);
            var combatants = Require<CombatantCatalog>(CombatantDataImporter.AssetPath);
            if (combatants.Monsters.Count != assignments.Count ||
                combatants.Monsters.Any(monster => !assignments.ContainsKey(monster.Id)))
                throw new InvalidOperationException("Monster.csv IDs differ from CombatantCatalog. Import Combatant CSV first.");

            var catalog = Save(prepared);
            combatants.SetMonsterPatterns(catalog, assignments);
            EditorUtility.SetDirty(combatants);
            AssetDatabase.SaveAssetIfDirty(combatants);
        }

        internal static (MonsterPattern[] Definitions, SkillCatalog Skills, ProjectileCatalog Projectiles,
            ProjectileResourceCatalog Resources, MonsterPatternCatalog Existing) Prepare(
            string masterPath, string weightPath, string monsterPath, IReadOnlyList<CombatantDefinition> monsters)
        {
            var skills = Require<SkillCatalog>(SkillDataImporter.AssetPath);
            var projectiles = Require<ProjectileCatalog>(ProjectileDataImporter.AssetPath);
            var resources = Require<ProjectileResourceCatalog>(ProjectileDataImporter.ResourceAssetPath);
            var patterns = ReadMaster(masterPath);
            ReadWeights(weightPath, patterns, skills, projectiles, resources);
            var definitions = patterns.Select(pair => Finish(weightPath, pair.Key, pair.Value)).ToArray();
            foreach (var monster in monsters)
                if (!patterns.ContainsKey(monster.PatternId))
                    throw new FormatException($"{monsterPath} [{monster.Id}]: missing pattern '{monster.PatternId}' in {masterPath}.");

            var existing = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            if (existing != null && !(existing is MonsterPatternCatalog))
                throw new InvalidOperationException("Unexpected asset type at " + AssetPath);

            return (definitions, skills, projectiles, resources, existing as MonsterPatternCatalog);
        }

        internal static MonsterPatternCatalog Save((MonsterPattern[] Definitions, SkillCatalog Skills,
            ProjectileCatalog Projectiles, ProjectileResourceCatalog Resources, MonsterPatternCatalog Existing) prepared)
        {
            var catalog = prepared.Existing ?? ScriptableObject.CreateInstance<MonsterPatternCatalog>();
            catalog.SetImportedData(prepared.Definitions, prepared.Skills, prepared.Projectiles, prepared.Resources);
            if (prepared.Existing == null) AssetDatabase.CreateAsset(catalog, AssetPath);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            return catalog;
        }

        private static T Require<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing catalog: " + path);

        private static List<(int Line, List<string> Fields)> Read(string path, int skip, string header)
        {
            try
            {
                var rows = CsvFileReader.ReadRows(CsvFileReader.ReadText(path));
                if (rows.Count < skip || !rows[1].Fields.Select(cell => cell.Trim()).SequenceEqual(header.Split(',')))
                    throw new FormatException("Missing or invalid header (row 2) or table preamble.");
                return rows.Skip(skip).ToList();
            }
            catch (Exception ex) { throw new InvalidDataException($"{path}: {ex.Message}", ex); }
        }

        private static string Cell(List<string> fields, int index) =>
            index < fields.Count ? fields[index].Trim() : "";

        private static float Number(string value, string context, string column)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ||
                !float.IsFinite(result) || result < 0)
                throw new FormatException($"{context}: {column} '{value}' must be finite and nonnegative.");
            return result;
        }

        private static Dictionary<string, PatternRows> ReadMaster(string path)
        {
            var result = new Dictionary<string, PatternRows>();
            foreach (var (line, fields) in Read(path, 2,
                "pattern_id,min_selection_interval_frames,max_selection_interval_frames,recovery_enter_ratio,recovery_exit_ratio"))
            {
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                var id = Cell(fields, 0);
                var context = $"{path}:{line} [{id}]";
                var data = new PatternRows();
                if (id == "" || !result.TryAdd(id, data))
                    throw new FormatException($"{context}: empty or duplicate pattern_id.");
                if (!int.TryParse(Cell(fields, 1), out data.Min) || !int.TryParse(Cell(fields, 2), out data.Max) ||
                    data.Min < 1 || data.Min > data.Max)
                    throw new FormatException($"{context}: expected integer frames 1 <= min <= max.");
                data.Enter = Number(Cell(fields, 3), context, "recovery_enter_ratio");
                data.Exit = Number(Cell(fields, 4), context, "recovery_exit_ratio");
                if (data.Enter >= data.Exit || data.Exit > 100)
                    throw new FormatException($"{context}: expected 0 <= enter < exit <= 100.");
            }
            return result;
        }

        private static void ReadWeights(string path, Dictionary<string, PatternRows> patterns, SkillCatalog skills,
            ProjectileCatalog projectiles, ProjectileResourceCatalog resources)
        {
            foreach (var (line, fields) in Read(path, 3,
                "pattern_id,slot_id,initial_weight,skill_id,,pattern_id,previous_slot_id,next_slot_id,weight"))
            {
                if (fields.Take(4).Any(cell => !string.IsNullOrWhiteSpace(cell)))
                {
                    var id = Cell(fields, 0);
                    var slot = Cell(fields, 1);
                    var skill = Cell(fields, 3);
                    var context = $"{path}:{line} slot [{id}/{slot}/{skill}]";
                    if (!patterns.TryGetValue(id, out var data)) throw new FormatException($"{context}: unknown pattern.");
                    if (slot == "" || data.Slots.Any(s => s.SlotId == slot))
                        throw new FormatException($"{context}: empty slot or duplicate slot_id.");
                    if (!skills.TryGetSkill(skill, out var definition))
                        throw new FormatException($"{context}: missing skill definition.");
                    if (!projectiles.TryGetProjectile(definition.ProjectileId, out _))
                        throw new FormatException($"{context}: missing projectile '{definition.ProjectileId}'.");
                    if (!resources.TryGetResource(definition.ProjectileId, out var resource) ||
                        !float.IsFinite(resource.ProjectileSize) || resource.ProjectileSize <= 0 ||
                        resources.GetProjectileSpriteOrDefault(definition.ProjectileId) == null)
                        throw new FormatException($"{context}: missing or invalid projectile resource '{definition.ProjectileId}'.");
                    data.Slots.Add(new MonsterPatternSlot(slot, skill, Number(Cell(fields, 2), context, "initial_weight")));
                }
                if (fields.Skip(5).Any(cell => !string.IsNullOrWhiteSpace(cell)))
                {
                    var id = Cell(fields, 5);
                    var previous = Cell(fields, 6);
                    var next = Cell(fields, 7);
                    var context = $"{path}:{line} transition [{id}/{previous}/{next}]";
                    if (!patterns.TryGetValue(id, out var data)) throw new FormatException($"{context}: unknown pattern.");
                    data.Transitions.Add((new MonsterPatternTransition(previous, next,
                        Number(Cell(fields, 8), context, "weight")), context));
                }
            }
        }

        private static MonsterPattern Finish(string path, string id, PatternRows data)
        {
            var context = $"{path} slot block [{id}]";
            if (data.Slots.Count < 1 || data.Slots.Count > MaxSlots || !data.Slots.Any(slot => slot.InitialWeight > 0))
                throw new FormatException($"{context}: expected 1-{MaxSlots} slots and a positive initial weight sum.");

            var pairs = new HashSet<(string, string)>();
            var ids = new HashSet<string>(data.Slots.Select(slot => slot.SlotId));
            foreach (var (transition, location) in data.Transitions)
            {
                if (!ids.Contains(transition.PreviousSlotId) || !ids.Contains(transition.NextSlotId))
                    throw new FormatException($"{location}: slot is undefined in this pattern.");
                if (!pairs.Add((transition.PreviousSlotId, transition.NextSlotId)))
                    throw new FormatException($"{location}: duplicate transition.");
            }
            foreach (var previous in ids)
            {
                foreach (var next in ids)
                    if (!pairs.Contains((previous, next)))
                        throw new FormatException($"{path} transition block [{id}/{previous}/{next}]: missing transition.");
                if (!data.Transitions.Any(t => t.Value.PreviousSlotId == previous && t.Value.Weight > 0))
                    throw new FormatException($"{path} transition block [{id}/{previous}]: outgoing weight sum is zero.");
            }
            return new MonsterPattern(id, data.Min, data.Max, data.Enter / 100f, data.Exit / 100f,
                data.Slots.ToArray(), data.Transitions.Select(t => t.Value).ToArray());
        }
    }
}
