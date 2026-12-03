# 첫 튜토리얼 전투 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 고블린과의 첫 전투에서 화면 정지·마스크·대사로 스킬 사용, 스태미나, 쿨타임을 안내하고, 보상 화면에서 무기를 3번 슬롯에 장착하게 하는 튜토리얼을 만든다.

**Architecture:** CSV를 ScriptableObject로 변환한 단계 목록을 Core의 순수 C# `TutorialRunner`가 순서대로 실행한다. Unity 쪽 `TutorialBattleController`가 전투 신호를 runner에 전달하고, runner의 단계 진입에 맞춰 정지·몬스터 발사·보상 화면 열기·오버레이 표시를 수행한다. 오버레이는 전체 화면 마스크 한 장(강조 구멍은 터치 통과)과 대사창으로 구성한다.

**Tech Stack:** Unity 6000.3.28f1, URP 2D, uGUI, NUnit / Unity Test Framework, Input System

**Spec:** `Docs/superpowers/specs/2026-12-01-tutorial-battle-design.md`

## Global Constraints

- `Assets/Scripts/Core/`에는 `using UnityEngine;`, `using UnityEditor;`를 쓰지 않는다. (`ThrowingWorld.Core`는 `noEngineReferences`)
- 새 `.cs` 파일의 `.meta`는 직접 만들지 않는다. Unity가 생성한 `.meta`를 커밋에 포함한다.
- `.unity`, `.prefab`, `.asset`, `.mat`, `.anim`, `.controller`의 YAML을 직접 쓰지 않는다. 에셋은 Editor API로만 만든다.
- 기존 에셋 재변환은 삭제 후 재생성하지 않고 내용만 갱신한다. (GUID 보존)
- CSV 컬럼명은 `snake_case`, C# 이름은 `PascalCase`/`camelCase`. 기존 CSV 판독은 `CsvFileReader`, `CsvTableLayout`을 쓴다.
- 테스트 어셈블리(`ThrowingWorld.EditMode.Tests`, `ThrowingWorld.PlayMode.Tests`)는 `InternalsVisibleTo`가 없으므로, 테스트가 호출하는 API는 `public`이다.
- 튜토리얼 수치(플레이어 HP 50 / 스태미나 10 / 초당 회복 5, 고블린 HP 20, 녹슨 단검 쿨타임 4초, 시작 쿨타임 0, 발사 0.3초, 승리 후 대기 1.5초)는 원본 CSV·에셋을 바꾸지 않고 `Tutorial.csv`에만 둔다.
- 정지는 `Time.timeScale = 0`이다. `BattleManager.SetPaused`는 스킬 입력까지 막으므로 쓰지 않는다.
- 튜토리얼 Canvas `sortingOrder`는 200이다. (기존 최대 150)
- Unity 검증 명령 (배치 모드, 에디터가 이 프로젝트를 열고 있으면 실패하므로 닫고 실행):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testFilter "<필터>" -testResults "$env:TEMP\tutorial-edit.xml" -logFile "$env:TEMP\tutorial-edit.log"
```

PlayMode는 `-testPlatform PlayMode`, 결과 파일 이름만 바꾼다. 에디터가 열려 있으면 Test Runner 창에서 같은 필터로 실행해도 된다. 결과는 `Select-String -Path $env:TEMP\tutorial-edit.xml -Pattern 'result="(Passed|Failed)"' | Select-Object -First 1`로 확인한다.

## Review Focus

- 두 번째 정지 직전에 `stamina_ready`가 `enemy_hit`보다 먼저 오거나 나중에 와도 한 번만 넘어가야 한다. (Task 1)
- 이전 단계에서 온 신호가 다음 단계를 미리 충족하면 안 된다. 예: 단계 2에서 온 `stamina_ready`가 단계 3에 남지 않는다. (Task 1)
- 단계 진입 직후 이미 만족된 상태(스태미나가 이미 충분)에서 신호가 오지 않아도 진행돼야 한다. (Task 5)
- 대상 UI를 찾지 못하거나 데이터가 잘못돼도 `timeScale`이 0으로 남거나 마스크가 화면을 잠그면 안 된다. (Task 5, Task 7)
- 키보드·게임패드 Submit이나 구멍 밖 터치로 안내하지 않은 버튼이 눌리면 안 된다. (Task 5)
- 일반 전투(`Initialize` 경로)의 쿨타임, AI, 스킬 버튼 배치는 그대로여야 한다. (Task 2, Task 3, Task 4)

---

## File Structure

| 파일 | 책임 |
|---|---|
| `Assets/Scripts/Core/TutorialStep.cs` (신규) | 단계 데이터, 신호, 요구 조건, 문자열 파서 |
| `Assets/Scripts/Core/TutorialRunner.cs` (신규) | 단계 순서 실행, 신호로 완료 판정 |
| `Assets/Scripts/Core/SkillManager.cs` (수정) | 시작 쿨타임 0 선택 사항 |
| `Assets/Scripts/Unity/TutorialData.cs` (신규) | 변환된 설정·단계의 ScriptableObject |
| `Assets/Scripts/Unity/TutorialTargets.cs` (신규) | 강조 대상 ID ↔ `RectTransform` 등록 |
| `Assets/Scripts/Unity/TutorialBattleOptions.cs` (신규) | 튜토리얼 전용 전투 시작 값 |
| `Assets/Scripts/Unity/BattleSessionInitializer.cs`, `BattleManager.cs` (수정) | 튜토리얼 시작 경로, AI 끄기, 지정 발사 |
| `Assets/Scripts/Unity/UIManager.cs`, `CharacterSkillUI.cs`, `BattleSkillButton.cs`, `CombatantResourceUI.cs` (수정) | 빈 칸 표시, 스킬 요청 신호, 대상 등록 |
| `Assets/Scripts/Unity/EquipmentSelectionView.cs`, `RewardSelectionView.cs` (수정) | 상호작용 신호, 대상 등록, 넘기기 제어 |
| `Assets/Scripts/Unity/TutorialMaskGraphic.cs`, `TutorialOverlay.cs` (신규) | 마스크와 대사창 |
| `Assets/Scripts/Unity/TutorialRewardPopup.cs` (신규) | 튜토리얼용 보상 화면 |
| `Assets/Scripts/Unity/TutorialBattleController.cs` (신규) | runner와 전투·보상·오버레이 연결 |
| `Assets/Scripts/Editor/TutorialCsvReader.cs`, `TutorialDataImporter.cs`, `TutorialBattleTestSetup.cs` (신규) | CSV 변환, 테스트 실행 메뉴 |
| `Assets/Data/Tutorial.csv` (신규) | 설정과 단계 원본 |
| `Assets/Tests/EditMode/TutorialRunnerTests.cs`, `TutorialCsvTests.cs` (신규), `SkillManagerTests.cs` (수정) | EditMode 테스트 |
| `Assets/Tests/PlayMode/TutorialBattleTests.cs` (신규) | PlayMode 테스트 |

---

### Task 1: 단계 모델과 진행기 (Core)

**Files:**
- Create: `Assets/Scripts/Core/TutorialStep.cs`, `Assets/Scripts/Core/TutorialRunner.cs`
- Test: `Assets/Tests/EditMode/TutorialRunnerTests.cs`

**Interfaces:**
- Produces (모두 `namespace ThrowingWorld.Core`):
  - `enum TutorialSignalKind { Tap, SkillUsed, EnemyHit, StaminaReady, BattleWon, RewardCardChosen, EquipSlotChosen, EquipConfirmed, RewardClaimed }`
  - `enum TutorialTimeMode { Keep, Pause, Run }`, `enum TutorialEntryAction { None, FireEnemy, ShowReward }`
  - `readonly struct TutorialSignal { TutorialSignal(TutorialSignalKind kind, string arg = ""); Kind; Arg }`
  - `readonly struct TutorialRequirement { TutorialRequirement(TutorialSignalKind kind, string arg); Kind; Arg; bool Matches(TutorialSignal s) }` — `Arg`가 비어 있으면 모든 인자를 허용한다.
  - `sealed class TutorialStep { string Id; int Order; string Speaker; string PortraitId; string Text; TutorialTimeMode Time; string TargetId; IReadOnlyList<TutorialRequirement> Completion; TutorialEntryAction Action; float ActionDelaySec }` — 생성자는 이 순서의 모든 값을 받는다.
  - `static class TutorialStepParser { TutorialTimeMode ParseTime(string); TutorialRequirement[] ParseCompletion(string); TutorialEntryAction ParseAction(string) }` — 잘못된 값은 `FormatException`. 값은 소문자 `keep|pause|run`, `none|fire_enemy|show_reward`, 완료는 `tap`, `skill_used:N`, `enemy_hit`, `stamina_ready`, `battle_won`, `reward_card_chosen`, `equip_slot_chosen:N`, `equip_confirmed`, `reward_claimed`를 `+`로 이은 형태. `N`은 1~5.
  - `sealed class TutorialRunner { TutorialRunner(IReadOnlyList<TutorialStep> steps); TutorialStep Current; bool IsCompleted; event Action<TutorialStep> StepEntered; event Action Completed; void Start(); bool Notify(TutorialSignal signal); void Abort(); }`

- [ ] **Step 1: 실패하는 테스트 작성** — `TutorialRunnerTests`
  - `StartEntersTheFirstStepAndRaisesStepEntered`
  - `TapAdvancesAndMismatchedKindOrArgIsIgnored`: 단계가 `skill_used:1`이면 `SkillUsed "2"`, `Tap` 통과 후 `Current.Id` 불변, `SkillUsed "1"` 후 다음 단계.
  - `CompoundCompletionNeedsBothSignalsInEitherOrder`: `enemy_hit+stamina_ready`를 `(EnemyHit, StaminaReady)`와 `(StaminaReady, EnemyHit)` 두 순서로 `TestCase`. 첫 신호 뒤에는 `Current` 유지, 두 번째 신호 뒤에 다음 단계. 같은 신호를 두 번 보내도 나머지가 필요하다.
  - `SignalsFromEarlierStepsDoNotPreSatisfyTheNextStep`: 단계 A(`tap`) 중 `StaminaReady`를 보내고, 단계 B(`stamina_ready`)로 넘어간 뒤에도 `Current`가 B다.
  - `NotifyInsideStepEnteredAppliesToTheNewStep`: `StepEntered` 핸들러에서 `Notify(StaminaReady)`를 호출하면 그 단계(`stamina_ready`)가 같은 호출 안에서 완료되고 다음 단계로 진행된다.
  - `CompletedFiresOnceAfterTheLastStepAndLaterSignalsAreIgnored`; `NotifyBeforeStartIsIgnored`
  - `AbortStopsWithoutRaisingCompleted`: `Current`가 null, `IsCompleted`는 false, 이후 `Notify`는 false.
  - `ConstructorRejectsEmptyOrNonAscendingOrder`: `ArgumentException`.
  - `ParserAcceptsAllDocumentedValuesAndRejectsUnknown`: `skill_used:2`, `enemy_hit+stamina_ready`, `fire_enemy`는 통과. `skill_used`(인자 없음), `skill_used:9`, `jump`, `tap+`, 빈 문자열은 `FormatException`. 빈 `entry_action`은 `None`으로 허용한다.

- [ ] **Step 2: 실행해 실패 확인** — `-testFilter "ThrowingWorld.Tests.TutorialRunnerTests"`. Expected: 컴파일 오류(타입 없음)로 FAIL.

- [ ] **Step 3: 구현** — 위 타입을 `TutorialStep.cs`, `TutorialRunner.cs`에 만든다. `Notify`는 현재 단계의 미충족 요구 조건 중 일치하는 것을 하나 충족 처리하고, 모두 충족되면 다음 단계로 진행한다. 다음 단계의 `Current`를 먼저 설정한 뒤 `StepEntered`를 호출하고, 단계 진입 시 충족 상태를 초기화한다. 반환값은 신호가 요구 조건 하나를 충족시켰는지 여부다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 명령. Expected: 모두 Passed.

- [ ] **Step 5: Commit**

```powershell
git add Assets/Scripts/Core/TutorialStep.cs Assets/Scripts/Core/TutorialStep.cs.meta Assets/Scripts/Core/TutorialRunner.cs Assets/Scripts/Core/TutorialRunner.cs.meta Assets/Tests/EditMode/TutorialRunnerTests.cs Assets/Tests/EditMode/TutorialRunnerTests.cs.meta
git commit -m "feat: 튜토리얼 단계 모델과 진행기 추가"
```

---

### Task 2: 시작 쿨타임 0 선택 사항 (Core)

**Files:**
- Modify: `Assets/Scripts/Core/SkillManager.cs:63-70` (생성자), `:39-51` (`Slot`)
- Test: `Assets/Tests/EditMode/SkillManagerTests.cs`

**Interfaces:**
- Produces: `public SkillManager(Combatant owner, IReadOnlyList<SkillSlotSettings> settings, bool startReady = false)` — `startReady`가 true면 모든 슬롯의 `RemainingCooldown`이 0으로 시작한다. 사용 후 쿨타임은 기존대로 `MaxCooldownSec`로 돌아간다.

- [ ] **Step 1: 실패하는 테스트 작성** — `SkillManagerTests`에 추가
  - `StartReadySlotsAreInputReadyAtOnceAndCooldownStartsAfterUse`: 소유자 스태미나 10, 슬롯 `(10f, 4f)`, `startReady: true`. `GetRemainingCooldown(1) == 0`; `StartBattle(1)` 후 `IsInputReady(1)` true; `TryUseSkill(1, 2) == Success`; `GetRemainingCooldown(1) == 4f`.
  - `DefaultConstructorStillStartsOnFullCooldown`: 같은 설정에 인자 생략 → `GetRemainingCooldown(1) == 4f`, `IsInputReady(1)`은 `StartBattle` 후에도 false.

- [ ] **Step 2: 실행해 실패 확인** — `-testFilter "ThrowingWorld.Tests.SkillManagerTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: 구현** — `Slot` 생성자에 `bool ready` 인자를 추가해 `RemainingCooldown = ready ? 0f : settings.MaxCooldownSec`. `SkillManager` 생성자가 이를 전달한다. 기존 호출부는 수정하지 않는다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터 전체 Passed (기존 테스트 포함).

