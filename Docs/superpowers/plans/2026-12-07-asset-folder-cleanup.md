# Assets 폴더 정리 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 번호 폴더를 일반 폴더로 합치고 `Scripts/Unity`·`Scripts/Editor`를 기능별로 나눈다.

**Architecture:** `git mv`로 파일과 `.meta`를 함께 옮겨 GUID를 유지한다. 코드 수정은 경로 상수와 `BattleViewSetup`의 프리팹 검색 범위뿐이다.

**Tech Stack:** Unity 6000.3.28f1 배치 실행, Unity Test Framework, Git

**Spec:** `Docs/superpowers/specs/2026-12-07-asset-folder-cleanup-design.md` (이동 대상 표는 설계 문서를 그대로 따른다)

## Global Constraints

- 게임 동작, GUID, 어셈블리 소속, 네임스페이스는 바꾸지 않는다.
- `.unity`, `.prefab`, `.asset` 내용은 편집하지 않는다. `SPUM`, `Pixem`, `Resources` 내부는 빈 `Sounds` 외에는 두고 간다.
- 작업 위치는 워크트리 `C:/Users/user/Project_Throwing_World/.claude/worktrees/asset-folder-cleanup` (이하 `<wt>`). 공용 작업 폴더의 브랜치를 바꾸지 않는다.
- 커밋에는 이 계획의 변경만 넣는다. Unity가 임포트하며 바꾼 `ShopCatalog.asset`, `ProjectSettings.asset` 등은 제외한다.
- 푸시와 PR은 사용자 확인 후에만 한다.

## Review Focus

1. `Configure Battle View` 류 도구가 `Prefabs/SpumBattle`의 SPUM 프리팹을 집는 경우 → 대상에서 빠져야 한다 (Task 3 테스트).
2. 에디터 도구가 옛 폴더를 다시 만드는 경우(`CreateFolder("Assets", "SpumBattle")`) → 새 위치를 써야 한다 (Task 3 문자열 검사).
3. `StageRegionCatalogImporter`의 원본 경로가 어긋나 CSV 수정이 조용히 반영되지 않는 경우 → 경로의 파일이 존재해야 한다 (Task 3 Step 6).
4. 옛 폴더에 파일을 추가한 브랜치(`dev_JJH_test`)를 나중에 병합하는 경우 → 새 파일을 새 위치로 옮겨야 한다 (Task 4 보고).
5. 팀원이 받은 뒤 로컬에 빈 옛 폴더가 남아 Unity가 `.meta`를 다시 만드는 경우 → 빈 폴더를 지우도록 안내한다 (Task 4 보고).

## 공통 명령

PowerShell, `$wt`는 `<wt>`, `$unity`는 `C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe`. 실행은 `Start-Process -Wait -PassThru`로 하고 종료 코드를 확인한다.

- **컴파일:** `-batchmode -quit -projectPath $wt -logFile $wt\Logs\<name>.log` → 종료 코드 0, 로그에 `error CS` 없음.
- **테스트:** `-batchmode -projectPath $wt -runTests -testPlatform EditMode|PlayMode -testResults $wt\Logs\<name>.xml -logFile $wt\Logs\<name>.log` → XML의 `total`, `passed`, `failed`, 실패 테스트 이름을 읽는다.

---

### Task 1: 선행 조건과 기준 결과

- [ ] **Step 1:** PlayMode 테스트 수정(`BattleProjectileTests` 등 5개 파일)이 커밋되었는지 확인한다. 커밋 전이면 **여기서 멈춘다.**
- [ ] **Step 2:** 그 커밋이 포함된 브랜치를 `<wt>`의 `chore/asset-folder-cleanup`에 병합한다.
- [ ] **Step 3:** EditMode·PlayMode 테스트를 돌려 `baseline-edit.xml`, `baseline-play.xml`을 남긴다.
- [ ] **Step 4:** 스크래치 폴더에 `guid-manifest.ps1`을 만든다. 출력은 (a) `Assets`의 `guid<TAB>path`, (b) 직렬화 파일이 참조하지만 `Assets`·`Packages`·`Library/PackageCache`의 `.meta`에 없는 GUID 목록. `before-*.txt`로 저장한다.

### Task 2: 1단계 이동

**Files:** 설계 문서 "1단계"의 삭제 목록과 두 분류표.

- [ ] **Step 1:** `Assets/01.Scenes`, `Assets/06.Audio`, `Assets/Resources/Backgrounds/Sounds`의 `.meta`를 `git rm`하고 남은 빈 폴더를 지운다. `InitTestScene*`는 추적되지 않는 파일이므로 공용 작업 폴더에서 Unity가 실행 중이 아닐 때 지운다.
- [ ] **Step 2:** `git mv Assets/02.Scripts Assets/Scripts/StageMap`, `git mv Assets/02.Scripts.meta Assets/Scripts/StageMap.meta`.
- [ ] **Step 3:** 분류표대로 각 `.cs`와 `.cs.meta`를 `git mv`한다. 이동 후 `Scripts/Unity`, `Scripts/Editor` 최상위에는 `.cs`가 없고 asmdef만 남는다.
- [ ] **Step 4:** 컴파일 명령 실행. Expected: 종료 코드 0, `error CS` 없음.
- [ ] **Step 5:** `git diff --cached -M --diff-filter=AMD --name-only`에 `.cs` 내용 변경이 없는지 확인하고, Unity가 만든 새 폴더 `.meta`를 추가해 커밋한다. 메시지: `Assets 폴더 정리 1단계: 빈 폴더 삭제, 스크립트 기능별 분리`.

