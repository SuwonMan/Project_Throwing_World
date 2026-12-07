using UnityEditor;
using UnityEngine;

public static class StageBattlePreviewMenu
{
    [MenuItem("Tools/Stage Map/Battle Preview/1. Simulate Entry Save and Open Battle")]
    private static void Enter() => Run(preview => preview.SimulateEntrySaved());

    [MenuItem("Tools/Stage Map/Battle Preview/2. Simulate Victory (Wait for Follow-up)")]
    private static void Win() => Run(preview => preview.SimulateOutcome(true));

    [MenuItem("Tools/Stage Map/Battle Preview/3. Simulate Follow-up and Completion Save")]
    private static void Finish() => Run(preview => preview.SimulateFollowUpAndCompletionSaved());

    [MenuItem("Tools/Stage Map/Battle Preview/Simulate Defeat (Do Not Complete Node)")]
    private static void Lose() => Run(preview => preview.SimulateOutcome(false));

    [MenuItem("Tools/Stage Map/Battle Preview/Simulate Application Pause")]
    private static void Pause()
    {
        if (!Application.isPlaying) return;
        Object.FindFirstObjectByType<StageResumeController>()?.PauseContent();
    }

    private static void Run(System.Func<StageBattlePreview, bool> action)
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("StageSystem_Test를 Play하고 일반 전투 노드를 두 번 눌러 이동을 요청하세요.");
            return;
        }
        var previews = Object.FindObjectsByType<StageBattlePreview>(FindObjectsSortMode.None);
        if (previews.Length != 1 || !action(previews[0]))
            Debug.LogWarning("현재 단계에서는 이 테스트 신호를 처리할 수 없습니다. 노드 종류와 진행 상태를 확인하세요.");
        else Debug.Log("[전투 연결 테스트] 스테이지 저장은 수행하며, 보상 지급·승패 계산은 테스트 신호입니다.");
    }
}