- [ ] **Step 5: Commit**

```powershell
git add Assets/Scripts/Core/SkillManager.cs Assets/Tests/EditMode/SkillManagerTests.cs
git commit -m "feat: SkillManager에 시작 쿨타임 0 옵션 추가"
```

---

### Task 3: 튜토리얼 CSV, 변환 도구, 데이터 에셋

**Files:**
- Create: `Assets/Data/Tutorial.csv`, `Assets/Scripts/Unity/TutorialData.cs`, `Assets/Scripts/Editor/TutorialCsvReader.cs`, `Assets/Scripts/Editor/TutorialDataImporter.cs`
- Test: `Assets/Tests/EditMode/TutorialCsvTests.cs`

**Interfaces:**
- Consumes: Task 1의 `TutorialStep`, `TutorialStepParser`, `TutorialTimeMode`, `TutorialEntryAction`.
- Produces:
  - `[Serializable] sealed class TutorialBattleConfig` (Unity): `CharacterId, MonsterId (string); MonsterLevel, CharacterMaxHp, CharacterMaxStamina, MonsterMaxHp, SlotCount (int); CharacterStaminaRecoveryPerSec, Slot1CooldownSec (float); Slot1SkillId, Slot2SkillId, MonsterSkillId, RewardSkillId (string)` — 프로퍼티는 읽기 전용, 생성자가 모두 받는다.
  - `sealed class TutorialData : ScriptableObject` (Unity): `TutorialBattleConfig Battle; IReadOnlyList<TutorialStep> CreateSteps(); static TutorialData Load()` (`Resources.Load<TutorialData>("TutorialData")`); 에디터 전용 `SetImportedData(TutorialBattleConfig battle, TutorialStepRecord[] steps)`. 직렬화용 `[Serializable] TutorialStepRecord`는 문자열 필드로 CSV 값을 그대로 보관하고 `CreateSteps()`가 `TutorialStepParser`로 변환한다.
  - `static class TutorialCsvReader` (Editor, public): `(TutorialBattleConfig Battle, TutorialStepRecord[] Steps) ReadFile(string path)`, `Parse(string text)`.
  - `static class TutorialDataImporter` (Editor, public): `const string CsvPath = "Assets/Data/Tutorial.csv"`, `const string AssetPath = "Assets/Resources/TutorialData.asset"`, 메뉴 `Tools/Throwing World/Import Tutorial CSV`, `ImportFiles(string csvPath, string assetPath)`.

