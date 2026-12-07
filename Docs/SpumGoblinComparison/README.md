# SPUM 고블린 외형 비교 기록

> 고블린 1종 단계의 기록입니다. 현재 구성은 [몬스터 SPUM 외형](../SpumMonsters/README.md)을 따릅니다.

적용 범위는 고블린 1종의 테스트 미리보기입니다. `Monster.csv`, 몬스터 풀, `CombatantCatalog`의 프리팹 연결은 바꾸지 않았습니다.

## 구성

| 항목 | 경로 |
|---|---|
| SPUM 원본(무수정) | `Assets/SPUM/` (`Units.unitypackage`에서 필요한 39개 에셋만 도입) |
| 게임용 프리팹 | `Assets/Prefabs/SpumBattle/SPUM_Goblin_Default.prefab` |
| 게임용 Animator Controller | `Assets/Prefabs/SpumBattle/SpumBattleView.controller` |
| 생성·갱신 도구 | `Tools/Throwing World/Configure SPUM Goblin Preview` |
| 테스트 씬 | `Assets/Scenes/Tests/BattleTest.unity`의 몬스터 목록 `SPUM_Goblin_Default` |

프리팹 계층은 `Root(CombatantView, BoxCollider2D) / Model / VisualScale / FootPivot / UnitRoot(Animator, SortingGroup)`입니다.

SPUM 스크립트는 asmdef 없이 `Assembly-CSharp`에 있습니다. 게임용 프리팹에는 SPUM 컴포넌트가 없고, 게임 asmdef도 SPUM 클래스를 참조하지 않습니다. 게임용 사본에서는 `SpritePos`와 `SPUM_MatchingList`를 제거했고 머티리얼을 URP `Sprite-Unlit-Default`로 바꿨습니다. 원본 머티리얼 `SpriteDiffuse`는 Built-in 셰이더를 씁니다.

## 텍스처 색상 (Android)

- 증상: Android 타깃에서 피부가 짙은 초록 (62,137,72)에서 옅은 청록 (124,193,141)으로 표시됐습니다.
- 원인: SPUM의 `Orc_1`, `Eye3`는 Android 형식이 RGBA4444였습니다. 이 형식은 `R4G4B4A4_UNormPack16`으로 임포트되어 sRGB 샘플링이 적용되지 않고, Linear 색 공간에서 밝게 보입니다. 처음 캡처는 Windows 타깃이라 드러나지 않았습니다.
- 수정: 두 텍스처의 Android 형식만 RGBA32 비압축으로 바꿨습니다. PNG, GUID, 스프라이트 분할, PPU, 필터는 그대로이며 Unity가 `.meta`를 현재 직렬화 형식으로 저장했습니다. 생성 도구가 같은 처리를 하고 EditMode 테스트가 확인합니다.
- 확인: Android 타깃 에디터 렌더에서 상위 색 (62,137,72), (41,101,49), (25,60,62)가 시트와 같았습니다. 실기기는 확인하지 않았습니다.
- 다른 SPUM 유닛을 도입할 때도 텍스처의 Android 형식을 확인해야 합니다.

## 클립 매핑

| 상태 | 전투 동작 | 원본 클립 | 길이 |
|---|---|---|---:|
| Idle | 대기 | `0_idle` (반복) | 0.500초 |
| AttackHigh | Magic, 라인 1 | `0_Attack_Magic` | 0.417초 |
| AttackMiddle | Slash, 라인 2 | `0_Attack_Normal` | 0.417초 |
| AttackLow | Shoot, 라인 3 | `0_Attack_Bow` | 0.833초 |
| Hit | 피격 | `0_Damaged` | 0.333초 |
| Death | 사망 | `0_Die` | 0.667초 |

여섯 클립 모두 애니메이션 이벤트가 없고 모든 바인딩이 `UnitRoot` 기준으로 해소됩니다. 클립 사본은 만들지 않았습니다. `0_Damaged`는 `UnitRoot`의 X 위치를 -0.15625로 옮깁니다.

