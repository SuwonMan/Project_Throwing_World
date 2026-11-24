#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>Editor-only integration preview. All persistence/reward/outcome signals are explicitly simulated.</summary>
public sealed class StageBattlePreview : MonoBehaviour
{
    private const string BattlePath = "Assets/Scenes/Battle.unity";
    private StageStartSelectionView map;
    private IReadOnlyDictionary<(int row, int col), StageContent> content;
    private readonly List<(Behaviour component, bool enabled)> hidden = new List<(Behaviour, bool)>();
    private Scene mapScene;
    private Scene battleScene;
    private BattleSessionInitializer session;
    private (int row, int col) target;
    private float? carriedHp;
    private bool outcomeReceived;
    private StageResumeController resume;
    private bool restoringBattle;
    public void AttachResume(StageResumeController controller)
    {
        resume = controller;
        resume.ResumeRequested += ResumeSaved;
        resume.PauseChanged += PauseChanged;
        resume.ResultMoveRequested += MoveFromResult;
    }
    private void PauseChanged(bool paused) { if (session != null) session.SetPaused(paused || outcomeReceived); }
    private void SaveHp(ThrowingWorld.Core.Combatant combatant)
    {
        if (!map.SaveCheckpoint(data => { data.hasBattleVitals = true; data.playerHp = combatant.CurrentHp; data.playerMaxHp = combatant.MaxHp; }))
        { session.SetPaused(true); resume?.ShowBlocked(); }
    }
    private void ResumeSaved(StageResumeAction action)
    {
        var data = map.SavedData;
        if (data.hasPending) target = (data.pending.row, data.pending.col);
        if (action == StageResumeAction.Defeat)
        {
            if (data.outcome != "defeat" && !map.RecordBattleOutcome(false)) { resume.ShowBlocked(); return; }
            OpenResultScene();
            Defeated = true; outcomeReceived = true; IsBusy = true; resume.ShowDefeat(); return;
        }
        if (action == StageResumeAction.FollowUp || action == StageResumeAction.Result)
        {
            // Recreate only the result screen. Never initialize another encounter after a saved victory.
            OpenResultScene();
            outcomeReceived = true; IsBusy = true; AwaitingFollowUp = action == StageResumeAction.FollowUp;
            resume.ShowBattleResult(action == StageResumeAction.Result);
            if (AwaitingFollowUp && data.followUpComplete) SimulateFollowUpAndCompletionSaved();
            else previewStatus = "[테스트] 저장된 전투 결과 화면 복원";
            return;
        }
        restoringBattle = data.contentActive;
        if (data.hasBattleVitals) carriedHp = data.playerHp;
        if (!SimulateEntrySaved()) { restoringBattle = false; resume.ShowBlocked(); }
    }
    public bool IsBusy { get; private set; }
    public bool AwaitingFollowUp { get; private set; }
    public bool Defeated { get; private set; }
    public bool BattleReady => IsBusy && session != null && session.Character != null && session.Monster != null && !outcomeReceived;
    [SerializeField, TextArea] private string previewStatus = "저장·승패·보상은 Editor 테스트 신호로만 처리합니다.";

    public void Initialize(StageStartSelectionView view,
        IReadOnlyDictionary<(int row, int col), StageContent> assignment)
    {
        map = view;
        content = assignment;
        mapScene = gameObject.scene;
    }

    public bool SimulateEntrySaved()
    {
        if (!Application.isPlaying || IsBusy || Defeated || map == null || !map.RequestedNode.HasValue) return false;
        var node = map.RequestedNode.Value;
        if (!content.TryGetValue(node, out var type) || type != StageContent.Battle)
        {
            Debug.LogWarning("이번 연결 검증은 일반 전투 노드만 지원합니다. 이벤트·상점·보스는 연결하지 않았습니다.", this);
            return false;
        }
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
        {
            Debug.LogWarning("이미 열린 Battle 씬을 먼저 닫아 주세요.", this);
            return false;
        }
        if (!map.ConfirmSaved(node.row, node.col)) return false;
        target = node;
        IsBusy = true;
        outcomeReceived = false;
        previewStatus = "[테스트] 이동 저장 성공 신호 전달 · 전투 화면 준비 중";
        StartCoroutine(OpenBattle());
        return true;
    }