**CSV 형식** (`Gold.csv`와 같은 3줄 머리글: 표 이름 줄, 컬럼 줄, 타입 줄. 두 표는 한 빈 컬럼으로 구분):
- `tutorial_battle` (레코드 1개): `character_id,monster_id,monster_level,character_max_hp,character_max_stamina,character_stamina_recovery_per_sec,monster_max_hp,slot_1_skill_id,slot_1_cooldown_sec,slot_2_skill_id,slot_count,monster_skill_id,reward_skill_id` (타입 `string,string,int,int,int,float,int,string,float,string,int,string,string`). 값: `pc_hero,mon_gob_default,1,50,10,5,20,SK_RUSTYDAGGER,4,SK_FRYINGPAN,3,SK_RUSTYSWORD,SK_OLDCLUB`
- `tutorial_step`: `step_id,step_order,speaker,portrait_id,text,time_mode,target_id,completion,entry_action,entry_arg,entry_delay_sec` (타입 `string,int,string,string,string,string,string,string,string,string,float`). 스펙 5장의 10단계를 그대로 담는다.

| step_id | order | time_mode | target_id | completion | entry_action / delay |
|---|---|---|---|---|---|
| explain_stamina | 1 | pause | player_stamina | tap | |
| press_slot_1 | 2 | pause | skill_slot_1 | skill_used:1 | |
| enemy_turn | 3 | run | | enemy_hit+stamina_ready | fire_enemy / 0.3 |
| explain_cooldown | 4 | pause | player_stamina | tap | |
| press_slot_2 | 5 | pause | skill_slot_2 | skill_used:2 | |
| finish_battle | 6 | run | | battle_won | |
| pick_weapon | 7 | keep | reward_card_1 | reward_card_chosen | show_reward / 1.5 |
| pick_slot | 8 | keep | equip_main_3 | equip_slot_chosen:3 | |
| confirm_equip | 9 | keep | equip_confirm | equip_confirmed | |
| claim | 10 | keep | reward_claim | reward_claimed | |

화자는 `고블린 사냥꾼` 등 임시 이름, `portrait_id`는 비워 두어도 되며, 대사는 단계 2·5·7~10에 조작 안내, 단계 1·4에 스태미나·쿨타임 설명 임시 문장을 쓴다. 단계 3·6의 대사는 비운다.

- [ ] **Step 1: 실패하는 테스트 작성** — `TutorialCsvTests` (`GoldTests`의 `Header + row` 방식으로 최소 CSV 문자열을 만든다)
  - `RepositoryCsvParsesTenStepsInAscendingOrderAndConfigValues`: `TutorialCsvReader.ReadFile("Assets/Data/Tutorial.csv")` → 단계 10개, 첫 `step_id == "explain_stamina"`, 마지막 `reward_claimed`, `Battle.MonsterMaxHp == 20`, `Battle.Slot1CooldownSec == 4f`, `Battle.CharacterStaminaRecoveryPerSec == 5f`, `Battle.RewardSkillId == "SK_OLDCLUB"`, `Battle.SlotCount == 3`. 각 단계가 `TutorialStepParser`를 통과한다.
  - `InvalidRecordsAreRejectedWithDiagnostics` (`TestCase`, `Assert.Throws<FormatException>`와 `Does.Contain`): 표 누락(`tutorial_step`), `tutorial_battle` 레코드 0개/2개, 중복 `step_id`, 중복·내림차순 `step_order`, 알 수 없는 `time_mode`, 잘못된 `completion`, 알 수 없는 `target_id`(허용: `player_stamina, skill_slot_1..3, reward_card_1, equip_main_1..5, equip_confirm, reward_claim`과 빈 값), 음수·0 수치(HP, 스태미나, 쿨타임 음수, 지연 음수), `slot_count < 2`, 마지막 단계가 `reward_claimed`로 끝나지 않음.
  - `ImportCreatesTheAssetOnceAndReimportKeepsItsGuid`: 임시 CSV와 `Assets/Tests/TutorialTemp/` 아래 임시 에셋 경로로 `ImportFiles`를 두 번 호출 → GUID가 같고 `TutorialData.CreateSteps().Count`가 일치. 두 번째 호출 전에 CSV 값을 바꿔 갱신 반영도 확인. 테스트 종료 시 임시 폴더를 `AssetDatabase.DeleteAsset`으로 정리한다.
  - `FailedImportLeavesTheExistingAssetUntouched`: 정상 import 후 잘못된 CSV로 `ImportFiles` → `FormatException`, 에셋 내용 불변.

