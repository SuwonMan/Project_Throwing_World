using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 투사체 트레일 이펙트 설정입니다. Tools > Throwing World > Setup Lane Trails가 에셋을 만듭니다.
    // 이펙트 그림은 충돌 이펙트와 같은 Resources/VFX 폴더의 VFX_TRAIL_SPARKLE.png(정사각형 프레임 가로 시트)이고,
    // 투사체가 일정 거리를 지날 때마다 그 자리에서 한 번 재생합니다. 재생은 BattleEffectPlayer가 맡습니다.
    // 라인 1 = 상단(주황), 2 = 중단(초록), 3 = 하단(파랑). 상단·중단은 포물선, 하단은 직선 경로를 그대로 따릅니다.
    public sealed class LaneTrailArt : ScriptableObject
    {
        public const string ResourceName = "LaneTrailArt";
        public const string EffectId = "VFX_TRAIL_SPARKLE";
        [SerializeField] private Color lane1Color = new Color32(255, 150, 40, 255);
        [SerializeField] private Color lane2Color = new Color32(90, 215, 100, 255);
        [SerializeField] private Color lane3Color = new Color32(70, 160, 255, 255);
        // 이펙트 크기(월드 단위), 이펙트 하나가 재생되는 시간(초), 이펙트를 남기는 이동 거리 간격(월드 단위)입니다.
        [SerializeField, Min(0.05f)] private float size = 0.5f;
        [SerializeField, Min(0.05f)] private float lifetime = 0.6f;
        [SerializeField, Min(0.05f)] private float spacing = 0.35f;

        public float Size => size;
        public float Lifetime => lifetime;
        public float Spacing => spacing;
        public Color ColorFor(int lane) => lane == 1 ? lane1Color : lane == 2 ? lane2Color : lane3Color;

        private static LaneTrailArt loaded;
        public static LaneTrailArt Load() => loaded != null ? loaded : (loaded = Resources.Load<LaneTrailArt>(ResourceName));
    }
}