### Task 3: 2단계 이동과 경로 수정

**Files:**
- Modify: 설계 문서 "2단계" 표의 코드·테스트·문서. 코드 위치는 `Scripts/StageMap/Editor`, `Scripts/Editor/{Battle,Monsters}`.
- Test: `Assets/Tests/EditMode/MonsterVisualIntegrationTests.cs`

**Interfaces:**
- Produces: `public static string[] BattleViewSetup.LegacyViewPrefabPaths()` — `Assets/Prefabs` **바로 아래** 프리팹의 경로 목록. 기존 `legacyBattleViews` 검색이 이 메서드를 쓴다.
- Produces: `SpumMonsterSetup.OutputFolder == "Assets/Prefabs/SpumBattle"`

- [ ] **Step 1: 이동**
  - `git mv Assets/03.Prefabs Assets/Prefabs/StageMap` (폴더 `.meta`도 `StageMap.meta`로)
  - `git mv Assets/04.Sprites Assets/Art/StageMap` (같은 방식)
  - `git mv Assets/05.Data Assets/Data/StageMap` (같은 방식)
  - `git mv Assets/SpumBattle Assets/Prefabs/SpumBattle` (같은 방식)
  - `Assets/Scenes/BattleGround.png`와 `.meta` → `Assets/Art/Backgrounds/`
- [ ] **Step 2: 실패하는 테스트 작성**

```csharp
[Test]
public void LegacyViewSearchSkipsSubfolders()
{
    var paths = BattleViewSetup.LegacyViewPrefabPaths();
    Assert.That(paths, Does.Contain("Assets/Prefabs/Hero_1.prefab"));
    Assert.That(paths.Where(path => Path.GetDirectoryName(path).Replace('\\', '/') != "Assets/Prefabs"), Is.Empty);
}
```

- [ ] **Step 3:** `LegacyViewPrefabPaths()`를 하위 폴더 필터 없이 먼저 만들고 EditMode를 돌린다. Expected: 위 테스트가 `SpumBattle` 경로 때문에 FAIL.
- [ ] **Step 4:** 필터를 넣고, 설계 문서 표의 경로 상수를 새 경로로 바꾼다. `SpumMonsterSetup`의 폴더 생성은 `AssetDatabase.CreateFolder("Assets/Prefabs", "SpumBattle")`.
- [ ] **Step 5:** `Docs`의 옛 경로를 갱신한다. `Docs/superpowers`는 제외한다. 스크립트 이동으로 깨진 `Assets/Scripts/Unity/…`, `Assets/Scripts/Editor/…` 링크도 함께 고친다.
- [ ] **Step 6: 옛 경로 검사**

Run: `git grep -nE "0[1-6]\.(Scenes|Scripts|Prefabs|Sprites|Data|Audio)|Assets/SpumBattle|Scenes/BattleGround|\"SpumBattle\")" -- Assets Docs ":!Docs/superpowers"`
Expected: `CreateFolder("Assets/Prefabs", "SpumBattle")` 한 줄만. 그리고 `Assets/Data/StageMap/StageRegions.csv`, `FallbackMap_D2.csv`가 존재한다.

- [ ] **Step 7:** 컴파일 후 EditMode 실행. Expected: 새 테스트 PASS, 나머지는 기준과 같음.
- [ ] **Step 8:** 커밋. 메시지: `Assets 폴더 정리 2단계: 번호 폴더 통합과 경로 수정`.

### Task 4: 전체 검증과 보고

- [ ] **Step 1:** EditMode·PlayMode를 돌려 기준 XML과 실패 테스트 이름을 비교한다. Expected: EditMode `total`은 기준 +1, 새 실패 없음.
- [ ] **Step 2:** `guid-manifest.ps1`을 다시 돌린다. Expected: 삭제한 폴더를 뺀 기존 GUID가 모두 남아 있고, 끊어진 참조 목록에 새 항목이 없다.
- [ ] **Step 3:** `git status`가 이 계획 밖의 변경을 커밋하지 않았는지 확인한다.
- [ ] **Step 4:** 결과를 `AGENTS.md` 10장 형식으로 보고한다. 포함: Android 빌드·플레이 확인 미실행, `dev_JJH_test` 병합 시 `LaneTrailArt.cs`를 `Scripts/Unity/Battle`로 이동, 받은 뒤 남은 빈 옛 폴더 삭제 안내. 푸시와 PR 여부를 묻는다.
