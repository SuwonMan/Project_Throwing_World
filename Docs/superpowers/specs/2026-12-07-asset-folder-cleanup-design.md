# Assets 폴더 정리 설계 (1·2단계)

2026-12-07 · 기준 커밋 `f710c045` · 작업 브랜치 `chore/asset-folder-cleanup`

## 목적

같은 역할의 폴더가 두 벌(번호 폴더와 일반 폴더)이고 스크립트가 한 폴더에 몰려 있어 파일을 찾기 어렵다. 번호 없는 폴더(`AGENTS.md`의 경로 규칙)로 합치고 스크립트를 기능별로 나눈다.

## 목표와 비목표

- 목표: 파일 위치만 바꾼다. 게임 동작, GUID, 어셈블리 소속, 네임스페이스는 그대로다.
- 비목표: 코드 리팩터링, `Data`의 CSV·생성 에셋 분리, `Prefabs`의 캐릭터·UI 분리, `Charactors` 오타 수정, 미사용 추정 파일 삭제.
- 건드리지 않음: `SPUM`, `Pixem`, `Resources` 내부 구조(빈 `Sounds` 폴더 삭제만 예외), `RunBuild`·`Tutorial` 씬 복사본, `BronzeSkillSlotFrame.png`.

## 검토한 방법

| 방법 | 장단점 | 결정 |
|---|---|---|
| 1단계만 (코드 수정 없음) | 가장 안전하지만 번호 폴더가 남는다 | 제외 |
| 1·2단계 | 번호 폴더가 모두 없어지고 코드 수정은 경로 상수 정도 | **선택 (2026-12-07 사용자)** |
| 1~3단계 | 가장 깔끔하지만 경로 수정이 많아 회귀 위험이 크다 | 제외 |

`02.Scripts`는 `Scripts/Unity`에 합치지 않고 `Scripts/StageMap`에 둔다. `Scripts/Unity`는 `ThrowingWorld.Unity.asmdef` 안이라 소속 어셈블리가 바뀌고, 지도 테스트들이 `Type.GetType("…, Assembly-CSharp")`로 클래스를 찾기 때문이다.

## 제약

- 파일과 폴더는 `.meta`와 함께 `git mv`로 옮긴다. 새 폴더의 `.meta`는 Unity가 만들며 그 결과를 커밋한다.
- 이동 중에는 Unity Editor를 닫는다.
- `.unity`, `.prefab`, `.asset`의 내용은 편집하지 않는다.
- 작업 전부터 수정 표시가 있는 `ShopCatalog.asset`, `ProjectSettings.asset`(내용 차이 없음)은 커밋에 넣지 않는다.

## 1단계: 코드 수정 없는 정리

1. 삭제: `01.Scenes`, `06.Audio`, `Resources/Backgrounds/Sounds`(각 `.meta` 포함), 최상위 `InitTestScene*.unity` 2개와 `.meta`(Git 제외 대상인 로컬 파일).
2. `02.Scripts` → `Scripts/StageMap` (`Editor` 하위 폴더 포함).
3. `Scripts/Unity` 분리. asmdef와 `Pixem/`은 그대로 둔다.

| 폴더 | 파일 |
|---|---|
| `Battle` | BattleCharacterData, BattleEffectPlayer, BattleFeedback, BattleManager, BattleMonsterData, BattlePauseControl, BattlePresentation, BattleProjectile, BattleSessionContacts, BattleSessionInitializer, BattleSkillButton, BattleTestMenu, BattleViewEvents, CharacterSkillLoadout, CharacterSkillUI, CombatantResourceUI, CombatantView, CombatantVisual, PrototypeBackgroundView, SkillCombination, UIManager |
| `Run` | AtomicCheckpoint, BuildMainView, GameManager, GameManager.Tutorial, MainMenuPopup, MapGoldView, MapSettingsView, RunBattleTestControls, RunClearBackdrop, RunLoadoutStatusView, RunPrototypePanel, RunSaveStore, RunScenes, RunShopView, RunStatTestPanel, RunTestView, StageMapPopupHost |
| `Reward` | EquipmentSelectionView, EquipmentUIArt, RewardCanvasView, RewardPanel, RewardPopup, RewardSelectionView, RewardSession, RewardTestRoom, RunRewardPopup |
| `Event` | EventManager, RunEventEntry, RunEventEquipmentView, StageEventView |
| `Tutorial` | TutorialBattleController, TutorialBattleOptions, TutorialData, TutorialDirector, TutorialGuide, TutorialLaneGraphic, TutorialMaskGraphic, TutorialOverlay, TutorialRecord, TutorialReturn, TutorialRewardPopup, TutorialRunData, TutorialTargets |
| `Audio` | AudioVolume, BgmDirector, BgmPlayer, UiSfx |
| `Catalogs` | CombatantCatalog, GoldCatalog, MonsterPatternCatalog, MonsterPoolCatalog, ProjectileCatalog, ProjectileResourceCatalog, PrototypeBackgroundCatalog, RewardCatalog, ShopCatalog, SkillCatalog, SkillResourceCatalog, StageEventCatalog |
| `UI` | GameFont, PausePopupUI, PointerOnlyButton, SafeAreaFitter, ScreenPauseButton, ScreenWipe, VolumeSettingsRows |

