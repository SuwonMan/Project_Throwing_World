using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Runtime-only UI over the existing map; scene and prefab assets remain untouched.</summary>
public sealed class StageStartSelectionView : MonoBehaviour
{
    private StageStartSelection selection;
    private readonly Dictionary<(int row, int col), Button> buttons = new Dictionary<(int, int), Button>();
    private ScrollRect scroll;
    private Image selectionCircle;
    private Sprite[] circleFrames;
    private (int row, int col)? displayedSelection;
    private float circleElapsed;
    private const float CircleFrameSeconds = 0.06f;
    // 선택 원·완료 원 모두 노드 크기의 1.4배입니다(기획서 7.2.1).
    private const float CircleScale = 1.4f;
    // 드래그 판정 거리는 Canvas 논리 픽셀 기준입니다. 화면 픽셀로 환산해 EventSystem에 넣습니다(기획서 7.2.9).
    private const float DragThresholdCanvasPixels = 10f;
    private Canvas rootCanvas;
    private float appliedDragScale = -1f;
    // 선택한 뒤 지도가 움직였는지 기록합니다. 움직였다면 같은 노드 재탭은 진입이 아니라 재선택입니다.
    private bool movedSinceSelection;
    private readonly HashSet<(int row, int col)> markedCompleted = new HashSet<(int, int)>();
    private readonly Dictionary<(int row, int col), CanvasGroup> nodeGroups = new Dictionary<(int, int), CanvasGroup>();
    private readonly Dictionary<(int row, int col), Image> nodeImages = new Dictionary<(int, int), Image>();
    private readonly Dictionary<(int row, int col), Sprite> normalIcons = new Dictionary<(int, int), Sprite>();
    private readonly Dictionary<Sprite, Sprite> dimIcons = new Dictionary<Sprite, Sprite>();
    private readonly List<((int row, int col) from, (int row, int col) to, RectTransform path, CanvasGroup group)> paths =
        new List<((int, int), (int, int), RectTransform, CanvasGroup)>();
    private readonly Dictionary<RectTransform, bool> dimmedPaths = new Dictionary<RectTransform, bool>();
    private Texture pathTexture, pathDimTexture;
#if UNITY_EDITOR
    [Header("개발용 상태 · 플레이어 화면에는 표시되지 않음")]
    [SerializeField, TextArea] private string developmentStatus;
#endif
    // 런타임에 붙는 컴포넌트라 Inspector 값은 Play 중 조정용입니다. 확정값은 아래 기본값을 바꿉니다.
    [Header("노드 상태 표시 · Play 중 조정용")]
    [SerializeField, Min(1f)] private float selectableScale = 1.15f;
    [SerializeField, Range(0f, 1f)] private float futureAlpha = 0.7f;
    [SerializeField, Range(0f, 1f)] private float unreachableAlpha = 0.4f;
    [Header("진입 조작")]
    [Tooltip("선택 직후 이 시간 안의 재탭은 무시합니다(빠른 연타 오입력 방지).")]
    [SerializeField, Min(0f)] private float entryDelay = 0.3f;
    // TEMP: 수치는 직접 보고 정합니다. 2026-12-07 사용자 결정: 보스 노드에서 잠깐 멈췄다가 느림 → 빠름 → 느림으로,
    // 속도가 끊기지 않고 그라데이션처럼 이어지게 움직입니다. 속도는 0에서 서서히 붙어 가운데에서 가장 빠르고,
    // 도착할 때 0으로 서서히 멈춥니다(IntroSpeed). 키프레임 곡선 대신 연속 함수라 어디에서도 속도가 튀지 않습니다.
    [Header("계층 진입 연출 · Play 중 조정용")]
    [Tooltip("원형 페이드가 열린 뒤 보스 노드에서 멈춰 있는 시간(초)입니다.")]
    [SerializeField, Min(0f)] private float introHoldSeconds = 0.4f;
    [Tooltip("보스 노드에서 시작 노드까지 지도를 훑는 시간(초)입니다.")]
    [SerializeField, Min(0f)] private float introSeconds = 2f;
    [Tooltip("처음·끝이 느린 정도입니다. 1이 사인 곡선(2026-12-07 사용자 요청으로 가운데를 조금 더 빠르게 1.3), 작을수록 고르게, 클수록 처음·끝이 더 느리고 가운데가 더 빠릅니다.")]
    [SerializeField, Range(0.3f, 3f)] private float introEase = 1.3f;
    private bool introPlaying;
    // 연출이 중간에 끊겨도(OnDisable) 되돌릴 수 있게 시작할 때의 값을 보관합니다.
    private bool introScrollWasEnabled;
    private float introTarget;
    // 컴포넌트만 꺼지면(enabled = false) Unity가 코루틴을 멈추지 않으므로 직접 멈출 수 있게 보관합니다.
    private Coroutine introRoutine;
    /// <summary>계층 진입 연출 중이면 true입니다. 이 동안 스크롤·노드 선택·팝업을 막습니다.</summary>
    public bool IntroPlaying => introPlaying;
    private float selectedAt;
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
    public event Action NodeCompleted;
    public event Action<int, int> ConfirmationRequested;
    public (int row, int col)? RequestedNode => selection?.Requested;
    public float MapScrollPosition => scroll.horizontalNormalizedPosition;

