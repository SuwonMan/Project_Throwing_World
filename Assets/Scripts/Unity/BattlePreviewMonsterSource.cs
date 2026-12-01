using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 아직 몬스터 데이터가 없는 외형을 BattleTest에서 볼 때, 능력치·패턴·스킬을 빌려 올 몬스터를 지정합니다.
    [DisallowMultipleComponent]
    public sealed class BattlePreviewMonsterSource : MonoBehaviour
    {
        [SerializeField] private string monsterId;

        public string MonsterId => monsterId;
    }
}
