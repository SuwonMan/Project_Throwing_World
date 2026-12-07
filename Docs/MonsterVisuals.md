# 전투원 외형 구성

전투원의 외형은 세 방식이 있고, 전투 코드(`CombatantView`)는 어느 방식이든 같은 방법으로 재생합니다.

| 방식 | 대상 | 외형 컴포넌트 | 만드는 도구 |
|---|---|---|---|
| 기존 시트 | 플레이어, BattleTest의 `[Legacy]` 미리보기 | `PixemSaveCharacter` | `Configure Battle Views` |
| SPUM | 몬스터 12종 | `CombatantVisual` | `Configure SPUM Monsters` |
| 파츠 조립 | 협곡 골렘(`Golem_Valley`), 용암 골렘(`Golem_Lava`), 샌드웜(`Sandworm_Default`) | `CombatantVisual` | `Configure Siege Golem`, `Configure Lava Golem`, `Configure Sandworm` |

## CombatantVisual

Animator, 배율을 받는 Transform(`scaleRoot`), 여섯 클립(Idle, AttackHigh/Middle/Low, Hit, Death)을 참조합니다. 발사·사망으로 넘어갈 때 겹치는 시간(`attackBlendSeconds`, `deathBlendSeconds`)도 여기서 정합니다. 기본값 0은 즉시 전환입니다.

- 전투 상태와 재생 순서는 `CombatantView`가, 판정은 루트의 히트박스가 담당합니다.
- 외형은 판정에 영향을 주지 않습니다. 모든 몬스터가 루트에 같은 1×2 히트박스를 두고, 외형의 크기·위치·그림자와 무관합니다. 투사체의 출발점과 도착점도 이 히트박스를 기준으로 합니다.

## 프리팹 계층

`Root(CombatantView, CombatantVisual, BoxCollider2D) / Model / VisualScale / FootPivot / Animator가 있는 노드`

파츠 조립 몬스터는 Animator 노드(`GolemRig`, `WormRig`) 아래에 `SortingGroup`(SPUM과 같은 순서), 그림자(`Shadow`, SPUM의 `Shadow.png`), 파츠 노드가 있습니다.

## CSV의 prefab_id

`Monster.csv`의 `prefab_id`는 프리팹 파일 이름과 같아야 합니다. 가져오기 도구(`MonsterPrefabLocator`)는 `Assets/Prefabs/SpumBattle`과 `Assets/Art/Monsters` 아래에서 그 이름의 프리팹을 찾으며, 폴더 구조는 상관없습니다. 같은 이름이 둘 이상이면 어느 것인지 알 수 없어 오류로 멈춥니다.

## 파츠 조립 몬스터를 추가할 때

1. 파츠 PNG를 `Assets/Art/Monsters/<이름>/Sprites`에 둡니다. 사방에 1px 여백을 둡니다.
2. 기존 설정 도구를 본떠 `RigSpec`(파츠 표, 발 위치, 그림자 위치·너비)과 `RigMotion`(동작 값)을 정의하고 `PartRigBuilder.Configure`를 호출합니다.
3. 동작 값의 원본은 설정 도구입니다. 클립을 직접 고쳐도 도구를 다시 실행하면 덮어씁니다.