    /// <param name="dimmed">Optional gray icon per normal icon for nodes that cannot be chosen now.</param>
    public void Initialize(Dictionary<(int row, int column), RectTransform> nodes,
        IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph = null,
        IEnumerable<(Sprite normal, Sprite dim)> dimmed = null)
    {
        if (selection != null) throw new InvalidOperationException("Selection UI already initialized.");
        if (dimmed != null)
            foreach (var (normal, dim) in dimmed)
                if (normal != null && dim != null) dimIcons[normal] = dim;
        var starts = new List<(int, int)>();
        foreach (var key in nodes.Keys) if (key.row == 1) starts.Add(key);
        selection = graph == null ? new StageStartSelection(starts) : new StageStartSelection(graph);
        scroll = GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.transform.parent == null)
            throw new InvalidOperationException("A parent map ScrollRect is required.");
        scroll.onValueChanged.AddListener(OnMapScrolled);
        var canvas = scroll.GetComponentInParent<Canvas>();
        rootCanvas = canvas != null ? canvas.rootCanvas : null;
        ApplyDragThreshold();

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
            // 알파는 노드와 자식(완료 동그라미·현재 표식)에 함께 적용됩니다. 입력 차단에는 쓰지 않습니다.
            nodeGroups.Add(key, node.gameObject.AddComponent<CanvasGroup>());
            nodeImages.Add(key, image);
            normalIcons.Add(key, image.sprite);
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
        // 이동 확정 버튼과 하단 안내는 두지 않습니다. 조작 설명은 튜토리얼이 맡습니다.
        Refresh();
    }

    /// <summary>
    /// Path segments follow the same rules as nodes: the travelled path and the next choices stay dark,
    /// other paths use the gray dash (when given) and fade.
    /// </summary>
    public void ShowPaths(IEnumerable<((int row, int col) from, (int row, int col) to, RectTransform path)> segments,
        Texture normal = null, Texture dim = null)
    {
        pathTexture = normal;
        pathDimTexture = dim;
        foreach (var (from, to, path) in segments)
        {
            // Unity 객체의 가짜 null 때문에 ?? 대신 TryGetComponent를 씁니다.
            if (!path.TryGetComponent<CanvasGroup>(out var group)) group = path.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            paths.Add((from, to, path, group));
        }
        if (selection != null) Refresh();
    }

    /// <summary>Re-applies the dash texture after the generator lays out (and may create) a segment's dashes.</summary>
    public void ApplyPathLook(RectTransform path)
    {
        if (dimmedPaths.TryGetValue(path, out var dim)) SetPathLook(path, dim);
    }

    private void SetPathLook(RectTransform path, bool dim)
    {
        dimmedPaths[path] = dim;
        var texture = dim && pathDimTexture != null ? pathDimTexture : pathTexture;
        if (texture == null) return;
        for (int i = 0; i < path.childCount; i++)
            if (path.GetChild(i).TryGetComponent<RawImage>(out var dash) && dash.texture != texture) dash.texture = texture;
    }

    /// <summary>First tap selects; tapping the selected node again after the entry delay enters it.</summary>
    public void SelectNode(int row, int col)
    {
        if (saveFault || resumePending || popupOpen || introPlaying || selection == null) return;
        if (selection.Selected == (row, col) && selection.CanConfirm)
        {
            // 선택 후 드래그·관성으로 지도가 움직였다면 이번 탭은 다시 고른 것으로 봅니다(기획서 7.2.9).
            if (movedSinceSelection)
            {
                movedSinceSelection = false;
                selectedAt = Time.unscaledTime;
                return;
            }
            if (Time.unscaledTime - selectedAt >= entryDelay) RequestConfirmation();
            return;
        }
        if (!selection.TrySelect((row, col))) return;
        selectedAt = Time.unscaledTime;
        movedSinceSelection = false;
        Refresh();
    }

    private void OnMapScrolled(Vector2 _)
    {
        if (selection != null && selection.Selected.HasValue) movedSinceSelection = true;
    }

    private void ApplyDragThreshold()
    {
        if (rootCanvas == null || EventSystem.current == null) return;
        appliedDragScale = rootCanvas.scaleFactor;
        EventSystem.current.pixelDragThreshold = Mathf.Max(1, Mathf.RoundToInt(DragThresholdCanvasPixels * appliedDragScale));
    }

    /// <summary>
    /// 지도에 들어올 때 스크롤 위치를 정합니다. 저장값이 아니라 완료 노드 기준이며, 완료 노드가 없으면 가장 왼쪽입니다(기획서 7.2.8).
    /// </summary>
    public void ApplyReturnScroll()
    {
        Canvas.ForceUpdateCanvases();
        float viewport = scroll.viewport != null ? scroll.viewport.rect.width : ((RectTransform)scroll.transform).rect.width;
        float max = StageMapLayout.MaxScroll(scroll.content.rect.width, viewport);
        float target = StageMapLayout.ReturnScroll(selection.Current?.row, viewport, max);
        // 다음 선택 가능 노드(확대 크기 기준)가 범례에 가려지면 가려지지 않는 위치까지 옮깁니다.
        if (rightOccluder != null && scroll.viewport != null)
        {
            var corners = new Vector3[4];
            rightOccluder.GetWorldCorners(corners);
            float visibleRight = scroll.viewport.InverseTransformPoint(corners[0]).x - scroll.viewport.rect.xMin;
            foreach (var pair in buttons)
            {
                if (!selection.CanSelect(pair.Key)) continue;
                var node = (RectTransform)pair.Value.transform;
                float half = node.sizeDelta.x * selectableScale * 0.5f;
                float x = node.anchoredPosition.x;
                target = StageMapLayout.RevealScroll(target, x - half, x + half, 0f, visibleRight, max);
            }
        }
        scroll.StopMovement();
        scroll.horizontalNormalizedPosition = max > 0f ? target / max : 0f;
    }

    // 지도 팝업(상태창·설정)이 열려 있는 동안입니다. 저장 실패·재개 대기(resumePending)와 따로 관리합니다(기획서 7.2.6).
    private bool popupOpen;

    /// <summary>이동 요청·콘텐츠 진행·저장 실패·재개 대기 중이 아니면 팝업을 열 수 있습니다.</summary>
    public bool CanOpenPopup => selection != null && !saveFault && !resumePending && !popupOpen && !introPlaying &&
                                !selection.Requested.HasValue && !selection.ContentActive;

    /// <summary>팝업이 열리면 스크롤을 멈추고 임시 선택·재탭 판정을 지웁니다. 방문·해금 정보는 그대로입니다.</summary>
    public void OnPopupOpened()
    {
        popupOpen = true;
        // StopMovement는 관성만 멈추므로, 팝업 전에 시작한 드래그까지 끊도록 ScrollRect를 끕니다(OnDisable이 드래그·관성 정리).
        // 콘텐츠 위치는 그대로라 닫은 뒤 기존 스크롤 위치가 유지됩니다.
        StopMapScroll();
        scrollEnabledBeforePopup = scroll.enabled;
        scroll.enabled = false;
        movedSinceSelection = false;
        if (selection != null && selection.Selected.HasValue && selection.ClearSelection()) Refresh();
    }

    public void OnPopupClosed()
    {
        popupOpen = false;
        // 지도 뷰·스크롤이 먼저 파괴된 경우(씬 정리 순서)에는 복구할 대상이 없습니다.
        if (scroll != null) scroll.enabled = scrollEnabledBeforePopup;
    }

    private bool scrollEnabledBeforePopup = true;

    // 지도 오른쪽을 덮는 고정 UI(범례)입니다. 복귀 위치 보정에 씁니다.
    private RectTransform rightOccluder;
    public void SetRightOccluder(RectTransform occluder) => rightOccluder = occluder;

    // 계층 진입 연출 중에 꺼지면 코루틴이 멈춰 복원 코드가 돌지 않으므로, 여기서 끝난 상태로 맞춥니다(2026-12-07 리뷰 반영).
    // GameObject가 꺼지면 코루틴도 멈추지만, 컴포넌트만 꺼지면 계속 돌므로 먼저 멈춘 뒤 복원합니다.
    private void OnDisable()
    {
        if (!introPlaying) return;
        if (introRoutine != null) StopCoroutine(introRoutine);
        EndIntro();
    }

    private void OnDestroy()
    {
        if (scroll != null) scroll.onValueChanged.RemoveListener(OnMapScrolled);
    }

    public void RequestConfirmation()
    {
        if (saveFault || resumePending || popupOpen || introPlaying || selection == null || !selection.TryRequestConfirmation()) return;
        StopMapScroll();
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
        NodeCompleted?.Invoke();
        return true;
    }

    public void AttachSave(StageSaveSession save,
        IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
    {
        selection = StageStartSelection.Restore(graph, save.Data);
        saveSession = save;
        resumePending = save.LoadedExisting;
        Refresh();
        ApplyReturnScroll();
        Debug.Log("스테이지 저장 연결: " + save.FilePath + (resumePending ? " · 재개 확인 대기" : ""), this);
    }

    public void RestoreRunProgress(IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph,
        StageSaveData data)
    {
        selection = StageStartSelection.Restore(graph, data);
        Refresh();
        // 저장된 mapScrollPosition은 복원에 쓰지 않습니다(이전 세로 지도 값 포함). 완료 노드 기준으로 다시 계산합니다.
        ApplyReturnScroll();
    }

    public void StopMapScroll() => scroll.StopMovement();

    /// <summary>
    /// 계층 진입 연출입니다(2026-12-07 사용자 결정). 지도를 보스 노드(오른쪽 끝)에 두었다가, holdWhile이 false가 되면
    /// (원형 페이드가 다 열리면) 잠깐 멈춘 뒤 진입 위치(ApplyReturnScroll 결과 = 시작 노드)까지 오른쪽→왼쪽으로 훑습니다.
    /// 완료 노드가 있으면(이어하기·계층 중간) 재생하지 않고 진행 위치를 그대로 보여 줍니다. 터치로 건너뛸 수 없습니다.
    /// RestoreRunProgress 다음에 부릅니다.
    /// </summary>
    public bool PlayFloorIntro(Func<bool> holdWhile)
    {
        if (selection == null || scroll == null || introPlaying || selection.Current.HasValue) return false;
        float target = scroll.horizontalNormalizedPosition;
        if (target >= 0.999f) return false;
        introRoutine = StartCoroutine(PlayIntro(target, holdWhile));
        return true;
    }

    private System.Collections.IEnumerator PlayIntro(float target, Func<bool> holdWhile)
    {
        introPlaying = true;
        introScrollWasEnabled = scroll.enabled;
        introTarget = target;
        // 드래그·관성을 끊고 연출 동안 스크롤 입력을 받지 않습니다.
        scroll.StopMovement();
        scroll.enabled = false;
        scroll.horizontalNormalizedPosition = 1f;
        while (holdWhile != null && holdWhile()) yield return null;
        // 원이 다 열린 뒤 보스 노드를 잠깐 보여 줍니다.
        for (float t = 0f; t < introHoldSeconds; t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f)) yield return null;
        var progress = IntroProgressTable(introEase);
        for (float t = 0f; t < introSeconds; t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f))
        {
            scroll.horizontalNormalizedPosition = Mathf.Lerp(1f, target, SampleProgress(progress, t / introSeconds));
            yield return null;
        }
        EndIntro();
    }

    // 연출을 끝난 상태로 맞춥니다. 정상 종료와 중간에 꺼진 경우(OnDisable)가 함께 씁니다.
    private void EndIntro()
    {
        introPlaying = false;
        introRoutine = null;
        movedSinceSelection = false;
        if (scroll == null) return;
        scroll.horizontalNormalizedPosition = introTarget;
        scroll.enabled = introScrollWasEnabled;
    }

    /// <summary>
    /// 연출 시간 비율 x(0~1)에서의 상대 속도 sin(πx)^ease입니다. 양 끝이 0이라 서서히 출발·정지하고 가운데에서 가장 빠릅니다
    /// (느림 → 빠름 → 느림). 모든 구간이 연속이라 속도가 튀지 않습니다.
    /// </summary>
    public static float IntroSpeed(float x, float ease)
    {
        // float의 sin(π)는 0이 아니라 아주 작은 음수(-8.7e-8)라, 정수가 아닌 지수의 Pow가 NaN이 됩니다. 0 아래를 잘라 냅니다.
        float s = Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(x)));
        return Mathf.Pow(s, Mathf.Max(0.01f, ease));
    }

    // 속도를 적분한 누적 진행률(0→1) 표입니다. 연출 시작 때 한 번 만듭니다.
    private const int IntroSamples = 128;

    public static float[] IntroProgressTable(float ease)
    {
        var table = new float[IntroSamples + 1];
        float previous = IntroSpeed(0f, ease), sum = 0f;
        for (int i = 1; i <= IntroSamples; i++)
        {
            float speed = IntroSpeed((float)i / IntroSamples, ease);
            sum += (previous + speed) * 0.5f;
            table[i] = sum;
            previous = speed;
        }
        // 계산이 잘못되면(NaN·0) 연출이 멈췄다가 끝 위치로 튀므로, 그때는 고른 속도로 대신합니다.
        bool valid = sum > 0f && !float.IsNaN(sum) && !float.IsInfinity(sum);
        for (int i = 1; i <= IntroSamples; i++) table[i] = valid ? table[i] / sum : (float)i / IntroSamples;
        return table;
    }

    public static float SampleProgress(float[] table, float x)
    {
        float position = Mathf.Clamp01(x) * IntroSamples;
        int index = Mathf.Min(IntroSamples - 1, Mathf.FloorToInt(position));
        return Mathf.Lerp(table[index], table[index + 1], position - index);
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

    // OnValidate는 메인 스레드 밖에서도 불릴 수 있어 표시만 하고, 갱신은 Update에서 합니다.
    private bool refreshRequested;

    private void OnValidate()
    {
        if (Application.isPlaying) refreshRequested = true;
    }

    private void Refresh()
    {
        var reachable = selection.GetReachable();
        var focus = selection.Requested ?? selection.Selected;
        foreach (var pair in buttons)
        {
            var key = pair.Key;
            pair.Value.interactable = !saveFault && !resumePending && selection.CanSelect(key);
            if (selection.IsCompleted(key) && markedCompleted.Add(key))
            {
                var node = (RectTransform)pair.Value.transform;
                var rect = MakeRect("CompletedCircle", node);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = node.sizeDelta * CircleScale;
                var circle = rect.gameObject.AddComponent<Image>();
                circle.sprite = circleFrames[7];
                circle.preserveAspect = true;
                circle.raycastTarget = false;
            }

            // 방문 완료는 원래 아이콘·검정 동그라미 그대로 둡니다.
            // 그 외: 선택(중) 가능 > 앞으로 도달 가능 > 도달 불가.
            float alpha = 1f;
            bool enlarged = false, dim = false;
            if (!selection.IsCompleted(key))
            {
                if (key == focus || selection.CanSelect(key)) enlarged = true;
                else if (reachable.Contains(key)) { alpha = futureAlpha; dim = true; }
                else { alpha = unreachableAlpha; dim = true; }
            }
            nodeGroups[key].alpha = alpha;
            pair.Value.transform.localScale = Vector3.one * (enlarged ? selectableScale : 1f);
            var icon = normalIcons[key];
            nodeImages[key].sprite = dim && icon != null && dimIcons.TryGetValue(icon, out var gray) ? gray : icon;
        }

        var origin = selection.Requested ?? selection.Current;
        foreach (var (from, to, path, group) in paths)
        {
            bool travelled = selection.IsCompleted(from) && selection.IsCompleted(to);
            bool next = from == selection.Current && (to == focus || selection.CanSelect(to));
            if (travelled || next) group.alpha = 1f;
            else if (reachable.Contains(to) && (reachable.Contains(from) || from == origin)) group.alpha = futureAlpha;
            else group.alpha = unreachableAlpha;
            SetPathLook(path, !(travelled || next));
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
                rect.sizeDelta = node.sizeDelta * CircleScale;
                selectionCircle.sprite = circleFrames[0];
            }
        }
        if (saveFault || resumePending)
            SetDevelopmentStatus(saveFault ? "저장 실패/결과 불명 · 진행 차단" : "미완료 이동 복원 · 콘텐츠/보상 상태 확인 필요");
        else if (selection.IsFinished) SetDevelopmentStatus("보스 노드 완료");
        else if (selection.ContentActive) SetDevelopmentStatus("콘텐츠 진행 중");
        else if (selection.Confirmed.HasValue) SetDevelopmentStatus("이동 확정됨");
        else if (selection.Requested.HasValue)
            SetDevelopmentStatus($"{selection.Requested.Value.row}행 {selection.Requested.Value.col}열 · 이동 요청됨");
        else
            SetDevelopmentStatus(selection.Selected.HasValue
                ? (selection.Selected.Value.row == StageMapStructure.Boss.row ? "보스 노드 선택" : $"{selection.Selected.Value.row}행 {selection.Selected.Value.col}열 선택")
                : selection.Current.HasValue ? "완료 · 연결된 다음 노드를 선택하세요" : "시작 노드를 선택하세요");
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
        if (refreshRequested && selection != null && selectionCircle != null)
        {
            refreshRequested = false;
            Refresh();
        }
        if (rootCanvas != null && rootCanvas.scaleFactor != appliedDragScale) ApplyDragThreshold();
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
}
