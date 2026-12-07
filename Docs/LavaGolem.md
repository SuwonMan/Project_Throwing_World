# 용암 골렘

`mon_golem_lava`(용암 골렘)의 외형입니다. 3계층(`VOLCANO`) 보스 풀(`VOLCANO_BOSS`)에 들어 있고, 몬스터 데이터는 `Monster.csv`에 있습니다.

## 보는 방법

1. `Assets/Scenes/Tests/BattleTest.unity`를 열고 Play합니다.
2. 몬스터 드롭다운에서 `용암 골렘`을 고릅니다.

## 구성

| 항목 | 경로 |
|---|---|
| 파츠 PNG | `Assets/Art/Monsters/LavaGolem/Sprites` |
| 클립 6개와 Controller | `Assets/Art/Monsters/LavaGolem/Animations` |
| 프리팹 | `Assets/Art/Monsters/LavaGolem/Golem_Lava.prefab` |
| 생성·갱신 도구 | `Tools/Throwing World/Configure Lava Golem` |

- 동작 값의 원본은 `LavaGolemSetup.cs`입니다. 클립을 직접 수정하면 도구를 다시 실행할 때 덮어씁니다. 구조와 타이밍은 [공성 골렘](SiegeGolem.md)과 같습니다.
- 파츠는 몸통, 머리, 왼팔, 오른팔, 왼다리, 오른다리 6개입니다(좌우는 화면 기준이라 `golem_fixed.zip`의 PNG 이름과 반대). 원본 PNG를 투명 영역을 잘라 사방 1px 여백을 두었습니다. 머리는 몸통의 자식입니다. 그리는 순서는 뒤에서부터 오른다리, 왼다리, 몸통, 머리, 왼팔, 오른팔입니다.
- 공격은 화면 왼쪽(플레이어 쪽)의 불타는 주먹이 합니다. 상단·중단·하단은 주먹이 올라가는 높이로 구분하고, 오른팔은 반동만 줍니다.
- 머리와 몸통이 한 장이라 머리만 따로 움직이지 않습니다.
- 원본 1픽셀은 `visualScale`(0.95) 기준 약 3.8화면 픽셀입니다. 공통 구성은 [MonsterVisuals.md](MonsterVisuals.md)를 보세요.
- 발 위치(`FootOrigin`)를 그림 중심보다 오른쪽에 두어, 피격으로 밀려도 화면 오른쪽 끝을 넘지 않습니다. 판정은 다른 몬스터와 같은 1×2 히트박스입니다.

## 데이터 (잠정값)

기획 확정 전 임시 값입니다. 바꿀 때는 CSV를 고치고 `Import Combatant CSV` / `Import Monster Pattern CSV` / `Import Monster Pools`를 실행합니다.

| 항목 | 값 |
|---|---|
| 능력치 | HP 784, 스태미나 80, 회복 16/초 (밸런스 확정안 v3의 3F 보스 체력, 스태미나·회복은 협곡 골렘과 동일) |
| 패턴 | `pat_golem_lava` — 협곡 골렘 패턴(`pat_gollem_a`)과 같은 슬롯 구성·전이 가중치, 스킬만 3계층용(`SK_BOOMSTICK` 등 6개) |
| 풀 | `VOLCANO_BOSS` |
