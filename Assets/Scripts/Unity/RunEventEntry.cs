using System;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    // 통합 런의 이벤트 씬(RunEvent / BuildRunEvent)에 두는 연결 담당입니다.
    // GameManager.EventEntryRequested를 받아 CommonEvent 씬의 EventManager로 저장된 이벤트를 띄우고,
    // 결과 확인 시 CompleteEvent(ticket)로 노드를 완료합니다.
    // 지출 선택지는 보상 표(GD_F{층}_EVENT_SPENT)로 금액을 표시하고, 런 골드로 선택 가능 여부를 판정합니다.
    // 결과의 골드 변화(SPENT는 표시 금액, EARN은 결과 표시 때 한 번 추첨)는 결과 확인 시 노드 완료와 함께 한 번에 저장합니다.
    // 체력·무기·전투 효과는 아직 반영하지 않습니다.
    public sealed class RunEventEntry : MonoBehaviour
    {
        public const string EventSceneName = "CommonEvent";

        private GameManager manager;
        private RunContentTicket? ticket;
        private AsyncOperation loading;
        private RewardCatalog rewards;
        private readonly System.Random random = new System.Random();

        // 표시 중인 결과가 확인 시 런 골드에 더할 값입니다.
        public int ResultGold { get; private set; }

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
            foreach (var root in scene.GetRootGameObjects())
            {
                // 통합 런 씬의 EventSystem을 쓰고, 이벤트 화면 카메라는 위에 그립니다.
                foreach (var system in root.GetComponentsInChildren<EventSystem>(true)) system.gameObject.SetActive(false);
                foreach (var camera in root.GetComponentsInChildren<Camera>(true)) camera.depth = 10;
                if (found == null) found = root.GetComponentInChildren<EventManager>(true);
            }
            if (found == null) throw new InvalidOperationException(EventSceneName + " needs an EventManager.");
            Detach();
            Events = found;
            // 보상 연결 전에는 무기 표시 없이도 결과를 확인할 수 있게 합니다.
            Events.View.RequireOutcomeDetails = false;
            Events.Floor = run.Floor;
            rewards = RewardCatalog.Load()
                ?? throw new InvalidOperationException("Missing RewardCatalog. Run Tools/Throwing World/Import Reward Tables.");
            Events.CostRule = CostRuleFor(rewards, run.Floor);
            Events.SetEntryGold(run.Gold);
            ResultGold = 0;
            Events.ResultShown += ShowResultGold;
            Events.ResultConfirmed += Confirm;
            Events.Begin(EventId);
        }

        // 선택 시점에 골드를 내는 결과(SPENT)만 비용 규칙을 돌려줍니다. 금액·변동폭은 보상 표가 정합니다.
        public static Func<EventResult, GoldRule> CostRuleFor(RewardCatalog rewards, int floor)
        {
            if (rewards == null) throw new ArgumentNullException(nameof(rewards));
            return result => result != null && result.SpendsGold
                ? rewards.Find(floor, EventRewardRules.EventSequence, EventRewardRules.GoldRuleId(floor, EventResult.SpentGold))
                : null;
        }

        // 결과가 보이는 시점에 골드 변화량을 정해 화면에 보여 줍니다. 확인 때 같은 값을 저장합니다.
        private void ShowResultGold(EventSession session)
        {
            var earn = session.Result.goldDrop == EventResult.EarnGold
                ? rewards.Find(session.Floor, EventRewardRules.EventSequence, EventRewardRules.GoldRuleId(session.Floor, EventResult.EarnGold))
                : null;
            ResultGold = EventRewardRules.ResultGold(session, earn, random);
            Events.View.SetOutcomeDetails(session.Result.scriptId, ResultGold != 0 ? $"골드 {ResultGold:+#;-#;0}" : "");
        }

        private void Confirm(EventSession session)
        {
            if (ticket.HasValue && manager != null) manager.CompleteEvent(ticket.Value, ResultGold);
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
        public static string FindEventId(StageSaveData stage, string nodeId)
        {
            if (stage == null || string.IsNullOrEmpty(nodeId)) throw new ArgumentException("Missing stage or node.");
            int colon = nodeId.LastIndexOf(':');
            var cell = nodeId.Substring(colon + 1).Split(',');
            if (cell.Length != 2 || !int.TryParse(cell[0], out int row) || !int.TryParse(cell[1], out int col))
                throw new ArgumentException("Invalid event node id: " + nodeId);
            if (stage.events != null)
                foreach (var saved in stage.events)
                    if (saved != null && saved.row == row && saved.col == col) return saved.eventId;
            throw new InvalidOperationException($"No saved event situation at {row},{col}.");
        }
    }
}
