투척세계 프로토타입 빌드의 메인 화면을 구현해줘.

## 먼저 읽을 것

1. `AGENTS.md`
2. `Docs/PrototypeMainMenuSpec.md` — 이번 작업의 승인 명세. 아래 내용과 다르면 명세를 따르고 차이를 알려줘.
3. 관련 코드: `GameManager`, `RunScenes`, `RunSaveStore`, `AtomicCheckpoint`, `RunProgress`, `RunTestView`, `RunPrototypePanel`, `GameFont`, `Assets/Scripts/StageMap/RunStageBridge.cs`, `Assets/Scripts/StageMap/Editor/RunIntegrationSceneSetup.cs`, `Assets/Tests/PlayMode/RunIntegrationPlayTests.cs`

## 시안 원본

- `C:\Users\robot\Downloads\투척세계 메인 타이틀 메뉴.png` (1672×941, 알파 없음)
- `C:\Users\robot\Downloads\나무 픽셀 경고 확인창.png` (1837×856, 알파 있음)

파일을 찾을 수 없으면 아트 작업 전에 알려줘. 원본은 수정하지 말고, 분리 결과만 `Assets/Art/MainMenu/`에 만들어.

## 시작 전 주의

- 현재 브랜치와 작업 트리를 확인해. `main`에서는 작업하지 마.
- `Assets/Tests/PlayMode/BattleProjectileTests.cs`에는 이 작업과 무관한 미커밋 변경이 있을 수 있어. 되돌리거나 섞지 마.
- `.unity`, `.prefab`, `.asset`, `.meta`와 `ProjectSettings` YAML은 직접 편집하지 말고 Unity Editor API로 처리해. 재실행할 수 있는 Editor 스크립트로 만들어.
- Editor를 실행할 수 없으면 가능한 코드 작업까지 하고, 실행해야 할 메뉴와 순서를 알려줘. 실행하지 않은 것은 성공으로 보고하지 마.
- 커밋과 푸시는 하지 마.

## 작업 순서

1. **아트 임시 분리**
   - 메인: 로고와 버튼 자리를 복원한 배경, 투명 로고, 투명 버튼 3개.
   - 팝업: 본문과 버튼 자리를 복원한 나무판(`경고` 레이블 유지), 글자를 지운 왼쪽·오른쪽 버튼판.
   - 1672×941 기준의 대략적인 영역(x, y 범위, 좌상단 원점): 로고 898–1558, 135–322 / 새 게임 1210–1553, 352–429 / 이어하기 1210–1553, 455–530 / 종료 1210–1553, 555–629. 실제 경계는 원본에서 다시 확인해.
   - 배치 기준값도 원본에서 구해서 1920×1080으로 환산해.
   - 임시 아트이므로 나중에 같은 파일 이름으로 교체할 수 있게 해. 분리 결과를 이미지로 확인하고, 복원 흔적이 남은 부분은 보고해.
2. **저장 삭제와 새 게임 흐름**
   - `RunSaveStore`에 런 ID 단위 삭제를 추가해. 순서는 `.json.tmp` → `.json.bak` → `.json`이고, 실패하면 거기서 멈춰.
   - `GameManager`에 초기화 확인을 거친 새 게임과 종료된 런 위의 새 게임 경로를 추가해. 기존 시작 로직을 재사용해.
   - 삭제 후 명세 3장의 런 참조를 모두 정리해.
   - 메인에서 발생한 실패는 새 팝업으로, 다른 씬의 실패는 기존 `RunPrototypePanel`로 표시되게 해.
3. **씬 라우팅과 연결**
   - 빌드의 `Main`을 `BuildRun`으로 바꿔. `BuildRunMain.unity`는 남기고 빌드 씬 목록에서만 제외해.
   - `RunIntegrationSceneSetup`의 테스트·빌드 씬 대응을 함께 고쳐. 이름만 바꾸면 `BuildRun`이 빌드 목록에 두 번 들어가고 임시 패널이 추가돼.
   - `RunPrototypePanel.OpenRunTest()`와 `RunScenes`의 다른 사용처도 확인해.
   - `RunStageBridge`의 `RequireComponent(RunTestView)` 의존을 정리하고, 테스트 씬 연결은 유지해.
4. **메인 화면 UI와 팝업**
   - 빌드 전용 메인 뷰와 공통 팝업 프리팹을 만들고, `BuildRun`의 임시 메뉴를 교체해.
   - `hero`, `loadout`, `catalog`, `goldCatalog`, `prototypePanel`, `subSlots=4`를 유지해.
   - 두 번 입력, 115% 확대, Submit 차단, 저장 상태별 팝업, Android 뒤로가기, Safe Area를 명세대로 구현해.
   - 새 Manager나 별도 UI 프레임워크는 추가하지 마.
5. **화면 방향**
   - 가로 전용으로 설정해. 좌우 가로 회전은 허용하고 세로 두 방향은 꺼. 다른 Player Settings는 바꾸지 마.
6. **테스트**
   - 삭제: 파일 세 종류 제거, 실패 시 중단과 재시도, 빌드·테스트 저장 분리.
   - 새 게임: 저장 없음, 취소, 확인, 종료된 런, 삭제 실패, 최초 저장 실패 후 재시도, 연속 입력.
   - 입력: 첫 입력 선택, 둘째 입력 실행, 다른 버튼 선택, 비활성 버튼, 팝업 뒤 입력 차단.
   - 종료: 테스트에서 종료 호출을 대체해 한 번만 호출되는지 확인.
   - 기존 PlayMode 테스트의 빌드 모드 흐름을 갱신하고 테스트 모드 흐름은 유지해. `Resume()` 도우미를 두 모드가 함께 쓰는 점에 주의해.

## 완료 확인

- Unity 컴파일, 관련 EditMode·PlayMode 테스트를 실행해.
- 씬 구성 도구를 두 번 실행한 뒤 빌드 씬 목록, 중복 오브젝트, 참조를 확인해.
- 1920×1080, 20:9, 4:3 화면을 캡처해 시안과 비교해.
- 명세 6장의 항목별 결과를 **성공 / 실패 / 미실행**으로 보고해.
- Android 기기에서만 확인할 수 있는 항목(터치, 뒤로가기, 앱 종료, 화면 회전, Safe Area)은 확인하지 못했으면 미실행으로 남기고 확인 방법을 적어줘.
- 결과 보고는 `AGENTS.md` 10장 형식을 따라.
