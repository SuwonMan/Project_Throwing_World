using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public static class RunStageRules
    {
        public const int FloorCount = 3;
        public const int EncounterMonsterLevel = 1;

        private static readonly string[] Themes = { "land", "sea", "sky" };
        private static readonly string[][] Regions =
        {
            new[] { "plains", "canyon", "volcano" },
            new[] { "coast", "ship", "pirate_island" },
            new[] { "jungle", "tower", "sky_island" }
        };

        public static (string themeId, string[] regionIds) ChooseTheme(Func<int, int> next)
        {
            int index = next(Themes.Length);
            return (Themes[index], (string[])Regions[index].Clone());
        }

        public static bool IsValidRoute(string themeId, string[] regionIds)
        {
            int index = Array.IndexOf(Themes, themeId);
            if (index < 0 || regionIds == null || regionIds.Length != FloorCount) return false;
            for (int floor = 0; floor < FloorCount; floor++)
                if (regionIds[floor] != Regions[index][floor]) return false;
            return true;
        }

        // Prototype encounter selection, shared by regular and boss nodes.
        public static string ChooseMonster(IReadOnlyList<string> monsterIds, Func<int, int> next)
        {
            if (monsterIds == null || monsterIds.Count == 0)
                throw new InvalidOperationException("No monsters are available for run encounters.");
            var index = next(monsterIds.Count);
            if (index < 0 || index >= monsterIds.Count)
                throw new ArgumentOutOfRangeException(nameof(next), index, $"Expected a monster index in [0, {monsterIds.Count}).");
            return monsterIds[index];
        }
    }
}
