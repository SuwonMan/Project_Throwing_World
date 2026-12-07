using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 실제 런에서는 전투를 마친 층과 현재 잔액을 보여 줍니다. 카드 선택과 지급 규칙은 테스트 화면과 공유합니다.
    public sealed class RunRewardPopup : RewardSelectionView
    {
        private const float CoinSize = 56f, CoinTextInset = 64f;
        protected override void DrawHeading(RewardRun run, RewardCatalog catalog)
        {
            string battle = run.pending.sequenceType == "battle_boss" ? "보스 전투" : "전투";
            // 제목 배너는 RewardSelectionView.DrawBanner가 그립니다. 마지막 값이 글자 최대 크기입니다.
            DrawBanner(catalog, $"{run.pending.floor}층 {battle} 승리\n보상을 수령하세요", 44);
            var goldBox = Box(transform, "Run gold", 700, 425, 370, 80, Gold);
            var goldLabel = Label(goldBox, $"현재 골드 {run.gold}");
            SkinButtonPanel(goldBox, GoldPanelPath);
            // 골드 아이콘은 판 왼쪽 안쪽에 두고, 글자는 남은 자리의 가운데에 맞춥니다.
            if (catalog != null && catalog.coin != null)
            {
                var coin = Box(goldBox, "Gold icon", -137, 0, CoinSize, CoinSize, Color.white).GetComponent<Image>();
                coin.sprite = catalog.coin;
                coin.preserveAspect = true;
                coin.raycastTarget = false;
                goldLabel.rectTransform.offsetMin = new Vector2(CoinTextInset, 0f);
            }
        }
    }
}
