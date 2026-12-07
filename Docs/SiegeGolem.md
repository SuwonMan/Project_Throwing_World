# 공성 골렘

`mon_golem_valley`(협곡 골렘)의 외형입니다. 몬스터 데이터는 `Monster.csv`에 있습니다.

## 보는 방법

1. `Assets/Scenes/Tests/BattleTest.unity`를 열고 Play합니다.
2. 몬스터 드롭다운에서 `협곡 골렘`을 고릅니다.

능력치·패턴·스킬은 `mon_golem_valley`의 데이터를 그대로 씁니다. 발사 라인은 이 몬스터의 스킬이 정합니다.

## 구성

| 항목 | 경로 |
|---|---|
| 파츠 PNG | `Assets/Art/Monsters/SiegeGolem/Sprites` |
| 클립 6개와 Controller | `Assets/Art/Monsters/SiegeGolem/Animations` |
| 프리팹 | `Assets/Art/Monsters/SiegeGolem/Golem_Valley.prefab` |
| 생성·갱신 도구 | `Tools/Throwing World/Configure Siege Golem` |

- 동작 값의 원본은 `SiegeGolemSetup.cs`입니다. 클립을 직접 수정하면 도구를 다시 실행할 때 덮어씁니다.
- 파츠 PNG는 받은 파츠에 원본의 외곽선 픽셀을 더하고 사방에 1px 여백을 둔 것입니다.
- 그리는 순서는 뒤에서부터 먼 쪽 다리, 작은 팔, 가까운 쪽 다리, 몸통, 머리, 공성추 팔입니다. 공성추 팔을 맨 앞에 두어 정지 자세는 원본 이미지와 어깨 부분 40픽셀이 다릅니다.
- 원본 1픽셀은 1920×1080에서 6화면 픽셀입니다. 프리팹의 `CombatantView.visualScale`(1.5)로 조절합니다.
- 외형 참조에는 SPUM 몬스터와 같은 `CombatantVisual`을 씁니다. 공통 구성은 [MonsterVisuals.md](MonsterVisuals.md)를 보세요.
- 발 아래에 SPUM 몬스터와 같은 그림자(`Shadow`)가 있고, 정렬 순서도 SPUM 몬스터와 같습니다.
- 에셋 생성 처리는 `PartRigBuilder`에 있고, 이 몬스터의 파츠 표와 동작 값만 설정 도구에 둡니다.

## 데이터와 이름

- `Monster.csv`의 `prefab_id`는 프리팹 이름 `Golem_Valley`입니다. 가져오기 도구는 이름이 같은 프리팹을 `Assets/Prefabs/SpumBattle`과 `Assets/Art/Monsters` 아래에서 찾습니다.
- 판정은 다른 몬스터와 같은 1×2 히트박스와 투사체 출발점을 씁니다. 외형은 판정과 분리되어 있어, 크기가 달라도 판정은 바뀌지 않습니다.
