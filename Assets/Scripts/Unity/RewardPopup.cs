using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 독립 테스트 씬에서 사용하는 보상 배너입니다.
    public sealed class RewardPopup : RewardSelectionView
    {
        protected override void DrawHeading(RewardRun run, RewardCatalog catalog)
        {
            // 명세의 좌상단 좌표를 1920×1080 Canvas 중앙 기준으로 환산합니다.
            var banner = Box(transform, "Reward banner", -40, 208, 920, 184, Color.white);
            banner.GetComponent<Image>().sprite = catalog.rewardBanner;
            // Reward 글자 위치 조정
            var rewardTitle = Label(banner, "Reward");
            rewardTitle.rectTransform.anchoredPosition = new Vector2(0f, 20f);
        }
    }
}
