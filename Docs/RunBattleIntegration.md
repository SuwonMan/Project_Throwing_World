# 런·전투 구조와 상점·이벤트·보상 연결 지침

빌드는 `Assets/Scenes/RunBuild/BuildRun.unity`에서 시작한다. Unity에서 테스트 모드로 전체 흐름을 확인할 때는 `Assets/Scenes/Tests/RunTest.unity`를 열고 **Run Start** 또는 **Resume Run**을 사용한다. 같은 화면의 **Battle Test Start**는 별도 체크포인트 없이 전투만 반복하는 검증 경로다.

두 런은 같은 전투·상점 규칙을 사용한다. 테스트 모드 전투에는 **몬스터 즉시 처치**가 표시되며 승리 후 일반 보상 흐름을 따른다. 상점의 **테스트 골드**에서는 보유 골드를 0부터 `GoldCatalog.MaxGold`까지의 정수로 설정할 수 있다. 테스트 모드의 이벤트에는 기존 능력치 검증 패널이 표시된다.

빌드용 런은 `RunProgress`에 저장하며 기존 런을 이어갈 수 있다. 테스트 모드의 저장은 `RunProgressTest`에 둔다. `Tools > Throwing World > Configure Run Integration Scenes`에서 빌드용 씬을 생성하고 빌드 시작 씬을 등록할 수 있다.

상점과 이벤트는 씬이 활성화된 뒤 노드 진입을 저장한다. 이벤트 구독자가 없으면 **다음** 버튼이 노드를 완료한다.

일반 전투는 현재 지역의 `NORMAL` 풀을, 보스 전투는 `BOSS` 풀을 사용한다. `ELITE` 풀도 계층마다 준비하며 이벤트는 몬스터를 추첨하지 않는다. 전투 노드 입장 확정 시 남은 항목에서 같은 확률로 한 마리를 뽑고 몬스터 ID와 레벨, 차감된 풀을 함께 저장한다. 소진된 풀은 해당 계층 진입 시 저장한 원본 목록으로 다시 채운다. 빈 풀과 누락된 풀은 `mon_gob_default` 레벨 1로 시작한다. 이어하기는 저장된 풀과 몬스터를 사용하며, 현재 카탈로그에서 필요한 몬스터나 레벨을 읽을 수 없으면 로비에서 새 런을 안내한다.

풀 원본은 [MosterPool.csv](../Assets/Data/MosterPool.csv)다. **Tools → Throwing World → Import Monster Pools**에서 `pool_id`로 두 테이블을 연결해 카탈로그를 갱신한다. **RunTestView** 인스펙터에서 **Force Land Theme For Testing**을 끄면 테스트 런도 기존 테마 선택 규칙을 사용한다. 현재 테스트 구성은 이 옵션을 켜며 육지 경로는 `PLANE → VALLEY → VOLCANO`다.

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

- `GameManager`는 씬 간에 유지된다. 맵에서 `EnterNode(stageId, row, col, mapScrollPosition)`을 받으면 `RunProgress`에 위임하고, 저장된 `RunPhase`에 따라 화면을 연다. `GameManager.CurrentRun`은 저장 성공 때마다 새 `RunData`를 반환하므로 화면 갱신 시 다시 읽는다. [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs) · [NodeMapStartGenerator](../Assets/Scripts/StageMap/NodeMapStartGenerator.cs) · [RunData](../Assets/Scripts/Core/RunData.cs)
- `RunProgress`는 `RunCheckpoint`에 HP·골드·장착 슬롯·맵 진행을 함께 저장한다. 콘텐츠 요청의 식별자는 `RunContentTicket`의 `RunId`, `SessionId`, `NodeId`, `NodeType` 네 값이다. `NodeId`는 `stageId:row,col` 형태다. 저장 실패 시 `Retry()`가 같은 후보를 다시 쓰고, 씬 로드 실패 시 이미 저장된 상태로 씬만 다시 연다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [RunCheckpoint](../Assets/Scripts/Core/RunCheckpoint.cs) · [RunBattleContracts](../Assets/Scripts/Core/RunBattleContracts.cs) · [RunSaveStore](../Assets/Scripts/Unity/Run/RunSaveStore.cs)
- `BattleSessionInitializer`는 `BattleStartData`의 계산된 `CharacterData`와 몬스터·장착 스킬을 사용한다. 입장 시 런의 최대 HP, 현재 HP, 최대 스태미나, 재생량이 전투원에 전달된다. `BattleManager`는 세션마다 생성되어 스킬 사용과 투사체 처리를 조율한다. `Combatant`가 자원과 피해를, `SkillManager`가 슬롯별 사용 조건과 쿨타임을 처리한다. [BattleSessionInitializer](../Assets/Scripts/Unity/Battle/BattleSessionInitializer.cs) · [BattleManager](../Assets/Scripts/Unity/Battle/BattleManager.cs) · [SkillManager](../Assets/Scripts/Core/SkillManager.cs)

