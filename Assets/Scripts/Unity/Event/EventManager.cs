using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 이벤트 씬의 흐름 담당입니다. StageEventView(화면)와 EventSession(상태·규칙)을 연결합니다.
    // 자원 차감·보상 지급·런 진행은 하지 않고, 결과 확인 시점을 ResultConfirmed로 알립니다.
    //
    // 통합 런 연결 예:
    //   manager.Floor = ...; manager.CostRule = ...; manager.SetEntryGold(run.Gold);
    //   manager.ResultConfirmed += session => { /* PaidGold·결과 반영 */ GameManager.Instance.CompleteEvent(ticket); };
    //   manager.Begin(savedEventId);
    public sealed class EventManager : MonoBehaviour
    {
        [SerializeField] private StageEventView view;
        [SerializeField] private int defaultEntryGold = 50;

        private readonly System.Random random = new System.Random();

        public EventSession Session { get; private set; }
        public StageEventView View => view;
        public int Floor { get; set; } = 1;
        public int EntryGold { get; private set; }
        public float EntryHp { get; private set; } = float.PositiveInfinity;
        // 선택 시점에 골드를 내는 결과의 규칙. 보상 매니저가 생기기 전까지는 바깥에서 넣어 줍니다.
        public Func<EventResult, GoldRule> CostRule { get; set; }
        // 골드 외에 선택지 버튼에 함께 보일 문구(예: "현재 체력 -10"). 없으면 null.
        public Func<EventChoice, string> ChoiceNote { get; set; }

        public event Action<EventSession> EventStarted;
        public event Action<EventSession> ResultShown;
        public event Action<EventSession> ResultConfirmed;

        private void Awake()
        {
            if (view == null) view = GetComponent<StageEventView>();
            EntryGold = defaultEntryGold;
        }

        private void OnEnable()
        {
            view.EventDisplayed += OnEventDisplayed;
            view.ChoiceSelected += OnChoiceSelected;
            view.ResultDisplayed += OnResultDisplayed;
            view.InteractionRequested += OnInteractionRequested;
        }

        private void OnDisable()
        {
            view.EventDisplayed -= OnEventDisplayed;
            view.ChoiceSelected -= OnChoiceSelected;
            view.ResultDisplayed -= OnResultDisplayed;
            view.InteractionRequested -= OnInteractionRequested;
        }

        private void Start()
        {
            if (view.CurrentEventId == null) Begin(view.InitialEventId);
        }

        // 이벤트 ID(M_EV_xx 또는 저장 ID Main-xxx)로 이벤트를 시작합니다. 선택지 비용은 이때 새로 뽑습니다.
        public void Begin(string eventId) => view.ShowEvent(eventId);

        public void SetEntryGold(int gold)
        {
            EntryGold = gold;
            if (Session == null || Session.Result != null) return;
            Session.SetEntryGold(gold);
            ApplyAvailability();
        }

        public void SetEntryHp(float hp)
        {
            EntryHp = hp;
            if (Session == null || Session.Result != null) return;
            Session.SetEntryHp(hp);
            ApplyAvailability();
        }

        // 층이 바뀌면 표가 달라지므로 결과 전이라면 같은 이벤트를 다시 시작해 비용을 새로 뽑습니다.
        public void SetFloor(int floor)
        {
            Floor = floor;
            if (Session != null && Session.Result == null && Session.Floor != floor) Begin(Session.Data.eventId);
        }

        // 에디터 미리보기용: 특정 결과를 확률과 무관하게 표시합니다.
        public void ShowResult(string scriptId) => view.ShowResult(scriptId);

        // 화면이 어떤 경로로 이벤트를 띄우든(Begin, 직접 ShowEvent) 같은 방식으로 세션을 만듭니다.
        private void OnEventDisplayed(string id)
        {
            Session = new EventSession(view.Catalog.Find(id).data, Floor, EntryGold, CostRule, random);
            if (!float.IsPositiveInfinity(EntryHp)) Session.SetEntryHp(EntryHp);
            var choices = Session.Data.choices;
            var labels = new string[choices.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                var cost = Session.IsCostShownOnChoice(i) ? $"골드 {Session.ChoiceCost(i):+#;-#;0}" : null;
                var note = ChoiceNote?.Invoke(choices[i]);
                labels[i] = cost != null && !string.IsNullOrWhiteSpace(note) ? cost + " · " + note
                    : cost ?? note ?? "";
            }
            view.SetChoiceCosts(labels);
            ApplyAvailability();
            EventStarted?.Invoke(Session);
        }

        private void OnChoiceSelected(int index)
        {
            if (Session == null || !Session.CanChoose(index)) return;
            // Unity float Random.value can return 1; integer sampling keeps Pick's [0,1) contract.
            var result = Session.Choose(index, UnityEngine.Random.Range(0, 16777216) / 16777216d);
            view.ShowResult(result.scriptId);
        }

        private void OnResultDisplayed(string id, EventResult result)
        {
            if (Session == null) return;
            if (Session.Result != result) Session.ForceResult(result.scriptId);
            ResultShown?.Invoke(Session);
        }

        private void OnInteractionRequested(string id, EventResult result)
        {
            if (Session == null || Session.Result != result) return;
            ResultConfirmed?.Invoke(Session);
            Session.Complete();
        }

        private void ApplyAvailability()
        {
            for (int i = 0; i < Session.Data.choices.Length; i++) view.SetChoiceAvailable(i, Session.CanChoose(i));
        }
    }
}
