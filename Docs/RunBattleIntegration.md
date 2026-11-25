# 런·전투 구조와 상점·이벤트·보상 연결 지침

Unity에서 전체 흐름을 확인할 때는 `Assets/Scenes/Tests/RunTest.unity`의 **Run Start** 또는 **Resume Run**을 사용한다. 같은 화면의 **Battle Test Start**는 별도 체크포인트 없이 전투만 반복하는 검증 경로다.

**Run Start**에서 시작한 뒤 상점 또는 이벤트 노드로 진입하면 `RunShopTest`와 `RunEventTest`에서 **Stat growth test**를 사용할 수 있다. 패널은 현재 단계, 현재 HP, 각 레벨과 상한, 실제 능력치 및 마지막 요청 결과를 보여 준다. 최소·최대 레벨과 저장 대기 상태에서는 해당 버튼이 비활성화된다. 변경 결과는 저장 성공 후 반영되고 골드는 유지된다.

실제 상점·이벤트 UI는 `Assets/Scenes/RunShop.unity`와 `Assets/Scenes/RunEvent.unity`의 Canvas에 연결한다. 두 씬은 Build Settings에 등록돼 있다. RunTest의 `RunTestView`에서 **Use Test Content Scenes**를 끄거나, 새 런 진입점에서 `GameManager.ConfigureRun`의 기본값을 사용하면 이 씬으로 이동한다.

실제 상점·이벤트 씬은 활성화 시 진입 이벤트 구독을 확인한 뒤 노드 진입을 저장한다. 구독자가 없으면 신규 진입은 지도 저장을 유지하고, 이어하기는 콘텐츠 저장을 유지한다. 오류 패널에서 다시 시도하거나 각각 지도와 메인으로 돌아갈 수 있다.

독립 `Battle` 미리보기는 카탈로그의 초기 세 레벨과 최대 HP로 시작한다. `Assets/Scenes/Tests/BattleTest.unity`에서는 **HP level**, **Stamina level**, **Regen level**을 각각 선택할 수 있으며, 카탈로그 검증 오류는 전투 테스트 메뉴에 표시된다.

## 현재 클래스 구조

```mermaid
flowchart TD
    subgraph U[Unity와 씬]
        Lobby[RunStageBridge → RunTestView]
        Map[NodeMapStartGenerator → StageStartSelectionView]
        GM[GameManager · 씬 전환과 오류 복구]
        Store[RunSaveStore → AtomicCheckpoint]
        Init[BattleSessionInitializer · 전투 생성과 해제]
        BM[BattleManager · 전투 세션]
        HUD[UIManager · CharacterSkillUI]
        View[CombatantView · BattleProjectile]
        Panel[RunPrototypePanel]
    end
    subgraph C[Core]
        RP[RunProgress · 상태 전이와 저장 후보]
        CP[RunCheckpoint · 저장 상태]
        RD[RunData · 화면이 읽는 스냅샷]
        Stage[StageSaveData · StageStartSelection]
        Combat[Combatant · SkillManager · MonsterSkillPattern · BattleResolution]
    end
    Lobby --> GM
    Map --> GM
    GM --> RP
    GM --> Init
    GM --> Panel
    RP --> CP
    CP --> Stage
    RP --> Stage
    RP -->|주입받은 저장 함수 호출| Store
    RP -->|저장 성공 후 생성| RD
    Init --> BM
    Init -->|전투 HUD 연결| HUD
    BM --> Combat
    BM --> View
    HUD -->|스킬 입력| Init
    BM -->|BattleResult| GM
```

