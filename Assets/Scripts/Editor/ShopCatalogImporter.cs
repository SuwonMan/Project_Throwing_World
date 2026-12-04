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
    public static class ShopCatalogImporter
    {
        public const string AssetPath = "Assets/Resources/" + ShopCatalog.ResourceName + ".asset";

        [MenuItem("Tools/Throwing World/Import Shop Tables")]
        public static void Import()
        {
            var skills = AssetDatabase.LoadAssetAtPath<SkillCatalog>(SkillDataImporter.AssetPath);
            var rewards = AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogImporter.AssetPath);
            var gold = AssetDatabase.LoadAssetAtPath<GoldCatalog>("Assets/Resources/GoldCatalog.asset");
            if (skills == null || rewards?.skillArt == null || rewards.projectiles == null || gold == null)
                throw new InvalidOperationException("상점 CSV보다 스킬, 리소스, 전투 보상, 골드 표를 먼저 임포트하세요.");
            var definitions = skills.Skills.ToDictionary(skill => skill.Id, StringComparer.Ordinal);
            var basePools = RewardCatalogImporter.Rows("WeaponDropPool")
                .Where(row => !bool.Parse(row[3])).Select(row => row[0]).ToHashSet(StringComparer.Ordinal);
            var poolFloors = RewardCatalogImporter.Rows("WeaponDropRule")
                .Where(row => ParseInt(row[2]) == 1 && basePools.Contains(row[4]))
                .Select(row => (pool: row[4], floor: ParseInt(row[1]))).Distinct()
                .ToDictionary(row => row.pool, row => row.floor, StringComparer.Ordinal);
            if (poolFloors.Values.Any(floor => floor < 1 || floor > RunStageRules.FloorCount))
                throw new FormatException("WeaponDropPool.csv: invalid shop floor.");

            var aliases = RewardCatalogImporter.Rows("ShopSkillAlias").Select(row => new ShopSkillAlias
            {
                skillId = row[0], sourceSkillId = row[1], displayName = row[2]
            }).ToDictionary(alias => alias.skillId, StringComparer.Ordinal);
            foreach (var alias in aliases.Values)
                if (string.IsNullOrWhiteSpace(alias.skillId) || string.IsNullOrWhiteSpace(alias.displayName) ||
                    definitions.ContainsKey(alias.skillId) || !definitions.TryGetValue(alias.sourceSkillId, out var source) ||
                    !rewards.projectiles.TryGetProjectile(source.ProjectileId, out _) ||
                    !rewards.skillArt.TryGetResource(alias.sourceSkillId, out var art) || art.ProjectileSprite == null)
                    throw new FormatException($"ShopSkillAlias.csv: invalid alias {alias.skillId}.");

            var rarity = SkillCsvReader.ReadRecords(SkillDataImporter.StatusCsvPath,
                    ("skill_id", "string"), ("skill_rarity", "int"))
                .ToDictionary(row => row.Values[0], row => ParseRarity(row.Values[1]), StringComparer.Ordinal);
            var restricted = SkillCsvReader.ReadRecords(SkillDataImporter.MasterCsvPath,
                    ("skill_id", "string"), ("skill_unlock", "string"))
                .Where(row => !string.Equals(row.Values[1], "None", StringComparison.OrdinalIgnoreCase))
                .Select(row => row.Values[0]).ToHashSet(StringComparer.Ordinal);

            var real = RewardCatalogImporter.ReadWeaponEntries()
                .Where(row => poolFloors.ContainsKey(row.pool) && !RunSkillData.IsStartingWeapon(row.skill))
                .ToLookup(row => row.pool, StringComparer.Ordinal);
            var fallback = RewardCatalogImporter.Rows("ShopPoolEntry").Select(row =>
            {
                if (!poolFloors.TryGetValue(row[0], out int floor) ||
                    (!aliases.ContainsKey(row[1]) && !definitions.ContainsKey(row[1])) ||
                    RunSkillData.IsStartingWeapon(row[1]))
                    throw new FormatException($"ShopPoolEntry.csv: invalid pool or skill {row[0]}, {row[1]}.");
                return (pool: row[0], candidate: new ShopCandidate
                {
                    floor = floor, skillId = row[1], rarity = ParseRarity(row[2]),
                    needsUnlock = restricted.Contains(row[1]) ||
                        (aliases.TryGetValue(row[1], out var alias) && restricted.Contains(alias.sourceSkillId))
                });
            }).ToLookup(row => row.pool, row => row.candidate, StringComparer.Ordinal);

            var baseCandidates = new List<ShopCandidate>();
            foreach (var pool in poolFloors)
            {
                if (real.Contains(pool.Key))
                {
                    foreach (var row in real[pool.Key])
                    {
                        if (!definitions.TryGetValue(row.skill, out var skill) ||
                            !rewards.projectiles.TryGetProjectile(skill.ProjectileId, out _) ||
                            !rarity.TryGetValue(row.skill, out var grade))
                            throw new FormatException($"WeaponDropEntry.csv: invalid shop skill {row.skill}.");
                        baseCandidates.Add(new ShopCandidate { floor = pool.Value, skillId = row.skill,
                            rarity = grade, needsUnlock = row.needsUnlock || restricted.Contains(row.skill) });
                    }
                }
                else baseCandidates.AddRange(fallback[pool.Key]);
            }
            // 상점은 지금 층과 아래층의 드랍 풀을 모두 후보로 씁니다(2층: 1+2층 풀, 3층: 1+2+3층 풀).
            var candidates = new List<ShopCandidate>();
            for (int shopFloor = 1; shopFloor <= RunStageRules.FloorCount; shopFloor++)
                foreach (var poolRow in baseCandidates.Where(candidate => candidate.floor <= shopFloor))
                    candidates.Add(new ShopCandidate { floor = shopFloor, sourceFloor = poolRow.floor, skillId = poolRow.skillId,
                        rarity = poolRow.rarity, needsUnlock = poolRow.needsUnlock });
            if (candidates.GroupBy(row => (row.floor, row.skillId)).Any(group => group.Count() > 1))
                throw new FormatException("Duplicate shop candidate on a floor.");

            var prices = ReadPrices();
            for (int floor = 1; floor <= RunStageRules.FloorCount; floor++)
                foreach (var price in prices)
                    _ = checked((int)Math.Round(((long)price.amount + price.variance) * (double)gold.GetFloorValue(floor),
                        MidpointRounding.AwayFromZero));

            var existing = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            if (existing != null && existing is not ShopCatalog)
                throw new InvalidOperationException($"Expected a ShopCatalog at {AssetPath}.");
            var catalog = (ShopCatalog)existing ?? ScriptableObject.CreateInstance<ShopCatalog>();
            // Sales membership can change while older runs still equip an alias.
            var removedAliases = catalog.Aliases.Where(alias => !aliases.ContainsKey(alias.skillId))
                .Select(alias => alias.skillId).ToArray();
            if (removedAliases.Length > 0)
                throw new FormatException($"ShopSkillAlias.csv: keep saved alias IDs and remove their ShopPoolEntry rows instead: " +
                    string.Join(", ", removedAliases));
            catalog.SetImportedData(candidates.ToArray(), aliases.Values.ToArray(), prices.Take(3).ToArray(),
                prices.Skip(3).ToArray());
            if (existing == null) AssetDatabase.CreateAsset(catalog, AssetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Shop tables imported at {AssetPath}.");
        }

        private static ShopPrice[] ReadPrices()
        {
            const string path = "Assets/Data/shop_default_price.csv";
            var rows = CsvFileReader.ReadRows(CsvFileReader.ReadText(path));
            if (rows.Count != 2 || rows[0].Fields.Count != rows[1].Fields.Count)
                throw new FormatException("shop_default_price.csv: expected one price record.");
            var cells = rows[0].Fields.Zip(rows[1].Fields, (key, value) => (key, value))
                .ToDictionary(cell => cell.key, cell => ParseInt(cell.value), StringComparer.Ordinal);
            return new[] { "skill_normal", "skill_rare", "skill_legendary", "hp", "stamina_max", "stamina_recovery" }
                .Select((name, index) =>
                {
                    int amount = cells["default_price_" + name];
                    int variance = index < 3 ? cells["default_variance_" + name] : 0;
                    if (variance < 0 || variance == int.MaxValue || amount < variance || (long)amount + variance > int.MaxValue)
                        throw new FormatException($"shop_default_price.csv: invalid price for {name}.");
                    return new ShopPrice { amount = amount, variance = variance };
                }).ToArray();
        }

        private static int ParseInt(string value) => int.Parse(value, CultureInfo.InvariantCulture);

        private static ShopRarity ParseRarity(string value)
        {
            int grade = ParseInt(value);
            if (!Enum.IsDefined(typeof(ShopRarity), grade)) throw new FormatException($"Invalid shop rarity {value}.");
            return (ShopRarity)grade;
        }
    }
}
