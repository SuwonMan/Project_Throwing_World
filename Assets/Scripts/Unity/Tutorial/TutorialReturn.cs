using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 설정 창에서 튜토리얼을 열었을 때 돌아갈 런을 기억합니다(2026-12-07 사용자 결정).
    /// 지도에서 연 튜토리얼이 끝나면(완주·패배·포기 모두) 메인 화면을 거쳐 그 런을 이어하기로 다시 엽니다.
    /// 지도의 런 저장은 처리 중이 아니면 이미 최신이므로 따로 저장하지 않고, 처리 중이 아닐 때만 튜토리얼을 엽니다.
    /// 튜토리얼 런은 실제 런 저장을 쓰지 않으며, 돌아올 때는 디스크의 저장을 다시 읽어 기존 이어하기 경로를 그대로 탑니다.
    /// GameManager·TutorialDirector의 공개 API만 사용합니다.
    /// </summary>
    public static class TutorialReturn
    {
        private static string runId;

        /// <summary>돌아갈 런이 기억되어 있으면 true입니다.</summary>
        public static bool Pending => runId != null;

        // 도메인 리로드가 꺼져 있어도 Play마다 비웁니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => runId = null;

        /// <summary>
        /// 지도에서 튜토리얼을 시작합니다. 빌드 모드의 진행 중 런이고, 저장·전환 처리 중이 아니어야 합니다.
        /// 튜토리얼이 실제로 시작되지 않으면 기억을 지우고 false를 돌려줍니다(지도 상태는 그대로입니다).
        /// </summary>
        public static bool LaunchFromMap(GameManager manager)
        {
            if (manager == null || manager.Mode != RunMode.Build || TutorialDirector.Current != null ||
                !manager.CanStartTutorialRun || manager.RunInProgressId == null) return false;
            var data = TutorialRunData.Load();
            if (data == null)
            {
                Debug.LogWarning("TutorialRunData is missing.");
                return false;
            }
            runId = manager.RunInProgressId;
            var director = TutorialDirector.LaunchReplay(data);
            if (director != null && director.Started) return true;
            runId = null;
            Debug.LogWarning("지도에서 튜토리얼을 시작하지 못했습니다. 지도에 그대로 머뭅니다.");
            return false;
        }

        /// <summary>
        /// 메인 화면이 뜰 때 부릅니다. 지도에서 연 튜토리얼에서 돌아왔고 기억한 런이 디스크의 진행 중 런과 같으면 이어하기합니다.
        /// 한 번 읽으면 기억을 지웁니다.
        /// </summary>
        public static bool TryResume(GameManager manager)
        {
            var id = runId;
            runId = null;
            if (id == null || manager == null || manager.Mode != RunMode.Build) return false;
            if (!manager.CanResume || manager.RunInProgressId != id)
            {
                Debug.LogWarning("튜토리얼 전에 진행하던 런을 찾지 못해 메인 화면에 머뭅니다.");
                return false;
            }
            manager.ResumeFullRun();
            return true;
        }
    }
}
