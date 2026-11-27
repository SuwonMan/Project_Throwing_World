using System;
using System.Collections.Generic;
using System.IO;

namespace ThrowingWorld.Core
{
    public static class RunStageRules
    {
        public const int FloorCount = 3;
        public const string DefaultMonsterId = "mon_gob_default";
        public const int DefaultMonsterLevel = 1;

        private static readonly string[] Themes = { "land", "sea", "sky" };
        private static readonly string[][] Regions =
        {
            new[] { "PLANE", "VALLEY", "VOLCANO" },
            new[] { "coast", "ship", "pirate_island" },
            new[] { "jungle", "tower", "sky_island" }
        };
        private static readonly MonsterBattleType[] BattleTypes =
            { MonsterBattleType.NORMAL, MonsterBattleType.ELITE, MonsterBattleType.BOSS };

        public static IReadOnlyList<string> LandRegionIds { get; } = Array.AsReadOnly(Regions[0]);

        public static (string themeId, string[] regionIds) ChooseTheme(Func<int, int> next, bool forceLand = false)
        {
            int index = forceLand ? 0 : next(Themes.Length);
            return (Themes[index], (string[])Regions[index].Clone());
        }

        public static bool IsKnownRegion(string areaId) => Array.Exists(Regions, route => Array.IndexOf(route, areaId) >= 0);

        public static bool IsValidRoute(string themeId, string[] regionIds)
        {
            int index = Array.IndexOf(Themes, themeId);
            if (index < 0 || regionIds == null || regionIds.Length != FloorCount) return false;
            for (int floor = 0; floor < FloorCount; floor++)
                if (regionIds[floor] != Regions[index][floor]) return false;
            return true;
        }

        public static List<RunSavedMonsterPool> CreateMonsterPools(string stageId, string areaId,
            Func<string, MonsterBattleType, (string Id, IReadOnlyList<MonsterPoolEntry> Items)> findPool,
            Action<string, int> validateMonster, Action<string> warn = null)
        {
            validateMonster(DefaultMonsterId, DefaultMonsterLevel);
            var pools = new List<RunSavedMonsterPool>(BattleTypes.Length);
            foreach (var battleType in BattleTypes)
            {
                var (id, items) = findPool(areaId, battleType);
                List<MonsterPoolEntry> original;
                if (items == null || items.Count == 0)
                {
                    string reason = id == null ? "missing pool" : $"empty pool '{id}'";
                    warn?.Invoke($"Monster pool {areaId}/{battleType}: {reason}. Using {DefaultMonsterId} level {DefaultMonsterLevel}.");
                    original = new List<MonsterPoolEntry> { new(DefaultMonsterId, DefaultMonsterLevel) };
                }
                else original = new List<MonsterPoolEntry>(items);

                pools.Add(new RunSavedMonsterPool
                {
                    stageId = stageId,
                    areaId = areaId,
                    battleType = battleType,
                    poolId = id,
                    original = original,
                    remaining = new List<MonsterPoolEntry>(original)
                });
            }
            return pools;
        }

        // The caller installs the new pool only on its checkpoint candidate.
        public static MonsterPoolEntry ChooseMonster(RunSavedMonsterPool pool, Func<int, int> next,
            out RunSavedMonsterPool updated)
        {
            if (pool?.original == null || pool.original.Count == 0 || pool.remaining == null)
                throw new InvalidOperationException("The monster pool was not initialized.");
            int count = pool.remaining.Count == 0 ? pool.original.Count : pool.remaining.Count;
            int index = next(count);
            if (index < 0 || index >= count)
                throw new ArgumentOutOfRangeException(nameof(next), index, $"Expected a monster index in [0, {count}).");
            updated = pool.CopyForDraw();
            var chosen = updated.remaining[index];
            updated.remaining.RemoveAt(index);
            return chosen;
        }

        internal static void ValidateMonsterPools(RunCheckpoint data, Action<string, int> validateMonster)
        {
            if (data.monsterPools == null || data.monsterPools.Count != BattleTypes.Length)
                throw new InvalidDataException("Missing floor monster pools.");

            var types = new HashSet<MonsterBattleType>();
            var poolIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pool in data.monsterPools)
            {
                if (pool == null || pool.stageId != data.Stage.stageId || pool.areaId != data.RegionId ||
                    Array.IndexOf(BattleTypes, pool.battleType) < 0 || !types.Add(pool.battleType) ||
                    (!string.IsNullOrEmpty(pool.poolId) && (string.IsNullOrWhiteSpace(pool.poolId) || !poolIds.Add(pool.poolId))) ||
                    pool.original == null || pool.original.Count == 0 || pool.remaining == null)
                    throw new InvalidDataException("Invalid floor monster pool.");

                var ids = new HashSet<string>(StringComparer.Ordinal);
                int remaining = 0;
                foreach (var entry in pool.original)
                {
                    if (string.IsNullOrWhiteSpace(entry.MonsterId) || entry.MonsterLevel < 1 || !ids.Add(entry.MonsterId))
                        throw new InvalidDataException("Invalid original monster pool entry.");
                    ValidateSavedMonster(entry.MonsterId, entry.MonsterLevel, validateMonster);
                    if (remaining < pool.remaining.Count && pool.remaining[remaining].Equals(entry))
                        remaining++;
                }
                if (remaining != pool.remaining.Count ||
                    (string.IsNullOrEmpty(pool.poolId) && (pool.original.Count != 1 ||
                        !pool.original[0].Equals(new MonsterPoolEntry(DefaultMonsterId, DefaultMonsterLevel)))))
                    throw new InvalidDataException("Invalid remaining monster pool entries or missing-pool fallback.");
            }
        }

        internal static void ValidateSavedMonster(string id, int level, Action<string, int> validateMonster)
        {
            try { validateMonster(id, level); }
            catch (Exception error) when (error is KeyNotFoundException or ArgumentException or InvalidOperationException)
            {
                throw new IncompatibleRunMonsterException(id, level, error);
            }
        }
    }
}