- `GameManager`는 씬 간에 유지된다. 맵에서 `EnterNode(stageId, row, col, mapScrollPosition)`을 받으면 `RunProgress`에 위임하고, 저장된 `RunPhase`에 따라 화면을 연다. `GameManager.CurrentRun`은 저장 성공 때마다 새 `RunData`를 반환하므로 화면 갱신 시 다시 읽는다. [GameManager](../Assets/Scripts/Unity/GameManager.cs) · [NodeMapStartGenerator](../Assets/02.Scripts/NodeMapStartGenerator.cs) · [RunData](../Assets/Scripts/Core/RunData.cs)
- `RunProgress`는 `RunCheckpoint`에 HP·골드·장착 슬롯·맵 진행을 함께 저장한다. 콘텐츠 요청의 식별자는 `RunContentTicket`의 `RunId`, `SessionId`, `NodeId`, `NodeType` 네 값이다. `NodeId`는 `stageId:row,col` 형태다. 저장 실패 시 `Retry()`가 같은 후보를 다시 쓰고, 씬 로드 실패 시 이미 저장된 상태로 씬만 다시 연다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [RunCheckpoint](../Assets/Scripts/Core/RunCheckpoint.cs) · [RunBattleContracts](../Assets/Scripts/Core/RunBattleContracts.cs) · [RunSaveStore](../Assets/Scripts/Unity/RunSaveStore.cs)
- `BattleSessionInitializer`는 `BattleStartData`의 계산된 `CharacterData`와 몬스터·장착 스킬을 사용한다. 입장 시 런의 최대 HP, 현재 HP, 최대 스태미나, 재생량이 전투원에 전달된다. `BattleManager`는 세션마다 생성되어 스킬 사용과 투사체 처리를 조율한다. `Combatant`가 자원과 피해를, `SkillManager`가 슬롯별 사용 조건과 쿨타임을 처리한다. [BattleSessionInitializer](../Assets/Scripts/Unity/BattleSessionInitializer.cs) · [BattleManager](../Assets/Scripts/Unity/BattleManager.cs) · [SkillManager](../Assets/Scripts/Core/SkillManager.cs)

## 현재 진행 순서

```mermaid
flowchart TD
    L[RunTest · 시작 또는 재개] -->|새 런 저장| M[Map · RunMap]
    L -->|재개| Restore[저장된 단계로 이동]
    M --> E[노드 확정 · 좌표와 스크롤 위치, 티켓 저장]
    E -->|일반 / 보스| B[Battle]
    E -->|상점| S[Shop · RunShop / RunShopTest]
    E -->|이벤트| V[Event · RunEvent / RunEventTest]
    B -->|승리와 생존 HP 저장| R[Reward · Battle 오버레이]
    B -->|패배와 HP 0 저장| O[Ended · RunIntermission]
    S -->|다음| C[현재 노드 완료 저장]
    V -->|CompleteEvent 또는 다음| C
    R -->|다음| C
    C -->|일반 / 상점 / 이벤트| M
    C -->|1·2층 보스| N[NextFloor · RunIntermission]
    C -->|3층 보스| O
    N -->|진입 확인 저장| P[PreparingFloor · 다음 층 생성]
    P -->|새 맵 저장| M
    O -->|종료 확인 저장| Main[Main · RunMain]
```

```mermaid
sequenceDiagram
    participant G as GameManager
    participant R as RunProgress
    participant I as BattleSessionInitializer
    participant B as BattleManager
    G->>R: BattleStart()
    R-->>G: BattleStartData
    G->>I: InitializeRun(entry, onResult)
    I->>B: 전투원·스킬·AI·UI 연결 후 Begin()
    loop 전투 중
        I->>B: FixedUpdate · 회복, 몬스터 쿨타임과 AI
        I->>B: Update · 투사체 이동과 접촉 처리
        I->>B: LateUpdate · 플레이어 쿨타임
    end
    B-->>G: 최초 유효 사망으로 BattleResult 확정
    G->>R: ApplyBattleResult(result)
    alt 승리 저장 성공
        R-->>G: Reward와 생존 HP
        G->>G: 같은 씬에서 보상 오버레이 표시
    else 패배 저장 성공
        R-->>G: Ended, Defeat, HP 0
        G->>G: RunIntermission 표시
    end
```

플레이어 입력과 AI는 슬롯 스킬을 요청한다. 투사체 준비에 성공하면 비용과 쿨타임을 반영하고 발사한다. 접촉은 발생 시각 순으로 처리하며, 같은 시각에는 투사체끼리의 충돌이 전투원 명중보다 앞선다. 최초 유효 사망에서 전투 처리와 후속 피해가 멈추고 `BattleResult`에 기존 티켓·승패·플레이어 남은 HP를 담는다. 위 반복 구간은 Unity 콜백별 책임을 나타낸다. [BattleManager](../Assets/Scripts/Unity/BattleManager.cs) · [BattleSessionContacts](../Assets/Scripts/Unity/BattleSessionContacts.cs)

