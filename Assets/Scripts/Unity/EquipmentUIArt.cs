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
    }
}
