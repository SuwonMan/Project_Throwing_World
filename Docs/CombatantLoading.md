# 전투원 데이터 로드 및 생성

기준: [전투 시스템 기획](https://docs.google.com/document/d/1wwu2jQUHjPmXmtg53bXsAZRS6nnkA4RKAAMO7UJv8LQ/edit)의 전투원 초기값 및 클래스 구조, 루트 AGENTS.md.

## 범위와 구조

- `Core/CharacterData`, `MonsterData`: 조회한 레벨 능력치의 유효 데이터. 캐릭터 현재 HP는 호출자가 명시적으로 전달한다.
- `Core/Combatant`: 각 전투원에 독립적으로 생성되는 초기 런타임 상태. 캐릭터 HP 보존, 몬스터 HP 최대치, 양측 스태미나 최대치로 초기화한다.
- `Unity/CombatantCatalog`는 CSV의 식별 정보와 레벨별 능력치, 프리팹·외형 참조를 저장한다.
- `Unity/BattleSessionInitializer`: 데이터 SO와 양쪽 슬롯을 검증하고 `CombatantView` 프리팹을 생성한다. 종료된 세션의 뷰와 이벤트 구독을 정리한 뒤 다시 초기화할 수 있다.
- `Editor/CombatantCsvReader`, `CombatantDataImporter`: CSV 전체 검증 후 카탈로그를 갱신한다.

`Assets/Data/Generated/CombatantCatalog.asset`의의 `Charactors`는 Inspector에서 프리팹과 외형을 연결한다. `Monsters`는 `Monster.csv`의 `prefab_id`를 `Assets/Prefabs/{prefab_id}.prefab`로 해석하고 프리팹의 `PixemSaveCharacter.CharacterData`를 사용한다. 일반 고블린과 킹 고블린은 `Goblin_1`을 공유하며 ID별 능력치와 패턴을 적용한다.

공통 전투 상태 그래프는 `Assets/Resources/Charactors/BattleView.controller`에 있다. 캐릭터별 `Animations/_Modified.controller`는 같은 폴더의 `Idle.anim`, `AttackLow.anim`, `AttackMiddle.anim`, `AttackHigh.anim`, `Hit.anim`, `Death.anim`을 해당 상태에 연결한다. 각 클립은 `AttackLow_0`처럼 상태 이름과 프레임 번호가 붙은 스프라이트를 `Model/Body`에 적용한다.

## 데이터 변환

`Tools > Throwing World > Import Combatant CSV`를 실행한다.

- 원본은 `Charactor.csv`, `Monster.csv`, `Battle/Pattern.csv`, `Battle/PatternSlot.csv`, `Battle/PatternTransition.csv`다. 패턴 데이터 규칙은 [MonsterPatternData.md](MonsterPatternData.md)를 따른다.
- `Assets/Data/Generated`의 `CombatantCatalog.asset`과 `MonsterPatternCatalog.asset`을 갱신한다.
- 현재 원본은 CP949이다. 엄격한 UTF-8 해독이 실패하면 CP949로 읽으며, 원본을 재인코딩하지 않는다.
- 각 파일의 1행은 표 이름, 2행은 컬럼명, 3행은 타입이다. 왼쪽 식별 정보와 오른쪽 레벨 표는 ID로 결합하며 행 순서로 결합하지 않는다.
- 필수 스키마, 타입, 중복 ID/레벨, 알 수 없는 참조 ID, 범위 및 비유한 실수를 검증한다.
- 몬스터 레벨 1과 패턴, 스킬, 투사체, 프리팹·외형 참조를 모두 검증한 뒤 기존 에셋을 갱신한다. 캐릭터의 Inspector 연결은 ID로 보존하고, 몬스터 연결에는 현재 CSV를 적용한다.
- 기존 ID 또는 레벨 행이 CSV에서 삭제되면 변환을 중단하고 보고한다. 카탈로그에서 자동 삭제하지 않는다.
- `pc_hidden`은 레벨 정보가 없어 경고와 함께 정의만 보존한다. 생성 시 명확한 예외를 발생시키며 기본 능력치를 만들지 않는다.
- `stamina_recovery_per_sec`는 기획서의 `StaminaRegenPerSec`로 매핑한다.
- 구형 몬스터 2종이 남아 있는 카탈로그는 **Tools > Throwing World > Migrate Prototype Monster Catalog**로 전환한다. 같은 메뉴에서 프리팹 설정과 독립 전투 미리보기도 갱신한다.

## 생성 호출

`Assets/Scenes/Battle.unity`에서 Play를 누르면 `Hero_1`과 `mon_gob_default`가 최대 HP로 소환된다. `BattleSession`의 **Preview Monster Id**로 미리보기 대상을 바꾸거나 `BattleTest` 씬의 몬스터 드롭다운에서 선택할 수 있다. 런 전투는 저장된 몬스터 ID와 레벨을 사용한다.

~~~csharp
initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23f, "mon_gob_default", 1);
var events = initializer.Events;
events.PublishAttack(initializer.Character.UnitId, BattleAttack.Shoot);
events.PublishHit(initializer.Monster.UnitId);
events.PublishDeath(initializer.Monster.UnitId);
events.EndBattle();
~~~

