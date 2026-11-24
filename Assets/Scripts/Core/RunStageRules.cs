using System;

namespace ThrowingWorld.Core
{
    public static class RunStageRules
    {
        public const int FloorCount = 3;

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
        public static string ChooseMonster(Func<int, int> next) => next(2) switch
        {
            0 => "mon_gob_001",
            1 => "mon_orc_001",
            _ => throw new ArgumentOutOfRangeException(nameof(next))
        };

        public static bool IsPrototypeMonster(string id) => id == "mon_gob_001" || id == "mon_orc_001";
    }
}
