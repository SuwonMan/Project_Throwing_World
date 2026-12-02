using System;
using System.Collections;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Layer confirmation and preparation over the existing stage checkpoint and generator.</summary>
public sealed class StageRunController : MonoBehaviour
{
    private StageStartSelectionView map;
    private StageSaveSession save;
    private NodeMapStartGenerator generator;
    private StageResumeController ui;
    private bool entering;
    private bool reloadPending;
    private static string liveEntryStageId;
    public event Action TitleReturnRequested;
    [SerializeField, TextArea] private string developmentStatus;
    public int Layer => save.Data.layer;
    public string Region => StageRunProgress.HasRun(save.Data) ? save.Data.regionNames[save.Data.layer - 1] : "기존 단일 지도";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEntry() { liveEntryStageId = null; }

    public void Initialize(StageStartSelectionView view, StageSaveSession store, NodeMapStartGenerator source, StageResumeController resume)
    {
        map = view; save = store; generator = source; ui = resume;
        map.NodeCompleted += OnNodeCompleted;
        developmentStatus = StageRunProgress.HasRun(save.Data)
            ? $"프로토타입 · {save.Data.themeName} · {Layer}계층 {Region} · 완료 계층 {save.Data.completedLayers}"
            : "이전 버전 단일 지도 저장을 보존합니다. 테마·계층은 새 런부터 적용됩니다.";
        if (StageRunProgress.HasRun(save.Data))
            foreach (var entry in save.Data.events)
                developmentStatus += $"\n{entry.row}행 {entry.col}열 · {entry.eventId} {StagePrototypeEvents.Name(entry.eventId)}";
        if (liveEntryStageId == save.Data.stageId)
        {
            liveEntryStageId = null;
            ui.AcceptResume();
        }
    }

    private void OnNodeCompleted() { HandleResume(); }

    public bool HandleResume()
    {
        var data = save.Data;
        if (!StageRunProgress.HasRun(data) || data.abandoned || data.resultPending) return false;
        if (data.runOutcome == "success")
        {
            ui.ShowRunMessage("RunSuccess", "화산 계층 완료 · 런 성공", null, null); return true;
        }
        if (data.nextLayerConfirmed) { EnterNextLayer(); return true; }
        if (!StageRunProgress.CanAdvance(data)) return false;
        ui.ShowRunMessage("LayerComplete", $"{Layer}계층 {Region} 완료\n다음 계층: {data.regionNames[Layer]}", "다음 계층", ConfirmNextLayer);
        return true;
    }

    public void ConfirmNextLayer()
    {
        if (entering || !StageRunProgress.CanAdvance(save.Data) || save.Data.nextLayerConfirmed) return;
        try
        {
            var candidate = save.CopyData(); StageRunProgress.ConfirmNext(candidate); save.Save(candidate);
            EnterNextLayer();
        }
        catch (Exception error) { ShowFailure(error); }
    }

    public void EnterNextLayer()
    {
        if (entering) return;
        if (!save.Data.nextLayerConfirmed && !reloadPending)
        {
            if (StageRunProgress.CanAdvance(save.Data)) ConfirmNextLayer();
            return;
        }
        entering = true;
        ui.ShowRunMessage("PreparingLayer", "다음 계층을 준비하고 있습니다.", null, null);
        try
        {
            if (save.Data.nextLayerConfirmed) generator.PrepareNextLayer(save);
            reloadPending = true;
            StartCoroutine(ReloadSavedMap());
        }
        catch (Exception error) { entering = false; ShowFailure(error); }
    }

    private IEnumerator ReloadSavedMap()
    {
        AsyncOperation loading = null;
        try
        {
            liveEntryStageId = save.Data.stageId;
#if UNITY_EDITOR
            loading = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(gameObject.scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            loading = SceneManager.LoadSceneAsync(gameObject.scene.path, LoadSceneMode.Single);
#endif
        }
        catch (Exception error) { liveEntryStageId = null; entering = false; ShowFailure(error); }
        if (loading != null) yield return loading;
    }

    private void ShowFailure(Exception error)
    {
        developmentStatus = "계층 준비 중단 · 진행 보존: " + error.Message;
        Debug.LogWarning(developmentStatus, this);
        // The project has no title scene yet. The actual title owner can subscribe to this boundary.
        ui.ShowRunMessage("LayerFailure", "다음 계층을 준비하지 못했습니다. 진행 상황은 보존됩니다.",
            "다시 시도", EnterNextLayer, "타이틀로 돌아가기", TitleReturnRequested == null ? null : () => TitleReturnRequested());
    }

    private void OnDestroy() { if (map != null) map.NodeCompleted -= OnNodeCompleted; }
}
