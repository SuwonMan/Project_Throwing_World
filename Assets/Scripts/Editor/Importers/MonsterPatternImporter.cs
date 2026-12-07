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
        internal const string Master = "Assets/Data/Battle/Pattern.csv";
        internal const string Slots = "Assets/Data/Battle/PatternSlot.csv";
        internal const string Transitions = "Assets/Data/Battle/PatternTransition.csv";
        internal const string StartState = "START";

        // 각 파일: 1행 컬럼명, 2행 한글 설명, 3행 타입, 4행부터 데이터.
        private const int HeaderRows = 3;
        public const int MaxSlots = 12;
        private static readonly string[] SlotColumns = Enumerable.Range(1, MaxSlots).Select(i => $"slot_{i:00}").ToArray();

        private sealed class PatternRows
        {
            public float Min, Max;
            public float Enter, Exit;
            public readonly List<(string SlotId, string SkillId, string Context)> Slots = new();
            public readonly Dictionary<string, (float?[] Weights, string Context)> States = new();
        }

        [MenuItem("Tools/Throwing World/Import Monster Pattern CSV")]
        public static void Import() => ImportFiles(Master, Slots, Transitions);

        public static void ImportFiles(string masterPath, string slotPath, string transitionPath)
        {
            var monsters = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true).Definitions;
            var prepared = Prepare(masterPath, slotPath, transitionPath, CombatantDataImporter.MonsterCsvPath, monsters);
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
            string masterPath, string slotPath, string transitionPath, string monsterPath,
            IReadOnlyList<CombatantDefinition> monsters)
        {
            var skills = Require<SkillCatalog>(SkillDataImporter.AssetPath);
            var projectiles = Require<ProjectileCatalog>(ProjectileDataImporter.AssetPath);
            var resources = Require<ProjectileResourceCatalog>(ProjectileDataImporter.ResourceAssetPath);
            var patterns = ReadMaster(masterPath);
            ReadSlots(slotPath, patterns, skills, projectiles, resources);
            ReadTransitions(transitionPath, patterns);
            // 모든 슬롯의 skill_id가 비어 있으면 스킬 미배정 초안이다. 가중치는 검증하지만 카탈로그에는 넣지 않는다.
            var drafts = new HashSet<string>();
            foreach (var (id, rows) in patterns)
            {
                var blank = rows.Slots.Count(slot => slot.SkillId == "");
                if (blank == 0) continue;
                if (blank != rows.Slots.Count)
                    throw new FormatException($"{slotPath} [{id}]: skill_id is blank for {blank} of {rows.Slots.Count} slots " +
                        "(leave every slot blank to keep the pattern as an unassigned draft).");
                drafts.Add(id);
            }
            var finished = patterns.Select(pair => (pair.Key, Pattern: Finish(slotPath, transitionPath, pair.Key, pair.Value))).ToArray();
            var definitions = finished.Where(entry => !drafts.Contains(entry.Key)).Select(entry => entry.Pattern).ToArray();
            if (drafts.Count > 0)
                Debug.LogWarning($"{slotPath}: skipped unassigned draft patterns (no skill_id): {string.Join(", ", drafts)}");
            foreach (var monster in monsters)
            {
                if (!patterns.ContainsKey(monster.PatternId))
                    throw new FormatException($"{monsterPath} [{monster.Id}]: missing pattern '{monster.PatternId}' in {masterPath}.");
                if (drafts.Contains(monster.PatternId))
                    throw new FormatException($"{monsterPath} [{monster.Id}]: pattern '{monster.PatternId}' is an unassigned draft " +
                        $"(no skill_id in {slotPath}).");
            }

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

        private static List<(int Line, List<string> Fields)> Read(string path, string header)
        {
            try
            {
                var rows = CsvFileReader.ReadRows(CsvFileReader.ReadText(path));
                if (rows.Count < HeaderRows || !rows[0].Fields.Select(cell => cell.Trim()).SequenceEqual(header.Split(',')))
                    throw new FormatException("Missing or invalid header (row 1) or header rows (description, type).");
                return rows.Skip(HeaderRows).ToList();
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
            foreach (var (line, fields) in Read(path,
                "pattern_id,min_selection_interval_seconds,max_selection_interval_seconds,recovery_enter_ratio,recovery_exit_ratio"))
            {
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                var id = Cell(fields, 0);
                var context = $"{path}:{line} [{id}]";
                var data = new PatternRows();
                if (id == "" || !result.TryAdd(id, data))
                    throw new FormatException($"{context}: empty or duplicate pattern_id.");
                data.Min = Number(Cell(fields, 1), context, "min_selection_interval_seconds");
                data.Max = Number(Cell(fields, 2), context, "max_selection_interval_seconds");
                if (data.Min <= 0 || data.Min > data.Max)
                    throw new FormatException($"{context}: expected seconds 0 < min <= max.");
                data.Enter = Number(Cell(fields, 3), context, "recovery_enter_ratio");
                data.Exit = Number(Cell(fields, 4), context, "recovery_exit_ratio");
                if (data.Enter >= data.Exit || data.Exit > 1)
                    throw new FormatException($"{context}: expected 0 <= enter < exit <= 1.");
            }
            return result;
        }

        private static void ReadSlots(string path, Dictionary<string, PatternRows> patterns, SkillCatalog skills,
            ProjectileCatalog projectiles, ProjectileResourceCatalog resources)
        {
            // note(비고)는 기획용 메모라 읽지 않는다.
            foreach (var (line, fields) in Read(path, "pattern_id,slot_id,skill_id,note"))
            {
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                var id = Cell(fields, 0);
                var slot = Cell(fields, 1);
                var skill = Cell(fields, 2);
                var context = $"{path}:{line} slot [{id}/{slot}/{skill}]";
                if (!patterns.TryGetValue(id, out var data)) throw new FormatException($"{context}: unknown pattern.");
                if (Array.IndexOf(SlotColumns, slot) < 0)
                    throw new FormatException($"{context}: slot_id must be one of {string.Join(", ", SlotColumns)}.");
                if (data.Slots.Any(s => s.SlotId == slot))
                    throw new FormatException($"{context}: duplicate slot_id.");
                if (skill == "")
                {
                    // 스킬 미배정 슬롯: 패턴 전체가 미배정이면 초안으로 취급한다(Prepare에서 판정).
                    data.Slots.Add((slot, "", context));
                    continue;
                }
                if (!skills.TryGetSkill(skill, out var definition))
                    throw new FormatException($"{context}: missing skill definition.");
                if (!projectiles.TryGetProjectile(definition.ProjectileId, out _))
                    throw new FormatException($"{context}: missing projectile '{definition.ProjectileId}'.");
                if (!resources.TryGetResource(definition.ProjectileId, out var resource) ||
                    !float.IsFinite(resource.ProjectileSize) || resource.ProjectileSize <= 0 ||
                    resources.GetProjectileSpriteOrDefault(definition.ProjectileId) == null)
                    throw new FormatException($"{context}: missing or invalid projectile resource '{definition.ProjectileId}'.");
                data.Slots.Add((slot, skill, context));
            }
        }

        // from_state 한 줄 = 직전 사용 상태 하나의 가중치 전체. 행이 없는 상태는 Finish에서 START 가중치를 사용한다.
        private static void ReadTransitions(string path, Dictionary<string, PatternRows> patterns)
        {
            foreach (var (line, fields) in Read(path, "pattern_id,from_state," + string.Join(",", SlotColumns)))
            {
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                var id = Cell(fields, 0);
                var state = Cell(fields, 1);
                var context = $"{path}:{line} transition [{id}/{state}]";
                if (!patterns.TryGetValue(id, out var data)) throw new FormatException($"{context}: unknown pattern.");
                var weights = new float?[SlotColumns.Length];
                for (int i = 0; i < weights.Length; i++)
                {
                    var cell = Cell(fields, 2 + i);
                    if (cell != "") weights[i] = Number(cell, context, SlotColumns[i]);
                }
                if (!data.States.TryAdd(state, (weights, context)))
                    throw new FormatException($"{context}: duplicate from_state.");
            }
        }

        private static MonsterPattern Finish(string slotPath, string transitionPath, string id, PatternRows data)
        {
            var context = $"{slotPath} slot block [{id}]";
            if (data.Slots.Count < 1 || data.Slots.Count > MaxSlots)
                throw new FormatException($"{context}: expected 1-{MaxSlots} slots.");

            var columns = data.Slots.ToDictionary(slot => slot.SlotId, slot => Array.IndexOf(SlotColumns, slot.SlotId));
            foreach (var (state, (weights, location)) in data.States)
            {
                if (state != StartState && !columns.ContainsKey(state))
                    throw new FormatException($"{location}: slot is undefined in this pattern.");
                for (int i = 0; i < weights.Length; i++)
                {
                    var defined = columns.ContainsValue(i);
                    if (defined && weights[i] == null)
                        throw new FormatException($"{location}: missing weight for {SlotColumns[i]} (write 0 explicitly).");
                    if (!defined && weights[i] != null)
                        throw new FormatException($"{location}: {SlotColumns[i]} is not a slot of this pattern.");
                }
                if (!weights.Any(weight => weight > 0))
                    throw new FormatException($"{location}: outgoing weight sum is zero.");
            }
            if (!data.States.TryGetValue(StartState, out var start))
                throw new FormatException($"{transitionPath} [{id}/{StartState}]: missing START row.");

            // 행이 없는 상태는 START 가중치를 사용하도록 모든 슬롯 쌍으로 펼쳐 기존 SO 구조를 유지한다.
            var slots = data.Slots.Select(slot =>
                new MonsterPatternSlot(slot.SlotId, slot.SkillId, start.Weights[columns[slot.SlotId]].Value)).ToArray();
            var transitions = new List<MonsterPatternTransition>();
            foreach (var previous in data.Slots)
            {
                var row = data.States.TryGetValue(previous.SlotId, out var explicitRow) ? explicitRow.Weights : start.Weights;
                foreach (var next in data.Slots)
                    transitions.Add(new MonsterPatternTransition(previous.SlotId, next.SlotId, row[columns[next.SlotId]].Value));
            }
            return new MonsterPattern(id, data.Min, data.Max, data.Enter, data.Exit, slots, transitions.ToArray());
        }
    }
}