- [ ] **Step 2: 실행해 실패 확인** — `-testFilter "ThrowingWorld.Tests.TutorialCsvTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: `TutorialData.cs`, `TutorialCsvReader.cs`, `TutorialDataImporter.cs`, `Tutorial.csv` 구현** — 판독은 `GoldCsvReader`의 구조(`CsvTableLayout.FindTable/ValidateTable/ValidateRow/HasRecord`)를 따른다. 검증 실패는 에셋을 건드리기 전에 예외로 끝낸다. 에셋은 `AssetDatabase.LoadMainAssetAtPath`로 찾아 있으면 `SetImportedData`로 갱신(`EditorUtility.SetDirty`, `SaveAssetIfDirty`), 없을 때만 `CreateAsset`한다. CSV 인코딩은 `CsvFileReader.ReadText`(UTF-8 우선, CP949 대체)에 맡기고, 새 CSV는 UTF-8로 저장한다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터 전체 Passed.

- [ ] **Step 5: 변환 실행** — Unity 에디터에서 `Tools/Throwing World/Import Tutorial CSV`를 실행하거나 `-executeMethod ThrowingWorld.Editor.TutorialDataImporter.Import`로 배치 실행. Expected: `Assets/Resources/TutorialData.asset` 생성, 콘솔에 가져온 단계 수 로그.

- [ ] **Step 6: Commit** — 새 `.cs`, `Tutorial.csv`, `TutorialData.asset`과 각각의 `.meta`, 테스트 파일.

```powershell
git add Assets/Data/Tutorial.csv Assets/Data/Tutorial.csv.meta Assets/Resources/TutorialData.asset Assets/Resources/TutorialData.asset.meta Assets/Scripts/Unity/TutorialData.cs Assets/Scripts/Unity/TutorialData.cs.meta Assets/Scripts/Editor/TutorialCsvReader.cs Assets/Scripts/Editor/TutorialCsvReader.cs.meta Assets/Scripts/Editor/TutorialDataImporter.cs Assets/Scripts/Editor/TutorialDataImporter.cs.meta Assets/Tests/EditMode/TutorialCsvTests.cs Assets/Tests/EditMode/TutorialCsvTests.cs.meta
git commit -m "feat: 튜토리얼 CSV 변환 도구와 데이터 에셋 추가"
```

---

### Task 4: 튜토리얼 전투 시작 경로와 빈 슬롯 표시 (Unity)

**Files:**
- Create: `Assets/Scripts/Unity/TutorialBattleOptions.cs`
- Modify: `Assets/Scripts/Unity/BattleSessionInitializer.cs:153-160,225-282`, `Assets/Scripts/Unity/BattleManager.cs:210-221`, `Assets/Scripts/Unity/UIManager.cs:46-66`, `Assets/Scripts/Unity/CharacterSkillUI.cs:19-74`
- Test: `Assets/Tests/PlayMode/TutorialBattleTests.cs`

**Interfaces:**
- Consumes: Task 2의 `SkillManager(owner, settings, startReady)`.
- Produces:
  - `public sealed class TutorialBattleOptions { CharacterData Hero; string MonsterId; int MonsterLevel; float MonsterMaxHp; SkillDefinition[] Loadout; int DisplaySlotCount; ProjectileCatalog Projectiles; }` — 객체 초기자로 채우는 단순 클래스.
  - `public void BattleSessionInitializer.InitializeTutorial(TutorialBattleOptions options, Action<BattleManager, bool, float> onResult)` — `catalog.FindCharacter(options.Hero.CharacterId)`, 레벨은 `options.MonsterLevel`로 찾되 `catalog.LoadMonster` 결과의 `MaxHp`만 `options.MonsterMaxHp`로 바꾼 `MonsterData`를 쓴다. 플레이어·몬스터의 `SkillManager`는 `startReady: true`. `Manager.Result += onResult`, 몬스터 AI는 꺼진 상태로 시작한다.
  - `public void BattleManager.SetMonsterAiEnabled(bool enabled)` — false면 `TickFixed`에서 `decisions.Tick`을 호출하지 않는다. 기본 true.
  - `public bool BattleManager.TryFireMonsterSkill(string skillId)` — `monsterSlots`에서 `Skill.Id == skillId`인 슬롯을 찾아 기존 `TryUseMonsterSlot(index)` 경로로 발사하고 성공 여부를 반환한다. 없는 ID는 false.
  - `public event Action<int, SkillUseResult> UIManager.SkillRequested` — `RequestSkillUse`가 결과를 얻은 직후 호출.
  - `UIManager.Bind(..., int displaySlots = 0)`, `CharacterSkillUI.Bind(..., int displaySlots = 0)` — `displaySlots`가 `definitions.Length`보다 크면 남는 칸에 누를 수 없는 빈 칸 오브젝트(`Image`, `raycastTarget = false`, 이름 `EmptySlot`)를 같은 간격으로 만든다. 0이면 기존과 같다. `Unbind`가 빈 칸도 제거한다.

- [ ] **Step 1: 실패하는 테스트 작성** — `TutorialBattleTests` (`BattleSkillUITests`처럼 `SceneManager.LoadSceneAsync("Battle")` 후 `BattleSessionInitializer`·`UIManager`를 찾는다. 스킬은 `Resources.Load<RewardCatalog>("RewardCatalog").startingLoadout.Catalog`에서 `SK_RUSTYDAGGER`, `SK_FRYINGPAN`을 찾고, 단검은 `new SkillDefinition(id, name, 10, 10, 3, 4f, 10f, projectileId)`로 쿨타임 4초 복제본을 만든다. 영웅은 `new CharacterData("pc_hero", 50, 50, 10, 5)`.)
  - `TutorialSessionAppliesOverridesAndStartsCooldownReady`: `Character.State.MaxStamina == 10`, `StaminaRegenPerSec == 5`, `Monster.State.MaxHp == 20`, `CharacterSkills.GetRemainingCooldown(1) == 0`, `GetRemainingCooldown(2) == 0`, 슬롯 수 2.
  - `MonsterNeverActsOnItsOwnWhileAiIsOff`: 3초 실시간 대기 후 활성 `BattleProjectile`이 0개.
  - `TryFireMonsterSkillLaunchesTheRustySwordOnceAndHitsTheHero`: 발사 직후 true; `UIManager`가 아닌 `session.Events.ProjectileHit`을 구독해 2초 안에 대상이 영웅인 호출이 오고, 영웅 HP가 `40`이 된다. 없는 ID `"SK_NONE"`은 false.
  - `ThreeDisplaySlotsShowTwoButtonsAndOneEmptyFrame`: 스킬 그룹 자식 3개, `BattleSkillButton`은 2개, 세 번째 자식 이름이 `EmptySlot`이고 `Image.raycastTarget`이 false. `Events.EndBattle()` 후 자식이 모두 사라진다.
  - `SkillRequestedReportsSlotAndResult`: `ui.RequestSkillUse(1)` → 이벤트 인자 `(1, Success)`.
  - `NormalInitializeKeepsAiOnFullCooldownAndThreeButtons`: `session.Initialize("pc_hero", new CharacterStatLevels(1,1,1), null, "mon_gob_default", 1)` → 버튼 수는 로드아웃 슬롯 수와 같고, `GetRemainingCooldown(1) > 0`.

- [ ] **Step 2: 실행해 실패 확인** — `-testPlatform PlayMode -testFilter "ThrowingWorld.Tests.TutorialBattleTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: 구현** — `StartSession`에 `TutorialBattleOptions tutorial = null`을 추가하고, `catalog.LoadMonster` 직후 `tutorial != null`이면 `new MonsterData(m.MonsterId, m.PatternId, tutorial.MonsterMaxHp, m.MaxStamina, m.StaminaRegenPerSec)`로 바꾼다. 두 `SkillManager` 생성에 `startReady: tutorial != null`을 전달하고, `skillUI.Bind`에 `tutorial?.DisplaySlotCount ?? 0`을 전달한다. `onPrepared`에서 `manager.SetMonsterAiEnabled(false)`와 `Result` 구독을 처리한다. 기존 `InitializeTestBattle` 등 다른 경로의 동작은 바꾸지 않는다. 몬스터 슬롯 검색은 `monsterSlots` 배열의 `Skill.Id` 비교다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터. 이어서 기존 전투 UI·투사체 회귀를 확인한다: `-testFilter "ThrowingWorld.Tests.BattleSkillUITests"`와 `-testFilter "ThrowingWorld.Tests.BattleProjectileTests"`. Expected: 모두 Passed.

