# 몬스터 패턴 데이터

몬스터 AI(스킬 선택 주기, 회복/공격 상태, 슬롯 가중치)의 CSV 원본과 편집 규칙이다. 런타임 동작은 `Core/MonsterSkillPattern`이 담당하며 CSV 구조 변경으로 달라지지 않는다.

## 파일 (`Assets/Data/Battle/`)

세 파일 모두 1행 컬럼명, 2행 한글 설명, 3행 타입, 4행부터 데이터이며 임포터는 1행만 검증한다.

| 파일 | 키 | 내용 |
|---|---|---|
| `Pattern.csv` | `pattern_id` | 선택 주기(초) 최소/최대, 회복 진입/복귀 스태미나 비율 |
| `PatternSlot.csv` | `pattern_id` + `slot_id` | 슬롯에 연결한 `skill_id` (패턴당 1~12개, 슬롯 ID는 `slot_01`~`slot_12`). `note`는 기획용 비고(하단·중단·상단 등)이며 임포트하지 않는다 |
| `PatternTransition.csv` | `pattern_id` + `from_state` | 직전 사용 상태별 다음 슬롯 선택 가중치 |

몬스터는 `Monster.csv`의 `pattern_id`로 패턴을 지정한다.

## 단위와 값

- 선택 주기는 **초**이며 `min`~`max` 구간의 균등 난수로 정한다(0 < min ≤ max).
- 회복 비율은 0~1 비율이다(0 ≤ enter < exit ≤ 1). 예: `0.2` / `0.4`.

## 전이 가중치 규칙 (`PatternTransition.csv`)

- `from_state`는 `START`(사용 이력 없음) 또는 슬롯 ID(그 슬롯을 직전에 사용). `START` 행은 패턴마다 필수이며 첫 선택의 초기 가중치다.
- 가로로 `slot_01`~`slot_12` 선택 가중치를 쓴다. 패턴에 있는 슬롯 열은 **0도 명시**해야 하고, 없는 슬롯 열은 비운다.
- **행을 생략한 상태는 `START` 행의 가중치를 쓴다.** 초기 가중치와 다른 상태만 행을 추가한다. (예: `pat_devilsl_a`는 `slot_01`, `slot_03` 행만 추가)
- 행 하나의 가중치 합은 0보다 커야 한다.
- 임포트 시 모든 슬롯 쌍으로 펼쳐 `MonsterPatternCatalog`에 저장하므로 런타임 구조는 이전과 같다.

## 스킬 미배정 초안 패턴

- 패턴의 **모든 슬롯 `skill_id`를 비워 두면** 스킬 미배정 초안이다. 슬롯·전이 가중치는 검증하지만 `MonsterPatternCatalog`에는 넣지 않고 경고만 남긴다.
- 일부 슬롯만 비우면 오류다. 스킬을 모두 배정하면 다음 임포트부터 정식 패턴이 된다.
- 초안 패턴을 `Monster.csv`가 참조하면 임포트 오류다.
- 현재 초안: `pat_lizardman_a`, `pat_devilsc_a`, `pat_vkobold_a`, `pat_lizardman_b`, `pat_vkobold_b`, `pat_sandworm_b`. 선택 주기·회복 비율은 기존 패턴과 같은 기본값(1~4초, 0.2/0.4)을 임시로 넣었다.

## 새 패턴을 추가하는 순서

1. `Pattern.csv`에 1행 추가.
2. `PatternSlot.csv`에 슬롯 행 추가.
3. `PatternTransition.csv`에 `START` 행 추가. 직전 사용 슬롯에 따라 가중치가 달라질 때만 해당 슬롯 행을 추가.
4. `Monster.csv`의 `pattern_id` 지정 후 **Tools > Throwing World > Import Combatant CSV** 실행.

검증에 실패하면 오류만 보고하고 기존 `MonsterPatternCatalog.asset`은 덮어쓰지 않는다.