## 고정 보정값

- 크기: 기존 시트 방식은 원본 1픽셀을 1920×1080에서 4화면 픽셀로 표시합니다. 같은 기준을 쓰려고 `BattlePresentation.WorldSpriteScale(32 PPU) / 0.8(원본 Root 배율)`을 계산해 `Model` 배율 **1.481481**을 적용했습니다. 사용자 배율 `visualScale`(기본 2)은 `VisualScale`에 한 번만 곱합니다.
- 발 위치: 보정 전 Idle의 가장 낮은 픽셀은 발 기준점보다 배율 1에서 2px(원본 반 픽셀) 위였습니다. `FootPivot.y = -0.5 / 32 × 0.8 = -0.0125`로 맞췄고 보정 후 측정값은 0px입니다. `Hit` 클립이 `UnitRoot`를 옮기므로 보정은 그 부모에 두었습니다.
- 외형 오프셋 조절은 기존처럼 `Model`의 위치를 사용합니다.
- `Animator.writeDefaultValuesOnDisable`을 켰습니다. 끄면 피격 중에 오브젝트를 껐다 켰을 때 Idle에서도 외형이 밀린 채 남았습니다.

## 시각 비교

왼쪽은 기존 시트 `Goblin_1`, 오른쪽은 SPUM입니다. 같은 카메라와 배경에서 에디터 배치 모드로 캡처한 정지 화면입니다.

![동작별 비교](compare_scale2.png)

![좌우 반전: 왼쪽 SPUM은 faceRight=false](facing.png)

- **같은 배율 비교**: 둘 다 `visualScale` 2입니다.
- **기본 자세 크기를 맞춘 비교**: 배율 1의 Idle 높이는 시트가 발 기준점 위 104px, SPUM이 102px입니다. 차이가 원본 반 픽셀(약 2%)이라 크기를 맞춘 배율도 2이며, 같은 배율 비교와 사실상 같은 화면입니다.
- 그림자: 시트는 프레임에 구워져 있고, SPUM은 별도의 반투명 타원 스프라이트입니다.
- 회전: SPUM은 부위를 실시간으로 회전해 대각선 윤곽의 픽셀 격자가 어긋납니다. `Hit`와 공격 화면에서 확인할 수 있습니다.
- `AttackHigh`: 시트는 뛰어오르는 동작이고 SPUM `0_Attack_Magic`은 지상에서 몸을 기울이는 동작이라 서로 다릅니다.
- 원본 기본 고블린은 무기 칸이 비어 있어 활·마법 공격에도 무기가 보이지 않습니다.
- 정지 화면에서는 부위가 빠지거나 분리되지 않았습니다. 움직이는 화면의 인상은 BattleTest에서 직접 확인해야 합니다.

## 에디터 성능 측정

Windows 에디터 배치 모드에서 3회 반복한 측정입니다. 모바일 성능의 근거가 아닙니다.

| 항목 | 시트 | SPUM |
|---|---:|---:|
| 유닛당 SpriteRenderer(스프라이트 있음) | 1 | 14 |
| 유닛당 Transform | 3 | 78 |
| Batches, 1마리 (빈 장면 2) | 3 | 18 |
| Batches, 20마리 | 22 | 322 |
| SetPass, 20마리 | 3 | 43 |
| 20마리 `Animator.Update` 수동 호출 | 0.19~0.22ms | 0.22~0.31ms |
| 20마리 Main Thread 중앙값 | 0.92~1.27ms | 2.48~3.11ms |
| GC Allocated In Frame | 418B | 418B (빈 장면도 418B) |

## 미실행

- Android 실기기 실행과 프로파일링. Android 대상 플레이어 스크립트 컴파일만 성공했고 APK는 빌드하지 않았습니다.
- 영상 녹화, GPU 시간 측정, Frame Debugger를 통한 배치 분리 원인 분석.