- [ ] **Step 5: Commit**

```powershell
git add Assets/Scripts/Unity/TutorialBattleOptions.cs Assets/Scripts/Unity/TutorialBattleOptions.cs.meta Assets/Scripts/Unity/BattleSessionInitializer.cs Assets/Scripts/Unity/BattleManager.cs Assets/Scripts/Unity/UIManager.cs Assets/Scripts/Unity/CharacterSkillUI.cs Assets/Tests/PlayMode/TutorialBattleTests.cs Assets/Tests/PlayMode/TutorialBattleTests.cs.meta
git commit -m "feat: 튜토리얼 전투 시작 경로와 빈 슬롯 표시 추가"
```

---

### Task 5: 강조 대상 등록, 마스크, 대사 오버레이 (Unity)

**Files:**
- Create: `Assets/Scripts/Unity/TutorialTargets.cs`, `Assets/Scripts/Unity/TutorialMaskGraphic.cs`, `Assets/Scripts/Unity/TutorialOverlay.cs`
- Modify: `Assets/Scripts/Unity/BattleSkillButton.cs` (`Bind`/`Unbind`), `Assets/Scripts/Unity/CombatantResourceUI.cs` (`Bind`)
- Test: `Assets/Tests/PlayMode/TutorialBattleTests.cs` (추가)

**Interfaces:**
- Consumes: Task 4의 스킬 버튼 생성 경로 (`BattleSkillButton.Bind(int id, ...)`).
- Produces:
  - `public static class TutorialTargets { void Register(string id, RectTransform rect); void Unregister(string id, RectTransform rect); bool TryGet(string id, out RectTransform rect); void Clear(); }` — 같은 ID는 마지막 등록이 우선이고, 파괴된 `RectTransform`(Unity null)은 `TryGet`이 false로 처리한다. 등록 ID는 `skill_slot_1..N`(버튼 `Bind`/`Unbind`), 스태미나 영역은 `player_stamina`이다. `player_stamina`는 영웅 쪽 `CombatantResourceUI`만 등록해야 하므로, `CombatantResourceUI`에 `[SerializeField] private string targetId;`를 추가하고 값이 비어 있지 않을 때만 `Bind`에서 `staminaFill`의 부모(스태미나 막대 영역)를 등록한다. 값은 Task 7의 Editor 설정이 영웅 쪽 인스턴스에 `player_stamina`로 넣는다.
  - `public sealed class TutorialMaskGraphic : MaskableGraphic, ICanvasRaycastFilter { void SetHole(Rect? holeInLocalSpace); bool BlocksInput { get; set; } }` — 구멍을 제외한 영역을 사각형 4개로 그린다. `BlocksInput`이 true면 구멍 밖(구멍이 없으면 전체)은 터치를 막고 구멍 안은 통과시킨다. false면 모두 통과. 순수 판정은 `public static bool TutorialMaskGraphic.IsBlocked(Rect area, Rect? hole, Vector2 localPoint)`로 분리한다.
  - `public sealed class TutorialOverlay : MonoBehaviour` — 런타임에 Canvas(`sortingOrder = 200`, `ScaleWithScreenSize 1920×1080`)를 만든다. 대사창과 일러스트(`SafeAreaFitter` 적용), 마스크를 가진다.
    - `void Show(TutorialStep step, RectTransform target)` — `dim = (step.Text 또는 target 있음)`이면 마스크를 어둡게(알파 0.65), 아니면 투명한 입력 차단막. 대사가 없으면 대사창을 숨긴다. 일러스트 스프라이트는 `Resources.Load<Sprite>("TutorialPortraits/" + portraitId)`이고 없으면 화자별 단색 블록을 보인다. 대사창은 대상의 중심이 화면 아래쪽 절반이면 위쪽에, 아니면 아래쪽에 둔다.
    - `void Hide()`, `event Action TapAdvanced` — 타이핑 중 터치는 문장을 모두 표시하고 다음 터치에 `TapAdvanced`를 호출한다. 타이핑은 `Time.unscaledDeltaTime`로 진행한다. `tap` 요구 단계에서만 터치를 받는다(`Show`의 `step.Completion`이 `Tap`을 포함할 때).
    - 활성 중에는 `EventSystem.current.sendNavigationEvents = false`로 두고 `Hide`/파괴 때 이전 값으로 복원한다.
    - 대상 `RectTransform`을 매 프레임 화면 좌표로 환산해 구멍을 갱신한다.

