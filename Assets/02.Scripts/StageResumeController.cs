using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Resume prompts and app suspension; content adapters own preparation and outcomes.</summary>
public sealed class StageResumeController : MonoBehaviour
{
    private StageStartSelectionView map;
    private StageSaveSession save;
    private IReadOnlyDictionary<(int row, int col), StageContent> content;
    private GameObject overlay;
    private Text message;
    private GameObject yes, no;
    private RectTransform resultFooter;
    private bool resultCanMove;
    public event Action ResultMoveRequested;
    private Action yesAction, noAction;
    private float remaining, priorTimeScale;
    private string previousState;
    public string State { get; private set; } = "Idle";
    public bool IsPaused => State == "Paused";
    public event Action<StageResumeAction> ResumeRequested;
    public event Action<bool> PauseChanged;

    public void Initialize(StageStartSelectionView view, StageSaveSession session,
        IReadOnlyDictionary<(int row, int col), StageContent> assignment)
    {
        map = view; save = session; content = assignment;
#if UNITY_EDITOR
        GetComponent<StageBattlePreview>()?.AttachResume(this);
#endif
        if (save == null) return;
        if (save.Data.abandoned) ShowAbandoned();
        else if (save.LoadedExisting) ShowPrompt();
    }

    public void ShowPrompt()
    {
        State = "Prompt"; map.LockInput(true);
        Show("마지막 지점부터 시작하시겠습니까?", "예", AcceptResume, "아니요", RequestAbandon);
    }

    public void RequestAbandon()
    {
        if (State != "Prompt") return;
        State = "ConfirmAbandon";
        Show("정말 포기하시겠습니까?", "포기", ConfirmAbandon, "취소", ShowPrompt);
    }

    public void ConfirmAbandon()
    {
        if (State != "ConfirmAbandon") return;
        try { save.Abandon(); ShowAbandoned(); }
        catch (Exception error) { ShowBlocked(); Debug.LogError("런 포기 저장 실패: " + error.Message, this); }
    }

    private void ShowAbandoned()
    {
        State = "Abandoned"; map.LockInput(true);
        Show("런을 포기했습니다.", null, null);
    }

    public void AcceptResume()
    {
        if (State != "Prompt") return;
        if (GetComponent<StageRunController>()?.HandleResume() == true) return;
        bool battle = save.Data.hasPending && content.TryGetValue((save.Data.pending.row, save.Data.pending.col), out var type)
            && (type == StageContent.Battle || type == StageContent.Boss);
        var action = StageResumeRules.Decide(save.Data, battle);
        if (action == StageResumeAction.Map) { State = "Idle"; Hide(); map.LockInput(false); return; }
        // Result recovery is routed to the content adapter, never displayed over the map.
        if (action == StageResumeAction.MissingVitals) { State = "Blocked"; Show("이전 저장에 전투 체력 정보가 없어 재개할 수 없습니다.", null, null); return; }
        if (action == StageResumeAction.EnterContent)
        {
            State = "Countdown"; remaining = 3f;
            Show("3초 후 콘텐츠에 진입합니다.", null, null, null, null, false);
            return;
        }
        Dispatch(action);
    }

    private void Dispatch(StageResumeAction action)
    {
        State = "Content"; Hide(); map.LockInput(false);
        if (ResumeRequested != null) ResumeRequested(action);
        else ShowBlocked();
    }

    public void ShowBlocked()
    {
        State = "Blocked"; map.LockInput(true);
        Show("지금은 콘텐츠를 진행할 수 없습니다.", null, null);
    }

    public void ShowBattleResult(bool canMove)
    {
        State = "Result"; map.LockInput(true); resultCanMove = canMove;
        Show("승리", "이동", AcknowledgeResult);
        overlay.GetComponent<Image>().color = new Color(0.08f, 0.06f, 0.04f, 1f);
        if (resultFooter == null)
        {
            resultFooter = Rect("BattleResultControls", overlay.transform, Vector2.zero, new Vector2(1, 0));
            resultFooter.pivot = new Vector2(0.5f, 0);
            resultFooter.sizeDelta = new Vector2(0, 100);
        }
        // Match the map's StageStartControls / ConfirmMove anchors and size exactly.
        var button = (RectTransform)yes.transform;
        button.SetParent(resultFooter, false);
        button.anchorMin = new Vector2(0.75f, 0.15f); button.anchorMax = new Vector2(0.98f, 0.85f);
        button.offsetMin = button.offsetMax = Vector2.zero;
        yes.GetComponent<Button>().interactable = canMove;
    }

    public void AcknowledgeResult()
    {
        if (State != "Result" || !resultCanMove || ResultMoveRequested == null) return;
        if (!map.SaveCheckpoint(data => { data.resultPending = false; data.followUpComplete = false; data.outcome = null; })) return;
        resultCanMove = false;
        State = "Returning"; Hide();
        ResultMoveRequested();
    }

    public void ReturnedToMap()
    {
        State = "Idle"; map.LockInput(false);
        GetComponent<StageRunController>()?.HandleResume();
    }

