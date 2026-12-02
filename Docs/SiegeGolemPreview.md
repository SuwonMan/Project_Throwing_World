# 공성 골렘 미리보기

몬스터 데이터가 아직 없는 외형입니다. `BattleTest` 씬에서만 확인합니다.

## 보는 방법

1. `Assets/Scenes/Tests/BattleTest.unity`를 열고 Play합니다.
2. 몬스터 드롭다운에서 `SiegeGolem_Preview`를 고릅니다.

능력치·패턴·스킬·이름은 `mon_troll_default`를 빌립니다(프리팹의 `BattlePreviewMonsterSource`). 트롤은 세 라인을 모두 사용해 발사 모션 3종이 나옵니다. HUD에는 트롤 이름이 표시됩니다.

## 구성

| 항목 | 경로 |
|---|---|
| 파츠 PNG | `Assets/Art/Monsters/SiegeGolem/Sprites` |
| 클립 6개와 Controller | `Assets/Art/Monsters/SiegeGolem/Animations` |
| 프리팹 | `Assets/Art/Monsters/SiegeGolem/SiegeGolem_Preview.prefab` |
| 생성·갱신 도구 | `Tools/Throwing World/Configure Siege Golem Preview` |

- 동작 값의 원본은 `SiegeGolemSetup.cs`입니다. 클립을 직접 수정하면 도구를 다시 실행할 때 덮어씁니다.
- 파츠 PNG는 받은 파츠에 원본의 외곽선 픽셀을 더하고 사방에 1px 여백을 둔 것입니다.
- 그리는 순서는 뒤에서부터 먼 쪽 다리, 작은 팔, 가까운 쪽 다리, 몸통, 머리, 공성추 팔입니다. 공성추 팔을 맨 앞에 두어 정지 자세는 원본 이미지와 어깨 부분 40픽셀이 다릅니다.
- 원본 1픽셀은 1920×1080에서 6화면 픽셀입니다. 프리팹의 `CombatantView.visualScale`(1.5)로 조절합니다.
- 외형 참조에는 SPUM 몬스터와 같은 `CombatantVisual`을 씁니다. 공통 구성은 [MonsterVisuals.md](MonsterVisuals.md)를 보세요.
- 발 아래에 SPUM 몬스터와 같은 그림자(`Shadow`)가 있고, 정렬 순서도 SPUM 몬스터와 같습니다.
- 에셋 생성 처리는 `PartRigBuilder`에 있고, 이 몬스터의 파츠 표와 동작 값만 설정 도구에 둡니다.

## 정식 몬스터로 추가할 때 정할 것

- 이름, 등급, 등장 지역, 능력치, 스킬, 공격 패턴
- 판정은 다른 몬스터와 같은 1×2 히트박스와 투사체 출발점을 그대로 씁니다. 외형은 판정과 분리되어 있어, 크기가 달라도 판정은 바뀌지 않습니다.
- `prefab_id`. 가져오기 도구는 이름이 같은 프리팹을 `Assets/SpumBattle`과 `Assets/Art/Monsters` 아래에서 찾습니다. 지금 프리팹 이름은 `_Preview`로 끝나므로 정식 몬스터가 되면 이름을 정합니다.