`Battle` 저장에서 재개하면 같은 티켓·몬스터·입장 HP로 전투를 다시 시작한다. 이전 전투의 투사체, 쿨타임, 소모 스태미나는 이어지지 않는다. `Reward` 저장에서 재개하면 새 전투를 만들지 않고 오버레이를 띄운다. 승리 직후에는 노드가 진행 중이며, 보상 완료를 저장해야 다음 노드를 선택할 수 있다. 패배는 해당 노드를 완료 처리하지 않고 런을 종료한다. 맵 복귀 시에는 입장 직전 스크롤 위치를 복원한다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [GameManager](../Assets/Scripts/Unity/GameManager.cs) · [StageStartSelectionView](../Assets/02.Scripts/StageStartSelectionView.cs)

## 담당자별 연결

| 담당 | 현재 진입점 | 구현할 연결 |
| --- | --- | --- |
| 상점 | `RunShop` 진입 시 `ShopEntryRequested(ticket)`을 발행한다. `RunShopTest`에서는 구독자가 없을 때 임시 `다음`과 성장 패널을 연다. | 상점 UI에서 티켓과 `CurrentRun`으로 상품을 표시한다. 나가기는 `CompleteShop(ticket)`을 호출한다. |
| 이벤트 | `RunEvent` 진입 시 `EventEntryRequested(ticket)`을 발행한다. `RunEventTest`에서는 구독자가 없을 때 임시 `다음`과 성장 패널을 연다. | 이벤트 UI에서 티켓과 `CurrentRun`으로 선택지를 표시한다. 완료는 `CompleteEvent(ticket)`을 호출한다. |
| 보상 | `Battle`의 `Reward` 분기가 임시 오버레이를 연다. `RunRewardTest`는 독립 `다음` 버튼 검증 씬이다 | `Reward` 분기에 보상 UI를 연결한다. 추첨·선택·수령을 통합 체크포인트에 기록하고 최종 수령 또는 스킵에서 노드를 완료한다. |

### 공통으로 먼저 합의할 저장 계약

1. 화면은 티켓과 저장된 스냅샷으로 초기화한다. 화면에서 선택한 항목 ID나 슬롯 번호를 `GameManager`에 전달한다. `RunProgress`는 현재 단계, 전체 티켓, 입력 유효성 및 잔액을 확인하고 변경 후보를 작성한다. 숫자 계산과 선택 규칙은 Core에서, uGUI·씬·SO 연결은 Unity에서 처리한다.
2. **씬 안에서 이어지는 조작**은 저장 성공 후 현재 화면을 갱신한다. `GameManager.ChangeStatLevel(ticket, sourceScene, stat, delta)`에는 진입 이벤트의 티켓과 요청을 만든 컨트롤러의 씬을 전달한다. 지연 콜백은 요청을 시작할 때 두 값을 캡처한다. 첫 저장과 재시도 모두 저장 성공 후 `RunStatsChanged`를 발행한다. 가격이 있는 구매에는 골드 차감과 성장 적용을 하나의 저장 후보로 묶는다. 노드 완료는 `RunProgress.Complete`를 재사용하고 저장 성공 후 라우팅한다.
3. 골드·HP·장비 변경과 해당 조작의 처리 기록을 한 `RunCheckpoint` 후보에 넣는다. 최종 확정에서는 같은 후보에 노드 완료도 함께 넣는다. `CopyForChange()`는 현재 `stages` 목록만 별도로 복사하므로, 새 조작에서 수정할 `RunSavedSlot`, 슬롯 목록, 콘텐츠별 목록·객체는 함께 복사한다. `Saved`, 원본 SO 및 이전 스냅샷에서 읽은 항목은 읽기 전용으로 취급한다.
4. 단계 변경 후에는 이전 티켓을 거부한다. 같은 단계에서 반복 가능한 구매나 수령은 티켓과 함께 상품 ID 및 거래 ID 또는 저장된 수령 상태를 검사한다. 저장 실패 시 새로 계산하거나 추첨하지 않고 `pendingWrite`의 동일 후보를 재시도한다. 씬을 떠나면 구독을 해제하고, 같은 티켓으로 재개될 때 이전 씬의 비동기 콜백도 취소한다.
5. 새 저장 필드의 초기값과 복원 규칙을 정의한다. 현재 버전 2는 세 능력치 레벨과 계산된 수치를 보존한다. 버전 1은 파일을 보존한 채 새 런 시작을 안내한다. 기존 버전 2의 `Reward` 체크포인트에서도 최초 한 번 보상 후보를 만들어 저장할 수 있어야 한다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [RunCheckpoint](../Assets/Scripts/Core/RunCheckpoint.cs) · [GameManager](../Assets/Scripts/Unity/GameManager.cs)