    public void ShowRunMessage(string state, string text, string accept, Action action,
        string secondary = null, Action secondaryAction = null)
    {
        State = state; map.LockInput(true);
        Show(text, accept, action, secondary, secondaryAction);
        if (secondary != null) no.GetComponent<Button>().interactable = secondaryAction != null;
    }

    public void ShowDefeat()
    {
        State = "Defeated"; map.LockInput(true);
        Show("패배 · 런이 종료되었습니다.", null, null);
        overlay.GetComponent<Image>().color = new Color(0.08f, 0.06f, 0.04f, 1f);
    }

    public void PauseContent()
    {
        if (IsPaused || (State != "Countdown" && ((State != "Content" && State != "Idle") || !map.RequestedNode.HasValue || !string.IsNullOrEmpty(map.SavedData?.outcome)))) return;
        previousState = State; priorTimeScale = Time.timeScale;
        State = "Paused"; Time.timeScale = 0; PauseChanged?.Invoke(true);
        Show("일시 정지", "게임 재개", ResumePaused);
    }

    public void ResumePaused()
    {
        if (!IsPaused) return;
        State = previousState; Time.timeScale = priorTimeScale; PauseChanged?.Invoke(false);
        if (State == "Countdown") Show("곧 콘텐츠에 진입합니다.", null, null, null, null, false);
        else Hide();
    }

    private void Update()
    {
        if (State != "Countdown") return;
        remaining -= Time.unscaledDeltaTime;
        message.text = Mathf.Max(0, Mathf.CeilToInt(remaining)) + "초 후 콘텐츠에 진입합니다.";
        if (remaining <= 0) Dispatch(StageResumeAction.EnterContent);
    }
    private void OnApplicationPause(bool paused) { if (paused && map != null) PauseContent(); }
#if !UNITY_EDITOR
    private void OnApplicationFocus(bool focused) { if (!focused && map != null) PauseContent(); }
#endif

    private void Show(string text, string accept, Action onAccept, string decline = null, Action onDecline = null, bool blocking = true)
    {
        if (overlay == null) BuildOverlay();
        overlay.SetActive(true);
        overlay.GetComponent<Canvas>().enabled = true;
        overlay.GetComponent<Image>().raycastTarget = blocking;
        overlay.GetComponent<Image>().color = blocking ? new Color(0, 0, 0, 0.85f) : Color.clear;
        var acceptRect = (RectTransform)yes.transform;
        acceptRect.SetParent(overlay.transform, false);
        acceptRect.anchorMin = new Vector2(0.25f, 0.3f); acceptRect.anchorMax = new Vector2(0.48f, 0.42f);
        acceptRect.offsetMin = acceptRect.offsetMax = Vector2.zero;
        yes.GetComponent<Button>().interactable = true;
        no.GetComponent<Button>().interactable = true;
        message.text = text; yesAction = onAccept; noAction = onDecline;
        yes.SetActive(accept != null); no.SetActive(decline != null);
        yes.GetComponentInChildren<Text>().text = accept; no.GetComponentInChildren<Text>().text = decline;
    }
    private void Hide() { if (overlay != null) overlay.SetActive(false); }
    private void BuildOverlay()
    {
        overlay = new GameObject("StageResumeOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(Image));
        SceneManager.MoveGameObjectToScene(overlay, gameObject.scene);
        var canvas = overlay.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        var scaler = overlay.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
        var mapScaler = map.GetComponentInParent<CanvasScaler>();
        if (mapScaler != null)
        {
            scaler.uiScaleMode = mapScaler.uiScaleMode;
            scaler.referenceResolution = mapScaler.referenceResolution;
            scaler.screenMatchMode = mapScaler.screenMatchMode;
            scaler.matchWidthOrHeight = mapScaler.matchWidthOrHeight;
            scaler.scaleFactor = mapScaler.scaleFactor;
        }
        message = Label("Message", overlay.transform, new Vector2(0.1f, 0.55f), new Vector2(0.9f, 0.75f));
        yes = MakeButton("ResumeYes", new Vector2(0.25f, 0.3f), new Vector2(0.48f, 0.42f), () => yesAction?.Invoke());
        no = MakeButton("ResumeNo", new Vector2(0.52f, 0.3f), new Vector2(0.75f, 0.42f), () => noAction?.Invoke());
    }
    private GameObject MakeButton(string name, Vector2 min, Vector2 max, Action action)
    {
        var rect = Rect(name, overlay.transform, min, max);
        var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(0.5f, 0.32f, 0.12f);
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        button.onClick.AddListener(() => action());
        Label("Label", rect, Vector2.zero, Vector2.one);
        return rect.gameObject;
    }
    private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false);
        rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
    }
    private static Text Label(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var text = Rect(name, parent, min, max).gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = 32;
        text.alignment = TextAnchor.MiddleCenter; text.color = Color.white; text.raycastTarget = false; return text;
    }
    private void OnDestroy()
    {
        if (IsPaused) Time.timeScale = priorTimeScale;
        if (overlay != null) Destroy(overlay);
    }
}