- [ ] **Step 1: 실패하는 테스트 작성**
  - `MaskBlocksOutsideTheHoleAndPassesInside` (`TutorialMaskGraphic.IsBlocked`): 영역 `(0,0,100,100)`, 구멍 `(20,20,30,30)` → 구멍 밖 점 `(5,5)` true, 안 점 `(30,30)` false, 구멍이 null이면 `(30,30)`도 true. 경계값은 구멍 포함 안쪽 `(20,20)` false, 바깥쪽 `(19.9,20)` true.
  - `TargetRegistryPrefersLatestAndIgnoresDestroyed`: 같은 ID를 두 번 등록하면 두 번째가 반환되고, `Destroy` 후(한 프레임 뒤) `TryGet`이 false.
  - `BattleBindingRegistersSkillSlotsAndPlayerStamina`: Task 4와 같은 방식으로 튜토리얼 전투 시작 후 `TutorialTargets.TryGet("skill_slot_1")`, `"skill_slot_2"`가 true이고 `"skill_slot_3"`은 false. `player_stamina`는 Task 7에서 씬 설정을 하므로 이 테스트에서는 `CombatantResourceUI`에 `targetId`를 리플렉션이 아닌 `SetTargetId(string)` 공개 메서드로 지정해 검증한다.
  - `OverlayDimsOnlyWhenThereIsTextOrTargetAndHidesTheBoxWithoutText`: 대사 없는 `Run` 단계 → 마스크 알파 0, `BlocksInput` true, 대사창 비활성. 대사 있는 `Pause` 단계 → 알파 0.65, 대사창 활성.
  - `TypingFinishesOnFirstTapAndAdvancesOnSecondTapWhileTimeScaleIsZero`: `Time.timeScale = 0`에서 긴 문장 `Show` → 한 프레임 뒤 일부만 표시, 첫 터치 호출(`overlay.SimulateTapForTest()` 공개 메서드) 후 전체 표시·`TapAdvanced` 미호출, 두 번째 호출 후 `TapAdvanced` 1회. 테스트 종료 시 `timeScale`을 1로 복원한다.
  - `NavigationEventsAreDisabledWhileShownAndRestoredOnHide`: `EventSystem.current.sendNavigationEvents`가 `Show` 후 false, `Hide` 후 원래 값.

- [ ] **Step 2: 실행해 실패 확인** — `-testPlatform PlayMode -testFilter "ThrowingWorld.Tests.TutorialBattleTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: 구현** — 위 인터페이스대로 만든다. `TutorialMaskGraphic`은 `OnPopulateMesh`에서 구멍 주위 4개 쿼드를 그리고, `IsRaycastLocationValid`가 `RectTransformUtility.ScreenPointToLocalPointInRectangle`로 로컬 좌표를 구해 `IsBlocked`에 위임한다. `BattleSkillButton.Bind`는 `TutorialTargets.Register("skill_slot_" + id, (RectTransform)transform)`, `Unbind`는 `Unregister`를 호출한다. 테스트 전용 `SimulateTapForTest`, `CombatantResourceUI.SetTargetId`는 `public`으로 둔다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터와 `BattleSkillUITests` 회귀. Expected: 모두 Passed.

- [ ] **Step 5: Commit**

```powershell
git add Assets/Scripts/Unity/TutorialTargets.cs Assets/Scripts/Unity/TutorialTargets.cs.meta Assets/Scripts/Unity/TutorialMaskGraphic.cs Assets/Scripts/Unity/TutorialMaskGraphic.cs.meta Assets/Scripts/Unity/TutorialOverlay.cs Assets/Scripts/Unity/TutorialOverlay.cs.meta Assets/Scripts/Unity/BattleSkillButton.cs Assets/Scripts/Unity/CombatantResourceUI.cs Assets/Tests/PlayMode/TutorialBattleTests.cs
git commit -m "feat: 튜토리얼 강조 대상 등록과 마스크·대사 오버레이 추가"
```

---

### Task 6: 보상·장착 화면의 신호, 대상 등록, 튜토리얼 보상 팝업 (Unity)

**Files:**
- Create: `Assets/Scripts/Unity/TutorialRewardPopup.cs`
- Modify: `Assets/Scripts/Unity/EquipmentSelectionView.cs:143-201,103-115`, `Assets/Scripts/Unity/RewardSelectionView.cs:24-79,106-177`
- Test: `Assets/Tests/PlayMode/TutorialBattleTests.cs` (추가)

**Interfaces:**
- Consumes: Task 5의 `TutorialTargets`. 기존 `RewardSession` internal 생성자 `RewardSession(RewardCatalog, RewardRun snapshot, Func<RewardRun,bool> saveCheckpoint, int maxGold)`.
- Produces:
  - `public enum RewardInteraction { CardChosen, SlotChosen, EquipConfirmed, Claimed }`
  - `EquipmentSelectionView`: `public event Action<RewardInteraction, int> Interacted;`와 `protected void RaiseInteraction(RewardInteraction kind, int arg)`. 메인 칸을 누르면(`SlotTile`의 `tall` 칸) `SlotChosen`(인자 = 1부터 센 칸 번호), `장착하기` 클릭은 `EquipConfirmed`. 대상 등록: 메인 칸 `equip_main_{n}`, 확인 버튼 `equip_confirm`. 화면을 다시 그릴 때마다 새 `RectTransform`으로 등록한다.
  - `RewardSelectionView`: 카드 선택 시 `CardChosen`(인자 = 카드 순번 1~), `수령 완료` 클릭 시 `Claimed`. 카드는 `reward_card_{n}`, 수령 버튼은 `reward_claim`으로 등록한다. 신호는 해당 동작을 적용한 직후(저장 성공 후)에 낸다. `protected virtual bool AllowSkip => true;` — false면 `넘기기` 버튼(`DrawExitButton`)을 그리지 않는다. 기존 `RunRewardPopup`, `RewardPopup`의 동작은 바뀌지 않는다.
  - `public sealed class TutorialRewardPopup : RewardSelectionView` — `AllowSkip => false`, 제목은 `DrawBanner(catalog, "튜토리얼 보상\n무기를 장착해 보세요", 44)`.
  - `public static RewardSession TutorialRewardPopup.CreateSession(RewardCatalog catalog, string rewardSkillId, string mainSkillId1, string mainSkillId2)` — 디스크에 쓰지 않는 세션: `RewardRun { mainSlots = 3, subSlots = RunSkillData.DefaultSubSlots, capacity = 3, weapons = [main1, main2], gold = 0, hp = 1 }`와 `pending = new NodeReward { node = "tutorial", sequenceType = "battle_normal", floor = 1, goldTaken = true, gold = 0, groups = [ new RewardGroup { rule = "tutorial", choices = [rewardSkillId] } ] }`, 저장 콜백은 `_ => true`, `maxGold`는 0.

- [ ] **Step 1: 실패하는 테스트 작성** — 테스트용 빈 `Canvas`에 `TutorialRewardPopup`을 붙여 `popup.Open(session, catalog, () => {})`.
  - `PopupShowsOneCardNoGoldCardAndNoSkipButton`: `TutorialTargets.TryGet("reward_card_1")` true, `reward_card_2` false, 화면에 `넘기기` 텍스트가 없고 `골드` 카드가 없다. 카드 라벨이 `RewardCatalog` 후보에 이름이 없으면 스킬 ID를 표시하므로, 라벨이 비어 있지 않은지만 확인한다.
  - `FullFlowRaisesInteractionsInOrderAndEquipsSlotThree`: 카드 버튼 `onClick` → `CardChosen 1`; 장착 화면에서 `equip_main_3` 클릭 → `SlotChosen 3`; `equip_confirm` 클릭 → `EquipConfirmed`; 이어서 `reward_claim` 클릭 → `Claimed`. 이후 `session.Snapshot.weapons[2] == "SK_OLDCLUB"`, `weapons.Count == 3`, `pending == null`이고 팝업 오브젝트가 비활성이다. 각 단계 사이에 `yield return null`로 한 프레임 기다려 재그리기를 처리한다.
  - `TargetsAreRegisteredAfterEachRedraw`: 카드 선택 직후 한 프레임 뒤 `equip_main_3`, `equip_confirm`(칸 선택 전에는 버튼이 있고 비활성)이 `TryGet`으로 조회되고, 이전 화면의 `reward_card_1`은 파괴 후 조회되지 않는다.
  - `OtherPopupsKeepSkipButtonAndRaiseNoRequiredSideEffects`: `RunRewardPopup` 또는 `RewardPopup`을 같은 방식으로 열어 `넘기기`가 있는지 확인(기존 동작 유지).
  - `SessionDoesNotWriteAnyFile`: `Application.persistentDataPath`의 `rewards-*.json` 개수가 `Claim` 전후로 변하지 않는다.

- [ ] **Step 2: 실행해 실패 확인** — `-testPlatform PlayMode -testFilter "ThrowingWorld.Tests.TutorialBattleTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: 구현** — `RaiseInteraction`은 `RewardSelectionView`의 `Apply` 안에서 변경을 적용한 뒤 `ResetSelection()`/`Draw()` 전에 부르지 않고, **다시 그린 직후**에 부른다(컨트롤러가 새 대상을 바로 찾을 수 있도록). 구현은 `Apply(Action change)`에 `Action afterDraw` 선택 인자를 더해 `Draw()` 뒤 호출한다. 카드 선택은 `Draw()`를 직접 호출하므로 그 뒤에 신호를 낸다. `SlotTile` 클릭과 `장착하기` 클릭도 `redraw()` 후에 신호를 낸다. 기존 호출부(`RewardPopup`, `RunRewardPopup`, `RewardTestRoom`)는 수정하지 않는다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터. 이어서 보상 화면을 쓰는 기존 테스트 회귀: EditMode `-testFilter "ThrowingWorld.Tests.RunProgressTests;ThrowingWorld.Tests.GoldTests"`, PlayMode `-testFilter "ThrowingWorld.Tests.RunIntegrationPlayTests"`. Expected: Passed.

