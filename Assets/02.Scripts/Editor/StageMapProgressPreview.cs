using UnityEditor;
using UnityEngine;

// Editor-only signal simulator. Never used as a persistence or content implementation.
public static class StageMapProgressPreview
{
    [MenuItem("Tools/Stage Map/Simulate Saved Node Completion (Play Only)")]
    private static void CompleteNode()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("StageSystem_Test를 Play한 뒤 노드를 두 번 눌러 이동을 먼저 요청하세요.");
            return;
        }
        var views = Object.FindObjectsByType<StageStartSelectionView>(FindObjectsSortMode.None);
        if (views.Length != 1 || views[0].gameObject.scene.path != "Assets/Scenes/Tests/StageSystem_Test.unity")
        {
            Debug.LogWarning("StageSystem_Test의 지도 하나에서만 진행 신호를 시험할 수 있습니다.");
            return;
        }
        var view = views[0];
        var battle = view.GetComponent<StageBattlePreview>();
        if (battle != null && (battle.IsBusy || battle.Defeated))
        {
            Debug.LogWarning("전투 연결 테스트 중이거나 패배한 상태입니다. Battle Preview 메뉴를 사용하세요.");
            return;
        }
        if (!view.RequestedNode.HasValue)
        {
            Debug.LogWarning("노드를 선택한 뒤 한 번 더 눌러 이동을 먼저 요청하세요.");
            return;
        }
        var target = view.RequestedNode.Value;
        view.ConfirmSaved(target.row, target.col);
        view.BeginPreparedContent(target.row, target.col);
        if (view.CompleteSavedContent(target.row, target.col))
            Debug.Log($"[테스트 신호] {target.row}행 {target.col}열 완료. 스테이지 저장은 수행했으며 콘텐츠·보상은 테스트 신호입니다.", view);
    }
}