4. `Scripts/Editor` 분리. asmdef는 그대로 둔다.

| 폴더 | 파일 |
|---|---|
| `Importers` | CombatantCsvReader, CombatantDataImporter, CsvFileReader, CsvTableLayout, GoldCsvReader, GoldDataImporter, MonsterPatternImporter, MonsterPoolImporter, ProjectileCsvReader, ProjectileDataImporter, PrototypeBackgroundImporter, RewardCatalogImporter, ShopCatalogImporter, SkillCsvReader, SkillDataImporter, SkillResourceImporter, SkillSpriteReferenceMigration, TutorialCsvReader, TutorialDataImporter, TutorialRunCsvReader, TutorialRunImporter |
| `Battle` | BattlePixelSpriteImport, BattlePresentationSetup, BattleProjectileSetup, BattleSkillUISetup, BattleTestSceneSetup, BattleViewSetup, CharacterSkillLoadoutEditor, EquipmentUISetup |
| `Monsters` | LavaGolemSetup, MonsterPrefabLocator, PartRigBuilder, SandwormSetup, SiegeGolemSetup, SpumMonsterSetup |
| `Run` | BuildSaveReset, MapGoldSetup, RewardTestSceneSetup, RunTestSceneSetup |
| `Event` | RunEventEntrySetup, StageEventResultPreview, StageEventResultSetup, StageEventSetup |
| `Tutorial` | TutorialBattleTestSetup, TutorialRunSetup |
| `Audio` | BgmImportSettings, SfxLeadSilenceReport |

## 2단계: 경로 상수를 함께 고치는 정리

| 이동 | 함께 고칠 곳 |
|---|---|
| `03.Prefabs/*` → `Prefabs/StageMap/` | 없음 (GUID 참조) |
| `04.Sprites/*` → `Art/StageMap/` | 없음 (GUID 참조) |
| `05.Data/*` → `Data/StageMap/` | MainMenuSetup, RunIntegrationSceneSetup, StageRegionCatalogImporter, StageContentRulesTests, StagePlacementOrderTests, StageSaveTests, RunIntegrationPlayTests |
| `Scenes/BattleGround.png` → `Art/Backgrounds/` | BattleViewSetup `GroundSpritePath` (같은 이름의 GameObject를 찾는 코드는 그대로) |
| `SpumBattle` → `Prefabs/SpumBattle` | SpumMonsterSetup(`OutputFolder`, `CreateFolder`), MonsterVisualIntegrationTests, SpumMonsterAssetTests, SpumBattleViewTests |

`Docs`의 옛 경로(PrototypeMainMenuPrompt, RunBattleIntegration, MonsterVisuals, Sandworm, SiegeGolem, SpumGoblinComparison, SpumMonsters)도 갱신한다. 지난 설계·계획 문서는 당시 기록이므로 두고 간다.

### 함께 고쳐야 하는 동작 하나

`BattleViewSetup`은 `Assets/Prefabs` **하위 전체**에서 `CombatantView`가 있는 프리팹을 찾아 Pixem 방식으로 설정한다. SPUM 프리팹 12개에도 `CombatantView`가 있어서, `Prefabs/SpumBattle`로 옮기면 이 도구가 SPUM 프리팹까지 집어 오류가 난다. 검색 결과를 `Assets/Prefabs` 바로 아래 파일로 제한한다.

## 작업 순서

1. 작업 브랜치에서 이동 전 EditMode·PlayMode 테스트를 돌려 기준 결과를 남기고, 전체 GUID 목록을 저장한다.
2. 1단계 이동 → Unity 배치 실행으로 임포트·컴파일 확인 → 커밋.
3. 2단계 이동과 코드·문서 수정 → 임포트·컴파일 확인 → 커밋.
4. 검증 후 결과 보고. 푸시와 PR은 사용자 확인 후.

## 검증 (완료 기준)

- 컴파일 오류가 없다.
- EditMode·PlayMode 테스트 결과가 이동 전과 같다.
- 삭제 대상을 제외한 모든 에셋의 GUID가 이동 전과 같고, 새로 끊어진 참조가 없다.
- `Assets`와 갱신 대상 문서에 옛 경로 문자열이 남아 있지 않다.
- 확인하지 않는 것: Android 실기기 빌드, 눈으로 하는 플레이 확인.

## 주의: `dev_JJH_test`

병합 전 브랜치 `origin/dev_JJH_test`가 `BattleEffectPlayer.cs`, `BattleProjectile.cs`를 수정하고 `Scripts/Unity/LaneTrailArt.cs`를 추가한다. 먼저 병합하는 것이 가장 안전하다. 이 정리를 먼저 하면 수정분은 Git의 이름 변경 감지로 따라가지만, `LaneTrailArt.cs`는 `Scripts/Unity` 최상위에 남아 `Battle`로 따로 옮겨야 한다.

## 구현자 재량

커밋 메시지, 이동 스크립트 작성 방식, 임시 검증 스크립트(스크래치 폴더에 두고 커밋하지 않음).