    private IEnumerator OpenBattle()
    {
        HideMap();
        AsyncOperation loading = null;
        try { loading = EditorSceneManager.LoadSceneAsyncInPlayMode(BattlePath, new LoadSceneParameters(LoadSceneMode.Additive)); }
        catch (Exception error) { previewStatus = "전투 씬 로드 실패: " + error.Message; }
        if (loading == null)
        {
            RestoreMap();
            IsBusy = false;
            Debug.LogError(previewStatus + " · 이동 대상은 유지하며 완료 처리하지 않습니다.", this);
            yield break;
        }
        yield return loading;
        yield return null; // Let the existing battle scene's Start initialize its configured preview encounter.
        battleScene = SceneManager.GetSceneByPath(BattlePath);
        bool cleanup = false;
        try
        {
            foreach (var root in battleScene.GetRootGameObjects())
                foreach (var candidate in root.GetComponentsInChildren<BattleSessionInitializer>())
                {
                    if (session != null) throw new InvalidOperationException("Multiple battle sessions.");
                    session = candidate;
                }
            if (session == null || session.Character == null || session.Monster == null)
                throw new InvalidOperationException("Configured battle preview did not initialize.");
            if (carriedHp.HasValue) session.Character.State.SetCurrentHp(carriedHp.Value);
            if (map.SavedData != null && map.SavedData.hasBattleVitals)
            {
                if (!Mathf.Approximately(map.SavedData.playerMaxHp, session.Character.State.MaxHp))
                    throw new InvalidOperationException("Saved player maximum HP differs from this encounter configuration.");
                session.Character.State.SetCurrentHp(map.SavedData.playerHp);
            }
            SaveHp(session.Character.State);
            if (map.HasSaveFault) throw new InvalidOperationException("Battle HP checkpoint failed.");
            session.Character.State.HpChanged += SaveHp;
            if (!restoringBattle && !map.BeginPreparedContent(target.row, target.col))
                throw new InvalidOperationException("Map rejected content preparation acknowledgement.");
            restoringBattle = false;
            if (resume != null && resume.IsPaused) session.SetPaused(true);
            SceneManager.SetActiveScene(battleScene);
            previewStatus = "[테스트] 팀 전투 화면 진입 · 승패 신호 대기";
        }
        catch (Exception error)
        {
            previewStatus = "전투 준비 실패: " + error.Message;
            Debug.LogError(previewStatus + " · 노드를 완료하지 않습니다.", this);
            cleanup = true;
        }
        if (cleanup) yield return ReturnToMap();
    }

    public bool SimulateOutcome(bool victory)
    {
        if (!BattleReady) return false;
        if (victory && session.Character.State.CurrentHp <= 0) return false;
        if (!map.RecordBattleOutcome(victory)) return false;
        outcomeReceived = true;
        carriedHp = session.Character.State.CurrentHp;
        session.SetPaused(true);
        AwaitingFollowUp = victory;
        Defeated = !victory;
        if (victory)
        {
            previewStatus = "[테스트] 승리 · 전투 결과 화면에서 후속 처리 대기";
            resume?.ShowBattleResult(false);
        }
        else
        {
            previewStatus = "[테스트] 패배 · 전투 종료 화면 유지, 다음 이동 차단";
            resume?.ShowDefeat();
        }
        return true;
    }

    public bool SimulateFollowUpAndCompletionSaved()
    {
        if (!IsBusy || !AwaitingFollowUp || Defeated) return false;
        if (map.SavedData != null && !map.SavedData.followUpComplete &&
            !map.SaveCheckpoint(data => data.followUpComplete = true)) return false;
        map.LockInput(false);
        bool completed = map.CompleteSavedContent(target.row, target.col);
        map.LockInput(true);
        if (!completed) return false;
        AwaitingFollowUp = false;
        previewStatus = "[테스트] 완료 저장 성공 · 결과 화면에서 이동 버튼 대기";
        resume?.ShowBattleResult(true);
        return true;
    }

    private void OpenResultScene()
    {
        HideMap();
        battleScene = SceneManager.CreateScene("StageBattleResult");
        var input = new GameObject("ResultEventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        SceneManager.MoveGameObjectToScene(input, battleScene);
        SceneManager.SetActiveScene(battleScene);
    }

    private void MoveFromResult()
    {
        if (IsBusy && outcomeReceived && !AwaitingFollowUp && !Defeated) StartCoroutine(ReturnToMap());
    }

    private IEnumerator ReturnToMap()
    {
        if (mapScene.IsValid() && mapScene.isLoaded) SceneManager.SetActiveScene(mapScene);
        if (session != null && session.Character != null) session.Character.State.HpChanged -= SaveHp;
        if (battleScene.IsValid() && battleScene.isLoaded)
        {
            var unloading = SceneManager.UnloadSceneAsync(battleScene);
            if (unloading != null) yield return unloading;
        }
        session = null;
        RestoreMap();
        IsBusy = false;
        if (Defeated) resume?.ShowDefeat();
        else
        {
            if (outcomeReceived && !AwaitingFollowUp) map.FocusCompletedNode();
            resume?.ReturnedToMap();
        }
    }

    private void HideMap()
    {
        hidden.Clear();
        foreach (var root in mapScene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<Behaviour>(true))
                if (component is Canvas || component is Camera || component is AudioListener || component is EventSystem)
                {
                    hidden.Add((component, component.enabled));
                    component.enabled = false;
                }
    }

    private void RestoreMap()
    {
        foreach (var item in hidden) if (item.component != null) item.component.enabled = item.enabled;
        hidden.Clear();
    }

    private void OnDestroy()
    {
        if (resume != null) { resume.ResumeRequested -= ResumeSaved; resume.PauseChanged -= PauseChanged; resume.ResultMoveRequested -= MoveFromResult; }
        if (session != null && session.Character != null) session.Character.State.HpChanged -= SaveHp;
        RestoreMap();
        if (Application.isPlaying && battleScene.IsValid() && battleScene.isLoaded)
            SceneManager.UnloadSceneAsync(battleScene);
    }
}
#endif
