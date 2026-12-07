using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace ThrowingWorld.Editor
{
    // Monster.csv의 prefab_id를 전투용 프리팹 경로로 바꿉니다.
    // 프리팹 이름이 prefab_id와 같고 아래 폴더 중 한 곳에 있으면 폴더 구조와 상관없이 찾습니다.
    public static class MonsterPrefabLocator
    {
        // SPUM 몬스터는 SpumMonsterSetup이, 파츠 조립 몬스터는 각자의 설정 도구가 이 폴더에 만듭니다.
        public static readonly string[] SearchFolders = { SpumMonsterSetup.OutputFolder, "Assets/Art/Monsters" };

        // 프리팹이 없으면 null입니다. 같은 이름이 둘 이상이면 어느 쪽인지 알 수 없어 예외를 던집니다.
        // listPrefabs는 폴더 아래의 모든 프리팹 경로를 돌려주며, 테스트에서 바꿔 끼울 수 있습니다.
        public static string Find(string prefabId, Func<string, IEnumerable<string>> listPrefabs = null)
        {
            if (string.IsNullOrWhiteSpace(prefabId) || prefabId.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 ||
                prefabId.Contains(".."))
                return null;

            listPrefabs ??= ListWithAssetDatabase;
            var fileName = prefabId + ".prefab";
            var matches = SearchFolders.SelectMany(listPrefabs)
                .Where(path => path.EndsWith("/" + fileName, StringComparison.Ordinal)).Distinct().ToArray();
            return matches.Length switch
            {
                0 => null,
                1 => matches[0],
                _ => throw new InvalidOperationException(
                    $"prefab_id '{prefabId}' matches several prefabs: {string.Join(", ", matches)}.")
            };
        }

        private static IEnumerable<string> ListWithAssetDatabase(string folder) =>
            AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                : Enumerable.Empty<string>();
    }
}