- [ ] **Step 5: Commit**

```powershell
git add Assets/Scripts/Unity/TutorialRewardPopup.cs Assets/Scripts/Unity/TutorialRewardPopup.cs.meta Assets/Scripts/Unity/EquipmentSelectionView.cs Assets/Scripts/Unity/RewardSelectionView.cs Assets/Tests/PlayMode/TutorialBattleTests.cs
git commit -m "feat: 보상·장착 화면의 상호작용 신호와 튜토리얼 보상 팝업 추가"
```

---

### Task 7: 컨트롤러와 전체 흐름 연결, 테스트 실행 메뉴

**Files:**
- Create: `Assets/Scripts/Unity/TutorialBattleController.cs`, `Assets/Scripts/Editor/TutorialBattleTestSetup.cs`
- Test: `Assets/Tests/PlayMode/TutorialBattleTests.cs` (추가)

**Interfaces:**
- Consumes: Task 1 `TutorialRunner`; Task 3 `TutorialData`, `TutorialBattleConfig`; Task 4 `InitializeTutorial`, `TryFireMonsterSkill`, `UIManager.SkillRequested`; Task 5 `TutorialOverlay`, `TutorialTargets`; Task 6 `TutorialRewardPopup`.
- Produces:
  - `public sealed class TutorialBattleController : MonoBehaviour` — `public static TutorialBattleController Begin(BattleSessionInitializer session, TutorialData data, RewardCatalog rewards)`: 새 GameObject에 컨트롤러를 붙이고 시작한다. `public TutorialRunner Runner { get; }`, `public event Action Completed;`, `public event Action<string> Failed;`.
  - `public sealed class TutorialBattleTestSetup` (Editor): 메뉴 `Tools/Throwing World/Run Tutorial Battle Test` — `TutorialDataImporter.Import()` 후 `RewardCatalog`(`Assets/Resources/RewardCatalog.asset`)가 없으면 오류 로그로 중단, `Assets/Scenes/Battle.unity`를 Play 모드로 열고(`RewardTestSceneSetup`의 `LoadSceneAsyncInPlayMode` + `sceneLoaded` 패턴) `Begin`을 호출한다. 영웅 쪽 `CombatantResourceUI`에는 `SetTargetId("player_stamina")`를 호출해 스태미나 영역을 등록한다(Battle 씬 에셋은 수정하지 않는다).

**컨트롤러 동작 (스펙 5·7·9장):**
1. 시작: 데이터·참조 검증(`config`의 영웅·몬스터·스킬 ID, 보상 스킬이 `rewards.startingLoadout.Catalog`/`rewards.projectiles`에 있는지). 실패하면 `Failed` 호출, 오류 로그, 정지·마스크 없이 종료. 통과하면 `session.InitializeTutorial(options, onResult)`(슬롯 1은 `Slot1CooldownSec`로 쿨타임을 바꾼 복제 정의) 후 한 프레임 기다려 `Runner.Start()`.
2. 단계 진입: `time_mode` 적용(`Pause`는 이전 `timeScale`을 저장하고 0, `Run`은 저장값 또는 1로 복원, `Keep`은 유지) → `ActionDelaySec`만큼 비스케일 시간으로 대기 → 동작 실행(`FireEnemy`: `Manager.TryFireMonsterSkill(config.MonsterSkillId)`, `ShowReward`: 보상 캔버스(`sortingOrder = 140`, 어두운 배경 + `TutorialRewardPopup`)를 열고 `CreateSession`으로 연 팝업 구성) → 대상 ID를 `TutorialTargets.TryGet`으로 최대 1초(비스케일) 찾기 → `overlay.Show(step, target)`. 대상이 필요한데 못 찾으면 `Abort`.
3. 신호 연결: `UIManager.SkillRequested`(Success일 때 `SkillUsed`, 인자 슬롯 번호), `Events.ProjectileHit`(대상이 영웅이면 `EnemyHit`), `Character.State.StaminaChanged`(현재 스태미나 ≥ 슬롯 2 스킬 비용이면 `StaminaReady`, 단계 진입 직후에도 현재값을 한 번 검사), `Result` 콜백(승리면 `BattleWon`), `TutorialRewardPopup.Interacted`(`CardChosen`, `SlotChosen`(인자 번호), `EquipConfirmed`, `Claimed`), `overlay.TapAdvanced`(`Tap`). 스킬 사용 성공 신호를 받은 단계가 `Pause`였다가 `Run`으로 가는 경우 같은 프레임에 `timeScale`이 복원된다.
4. 종료: `Runner.Completed` → 오버레이·보상 캔버스 제거, `timeScale` 복원, 신호 구독 해제, `Completed` 호출과 `Debug.Log("Tutorial battle completed.")`. `OnDestroy`/`Abort`/`Failed`에서도 `timeScale`과 내비게이션 이벤트 설정을 복원한다.

