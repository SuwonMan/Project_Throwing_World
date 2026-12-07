using System;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    // 통합 런의 이벤트 씬에 두는 연결 담당입니다. 빌드·튜토리얼은 CommonEvent 씬이 곧 이벤트 씬이고,
    // 에디터 테스트 런(RunEvent)은 CommonEvent를 덧불러옵니다.
    // GameManager.EventEntryRequested를 받아 CommonEvent 씬의 EventManager로 저장된 이벤트를 띄우고,
    // 결과 확인 시 GameManager.CompleteEvent로 효과와 노드 완료를 한 번에 저장합니다.
    // - 골드: 지출(SPENT)은 선택지에 표시한 금액, 획득(EARN)은 결과 표시 때 한 번 추첨. 런 골드로 지출 선택 가능 여부 판정
    // - 현재 체력: choice_cost "현재 체력 -N". 내고 나서 1 이상 남을 때만 선택 가능
    // - 무기: 결과 표시 때 보상 표(DR_F{층}_M2)에서 한 개 추첨해 보여 주고, 확인 시 장착 칸을 고르거나, X(확인창)로 받지 않을 수 있음
    // - 능력치: stat_level_up(S_04, S_10은 최대 체력)을 상점과 같은 레벨표로 1 올림. 현재 체력은 유지
    // - 결과 복원: 결과가 정해지면 결과 ID·골드·무기를 바로 저장하고, 재개하면 선택 화면 대신 같은 결과창을 보여 줌
    // - 전투 결과: 같은 노드에서 일반 전투로 이어지고, 승리 시 일반 전투 보상을 거쳐 완료(이벤트 전투 규칙이 생기면 교체)
    public sealed class RunEventEntry : MonoBehaviour
    {
        public const string EventSceneName = "CommonEvent";

        private GameManager manager;
        private RunContentTicket? ticket;
        private AsyncOperation loading;
        private RewardCatalog rewards;
        private readonly System.Random random = new System.Random();

        private RunEventEquipmentView equipment;
        private (string ResultId, int Gold, string Weapon)? restoring;
        // 표시 중인 결과가 전투로 이어지는지입니다. 이벤트 화면 BGM(정적 여부)을 정할 때 씁니다.
        private bool resultIsBattle;

        // 표시 중인 결과가 확인 시 런에 반영할 값입니다.
        public int ResultGold { get; private set; }
        public int ResultHpCost { get; private set; }
        public string ResultWeapon { get; private set; }
        public CharacterStat? ResultStat { get; private set; }
        // 저장된 결과로 결과창을 다시 연 경우 true입니다.
        public bool RestoredResult { get; private set; }
        public RunEventEquipmentView Equipment => equipment;

        public EventManager Events { get; private set; }
        public string EventId { get; private set; }

        // 진입 이벤트는 sceneLoaded에서 발행되므로 OnEnable에서 구독합니다(RunBattleIntegration.md 지침).
        private void OnEnable()
        {
            manager = GameManager.Instance;
            if (manager != null) manager.EventEntryRequested += Enter;
        }

        private void OnDisable()
        {
            if (manager != null) manager.EventEntryRequested -= Enter;
            Detach();
            manager = null;
            ticket = null;
        }

        private void Enter(RunContentTicket entry)
        {
            ticket = entry;
            EventId = FindEventId(manager.GetStageSnapshot(), entry.NodeId);
            var run = manager.CurrentRun;
            // 이벤트 화면 씬에 직접 놓였으면 추가 로드 없이 바로 띄웁니다.
            if (gameObject.scene.name == EventSceneName) { Show(gameObject.scene, run); return; }
            var loaded = SceneManager.GetSceneByName(EventSceneName);
            if (loaded.isLoaded) { Show(loaded, run); return; }
            loading = SceneManager.LoadSceneAsync(EventSceneName, LoadSceneMode.Additive)
                ?? throw new InvalidOperationException("Could not load " + EventSceneName + ". Add it to Build Settings.");
            loading.completed += _ =>
            {
                // 그 사이 다른 노드로 넘어갔거나 씬이 내려갔다면 오래된 콜백은 무시합니다.
                if (this == null || !isActiveAndEnabled || !ticket.HasValue || !ticket.Value.Equals(entry)) return;
                Show(SceneManager.GetSceneByName(EventSceneName), run);
            };
        }

        private void Show(Scene scene, RunData run)
        {
            EventManager found = null;
            bool additive = scene != gameObject.scene;
            foreach (var root in scene.GetRootGameObjects())
            {
                // 덧불러온 경우에는 통합 런 씬의 EventSystem과 연결 담당을 쓰므로 이벤트 화면 쪽 것은 끕니다.
                if (additive)
                {
                    foreach (var system in root.GetComponentsInChildren<EventSystem>(true)) system.gameObject.SetActive(false);
                    foreach (var other in root.GetComponentsInChildren<RunEventEntry>(true)) other.gameObject.SetActive(false);
                }
                // 이벤트 화면 카메라는 위에 그립니다.
                foreach (var camera in root.GetComponentsInChildren<Camera>(true)) camera.depth = 10;
                if (found == null) found = root.GetComponentInChildren<EventManager>(true);
            }
            if (found == null) throw new InvalidOperationException(EventSceneName + " needs an EventManager.");
            Detach();
            Events = found;
            var canvas = found.View.GetComponentInParent<Canvas>(true);
            if (canvas == null) throw new InvalidOperationException(EventSceneName + " needs a Canvas for the equipment screen.");
            if (equipment == null || equipment.gameObject.scene != scene) equipment = RunEventEquipmentView.Create(canvas.rootCanvas.transform);
            equipment.Close();
            // 무기 표시는 결과가 뜰 때 바로 채웁니다. 후보가 없어 무기가 없더라도 결과 확인은 막지 않습니다.
            Events.View.RequireOutcomeDetails = false;
            Events.Floor = run.Floor;
            rewards = RewardCatalog.Load()
                ?? throw new InvalidOperationException("Missing RewardCatalog. Run Tools/Throwing World/Import Reward Tables.");
            Events.CostRule = CostRuleFor(rewards, run.Floor);
            Events.ChoiceNote = HpNote;
            Events.SetEntryGold(run.Gold);
            Events.SetEntryHp(run.Character.CurrentHp);
            ResultGold = 0; ResultHpCost = 0; ResultWeapon = null; ResultStat = null; RestoredResult = false;
            Events.ResultShown += ShowResultGold;
            Events.ResultConfirmed += Confirm;
            resultIsBattle = false;
            Events.Begin(EventId);
            // 결과까지 저장된 상태에서 재개하면 선택 단계를 건너뛰고 같은 결과·금액·무기를 보여 줍니다.
            if (manager.SavedEventResult is { } saved)
            {
                restoring = saved;
                try { Events.ShowResult(saved.ResultId); }
                finally { restoring = null; }
                RestoredResult = true;
            }
            // 저장된 전투 결과로 다시 들어온 경우 이벤트 곡을 틀지 않고 정적을 유지합니다.
            BgmDirector.EventShown(resultIsBattle);

            manager.ReportTutorialEvent(Events);
        }

        // 선택 시점에 골드를 내는 결과(SPENT)만 비용 규칙을 돌려줍니다. 금액·변동폭은 보상 표가 정합니다.
        public static Func<EventResult, GoldRule> CostRuleFor(RewardCatalog rewards, int floor)
        {
            if (rewards == null) throw new ArgumentNullException(nameof(rewards));
            return result => result != null && result.SpendsGold
                ? rewards.Find(floor, EventRewardRules.EventSequence, EventRewardRules.GoldRuleId(floor, EventResult.SpentGold))
                : null;
        }

        // 결과창 문구입니다. 에디터 미리보기도 같은 문구를 씁니다.
        public static string StatLevelUpText(CharacterStat stat) => stat switch
        {
            CharacterStat.MaxHp => "최대 체력 레벨 +1",
            CharacterStat.MaxStamina => "최대 스태미나 레벨 +1",
            _ => "스태미나 회복 레벨 +1"
        };

        private static string HpNote(EventChoice choice)
        {
            int cost = 0;
            foreach (var r in choice.results) cost = Math.Max(cost, r.hpCost);
            return cost > 0 ? $"현재 체력 -{cost}" : null;
        }

        // 결과가 보이는 시점에 골드·체력·무기를 정해 화면에 보여 줍니다. 확인 때 같은 값을 저장합니다.
        private void ShowResultGold(EventSession session)
        {
            var result = session.Result;
            // 튜토리얼의 골드는 TutorialRun.csv 값만 씁니다. 일반 게임의 골드 수급 표는 읽지 않습니다.
            bool fixedGold = manager != null && manager.Mode == RunMode.Tutorial;
            var earn = !fixedGold && result.goldDrop == EventResult.EarnGold
                ? rewards.Find(session.Floor, EventRewardRules.EventSequence, EventRewardRules.GoldRuleId(session.Floor, EventResult.EarnGold))
                : null;
            if (restoring is { } saved)
            {
                ResultGold = saved.Gold;
                ResultWeapon = saved.Weapon;
            }
            else
            {
                ResultGold = fixedGold ? 0 : EventRewardRules.ResultGold(session, earn, random);
                ResultWeapon = result.IsWeapon && ticket.HasValue ? RollWeapon(manager.EventRewardSnapshot, ticket.Value.NodeId, session.Floor) : null;
                if (ticket.HasValue) manager.RecordEventResult(ticket.Value, result.scriptId, ResultGold, ResultWeapon);
            }
            resultIsBattle = result.IsBattle;
            // 결과가 전투로 확정되는 순간 BGM을 페이드 없이 끕니다. 전투 씬이 로드될 때까지 정적입니다.
            if (result.IsBattle && restoring == null) BgmDirector.EventBattleConfirmed();
            ResultHpCost = result.IsBattle ? 0 : result.hpCost;
            var parts = new System.Collections.Generic.List<string>();
            if (ResultGold != 0) parts.Add($"골드 {ResultGold:+#;-#;0}");
            if (ResultHpCost > 0) parts.Add($"현재 체력 -{ResultHpCost}");
            ResultStat = result.IsBattle ? null : result.StatLevelUp;
            if (ResultStat.HasValue) parts.Add(StatLevelUpText(ResultStat.Value));
            Events.View.SetOutcomeDetails(result.scriptId, string.Join("\n", parts), ResultWeapon);
        }

        // 이벤트 무기는 보상 표의 node_type 2 규칙으로 한 개 뽑습니다. 이미 받은 무기는 제외되고, 후보가 없으면 표의 대체 무기입니다.
        private string RollWeapon(RewardRun snapshot, string node, int floor)
        {
            snapshot.pending = null;
            var reward = EventRewardRules.Roll(snapshot, node, floor, null, true, rewards.weapons, rewards.entries, random);
            return reward.groups.Count > 0 && reward.groups[0].choices.Count > 0 ? reward.groups[0].choices[0] : null;
        }

        private void Confirm(EventSession session)
        {
            if (!ticket.HasValue || manager == null) return;
            var entry = ticket.Value;
            if (session.Result.IsBattle)
            {
                manager.StartEventBattle(entry);
                return;
            }
            if (string.IsNullOrEmpty(ResultWeapon))
            {
                manager.CompleteEvent(entry, ResultGold, -ResultHpCost, statLevelUp: ResultStat);
                return;
            }
            // 무기는 장착 칸을 고른 뒤 골드·체력과 함께 저장합니다. X는 확인창을 거쳐 무기 없이 골드·체력만 반영합니다.
            equipment.Open(rewards, manager.EventRewardSnapshot, ResultWeapon,
                slot => manager.CompleteEvent(entry, ResultGold, -ResultHpCost, ResultWeapon, slot, ResultStat),
                () => manager.CompleteEvent(entry, ResultGold, -ResultHpCost, statLevelUp: ResultStat));
        }

        private void Detach()
        {
            if (Events != null)
            {
                Events.ResultShown -= ShowResultGold;
                Events.ResultConfirmed -= Confirm;
            }
            Events = null;
        }

        // NodeId는 "stageId:row,col" 형식입니다. 해당 위치에 지도 생성 때 확정한 이벤트 ID(Main-00x)를 찾습니다.
        // 배정이 있는데 이 노드만 빠져 있으면 데이터 오류로 보고 예외를 냅니다.
        public static string FindEventId(StageSaveData stage, string nodeId)
        {
            if (stage == null || string.IsNullOrEmpty(nodeId)) throw new ArgumentException("Missing stage or node.");
            int colon = nodeId.LastIndexOf(':');
            var cell = nodeId.Substring(colon + 1).Split(',');
            if (cell.Length != 2 || !int.TryParse(cell[0], out int row) || !int.TryParse(cell[1], out int col))
                throw new ArgumentException("Invalid event node id: " + nodeId);
            // 배정이 하나도 없는 저장은 이벤트 배정 이전(main)에 만든 런입니다. 노드 위치로 고정된 이벤트를 씁니다.
            if (stage.events == null || stage.events.Count == 0) return StagePrototypeEvents.FallbackFor(stage.stageId, row, col);
            foreach (var saved in stage.events)
                if (saved != null && saved.row == row && saved.col == col) return saved.eventId;
            throw new InvalidOperationException($"No saved event situation at {row},{col}.");
        }
    }
}