문자열 초기화에서 캐릭터는 ID 또는 `Battle Key`로, 몬스터는 ID로 조회한다. 몬스터 외형 SO가 여러 정의에 연결돼 있으면 명시적 ID가 필요하다. `Resources/Charactors` 아래의 기존 SO는 카탈로그, 프리팹, 씬에서 직접 참조한다. 공격·피격·사망은 각각 실제 전투에서 해당 사건이 발생했을 때 발행한다. 마지막 사망 자세를 보여 준 뒤 세션을 닫을 때 `EndBattle()`을 호출한다.

## 검증 실행

- **Tools > Throwing World > Verify Combatant Creation**에서 현재 몬스터 정의 전체를 순서대로 생성해 레벨 1 능력치와 패턴, 두 전투 슬롯을 확인한다.
- Test Runner의 EditMode에서 `ThrowingWorld.Tests.CombatantTests`, PlayMode에서 `ThrowingWorld.Tests.BattleViewTests`를 실행한다.
- 프리팹·SO·씬을 다시 구성할 때는 `Tools > Throwing World > Configure Battle Views`를 실행한다.
- 배치 변환 및 생성 확인: `-batchmode -nographics -quit -projectPath <project> -executeMethod ThrowingWorld.Editor.CombatantDataImporter.ImportAndVerify -logFile <log>`.
- 배치 EditMode 테스트: `-batchmode -nographics -projectPath <project> -runTests -testPlatform EditMode -assemblyNames ThrowingWorld.EditMode.Tests -testResults <xml> -logFile <log>`.

Unity가 생성한 신규 `.meta`와 카탈로그 에셋을 코드·CSV와 함께 커밋해야 한다. 이 작업은 로컬 구현만 수행하며 커밋/푸시는 하지 않는다.

## 이전 CSV 로드 작업의 검증 기록

- 성공: Unity 6000.3.28f1 배치 컴파일, `ImportAndVerify` 실행, 실제 카탈로그 생성 및 임시 전투원 GameObject 생성/초기값 검증.
- 성공: EditMode 22개 테스트 전부 통과(실패 0, 건너뜀 0). 재변환 후 카탈로그 GUID와 인스턴스 유지 포함.
- 실패 후 해소: 최초 제한 환경의 Unity 라이선스 초기화 대기. 정상 사용자 환경에서 재시도하여 검증 완료.
- 미실행: PlayMode 게임 진행, Android 빌드 및 실기기 실행. 화면 표시와 전투 진행은 이번 범위 밖이다.
- 실행 로그: `Logs/combatant-import-retry.log`, `Logs/combatant-tests.log`, `Logs/combatant-tests.xml` (Git 제외 경로).