- [ ] **Step 1: 실패하는 테스트 작성** — `Battle` 씬 로드 → `TutorialData`는 `Tutorial.csv` 파싱 결과로 만든 인스턴스(`TutorialCsvReader`는 Editor 전용이므로 PlayMode 테스트에서는 `Resources.Load<TutorialData>("TutorialData")` 사용) → `TutorialBattleController.Begin`. 각 `yield return new WaitUntil(() => cond)`는 최대 10초 제한으로 감싼 헬퍼를 쓴다.
  - `FullTutorialRunsFromFirstPauseToClaimWithSpecTimings`: ① `Runner.Current.Id == "explain_stamina"`, `Time.timeScale == 0`, `Monster.State.MaxHp == 20` → `overlay.SimulateTapForTest()` → `press_slot_1`. ② `ui.RequestSkillUse(1)`이 `Success`, 같은 프레임 후 `Time.timeScale == 1`, `Runner.Current.Id == "enemy_turn"`, 영웅 스태미나 0. ③ 실시간 0.6초 안에 몬스터 발사 투사체가 생기고, 실시간 3초 안에 `Runner.Current.Id == "explain_cooldown"`이 되며 이때 `Time.timeScale == 0`, 영웅 HP 40, 스태미나 ≥ 10, `CharacterSkills.GetRemainingCooldown(1) > 0`, `Monster.State.CurrentHp == 10`. ④ 탭 → `press_slot_2` → `RequestSkillUse(2)` `Success` → `finish_battle`, 이후 `Monster.State.CurrentHp == 0`. ⑤ 실시간 1.2~3초 안에 `Runner.Current.Id == "pick_weapon"`과 `TutorialTargets.TryGet("reward_card_1")`; 카드·`equip_main_3`·`equip_confirm`·`reward_claim`의 `Button.onClick.Invoke()`로 마지막까지 진행 → `Completed` 발생, `Time.timeScale == 1`, 보상 세션의 `weapons[2] == "SK_OLDCLUB"`, 오버레이 비활성.
  - `OnlyTheHighlightedTargetReceivesInput`: `press_slot_1` 단계에서 `EventSystem.current`로 `GraphicRaycaster.Raycast`를 수동 실행해 슬롯 1 중심 점은 스킬 버튼에 닿고, 슬롯 2 중심 점과 빈 곳은 `TutorialMaskGraphic`에 막힌다. `enemy_turn` 단계에서는 슬롯 1 중심도 막힌다.
  - `MissingTargetAbortsAndRestoresTimeAndInput`: `reward_card_1` 등록을 `TutorialTargets.Clear()`로 지우고(또는 `ShowReward`를 막는 잘못된 보상 스킬 ID) `pick_weapon`에 진입 → 1초(비스케일) 뒤 `Failed` 호출, `Time.timeScale == 1`, `sendNavigationEvents`가 원래 값, 마스크 비활성.
  - `InvalidConfigFailsBeforeAnyPauseOrMask`: `MonsterMaxHp`가 0 이하이거나 없는 스킬 ID인 `TutorialBattleConfig`로 `Begin` → `Failed`, `Time.timeScale == 1`, 오버레이 없음, 전투 세션이 생성되지 않음.
  - `DestroyingTheControllerMidPauseRestoresTimeScale`: `press_slot_1`(timeScale 0)에서 컨트롤러 오브젝트 `Destroy` → 다음 프레임 `Time.timeScale == 1`.
  - `NormalBattleAfterTutorialIsUnchanged`: 튜토리얼 종료 후 `session.Events.EndBattle()` → 일반 `Initialize(...)`가 쿨타임 0이 아닌 상태로 시작.

- [ ] **Step 2: 실행해 실패 확인** — `-testPlatform PlayMode -testFilter "ThrowingWorld.Tests.TutorialBattleTests"`. Expected: 컴파일 오류로 FAIL.

- [ ] **Step 3: 구현** — 위 컨트롤러 동작대로 만든다. 단계별 처리는 `Runner.StepEntered` 핸들러에서 코루틴 하나를 시작하고, 단계가 바뀌면 이전 코루틴을 중단한다. 대기·타임아웃은 모두 `WaitForSecondsRealtime`/`Time.unscaledDeltaTime`이다. `TutorialBattleTestSetup`은 `RewardTestSceneSetup`의 런처 패턴을 따르며, 에디터 전용 `#if UNITY_EDITOR` 없이 `Assets/Scripts/Editor/`에만 둔다.

- [ ] **Step 4: 실행해 통과 확인** — 같은 필터 전체 Passed. 이어서 회귀: EditMode 전체와 PlayMode 전체. Expected: 이 작업 전에 통과하던 테스트가 모두 통과한다(이전부터 실패하던 테스트가 있으면 이름과 함께 구분해 기록한다).

- [ ] **Step 5: Unity 실행 확인 (수동)** — `Tools/Throwing World/Run Tutorial Battle Test`를 실행해 10단계를 끝까지 진행한다. 확인할 것: ① 화면 정지·재개 시점, ② 슬롯 3의 빈 칸 표시, ③ 구멍 밖 터치 차단, ④ 대사창이 강조 대상을 가리지 않는지, ⑤ 두 번째 정지 시점의 단검 쿨타임 표시가 남아 있는지, ⑥ 종료 후 `Time.timeScale`, ⑦ 16:9가 아닌 해상도(Game 뷰 `21:9`, `4:3`)에서 구멍 위치. 결과를 성공/실패/미실행으로 기록한다.

- [ ] **Step 6: Commit**

```powershell
git add Assets/Scripts/Unity/TutorialBattleController.cs Assets/Scripts/Unity/TutorialBattleController.cs.meta Assets/Scripts/Editor/TutorialBattleTestSetup.cs Assets/Scripts/Editor/TutorialBattleTestSetup.cs.meta Assets/Tests/PlayMode/TutorialBattleTests.cs
git commit -m "feat: 튜토리얼 컨트롤러와 테스트 실행 메뉴 추가"
```

---

## 남는 확인 사항 (실행 중 기록)

- 스펙 8장은 변환 시 없는 스킬·몬스터 ID 검증을 요구하지만, 스킬·몬스터 카탈로그는 별도 에셋이라 이 계획은 변환 도구에서는 형식·범위만 검증하고 **ID 존재 여부는 시작 시(Task 7)** 검증한다. 변환 시점 검증이 필요하면 `TutorialDataImporter.ImportFiles`에 카탈로그 확인을 추가한다.
- `TutorialBattleConfig` 생성자 인자 순서는 위 Interfaces의 선언 순서와 같다.

- 스펙 5장의 타이밍은 계산값이다. Task 7의 `FullTutorialRunsFromFirstPauseToClaimWithSpecTimings`와 수동 실행에서 실제 명중 시점을 확인하고, 어긋나면 `Tutorial.csv`의 지연 값만 조정한다.
- 일러스트 파일, 최종 대사, 지급 무기(`reward_skill_id`)는 임시 값이다. CSV만 수정하고 `Import Tutorial CSV`를 다시 실행한다.
- Android 기기에서 대사 중 앱을 내렸다 복귀하는 동작은 이 계획의 자동 테스트로 확인하지 못한다. 기기 빌드에서 확인한다.
