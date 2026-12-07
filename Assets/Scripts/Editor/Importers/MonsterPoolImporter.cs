using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class MonsterPoolImporter
    {
        public const string CsvPath = "Assets/Data/MosterPool.csv";
        public const string AssetPath = "Assets/Resources/" + MonsterPoolCatalog.ResourcePath + ".asset";

        [MenuItem("Tools/Throwing World/Import Monster Pools")]
        public static void Import()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            if (catalog == null) throw new InvalidOperationException("Import the Combatant CSV before importing monster pools.");

            ImportFile(CsvPath, AssetPath, catalog.ValidateEncounterMonster);
        }

        public static void ImportFile(string csvPath, string assetPath, Action<string, int> validateMonster)
        {
            var pools = Read(CsvFileReader.ReadText(csvPath), validateMonster, csvPath);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && existing is not MonsterPoolCatalog)
                throw new InvalidOperationException($"Unexpected asset type at {assetPath}.");

            foreach (var pool in pools)
                if (pool.Items.Count == 0)
                    Debug.LogWarning($"{csvPath}: empty monster pool '{pool.Id}' ({pool.AreaId}/{pool.BattleType}).");

            var asset = existing as MonsterPoolCatalog ?? ScriptableObject.CreateInstance<MonsterPoolCatalog>();
            asset.SetImportedData(pools);
            if (existing == null) AssetDatabase.CreateAsset(asset, assetPath);
            else EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"Monster pool import complete: {pools.Count} pools, {pools.Sum(pool => pool.Items.Count)} items ({assetPath}).");
        }

        public static IReadOnlyList<MonsterPoolCatalog.Pool> Read(string csv, Action<string, int> validateMonster,
            string context = CsvPath)
        {
            var rows = CsvFileReader.ReadRows(csv);
            var layout = new CsvTableLayout(rows, context);
            const string master = "pool_master", items = "pool_items";
            int mastersStart = layout.FindTable(master), itemsStart = layout.FindTable(items);
            layout.ValidateTable(master, mastersStart, new[] { "pool_id", "battle_type", "area_id" },
                new[] { "string", "string", "string" });
            layout.ValidateTable(items, itemsStart, new[] { "pool_id", "mon_id", "mon_level" },
                new[] { "string", "string", "int" });

            var masters = new Dictionary<string, (string Area, MonsterBattleType Type, List<MonsterPoolEntry> Items)>(StringComparer.Ordinal);
            var combinations = new HashSet<(string, MonsterBattleType)>();
            foreach (var (line, fields) in rows.Skip(3))
            {
                layout.ValidateRow(fields, line, context);
                if (!CsvTableLayout.HasRecord(fields, mastersStart, 3)) continue;
                string id = Required(fields, mastersStart, "pool_id", line);
                string type = Required(fields, mastersStart + 1, "battle_type", line);
                string area = Required(fields, mastersStart + 2, "area_id", line);
                if (!Enum.TryParse<MonsterBattleType>(type, out var battleType) ||
                    Enum.GetName(typeof(MonsterBattleType), battleType) != type)
                    throw new FormatException($"{context} row {line}: invalid battle_type '{type}'.");
                if (!RunStageRules.IsKnownRegion(area))
                    throw new FormatException($"{context} row {line}: unknown area_id '{area}'.");
                if (!masters.TryAdd(id, (area, battleType, new List<MonsterPoolEntry>())))
                    throw new FormatException($"{context} row {line}: duplicate pool_id '{id}'.");
                if (!combinations.Add((area, battleType)))
                    throw new FormatException($"{context} row {line}: duplicate pool for {area}/{type}.");
            }

            if (masters.Count == 0) throw new FormatException($"{context}: no pool_master records.");
            foreach (var (line, fields) in rows.Skip(3))
            {
                if (!CsvTableLayout.HasRecord(fields, itemsStart, 3)) continue;
                string id = Required(fields, itemsStart, "pool_id", line);
                string monster = Required(fields, itemsStart + 1, "mon_id", line);
                string levelText = Required(fields, itemsStart + 2, "mon_level", line);
                if (!masters.TryGetValue(id, out var pool))
                    throw new FormatException($"{context} row {line}: pool_items references unknown pool_id '{id}'.");
                if (!int.TryParse(levelText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level < 1)
                    throw new FormatException($"{context} row {line}: mon_level must be a positive integer.");
                if (pool.Items.Exists(entry => entry.MonsterId == monster))
                    throw new FormatException($"{context} row {line}: duplicate monster '{monster}' in pool '{id}'.");
                Validate(monster, level, $"row {line}, pool '{id}'");
                pool.Items.Add(new MonsterPoolEntry(monster, level));
            }

            Validate(RunStageRules.DefaultMonsterId, RunStageRules.DefaultMonsterLevel, "default monster");
            return masters.Select(pool => new MonsterPoolCatalog.Pool(pool.Key, pool.Value.Area,
                pool.Value.Type, pool.Value.Items)).ToArray();

            string Required(List<string> fields, int index, string column, int line)
            {
                string value = CsvTableLayout.Cell(fields, index).Trim();
                if (value.Length == 0) throw new FormatException($"{context} row {line}: missing {column}.");
                return value;
            }

            void Validate(string monster, int level, string location)
            {
                try { validateMonster(monster, level); }
                catch (Exception error) when (error is ArgumentException or KeyNotFoundException or InvalidOperationException)
                {
                    throw new FormatException($"{context} {location}: invalid monster '{monster}' level {level}. {error.Message}", error);
                }
            }
        }
    }
}
