using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 독립 테스트 씬에서 사용하는 보상 배너입니다.
    public sealed class RewardPopup : RewardSelectionView
    {
        protected override void DrawHeading(RewardRun run, RewardCatalog catalog)
        {
            // 제목 배너는 RewardSelectionView.DrawBanner가 그립니다. 둘째 값이 글자 최대 크기입니다.
            DrawBanner(catalog, "Reward", 56);
        }
    }
}