## 현재 진행 순서

```mermaid
flowchart TD
    L[RunTest · 시작 또는 재개] -->|새 런 저장| M[Map · RunMap]
    L -->|재개| Restore[저장된 단계로 이동]
    M --> E[노드 확정 · 좌표와 스크롤 위치, 티켓 저장]
    E -->|일반 / 보스| B[Battle]
    E -->|상점| S[Shop · BuildRunShop / RunShop]
    E -->|이벤트| V[Event · CommonEvent / RunEvent]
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

플레이어 입력과 AI는 슬롯 스킬을 요청한다. 투사체 준비에 성공하면 비용과 쿨타임을 반영하고 발사한다. 접촉은 발생 시각 순으로 처리하며, 같은 시각에는 투사체끼리의 충돌이 전투원 명중보다 앞선다. 명중 피해는 공격력에 남은 내구도 ÷ 처음 내구도를 곱해, 충돌로 깎인 내구도 비율만큼 줄어든다(플레이어·몬스터 공통, `ProjectileDamage`). 최초 유효 사망에서 전투 처리와 후속 피해가 멈추고 `BattleResult`에 기존 티켓·승패·플레이어 남은 HP를 담는다. 위 반복 구간은 Unity 콜백별 책임을 나타낸다. [BattleManager](../Assets/Scripts/Unity/Battle/BattleManager.cs) · [BattleSessionContacts](../Assets/Scripts/Unity/Battle/BattleSessionContacts.cs)

`Battle` 저장에서 재개하면 같은 티켓·몬스터·입장 HP로 전투를 다시 시작한다. 이전 전투의 투사체, 쿨타임, 소모 스태미나는 이어지지 않는다. `Reward` 저장에서 재개하면 새 전투를 만들지 않고 오버레이를 띄운다. 승리 직후에는 노드가 진행 중이며, 보상 완료를 저장해야 다음 노드를 선택할 수 있다. 패배는 해당 노드를 완료 처리하지 않고 런을 종료한다. 맵 복귀 시에는 입장 직전 스크롤 위치를 복원한다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs) · [StageStartSelectionView](../Assets/Scripts/StageMap/StageStartSelectionView.cs)

## 전투·상점 임시 배경

프로토타입에서는 현재 런의 계층으로 배경을 선택한다. 1계층은 `PLANE`, 2계층은 `VALLEY`, 3계층은 `VOLCANO`다. CSV의 지역 ID는 `VOLCANO`이며 이미지 ID는 기존 `PANEL_VALCANO`와 `FLOOR_VALCANO`를 사용한다. 런 없이 실행한 전투 씬은 1계층 배경을 표시한다.

전투와 상점은 화면 전체에 패널을 표시하고 그 위에 기존 게임 콘텐츠를 그린다. 바닥을 켜면 패널과 기존 게임 콘텐츠 사이에 표시된다. 원본 매핑은 [Backgrounds.csv](../Assets/Data/Backgrounds.csv)에 있다. 매핑을 변경한 뒤 Unity의 **Tools → Throwing World → Import Prototype Backgrounds**에서 배경 카탈로그를 갱신한다.

[PrototypeBackgroundCatalog](../Assets/Resources/Backgrounds/PrototypeBackgroundCatalog.asset)의 인스펙터에서 **Show Floor**를 켜면 다음 전투·상점 진입부터 바닥이 표시된다. 기본값은 끔이다.

## 담당자별 연결

| 담당 | 현재 진입점 | 구현할 연결 |
| --- | --- | --- |
| 상점 | 두 런의 상점은 `ShopEntryRequested(ticket)`을 발행한다. | `RunShopView`가 저장된 상품과 `CurrentRun` 잔액을 표시한다. 나가기는 `CompleteShop(ticket)`을 호출한다. |
| 이벤트 | 두 런의 이벤트는 `EventEntryRequested(ticket)`을 발행한다. | 이벤트 UI에서 티켓과 `CurrentRun`으로 선택지를 표시한다. 완료는 `CompleteEvent(ticket)`을 호출한다. |
| 보상 | 전투 씬의 `Reward` 분기에서 골드 보상을 수령하거나 건너뛴다. 수령은 잔액과 수령 여부를 함께 저장하고, 화면을 마칠 때 노드를 완료한다. | 장비 보상의 추첨, 선택, 교체를 기존 장착 슬롯 규칙과 연결한다. |

### 공통으로 먼저 합의할 저장 계약

1. 화면은 티켓과 저장된 스냅샷으로 초기화한다. 화면에서 선택한 항목 ID나 슬롯 번호를 `GameManager`에 전달한다. `RunProgress`는 현재 단계, 전체 티켓, 입력 유효성 및 잔액을 확인하고 변경 후보를 작성한다. 숫자 계산과 선택 규칙은 Core에서, uGUI·씬·SO 연결은 Unity에서 처리한다.
2. **씬 안에서 이어지는 조작**은 저장 성공 후 현재 화면을 갱신한다. `GameManager.ChangeStatLevel(ticket, sourceScene, stat, delta)`에는 진입 이벤트의 티켓과 요청을 만든 컨트롤러의 씬을 전달한다. 지연 콜백은 요청을 시작할 때 두 값을 캡처한다. 첫 저장과 재시도 모두 저장 성공 후 `RunStatsChanged`를 발행한다. 가격이 있는 구매에는 골드 차감과 성장 적용을 하나의 저장 후보로 묶는다. 노드 완료는 `RunProgress.Complete`를 재사용하고 저장 성공 후 라우팅한다.
3. 골드·HP·장비 변경과 해당 조작의 처리 기록을 한 `RunCheckpoint` 후보에 넣는다. 최종 확정에서는 같은 후보에 노드 완료도 함께 넣는다. `CopyForChange()`는 현재 `stages` 목록만 별도로 복사하므로, 새 조작에서 수정할 `RunSavedSlot`, 슬롯 목록, 콘텐츠별 목록·객체는 함께 복사한다. `Saved`, 원본 SO 및 이전 스냅샷에서 읽은 항목은 읽기 전용으로 취급한다.
4. 단계 변경 후에는 이전 티켓을 거부한다. 같은 단계에서 반복 가능한 구매나 수령은 티켓과 함께 상품 ID 및 거래 ID 또는 저장된 수령 상태를 검사한다. 저장 실패 시 새로 계산하거나 추첨하지 않고 `pendingWrite`의 동일 후보를 재시도한다. 씬을 떠나면 구독을 해제하고, 같은 티켓으로 재개될 때 이전 씬의 비동기 콜백도 취소한다.
5. 새 저장 필드의 초기값과 복원 규칙을 정의한다. 현재 버전 3은 세 능력치 레벨과 계산된 수치, 현재 계층의 몬스터 풀을 보존한다. 버전 1과 2를 발견하면 새 런 시작을 안내한다. [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [RunCheckpoint](../Assets/Scripts/Core/RunCheckpoint.cs) · [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs)

### 상점 담당자

- `RunShopView`는 `OnEnable`에 `ShopEntryRequested`를 구독하고 `OnDisable`에서 해제한다. 계층 진입 때 공용 확률표를 저장한다. 각 상점의 첫 진입 때 재고와 가격을 별도로 저장하며 이어하기에서 복원한다.
- `Tools > Throwing World > Import Shop Tables`가 기본 드랍 CSV, `ShopPoolEntry.csv`, `ShopSkillAlias.csv`, `shop_default_price.csv`를 읽어 `ShopCatalog.asset`을 갱신한다. 빈 기본 드랍 풀은 `ShopPoolEntry.csv`의 후보를 사용한다. 판매를 중단한 임시 무기는 후보 행에서 제거하고 `ShopSkillAlias.csv`의 ID를 보존해야 이미 장착한 저장에서도 해석된다. [ShopCatalogImporter](../Assets/Scripts/Editor/Importers/ShopCatalogImporter.cs)
- 상점 가격 = (기본가 ± 변동폭) × 층 가중치(`Gold.csv`)이며 현재 가중치는 1층 1.0 / 2층 0.9 / 3층 1.2이다. 기본가는 일반 50±10, 레어 150±30, 전설 300±45, 스탯 100(체력·스태미나·회복)이다. 1층 상점 가격(스탯 100, 일반 50±10)을 유지하면서 2층·3층 스탯 가격을 90·120, 레어를 135±27·180±36으로 맞추려고 정한 값이라 층이 올라도 가중치가 단조 증가하지 않는다. 골드 드랍(`GoldDrop.csv`)은 획득 항목(일반 전투·엘리트·보스·이벤트 획득)을 이전 값의 약 1.3배로 올렸고, 소모(SPENT) 항목은 이벤트 구매 가격이므로 유지했다. 임포트 전에 두 CSV를 같이 바꿔야 한다.
- 무기는 장착 확정 시 골드 차감, 장비 교체, 품절을 한 번에 저장한다. 능력치는 골드 차감, 레벨 증가, 구매 한도 소진을 함께 저장한다. 최대 HP 구매 시 `35/50`은 `60/75`가 된다. 구매 후에도 `Shop` 단계가 유지되며 나가기에서 노드를 완료한다. [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs) · [RunProgress.Shop](../Assets/Scripts/Core/RunProgress.Shop.cs)

### 이벤트 담당자

- 이벤트 씬(빌드·튜토리얼 `CommonEvent`, 에디터 테스트 런 `RunEvent`)에서 `Awake` 또는 `OnEnable`에 `GameManager.EventEntryRequested`를 구독한다. 진입 이벤트는 `sceneLoaded`에서 발행된다. `OnDisable`에서 해제한다. 이벤트로 최대 체력이 증가하더라도 현재 체력을 유지한다. 최대 체력이 줄어들면 현재 체력을 새 최대 체력 이하로 보정한다.
- `CompleteEvent(ticket)`은 현재 선택 효과 없이 해당 노드를 완료하는 호출이다. 선택 즉시 이벤트가 끝난다면 골드·HP·장비 효과와 노드 완료를 함께 저장한다. 결과 화면을 거친다면 선택과 화면 단계를 저장해 재개 시 같은 결과를 표시하고, 이미 적용한 효과는 완료 시 재처리하지 않는다. `GoldRule.CanAfford`는 변동폭을 포함한 최대 지출 기준을 검사한다. 예를 들어 1층 `GD_F1_EVENT_SPENT`는 15골드부터 선택할 수 있다.
- 현재 구현: `RunEventEntry`가 저장된 이벤트를 `CommonEvent` 씬으로 표시한다. 빌드·튜토리얼은 `CommonEvent`를 바로 불러오고, 에디터 테스트 런만 `RunEvent`에서 덧불러온다. 이전의 `BuildRunEvent`·`TutorialEvent`는 파일만 남기고 빌드 목록에서 뺐다. 결과 확인 시 `GameManager.CompleteEvent(ticket, goldDelta, hpDelta, weapon, slot)` → `RunProgress.CompleteEvent`([RunProgress.Event](../Assets/Scripts/Core/RunProgress.Event.cs))가 골드·현재 체력·무기와 노드 완료를 한 파일에 저장한다. 지출(SPENT)은 선택지에 표시한 금액, 획득(EARN)은 결과 표시 때 한 번 추첨한 금액이며 전투 결과(ELITE)의 골드는 0이다. `choice_cost`의 "현재 체력 -N"은 내고 나서 1 이상 남을 때만 선택할 수 있다. 무기 결과는 보상 표 node_type 2 규칙으로 한 개를 뽑아 결과창에 보여 주고, 확인 후 장착 화면에서 칸을 고른다. 장착 화면의 X는 상점처럼 받지 않기이며, 확인창(취소·받지 않기 확인)을 거친 뒤 무기 없이 골드·체력만 반영한다. 이벤트 무기는 전투 보상과 같은 출처(`BattleReward`)로 기록되고 `acquiredRewards`에 남아 이후 추첨에서 제외된다. 결과가 정해지면 `RecordEventResult`로 결과 ID·골드 변화·뽑힌 무기를 `RunCheckpoint.eventResultId/eventResultGold/eventResultWeapon`에 바로 저장하고, 결과 확인 전에 재개하면 선택 화면 대신 같은 결과창을 보여 준다. 이 값은 `Event` 단계에서만 허용되며 노드 완료·전투 전환 시 지운다. `PreviewChanges.csv`의 `stat_level_up`(M_EV_S_04, M_EV_S_10은 `max_hp`)은 상점과 같은 레벨 표로 해당 능력치를 1레벨 올린다. 이미 최대 레벨이면 변화 없이 완료하고, 최대 체력이 올라도 현재 체력은 유지한다. 전투 결과(M_EV_S_02)는 `StartEventBattle`로 같은 노드(노드 종류 `Event`, 같은 티켓)에서 NORMAL 풀 몬스터와 일반 전투를 시작하고, 승리 시 일반 전투 골드·무기 보상을 거쳐 완료, 패배 시 런이 끝난다. 이를 위해 `Battle`·`Reward` 단계 검증이 이벤트 노드도 허용한다. 이벤트 전용 전투 규칙이 생기면 이 전이를 교체한다. [RunEventEntry](../Assets/Scripts/Unity/Event/RunEventEntry.cs) · [EventRewardRules](../Assets/Scripts/Core/EventRewardRules.cs)
- 이벤트 전투가 기획에 포함되면 별도 전이가 필요하다. 현재 검증은 `Battle`·`Reward` 단계에서 `Battle` 또는 `Boss` 노드만 허용한다. 이벤트 노드의 원래 정체성을 보존한 채 전투 입장, 승패 후속 처리와 재개 경로를 정의한다. [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs) · [RunProgress](../Assets/Scripts/Core/RunProgress.cs) · [GoldDrop.csv](../Assets/Data/GoldDrop.csv)

### 보상 담당자

- 승리 체크포인트에 계층과 노드 종류에 맞는 골드 규칙 ID와 추첨액을 저장한다. `RewardCatalog.FindBattleGold()`는 `Battle`을 일반 보상 `1`로, `Boss`를 보스 보상 `3`으로 매핑한다. 재개 시 같은 추첨액을 표시한다. [RewardCatalog](../Assets/Scripts/Unity/Catalogs/RewardCatalog.cs) · [RunProgress](../Assets/Scripts/Core/RunProgress.cs)
- 골드를 받으면 `RunCheckpoint.gold`와 `rewardGoldTaken`을 같은 후보에 담는다. 상한에서 잔액이 그대로여도 수령 완료를 기록한다. 건너뛰기나 수령 후 다음 단계는 노드만 완료하며, 완료한 노드의 보상은 다시 열리지 않는다. 통합 런의 골드 지급은 런 체크포인트 한 파일에서 처리하고, 독립 테스트의 `RewardSession`은 기존 테스트 파일을 사용한다. [GameManager](../Assets/Scripts/Unity/Run/GameManager.cs) · [RunCheckpoint](../Assets/Scripts/Core/RunCheckpoint.cs) · [RewardSession](../Assets/Scripts/Unity/Reward/RewardSession.cs)
- 보상 CSV는 `Tools > Throwing World > Import Reward Tables`로 `Assets/Resources/RewardCatalog.asset`을 생성·갱신한다. 장비 보상을 연결할 때는 `NodeRewardRules.Roll/Select/Complete`의 추첨·선택과 스킵 규칙을 재사용한다. 현재 후보와 대체 보상의 고유 ID 16개는 `Skill_Master.csv`와 `Skill_Status.csv`에 모두 있다. 지급 전에 씬에서 사용하는 `SkillCatalog`와 투사체 설정에서도 해석되는지 확인한다. `ResolveSlots()`는 미등록 ID에서 예외를 낸다. [RewardCatalogImporter](../Assets/Scripts/Editor/Importers/RewardCatalogImporter.cs) · [BattleSessionInitializer](../Assets/Scripts/Unity/Battle/BattleSessionInitializer.cs)
- 2계층 레어 스킬 15종(`SK_TAINTEDCRYSTAL`~`SK_BRICK`, 하단 20~24·중단 25~29·상단 30~34번)을 `Skill_Master`·`Skill_Status`·`Skill_Resource`·`Projectile`·`Projectile_Resource`·`RewardSkillStats`·`WeaponDropEntry`(`POOL_F2_BASE`)에 추가했다. 수치는 2계층 기획서 12월 2일 표를 따른다. 스프라이트는 `Assets/Resources/Skills/Sprites/SPR_<이름>.png`이며 `.meta`는 Unity가 임포트 때 만든다. 임포트 순서는 `Import Skill CSV`(스킬) → `Import Projectile CSV` → `Import Skill Resources` → `Import Reward Tables` → `Import Shop Tables`이다. 스프라이트는 1계층과 같은 48×48 캔버스(긴 변 약 34~40px)로 줄여 두었다. `WeaponDropEntry`의 `POOL_F2_BASE` 실제 행이 있으면 `Import Shop Tables`가 이를 상점 후보로 쓰므로(모두 레어) 2계층 상점에 새 스킬 15종이 나오고 `ShopPoolEntry.csv`의 임시 F2 행(`SK_SHOP_TMP_F2_*`)은 무시된다(별칭 정의는 유지). 충돌 효과·사운드 `*_GLASS`·`*_ROCK`과 `SFX_FLY_HOLY` 리소스 파일이 없어 전투 중 경고만 출력된다.
- 보상 테스트 화면의 보관칸 25개와 전투 시작 장착 3~5칸의 관계는 합의가 필요하다. 보관 인벤토리가 필요하면 통합 런에 보관 목록을 추가하고 전투 장착 슬롯은 기존 `RunSavedSlot`으로 전달한다. 슬롯 배열 위치 `index + 1`이 전투 `slotId`이고 `instanceId`는 장비 인스턴스 식별자다. 같은 `skillId`가 여러 칸에 있어도 인스턴스 ID는 구별한다. 보상 UI의 교체 번호는 0부터 시작한다. 현재 전투는 `SkillId`로 스킬을 해석하며 `EnhancementLevel`, `CombinationId`의 전투 효과는 연결돼 있지 않다. [RewardTestRoom](../Assets/Scripts/Unity/Reward/RewardTestRoom.cs) · [CharacterSkillLoadout](../Assets/Scripts/Unity/Battle/CharacterSkillLoadout.cs) · [RunData](../Assets/Scripts/Core/RunData.cs) · [BattleSessionInitializer](../Assets/Scripts/Unity/Battle/BattleSessionInitializer.cs)

## 통합 순서와 검증 기준

공통 저장 계약과 장비 모델을 먼저 맞춘다. 이후 상점·이벤트·보상 UI와 규칙은 각자 개발하고, `GameManager.ShowRunScreen`과 `RunProgress`를 수정하는 변경은 합쳐서 검증한다. 상점 가격·재고 정책, 이벤트 목록·선택 효과, 보관과 장착 정책은 승인된 기획 데이터로 정한다.

| 확인 경로 | 기대 결과 |
| --- | --- |
| 상점 구매·잔액 부족·구매 없이 나가기 | 성공 건만 골드 및 장비와 재고에 한 번 반영되고, 나가기를 저장한 뒤 맵으로 돌아간다. |
| 이벤트 선택 후 재개·이전 씬 콜백 | 같은 이벤트와 선택 결과를 복원한다. 오래된 요청과 중복 완료는 두 번째 효과를 만들지 않는다. |
| 승리 직후 또는 골드 수령 후 재개 | 저장된 HP, 추첨액, 잔액, 수령 여부가 유지된다. 이어하기에서 골드를 다시 지급하지 않는다. |
| 보상 수령·스킵과 종료 | 일반 노드는 맵으로, 1·2층 보스는 다음 층 확인으로, 3층 보스는 성공 화면으로 연결된다. 패배 시 보상 화면을 열지 않는다. |
| 저장 실패와 씬 로드 실패 | 저장 실패 시 다음 화면으로 넘어가지 않으며 같은 후보를 재시도한다. 저장 성공 후 씬만 실패하면 지급을 다시 하지 않고 화면만 다시 연다. |

현재 통합 테스트는 노드 진입·재개·완료, HP 인계, 골드 수령, 실패 복구, 층 전환, 상점 구매 및 다음 전투의 조합 수치를 다룬다. [RunProgressTests](../Assets/Tests/EditMode/RunProgressTests.cs) · [RunIntegrationPlayTests](../Assets/Tests/PlayMode/RunIntegrationPlayTests.cs)
- 보상 카드와 장착 화면 표시(플레이 테스트 피드백 반영): 보상 카드는 좌상단에 라인 아이콘, 하단에 스킬 자체의 공격력·내구도 아이콘과 수치를 보여 주고, 서브가 합산된 값은 칸을 고른 뒤 장착 화면에서 확인한다. 쿨타임과 투사체 도착 시간은 수치 대신 빠름/중간/느림으로 표시하며, 구간은 skill_rarity 1 스킬 15종을 메인 1 + 서브 0~4로 조합했을 때 나오는 평균값 범위(쿨타임 0.75~3.0초, 도착 1.0~2.2초)를 3등분한 값이다. 쿨타임은 1.5초 이하 빠름·2.25초 이하 중간·초과 느림, 도착은 1.4초 이하 빠름·1.8초 이하 중간·초과 느림이며, 새 등급 스킬이 들어오면 `SkillTiers` 상수를 갱신한다. 장착 화면의 변화 수치는 공격력·내구도 상승, 쿨타임·코스트·도착 감소가 초록, 반대가 빨강이다(쿨타임·도착은 단계가 바뀔 때만 색이 바뀐다). 보상 화면의 `전부 수령` 버튼은 골드를 먼저 받고 받을 스킬이 있으면 장착 창을 연다. 장착을 마치면 다음 스킬의 장착 창이 이어서 뜨고 모두 끝나면 노드를 완료한다. 장착할 수 있는 슬롯이 하나도 없으면 골드만 받고 "장착할 슬롯이 없습니다."를 표시하며, 한 묶음에 선택지가 둘 이상이면 카드에서 직접 고른다. [SkillTier](../Assets/Scripts/Core/SkillTier.cs) · [RewardSelectionView](../Assets/Scripts/Unity/Reward/RewardSelectionView.cs) · [EquipmentSelectionView](../Assets/Scripts/Unity/Reward/EquipmentSelectionView.cs)