### 상점 담당자

- `RunShop`에서 `Awake` 또는 `OnEnable`에 `GameManager.ShopEntryRequested`를 구독하고 `OnDisable`에서 해제한다. 첫 진입 때 상품이 랜덤이면 상품·가격·재고를 티켓에 묶어 저장한 뒤 표시한다. 다시 열 때 저장된 목록을 복원한다. 정적 상품과 가격은 승인된 데이터가 마련되면 `CSV → Editor 변환 → ScriptableObject` 경로로 연결한다.
- 구매 요청에서 잔액·가격·재고·장비 수용 여부를 확인한다. 성공 시 골드 차감과 재고 변화, 지급을 함께 저장하고 구매 화면을 갱신한다. 최대 체력 레벨을 구매하면 최대 체력이 실제로 증가한 만큼 현재 체력도 증가한다. 현재 체력 35, 최대 체력 50에서 최대 체력이 75가 되면 현재 체력은 60이 된다. 레벨 상한으로 최대 체력이 그대로면 현재 체력도 그대로다. 구매 없이 나가기와 구매 후 나가기 모두 `CompleteShop(ticket)`을 사용한다. [GameManager](../Assets/Scripts/Unity/GameManager.cs) · [RunProgress](../Assets/Scripts/Core/RunProgress.cs)

### 이벤트 담당자

