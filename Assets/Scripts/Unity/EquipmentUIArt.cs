using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 장비 장착 화면이 쓰는 스프라이트 모음입니다.
    // Unity 메뉴 Tools > Throwing World > Setup Equipment UI 를 실행하면 자동으로 채워집니다.
    public sealed class EquipmentUIArt : ScriptableObject
    {
        public Sprite windowPanel, windowTitle, mainSlot, subSlot, infoPanel, confirmButton;
        public Sprite attackIcon, durabilityIcon, cooldownIcon, staminaIcon, speedIcon;
        // skill_lane 값: 1 = 상단(빨강), 2 = 중단(초록), 3 = 하단(파랑)
        public Sprite laneUp, laneMid, laneDown;
        // skill_rarity 값: 1 = 노말(베이지), 2 = 레어(파랑), 3 = 레전더리(보라). 상점·장착 화면의 무기 아이콘 뒤 배경입니다.
        // 정사각형은 상점과 장착 화면 메인 슬롯, 원형(Round)은 서브 슬롯에서 씁니다.
        public Sprite rarityNormal, rarityRare, rarityLegendary;
        public Sprite rarityNormalRound, rarityRareRound, rarityLegendaryRound;
        // 보상 카드 패널(등급별). 골드 카드는 노말 패널을 씁니다.
        public Sprite rewardCardNormal, rewardCardRare, rewardCardLegendary;

        public Sprite RarityBackground(int rarity, RarityStyle style = RarityStyle.Square) => style switch
        {
            RarityStyle.Round => Pick(rarity, rarityNormalRound, rarityRareRound, rarityLegendaryRound),
            _ => Pick(rarity, rarityNormal, rarityRare, rarityLegendary)
        };

        public Sprite RewardCard(int rarity) => Pick(rarity, rewardCardNormal, rewardCardRare, rewardCardLegendary);

        private static Sprite Pick(int rarity, Sprite normal, Sprite rare, Sprite legendary) => rarity switch
        {
            1 => normal,
            2 => rare,
            3 => legendary,
            _ => null
        };
    }

    public enum RarityStyle
    {
        Square,
        Round
    }
}
