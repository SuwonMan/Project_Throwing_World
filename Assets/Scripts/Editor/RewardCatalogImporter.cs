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
        // 첫 줄은 열 이름이므로 건너뜁니다. 각 데이터 줄을 쉼표로 나누면 r[0]은 첫 번째 칸, r[1]은 두 번째 칸입니다.
        private static string[][] Rows(string file) => File.ReadAllLines("Assets/Data/" + file + ".csv")
            .Skip(1).Where(line => line.Length > 0).Select(line => line.Split(',')).ToArray();

        // Unity 상단의 Tools → Throwing World → Import Reward Tables를 누르면 아래 Import 함수가 실행됩니다.
        [MenuItem("Tools/Throwing World/Import Reward Tables")]
        public static void Import()
        {
            var gold = Rows("GoldDrop").Select(r => new GoldRule { id=r[0], floor=int.Parse(r[1]),
                nodeType=int.Parse(r[2]), amount=int.Parse(r[3]), variance=int.Parse(r[4]) }).ToArray();
            var pools = Rows("WeaponDropPool").ToDictionary(r => r[0], r => int.Parse(r[2]));
            // 무기 규칙의 각 칸을 층, 노드 종류, 선택지 수 같은 이름 있는 값으로 옮깁니다.
            var rules = Rows("WeaponDropRule").Select(r =>
            {
                if (r[6] != "1") throw new FormatException("Only one selection per group is supported.");
                return new WeaponRule { id=r[0], floor=int.Parse(r[1]), nodeType=int.Parse(r[2]),
                    order=int.Parse(r[3]), pool=r[4], choices=int.Parse(r[5]), fallback=r[7] };
            }).ToArray();
            var stats = Rows("RewardSkillStats").ToDictionary(r => r[0]);
            var entries = Rows("WeaponDropEntry").Select(r => new WeaponCandidate { pool=r[1], skill=r[2],
                displayName=r[3], attack=int.Parse(stats[r[2]][1]), durability=int.Parse(stats[r[2]][2]),
                weight=double.Parse(r[4], CultureInfo.InvariantCulture), needsUnlock=bool.Parse(r[5]) }).ToArray();
            // 잘못된 변동폭, 존재하지 않는 풀, 중복된 규칙 등을 먼저 검사합니다. 잘못된 표로 기존 설정을 덮어쓰는 일을 막습니다.
            if (gold.Any(g => g.variance < 0 || g.variance == int.MaxValue ||
                    g.variance > Math.Abs((long)g.amount) || (long)g.amount + g.variance > int.MaxValue ||
                    (long)g.amount - g.variance < int.MinValue)
                || gold.GroupBy(g => g.id).Any(g => g.Count() > 1)
                || gold.Where(g => g.nodeType != 2).GroupBy(g => (g.floor,g.nodeType)).Any(g => g.Count() > 1)
                || rules.Any(r => !pools.ContainsKey(r.pool) || r.choices < 1 || string.IsNullOrEmpty(r.fallback))
                || rules.GroupBy(r => (r.floor,r.nodeType,r.order)).Any(g => g.Count() > 1)
                || entries.Any(e => !pools.ContainsKey(e.pool) || !(e.weight > 0) || double.IsInfinity(e.weight))
                || entries.GroupBy(e => (e.pool,e.skill)).Any(g => g.Count() > 1))
                throw new FormatException("Invalid or duplicate reward table entry.");
            for (int floor = 1; floor <= RunStageRules.FloorCount; floor++)
                foreach (int type in new[] { 1, 3 })
                    if (!gold.Any(g => g.floor == floor && g.nodeType == type && g.amount >= 0))
                        throw new FormatException($"GoldDrop.csv: missing nonnegative battle gold rule for floor {floor}, node type {type}.");

            var catalog = LoadOrMoveExistingCatalog();
            bool create = catalog == null;
            if (create) catalog = ScriptableObject.CreateInstance<RewardCatalog>();
            catalog.gold = gold;
            catalog.weapons = rules;
            catalog.entries = entries;
            if (create) AssetDatabase.CreateAsset(catalog, AssetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Reward tables imported at {AssetPath}.");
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
