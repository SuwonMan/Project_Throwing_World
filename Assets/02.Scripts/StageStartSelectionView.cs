using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Runtime-only UI over the existing map; scene and prefab assets remain untouched.</summary>
public sealed class StageStartSelectionView : MonoBehaviour
{
    private StageStartSelection selection;
    private readonly Dictionary<(int row, int col), Button> buttons = new Dictionary<(int, int), Button>();
    private ScrollRect scroll;
    private RectTransform focusBounds;
    private Vector2 focusViewportSize;
    private bool focusLayoutPending;
    private Image selectionCircle;
    private Sprite[] circleFrames;
    private (int row, int col)? displayedSelection;
    private float circleElapsed;
    private const float CircleFrameSeconds = 0.06f;
    private GameObject footer;
    private Button confirmButton;
    private readonly HashSet<(int row, int col)> markedCompleted = new HashSet<(int, int)>();
#if UNITY_EDITOR
    [Header("개발용 상태 · 플레이어 화면에는 표시되지 않음")]
    [SerializeField, TextArea] private string developmentStatus;
#endif
    private Text buttonText;
    private StageSaveSession saveSession;
    private bool saveFault;
    private bool resumePending;
    public StageSaveData SavedData => saveSession?.Data;
    public bool ContentActive => selection != null && selection.ContentActive;
    public bool HasSaveFault => saveFault;
    public void LockInput(bool locked) { resumePending = locked; Refresh(); }
    public bool SaveCheckpoint(Action<StageSaveData> update)
    {
        if (saveSession == null) return true;
        if (saveFault) return false;
        try { var candidate = saveSession.CopyData(); update(candidate); StageResumeRules.Validate(candidate); saveSession.Save(candidate); return true; }
        catch (Exception error) { saveFault = true; Refresh(); Debug.LogError("스테이지 저장 실패: " + error.Message, this); return false; }
    }
    public event Action<int, int> ConfirmationRequested;
    public (int row, int col)? RequestedNode => selection?.Requested;

    public void Initialize(Dictionary<(int row, int column), RectTransform> nodes,
        IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph = null)
    {
        if (selection != null) throw new InvalidOperationException("Selection UI already initialized.");
        var starts = new List<(int, int)>();
        foreach (var key in nodes.Keys) if (key.row == 1) starts.Add(key);
        selection = graph == null ? new StageStartSelection(starts) : new StageStartSelection(graph);
        scroll = GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.transform.parent == null)
            throw new InvalidOperationException("A parent map ScrollRect is required.");

