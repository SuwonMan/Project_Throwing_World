using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 실제 런에서는 전투를 마친 층과 현재 잔액을 보여 줍니다. 카드 선택과 지급 규칙은 테스트 화면과 공유합니다.
    public sealed class RunRewardPopup : RewardSelectionView
    {
        protected override void DrawHeading(RewardRun run, RewardCatalog catalog)
        {
            string battle = run.pending.sequenceType == "battle_boss" ? "보스 전투" : "전투";
            var header = Box(transform, "Run reward heading", -40, 208, 920, 144, Navy);
            Label(header, $"{run.pending.floor}층 {battle} 승리\n보상을 선택하세요");
            Label(Box(transform, "Run gold", 700, 425, 370, 80, Gold), $"현재 골드 {run.gold}");
        }
    }
}
