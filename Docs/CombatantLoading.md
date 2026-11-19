# 전투원 데이터 로드 및 생성

기준: [전투 시스템 기획](https://docs.google.com/document/d/1wwu2jQUHjPmXmtg53bXsAZRS6nnkA4RKAAMO7UJv8LQ/edit)의 전투원 초기값 및 클래스 구조, 루트 AGENTS.md.

## 범위와 구조

- `Core/CharacterData`, `MonsterData`: 조회한 레벨 능력치의 유효 데이터. 캐릭터 현재 HP는 호출자가 명시적으로 전달한다.
- `Core/Combatant`: 각 전투원에 독립적으로 생성되는 초기 런타임 상태. 캐릭터 HP 보존, 몬스터 HP 최대치, 양측 스태미나 최대치로 초기화한다.
- `Unity/CombatantCatalog`: CSV 식별 정보와 레벨별 능력치를 저장하는 읽기 전용 ScriptableObject.
- `Unity/BattleSessionInitializer`: 두 데이터의 유효성을 먼저 확인하고 자식 GameObject와 `CombatantView`를 생성한다. 중복 초기화는 거부하며 `DisposePartial` 후 다시 초기화할 수 있다.
- `Editor/CombatantCsvReader`, `CombatantDataImporter`: CSV 전체 검증 후 카탈로그를 갱신한다.

스킬, 회복 틱, 피해, 승패, UI, AI, 몬스터 풀 선택, 스프라이트/배치 및 저장 시스템은 구현하지 않았다. 생성된 GameObject에는 표시용 스프라이트가 없다. Core/Unity/Editor/테스트를 신규 asmdef로 분리했으며 기존 어셈블리를 재구성하지 않았다.

## 데이터 변환

`Tools > Throwing World > Import Combatant CSV`를 실행한다.

- 입력: `Assets/Data/캐릭터.csv`, `Assets/Data/몬스터.csv`.
- 출력: `Assets/Data/Generated/CombatantCatalog.asset`.
- 현재 원본은 CP949이다. 엄격한 UTF-8 해독이 실패하면 CP949로 읽으며, 원본을 재인코딩하지 않는다.
- 각 파일의 1행은 표 이름, 2행은 컬럼명, 3행은 타입이다. 왼쪽 식별 정보와 오른쪽 레벨 표는 ID로 결합하며 행 순서로 결합하지 않는다.
- 필수 스키마, 타입, 중복 ID/레벨, 알 수 없는 참조 ID, 범위 및 비유한 실수를 검증한다.
- 두 파일의 검증이 모두 성공해야 저장한다. 기존 에셋은 삭제하지 않고 갱신하여 GUID를 유지한다.
- 기존 ID 또는 레벨 행이 CSV에서 삭제되면 변환을 중단하고 보고한다. 카탈로그에서 자동 삭제하지 않는다.
- `pc_hidden`은 레벨 정보가 없어 경고와 함께 정의만 보존한다. 생성 시 명확한 예외를 발생시키며 기본 능력치를 만들지 않는다.
- `stamina_recovery_per_sec`는 기획서의 `StaminaRegenPerSec`로 매핑한다.
- 고블린의 빈 `pattern_id`와 오크의 `pat_orc_a`는 보존한다. 패턴/스킬 테이블은 제공되지 않았으므로 관련 참조 검증과 동작은 후속 범위다.

## 생성 호출

대상 전투 씬의 새 GameObject에 `BattleSessionInitializer`를 추가하고 `catalog`에 생성된 카탈로그를 연결한다. 또는 코드에서 `SetCatalog`로 전달한다. 씬과 프리팹은 이번 작업에서 변경하지 않는다.

```csharp
initializer.SetCatalog(catalog);
initializer.Initialize("pc_hero", 1, 23f, "mon_gob_001", 1);
// 예제의 23은 검증용 현재 HP 입력이며 신규 런의 기본 HP가 아니다.
var character = initializer.Character.State;
var monster = initializer.Monster.State;
// 세션을 다시 구성할 때:
initializer.DisposePartial();
```

`Initialize`는 자동으로 호출되지 않는다. 저장/런 데이터 소유자가 ID·레벨·현재 HP를 확정해서 호출한다. 생성에 실패하면 부분 생성된 오브젝트를 정리한다. 런타임 CSV 파싱 및 Resources 전역 조회는 없다.

## 검증 실행

- `Tools > Throwing World > Verify Combatant Creation`: 임시 GameObject에서 캐릭터 HP 23/50·스태미나 100/100, 고블린 HP 50/50·스태미나 50/50 및 자식 수 2개를 확인하고 제거한다. 씬 저장은 하지 않는다.
- Test Runner의 EditMode에서 `ThrowingWorld.Tests.CombatantTests`를 실행한다.
- 배치 변환 및 생성 확인: `-batchmode -nographics -quit -projectPath <project> -executeMethod ThrowingWorld.Editor.CombatantDataImporter.ImportAndVerify -logFile <log>`.
- 배치 EditMode 테스트: `-batchmode -nographics -projectPath <project> -runTests -testPlatform EditMode -assemblyNames ThrowingWorld.EditMode.Tests -testResults <xml> -logFile <log>`.

Unity가 생성한 신규 `.meta`와 카탈로그 에셋을 코드·CSV와 함께 커밋해야 한다. 이 작업은 로컬 구현만 수행하며 커밋/푸시는 하지 않는다.

## 이번 작업 검증 결과

- 성공: Unity 6000.3.28f1 배치 컴파일, `ImportAndVerify` 실행, 실제 카탈로그 생성 및 임시 전투원 GameObject 생성/초기값 검증.
- 성공: EditMode 22개 테스트 전부 통과(실패 0, 건너뜀 0). 재변환 후 카탈로그 GUID와 인스턴스 유지 포함.
- 실패 후 해소: 최초 제한 환경의 Unity 라이선스 초기화 대기. 정상 사용자 환경에서 재시도하여 검증 완료.
- 미실행: PlayMode 게임 진행, Android 빌드 및 실기기 실행. 화면 표시와 전투 진행은 이번 범위 밖이다.
- 실행 로그: `Logs/combatant-import-retry.log`, `Logs/combatant-tests.log`, `Logs/combatant-tests.xml` (Git 제외 경로).