        foreach (var pair in nodes)
        {
            var node = pair.Value;
            var image = node.GetComponent<Image>();
            if (image == null) throw new InvalidOperationException("Map node Image missing.");
            var key = pair.Key;
            var button = node.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => SelectNode(key.row, key.column));
            buttons.Add(key, button);
        }

        circleFrames = Resources.LoadAll<Sprite>("StageMap/SelectionCircle");
        Array.Sort(circleFrames, (a, b) => string.CompareOrdinal(a.name, b.name));
        if (circleFrames.Length != 8)
            throw new InvalidOperationException("Selection circle requires eight imported sprite frames.");
        var circleRect = MakeRect("SelectionCircle", transform);
        selectionCircle = circleRect.gameObject.AddComponent<Image>();
        selectionCircle.raycastTarget = false;
        selectionCircle.preserveAspect = true;
        selectionCircle.gameObject.SetActive(false);
        // Sibling of ScrollRect: fixed to the screen, not to the scrolling parchment.
        var rect = MakeRect("StageStartControls", scroll.transform.parent);
        footer = rect.gameObject;
        rect.anchorMin = new Vector2(0, 0);
        rect.anchorMax = new Vector2(1, 0);
        rect.pivot = new Vector2(0.5f, 0);
        rect.sizeDelta = new Vector2(0, 100);
        var buttonRect = MakeRect("ConfirmMove", rect);
        buttonRect.anchorMin = new Vector2(0.75f, 0.15f);
        buttonRect.anchorMax = new Vector2(0.98f, 0.85f);
        buttonRect.offsetMin = buttonRect.offsetMax = Vector2.zero;
        var buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.color = new Color(0.5f, 0.32f, 0.12f, 1);
        confirmButton = buttonRect.gameObject.AddComponent<Button>();
        confirmButton.targetGraphic = buttonImage;
        confirmButton.navigation = new Navigation { mode = Navigation.Mode.None };
        confirmButton.onClick.AddListener(RequestConfirmation);
        buttonText = MakeText("Label", buttonRect, Vector2.zero, Vector2.one);
        buttonText.text = "이동 확정";
        Refresh();
    }

    public void SelectNode(int row, int col)
    {
        if (!saveFault && !resumePending && selection != null && selection.TrySelect((row, col))) Refresh();
    }

    public void RequestConfirmation()
    {
        if (saveFault || resumePending || selection == null || !selection.TryRequestConfirmation()) return;
        Refresh();
        var target = selection.Requested.Value;
        if (saveSession != null)
        {
            if (!Persist(selection)) return;
            selection.TryConfirmSaved(target);
            Refresh();
        }
        if (ConfirmationRequested == null)
            Debug.Log($"이동 확정 요청: {target.row}행 {target.col}열. 콘텐츠 진입 연결을 기다립니다.", this);
        else ConfirmationRequested(target.row, target.col);
    }

    /// <summary>Call only after the persistence integration has verified a successful save.</summary>
    public bool ConfirmSaved(int row, int col)
    {
        if (saveFault || resumePending || selection == null) return false;
        if (saveSession != null && selection.Confirmed == (row, col)) return true;
        if (!selection.TryConfirmSaved((row, col))) return false;
        Refresh();
        return true;
    }

    // Integration entry points. Neither method manufactures a successful save or battle result.
    public bool BeginPreparedContent(int row, int col)
    {
        if (saveFault || resumePending || selection == null) return false;
        var candidate = selection.Copy();
        if (!candidate.TryBeginContent((row, col)) || !Persist(candidate)) return false;
        selection = candidate;
        Refresh();
        return true;
    }

    public bool CompleteSavedContent(int row, int col)
    {
        if (SavedData != null && (SavedData.outcome == "defeat" ||
            (SavedData.outcome == "victory" && !SavedData.followUpComplete))) return false;
        if (saveFault || resumePending || selection == null) return false;
        var candidate = selection.Copy();
        if (!candidate.TryCompleteSaved((row, col)) || !Persist(candidate)) return false;
        selection = candidate;
        Refresh();
        return true;
    }

    public void AttachSave(StageSaveSession save,
        IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
    {
        selection = StageStartSelection.Restore(graph, save.Data);
        saveSession = save;
        resumePending = save.LoadedExisting;
        Refresh();
        Debug.Log("스테이지 저장 연결: " + save.FilePath + (resumePending ? " · 재개 확인 대기" : ""), this);
    }

    public void RestoreRunProgress(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph,
        StageSaveData data)
    {
        selection = StageStartSelection.Restore(graph, data);
        Refresh();
        FocusCompletedNode();
    }

    public void FocusCompletedNode()
    {
        if (selection.Current is not { } coordinate || !buttons.TryGetValue(coordinate, out var button)) return;

        Canvas.ForceUpdateCanvases();
        var viewport = scroll.viewport;
        var map = (RectTransform)transform;
        var node = (RectTransform)button.transform;
        var center = map.InverseTransformPoint(node.TransformPoint(node.rect.center));
        var viewSize = viewport.rect.size;
        var mapRect = map.rect;

        // Keep the map's size and add only the scroll space needed to center an edge node.
        float horizontalPadding = Mathf.Max(0f, viewSize.x * 0.5f -
            Mathf.Min(center.x - mapRect.xMin, mapRect.xMax - center.x));
        float bottomPadding = Mathf.Max(0f, viewSize.y * 0.5f - (center.y - mapRect.yMin));
        float topPadding = Mathf.Max(0f, viewSize.y * 0.5f - (mapRect.yMax - center.y));

        if (focusBounds == null)
        {
            focusBounds = MakeRect("MapScrollBounds", viewport);
            focusBounds.anchorMin = Vector2.zero;
            focusBounds.anchorMax = Vector2.right;
            focusBounds.pivot = new Vector2(0.5f, 0f);
            map.SetParent(focusBounds, false);
            scroll.content = focusBounds;
        }

        focusBounds.sizeDelta = new Vector2(horizontalPadding * 2f, mapRect.height + bottomPadding + topPadding);
        map.sizeDelta = new Vector2(-horizontalPadding * 2f, mapRect.height);
        map.anchoredPosition = new Vector2(0f, bottomPadding);
        scroll.horizontal = horizontalPadding > 0f;
        scroll.StopMovement();
        Canvas.ForceUpdateCanvases();

        var centerInBounds = (Vector2)focusBounds.InverseTransformPoint(node.TransformPoint(node.rect.center));
        var scrollable = focusBounds.rect.size - viewSize;
        var offset = centerInBounds - focusBounds.rect.min - viewSize * 0.5f;
        scroll.normalizedPosition = new Vector2(
            scrollable.x > 0f ? Mathf.Clamp01(offset.x / scrollable.x) : 0.5f,
            scrollable.y > 0f ? Mathf.Clamp01(offset.y / scrollable.y) : 0f);
        focusViewportSize = viewSize;
        focusLayoutPending = false;
    }

    private void OnRectTransformDimensionsChange()
    {
        if (focusBounds != null) focusLayoutPending = true;
    }

    private void LateUpdate()
    {
        if (!focusLayoutPending) return;
        focusLayoutPending = false;
        if (scroll.viewport.rect.size != focusViewportSize) FocusCompletedNode();
    }

    public bool RecordBattleOutcome(bool victory)
    {
        if (saveFault || resumePending || selection == null || !selection.ContentActive || !string.IsNullOrEmpty(SavedData?.outcome)) return false;
        return Persist(selection, victory ? "victory" : "defeat");
    }

    private bool Persist(StageStartSelection candidate, string outcome = null)
    {
        if (saveSession == null) return true;
        try { saveSession.SaveProgress(candidate, outcome); return true; }
        catch (Exception error)
        {
            saveFault = true;
            Refresh();
            Debug.LogError("스테이지 저장 실패. 기존 진행을 보존하고 입력을 차단합니다: " + error.Message, this);
            return false;
        }
    }

    private void Refresh()
    {
        foreach (var pair in buttons)
        {
            pair.Value.interactable = !saveFault && !resumePending && selection.CanSelect(pair.Key);
            if (selection.IsCompleted(pair.Key) && markedCompleted.Add(pair.Key))
            {
                var node = (RectTransform)pair.Value.transform;
                var rect = MakeRect("CompletedCircle", node);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = node.sizeDelta * 1.5f;
                var circle = rect.gameObject.AddComponent<Image>();
                circle.sprite = circleFrames[7];
                circle.preserveAspect = true;
                circle.raycastTarget = false;
            }

        }
        if (selection.Selected != displayedSelection)
        {
            displayedSelection = selection.Selected;
            circleElapsed = 0f;
            selectionCircle.gameObject.SetActive(displayedSelection.HasValue);
            if (displayedSelection.HasValue)
            {
                var node = (RectTransform)buttons[displayedSelection.Value].transform;
                var rect = selectionCircle.rectTransform;
                rect.SetParent(node, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = node.sizeDelta * 1.5f;
                selectionCircle.sprite = circleFrames[0];
            }
        }
        confirmButton.interactable = !saveFault && !resumePending && selection.CanConfirm;
        if (saveFault || resumePending)
        {
            SetDevelopmentStatus(saveFault ? "저장 실패/결과 불명 · 진행 차단" : "미완료 이동 복원 · 콘텐츠/보상 상태 확인 필요");
            buttonText.text = "처리 대기";
        }
        else if (selection.IsFinished)
        {
            SetDevelopmentStatus("보스 노드 완료");
            buttonText.text = "완료";
        }
        else if (selection.ContentActive)
        {
            SetDevelopmentStatus("콘텐츠 진행 중");
            buttonText.text = "진행 중";
        }
        else if (selection.Confirmed.HasValue)
        {
            SetDevelopmentStatus("이동 확정됨");
            buttonText.text = "확정 완료";
        }
        else if (selection.Requested.HasValue)
        {
            SetDevelopmentStatus($"{selection.Requested.Value.row}행 {selection.Requested.Value.col}열 · 이동 요청됨");
            buttonText.text = "처리 대기";
        }
        else
        {
            SetDevelopmentStatus(selection.Selected.HasValue
                ? (selection.Selected.Value.row == 9 ? "보스 노드 선택" : $"{selection.Selected.Value.row}행 {selection.Selected.Value.col}열 선택")
                : selection.Current.HasValue ? "완료 · 연결된 다음 노드를 선택하세요" : "시작 노드를 선택하세요");
            buttonText.text = "이동 확정";
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void SetDevelopmentStatus(string message)
    {
#if UNITY_EDITOR
        developmentStatus = message;
#endif
    }

    private void Update()
    {
        AdvanceCircle(Time.unscaledDeltaTime);
    }

    private void AdvanceCircle(float seconds)
    {
        if (selectionCircle == null || !selectionCircle.gameObject.activeSelf) return;
        circleElapsed = Mathf.Min(circleElapsed + Mathf.Max(0, seconds), CircleFrameSeconds * 7);
        int index = Mathf.Min(7, Mathf.FloorToInt((circleElapsed + 0.00001f) / CircleFrameSeconds));
        if (selectionCircle.sprite != circleFrames[index]) selectionCircle.sprite = circleFrames[index];
    }

    private static RectTransform MakeRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }

    private static Text MakeText(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var rect = MakeRect(name, parent);
        rect.anchorMin = min; rect.anchorMax = max;
        rect.offsetMin = new Vector2(12, 0); rect.offsetMax = new Vector2(-12, 0);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 28;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private void OnDestroy()
    {
        if (footer == null) return;
        if (Application.isPlaying) Destroy(footer);
        else DestroyImmediate(footer);
    }
}
