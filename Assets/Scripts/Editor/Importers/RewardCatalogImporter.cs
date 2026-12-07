using System;
using System.Globalization;
using System.IO;
using System.Linq;
using ThrowingWorld.Core;
using UnityEditor;
using UnityEngine;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Editor
{
    // 엑셀에서 만든 CSV 표를 Unity가 읽을 수 있는 보상 설정 파일로 바꾸는 에디터 도구입니다.
    public static class RewardCatalogImporter
    {
        public const string AssetPath = "Assets/Resources/" + RewardCatalog.ResourceName + ".asset";
        private const string PreviousAssetPath = "Assets/Data/RewardCatalog.asset";
        // 엑셀에서 저장한 한글 CSV(CP949)와 UTF-8을 같은 방식으로 읽습니다.
        internal static string[][] Rows(string file) =>
            CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/" + file + ".csv"))
                .Skip(1).Where(row => row.Fields.Any(field => !string.IsNullOrWhiteSpace(field)))
                .Select(row => row.Fields.ToArray()).ToArray();

        private static GoldRule[] ReadGold()
        {
            var lines = File.ReadAllLines("Assets/Data/GoldDrop.csv");
            var columns = lines.First().Split(',').Select((name, index) => (name, index))
                .ToDictionary(column => column.name.Trim(), column => column.index);
            var result = lines.Skip(1).Where(line => !string.IsNullOrWhiteSpace(line)).Select(line =>
            {
                var cells = line.Split(',');
                string Value(string key) => cells[columns[key]].Trim();
                return new GoldRule { id = Value("gold_drop_id"), floor = int.Parse(Value("floor")),
                    amount = int.Parse(Value("gold_base")), variance = int.Parse(Value("gold_variance")),
                    sequenceType = Value("sequence_type") };
            }).ToArray();
            // 전투 골드는 승리 보상입니다. 추첨의 최솟값이 음수면 저장하기 전에 표에서 바로 알려 줍니다.
            foreach (var row in result)
                if (row.sequenceType != "event" && (long)row.amount - row.variance < 0)
                    throw new FormatException($"GoldDrop.csv [{row.id}]: minimum battle gold must be at least zero.");
            if (result.Any(r => string.IsNullOrWhiteSpace(r.id) || r.floor < 1 || r.floor > 3 ||
                r.variance < 0 || r.variance == int.MaxValue || r.variance > Math.Abs((long)r.amount) ||
                (long)r.amount - r.variance < int.MinValue || (long)r.amount + r.variance > int.MaxValue ||
                !(new[] { "event", "battle_normal", "battle_event", "battle_boss" }).Contains(r.sequenceType)) ||
                result.GroupBy(r => r.id).Any(g => g.Count() != 1))
                throw new FormatException("GoldDrop.csv contains an invalid or duplicate gold rule.");
            for (int floor = 1; floor <= 3; floor++)
            {
                foreach (string sequence in new[] { "battle_normal", "battle_event", "battle_boss" })
                    if (result.Count(r => r.floor == floor && r.sequenceType == sequence) != 1)
                        throw new FormatException($"GoldDrop.csv: expected one {sequence} for floor {floor}.");
                foreach (string outcome in new[] { "EARN", "SPENT" })
                {
                    var row = result.SingleOrDefault(r => r.id == $"GD_F{floor}_EVENT_{outcome}" &&
                        r.floor == floor && r.sequenceType == "event");
                    if (row == null || (outcome == "SPENT" ? row.amount >= 0 : row.amount <= 0))
                        throw new FormatException($"GoldDrop.csv: missing or invalid {outcome} for floor {floor}.");
                }
            }
            return result;
        }

        // Unity 상단의 Tools → Throwing World → Import Reward Tables를 누르면 아래 Import 함수가 실행됩니다.
        [MenuItem("Tools/Throwing World/Import Reward Tables")]
        public static void Import()
        {
            var gold = ReadGold();
            var pools = Rows("WeaponDropPool").ToDictionary(r => r[0], r => bool.Parse(r[3]));
            // 무기 규칙의 각 칸을 층, 노드 종류, 선택지 수 같은 이름 있는 값으로 옮깁니다.
            var rules = Rows("WeaponDropRule").Select(r =>
            {
                if (r[6] != "1") throw new FormatException("Only one selection per group is supported.");
                return new WeaponRule { id=r[0], floor=int.Parse(r[1]), nodeType=int.Parse(r[2]),
                    order=int.Parse(r[3]), pool=r[4], choices=int.Parse(r[5]), fallback=r[7],
                    repeatable=pools.TryGetValue(r[4], out bool unique) && !unique };
            }).ToArray();
            var entries = ReadWeaponEntries();
            // 잘못된 변동폭, 존재하지 않는 풀, 중복된 규칙 등을 먼저 검사합니다. 잘못된 표로 기존 설정을 덮어쓰는 일을 막습니다.
            if (rules.Any(r => !pools.ContainsKey(r.pool) || r.choices < 1 || string.IsNullOrEmpty(r.fallback))
                || rules.GroupBy(r => (r.floor,r.nodeType,r.order)).Any(g => g.Count() > 1)
                || entries.Any(e => !pools.ContainsKey(e.pool) || !(e.weight > 0) || double.IsInfinity(e.weight))
                || entries.GroupBy(e => (e.pool,e.skill)).Any(g => g.Count() > 1))
                throw new FormatException("Invalid or duplicate reward table entry.");
            for (int floor = 1; floor <= RunStageRules.FloorCount; floor++)
                foreach (int type in new[] { 1, 3 })
                    if (!gold.Any(g => g.floor == floor && g.WeaponNodeType == type && g.amount >= 0))
                        throw new FormatException($"GoldDrop.csv: missing nonnegative battle gold rule for floor {floor}, node type {type}.");

            var catalog = LoadOrMoveExistingCatalog();
            bool create = catalog == null;
            if (create) catalog = ScriptableObject.CreateInstance<RewardCatalog>();
            var loadout = create ? AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>("Assets/Data/Generated/SampleCharacterSkillLoadout.asset") : catalog.startingLoadout;
            var shots = create ? AssetDatabase.LoadAssetAtPath<ProjectileCatalog>("Assets/Data/Generated/ProjectileCatalog.asset") : catalog.projectiles;
            RewardCatalog.ValidateDropSkills(loadout, shots, entries, rules);
            catalog.startingLoadout = loadout;
            catalog.projectiles = shots;
            catalog.skillArt = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>("Assets/Data/Generated/SkillResourceCatalog.asset");
            catalog.gold = gold;
            catalog.weapons = rules;
            catalog.entries = entries;
            if (create) AssetDatabase.CreateAsset(catalog, AssetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Reward tables imported at {AssetPath}.");
        }

        internal static WeaponCandidate[] ReadWeaponEntries()
        {
            var stats = Rows("RewardSkillStats").ToDictionary(r => r[0]);
            // NONE/0인 시작 무기 행은 표에만 기록되며 새 런에서 직접 지급합니다.
            return Rows("WeaponDropEntry")
                .Where(r => !(RunSkillData.IsStartingWeapon(r[2]) && r[0] == "NONE" && r[1] == "NONE" && r[4] == "0"))
                .Select(r => new WeaponCandidate { pool=r[1], skill=r[2],
                displayName=r[3], attack=int.Parse(stats[r[2]][1]), durability=int.Parse(stats[r[2]][2]),
                weight=double.Parse(r[4], CultureInfo.InvariantCulture), needsUnlock=bool.Parse(r[5]) }).ToArray();
        }

        private static RewardCatalog LoadOrMoveExistingCatalog()
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            var previous = AssetDatabase.LoadMainAssetAtPath(PreviousAssetPath);
            if ((existing != null && existing is not RewardCatalog) ||
                (previous != null && previous is not RewardCatalog) ||
                (existing != null && previous != null))
                throw new InvalidOperationException("Conflicting reward catalog assets. Existing assets preserved.");

            if (previous == null) return (RewardCatalog)existing;

            // Resources makes the same catalog available to the integrated run. Moving preserves its GUID.
            var error = AssetDatabase.MoveAsset(PreviousAssetPath, AssetPath);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            return (RewardCatalog)previous;
        }
    }
}