- `RunEvent`에서 `Awake` 또는 `OnEnable`에 `GameManager.EventEntryRequested`를 구독한다. 진입 이벤트는 `sceneLoaded`에서 발행된다. `OnDisable`에서 해제한다. 이벤트로 최대 체력이 증가하더라도 현재 체력을 유지한다. 최대 체력이 줄어들면 현재 체력을 새 최대 체력 이하로 보정한다.
- `CompleteEvent(ticket)`은 현재 선택 효과 없이 해당 노드를 완료하는 호출이다. 선택 즉시 이벤트가 끝난다면 골드·HP·장비 효과와 노드 완료를 함께 저장한다. 결과 화면을 거친다면 선택과 화면 단계를 저장해 재개 시 같은 결과를 표시하고, 이미 적용한 효과는 완료 시 재처리하지 않는다. `GoldRule.CanAfford`는 변동폭을 포함한 최대 지출 기준을 검사한다. 예를 들어 1층 `GD_F1_EVENT_SPENT`는 15골드부터 선택할 수 있다.
- 이벤트 전투가 기획에 포함되면 별도 전이가 필요하다. 현재 검증은 `Battle`·`Reward` 단계에서 `Battle` 또는 `Boss` 노드만 허용한다. 이벤트 노드의 원래 정체성을 보존한 채 전투 입장, 승패 후속 처리와 재개 경로를 정의한다. [GameManager](../Assets/Scripts/Unity/GameManager.cs) · [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [GoldDrop.csv](../Assets/Data/GoldDrop.csv)

### 보상 담당자

- `GameManager.ShowRunScreen()`의 `Reward` 분기에서 보상 화면을 연다. 이 경로는 전투 직후와 재개에서 모두 호출된다. 보상 입력은 티켓·현재 층·승리 저장 후 HP와 골드다. 현재 보상 데이터에서 일반은 `1`, 이벤트는 `2`, 보스는 `3`이다. `StageContent`는 `Battle=0`, `Event=1`, `Shop=2`, `Boss=3` 순서이므로 명시적으로 매핑한다. 이벤트 유형은 골드 규칙 ID도 필요하다. [StageContent](../Assets/Scripts/Core/StageMap/StageContentRules.cs) · [RewardCatalog](../Assets/Scripts/Unity/RewardCatalog.cs)
- `RewardCatalog`와 `NodeRewardRules.Roll/Select/Complete`의 규칙을 재사용한다. `RewardPopup`의 UI를 쓰려면 `RewardSession`을 직접 호출하는 부분을 통합 런의 읽기·선택·수령 콜백에 연결한다. 현재 `RewardSession`은 `rewards-<id>.json`에 별도 골드·무기·완료 상태를 저장하므로 파일을 통합 런의 지급 경로에 사용하면 상태가 두 곳에 나뉜다. 추첨 후보, 현재 묶음, 선택·교체, 골드 수령 상태를 통합 체크포인트에 담는다. 골드 카드를 이미 수령했다면 최종 확정에서 기록된 잔액을 사용한다. 스킵은 기존 규칙에 따라 선택한 장비와 필수 지출을 보존한다. [NodeRewardRules](../Assets/Scripts/Core/NodeRewardRules.cs) · [RewardSession](../Assets/Scripts/Unity/RewardSession.cs) · [RewardPopup](../Assets/Scripts/Unity/RewardPopup.cs)
- 보상 CSV는 `Tools > Throwing World > Import Reward Tables`로 `Assets/Data/RewardCatalog.asset`을 생성·갱신한다. 현재 후보와 대체 보상의 고유 ID 16개는 `Skill_Master.csv`와 `Skill_Status.csv`에 모두 있다. 지급 전에 씬에서 사용하는 `SkillCatalog`와 투사체 설정에서도 해석되는지 확인한다. `ResolveSlots()`는 미등록 ID에서 예외를 낸다. [RewardCatalogImporter](../Assets/Scripts/Editor/RewardCatalogImporter.cs) · [BattleSessionInitializer](../Assets/Scripts/Unity/BattleSessionInitializer.cs)
- 보상 테스트 화면의 보관칸 25개와 전투 시작 장착 3~5칸의 관계는 합의가 필요하다. 보관 인벤토리가 필요하면 통합 런에 보관 목록을 추가하고 전투 장착 슬롯은 기존 `RunSavedSlot`으로 전달한다. 슬롯 배열 위치 `index + 1`이 전투 `slotId`이고 `instanceId`는 장비 인스턴스 식별자다. 같은 `skillId`가 여러 칸에 있어도 인스턴스 ID는 구별한다. 보상 UI의 교체 번호는 0부터 시작한다. 현재 전투는 `SkillId`로 스킬을 해석하며 `EnhancementLevel`, `CombinationId`의 전투 효과는 연결돼 있지 않다. [RewardTestRoom](../Assets/Scripts/Unity/RewardTestRoom.cs) · [CharacterSkillLoadout](../Assets/Scripts/Unity/CharacterSkillLoadout.cs) · [RunData](../Assets/Scripts/Core/RunData.cs) · [BattleSessionInitializer](../Assets/Scripts/Unity/BattleSessionInitializer.cs)

## 통합 순서와 검증 기준

공통 저장 계약과 장비 모델을 먼저 맞춘다. 이후 상점·이벤트·보상 UI와 규칙은 각자 개발하고, `GameManager.ShowRunScreen`과 `RunProgress`를 수정하는 변경은 합쳐서 검증한다. 상점 가격·재고 정책, 이벤트 목록·선택 효과, 보관과 장착 정책은 승인된 기획 데이터로 정한다.

| 확인 경로 | 기대 결과 |
| --- | --- |
| 상점 구매·잔액 부족·구매 없이 나가기 | 성공 건만 골드 및 장비와 재고에 한 번 반영되고, 나가기를 저장한 뒤 맵으로 돌아간다. |
| 이벤트 선택 후 재개·이전 씬 콜백 | 같은 이벤트와 선택 결과를 복원한다. 오래된 요청과 중복 완료는 두 번째 효과를 만들지 않는다. |
| 승리 직후 또는 보상 선택 도중 재개 | 저장된 HP와 보상 후보·선택 내용이 유지된다. 수령 후 다음 전투에서 장착한 스킬을 쓸 수 있다. |
| 보상 수령·스킵과 종료 | 일반 노드는 맵으로, 1·2층 보스는 다음 층 확인으로, 3층 보스는 성공 화면으로 연결된다. 패배 시 보상 화면을 열지 않는다. |
| 저장 실패와 씬 로드 실패 | 저장 실패 시 다음 화면으로 넘어가지 않으며 같은 후보를 재시도한다. 저장 성공 후 씬만 실패하면 지급을 다시 하지 않고 화면만 다시 연다. |

기존 테스트의 기준은 [RunProgressTests](../Assets/Tests/EditMode/RunProgressTests.cs)와 [RunIntegrationPlayTests](../Assets/Tests/PlayMode/RunIntegrationPlayTests.cs)에 있다. 현재 통합 테스트는 노드 진입·재개·완료, HP 인계, 실패 복구, 층 전환을 다룬다. 상점 거래와 실제 보상 지급은 각 기능 연결 후 검증할 항목이다.
