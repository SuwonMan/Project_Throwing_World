using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 튜토리얼 전투 전용 덮어쓰기 값입니다. 원본 CSV·에셋은 바꾸지 않습니다.
    public sealed class TutorialBattleOptions
    {
        public CharacterData Hero;
        public string MonsterId;
        public int MonsterLevel;
        public float MonsterMaxHp;
        public SkillDefinition[] Loadout;
        // 0이면 Loadout 수만큼만 표시합니다. 더 크면 남는 칸을 누를 수 없는 빈 칸으로 표시합니다.
        public int DisplaySlotCount;
        public ProjectileCatalog Projectiles;
    }
}
