using System;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // ScriptableObject는 설정값을 프로젝트 파일로 보관하는 Unity 자료형입니다. 여기에는 에디터에서 변환한 보상 표가 들어갑니다.
    public sealed class RewardCatalog : ScriptableObject
    {
        public GoldRule[] gold;
        public WeaponRule[] weapons;
        public WeaponCandidate[] entries;

        public const string ResourceName = "RewardCatalog";

        public static RewardCatalog Load() => Resources.Load<RewardCatalog>(ResourceName);

        public GoldRule FindBattleGold(int floor, StageContent node) => Find(floor, node switch
        {
            StageContent.Battle => 1,
            StageContent.Boss => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(node))
        });

        // 층과 노드 종류(1 일반, 2 이벤트, 3 보스)로 골드 규칙 한 줄을 찾습니다. 이벤트는 획득·지출 등을 구분할 규칙 ID도 필요합니다.
        public GoldRule Find(int floor, int nodeType, string eventGoldId = null)
        {
            var found = gold.SingleOrDefault(r => r.floor == floor && r.nodeType == nodeType
                && (nodeType != 2 || r.id == eventGoldId));
            return found ?? throw new InvalidOperationException("No matching gold rule.");
        }
    }
}
