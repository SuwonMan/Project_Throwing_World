# 몬스터 SPUM 외형

전투 몬스터 9종은 모두 SPUM 외형을 사용합니다. 기존 시트 방식 몬스터는 `BattleTest` 씬의 `[Legacy]` 미리보기에만 남습니다. 플레이어(`Hero_1`)는 기존 방식 그대로입니다.

## 매핑

`Monster.csv`의 `prefab_id`가 원본입니다. 게임용 프리팹은 `Assets/Prefabs/SpumBattle/<prefab_id>.prefab`입니다.

| monster_id | 이름 | prefab_id | SPUM 원본 | 계열 |
|---|---|---|---|---|
| mon_gob_default | 고블린 | SPUM_Goblin_Default | MOB_GOB_DEFAULT | Unit |
| mon_kobold_default | 코볼트 | SPUM_Kobold_Default | MOB_KOBOLD_DEFAULT | Unit |
| mon_bandit_default | 도적 | SPUM_Bandit_Default | MOB_BANDIT_DEFAULT | Unit |
| mon_gob_archer | 고블린 궁수 | SPUM_Goblin_Archer | MOB_GOB_ARCHER | Unit |
| mon_kobold_archer | 코볼트 궁수 | SPUM_Kobold_Archer | MOB_KOBOLD_ARCHER | Unit |
| mon_bandit_archer | 마적 | SPUM_Bandit_Archer | MOB_BANDIT_ARCHER | Horse |
| mon_troll_default | 트롤 | SPUM_Troll_Default | MOB_TROLL_DEFAULT | Unit |
| mon_kinggob_default | 킹 고블린 | SPUM_Goblin_King | MOB_GOB_KING (전용) | Unit |
| mon_devilsl_default | 마족 정찰대장 | SPUM_DevilSL_Default | MOB_DEVILSL_DEFAULT | Horse |

## 몬스터를 추가하거나 바꿀 때

1. `SpumMonsterSetup`의 `Monsters` 표에 `prefab_id`, SPUM 원본, 계열을 추가합니다.
2. `Tools/Throwing World/Configure SPUM Monsters`를 실행합니다.
3. `Monster.csv`를 고치고 `Tools/Throwing World/Import Combatant CSV`를 실행합니다.

가져오기 도구는 `Assets/Prefabs/SpumBattle`의 SPUM 프리팹만 받습니다. 기존 시트 프리팹 이름을 넣으면 실패하고 기존 카탈로그를 유지합니다. SPUM 몬스터의 `AppearanceData`는 비어 있습니다.

## 계열별 설정

| | Unit (7종) | Horse (2종) |
|---|---|---|
| Controller | `SpumBattleView` | `SpumHorseBattleView` |
| Magic / 라인 1 | `0_Attack_Magic` | `2_Attack_Magic` |
| Slash / 라인 2 | `0_Attack_Normal` | `2_Attack_Normal` |
| Shoot / 라인 3 | `0_Attack_Bow` | `2_Attack_Bow` |
| 대기 / 피격 / 사망 | `0_idle` / `0_Damaged` / `0_Die` | `0_idle` / `3_damaged` / `4_Death` |
| 발 정렬(캐릭터 원본 픽셀) | 0.5 | -0.375 |

- 9종 모두 `Model` 배율은 1.481481이고 사용자 배율은 기존 `visualScale`(2)입니다. 캐릭터의 원본 1픽셀 크기가 기존 시트와 같습니다. 말 부위는 원본 배율(1.0)이 캐릭터(0.8)보다 커서 같은 비율로 크게 보이며, 기존 시트의 비율과 같습니다.
- 말의 `2_Attack_Bow`와 `3_damaged`는 원본이 반복 설정입니다. Controller가 첫 반복 뒤 Idle로 보내므로 클립은 수정하지 않았습니다.
- 말의 대기와 공격 클립에는 현재 계층에 없는 `Root/...` 바인딩이 일부 남아 있습니다. 원본 프리팹에서도 해소되지 않습니다. 탑승자는 `Pivot_Main/.../Acc/Root/...` 바인딩으로 움직입니다.
- 클립 여섯 개씩 모두 애니메이션 이벤트가 없습니다.

## 텍스처 색상

몬스터가 쓰는 SPUM 텍스처 중 Android에서 16비트 또는 손실 압축이 되는 것은 RGBA32 비압축으로 바꿉니다. PNG 픽셀은 그대로이고 `.meta`만 달라집니다. 16비트는 색이 밝게 뜨고, 압축은 코볼트 피부색 등을 바꿨습니다. 생성 도구가 적용하며 EditMode 테스트가 확인합니다.

## 비교 화면

![9종 비교](roster.png)

Android 타깃의 에디터에서 클립의 한 시점을 샘플링해 렌더한 정지 화면입니다. 첫 열은 기존 시트의 대기 자세이고 나머지는 SPUM입니다. 동작 열은 클립의 45% 지점이며 Death는 마지막 자세입니다. 말 유닛은 일부 자세가 칸 위쪽에서 잘립니다.

- 킹 고블린은 이전에는 고블린 시트를 공유해서 첫 열이 일반 고블린입니다. 이제 투구, 등 장식, 무기가 있는 전용 외형이며 히트박스(1×2)보다 훨씬 큽니다.
- 트롤과 킹 고블린은 무기 끝이 지면 아래로 내려옵니다. 기준은 발입니다. 대기 자세에서 배율 2 기준 각각 24px, 27px입니다.
- 트롤의 기존 시트는 발이 지면에서 약 20px 떠 있었고, SPUM은 발이 지면에 있습니다.

## 남은 확인

- Android 실기기 실행과 성능 측정, APK 빌드는 하지 않았습니다. Android 대상 스크립트 컴파일만 확인했습니다.
- SPUM은 1마리당 SpriteRenderer가 10개 이상이라 시트보다 렌더 배치가 많습니다. 고블린 에디터 측정은 `../SpumGoblinComparison/README.md`에 있고, 다른 8종은 측정하지 않았습니다.
- 기존 시트 이미지는 `Assets/Resources` 아래에 있어 레거시 전용이어도 빌드에 포함됩니다. 이번에는 옮기거나 삭제하지 않았습니다.
