using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    /// <summary>
    /// 이 PC에 남은 빌드 버전의 저장(런 저장·계층 해금·튜토리얼 완료 기록)을 지워 첫 실행 상태로 만듭니다.
    /// 에디터와 PC 빌드는 같은 저장 위치를 씁니다. Android 기기의 저장, 테스트 런 저장, 음량 설정은 건드리지 않습니다.
    /// </summary>
    public static class BuildSaveReset
    {
        private const string Menu = "Tools/Throwing World/Delete Build Save Data";
        private const string Title = "빌드 저장 삭제";

        /// <summary>지금 남아 있는 삭제 대상(런 저장 폴더, 튜토리얼 완료 기록)입니다.</summary>
        public static List<string> Existing()
        {
            var paths = new List<string>();
            if (Directory.Exists(RunSaveStore.BuildDirectory)) paths.Add(RunSaveStore.BuildDirectory);
            if (File.Exists(TutorialRecord.FilePath)) paths.Add(TutorialRecord.FilePath);
            return paths;
        }

        public static void Delete()
        {
            foreach (var path in Existing())
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else File.Delete(path);
        }

        // 실행 중에는 GameManager가 들고 있는 런을 다시 저장할 수 있어 편집 모드에서만 지웁니다.
        [MenuItem(Menu, true)]
        private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Menu)]
        private static void Run()
        {
            var paths = Existing();
            if (paths.Count == 0)
            {
                EditorUtility.DisplayDialog(Title, "지울 빌드 저장이 없습니다.", "확인");
                return;
            }
            var message = "다음 저장을 지웁니다. 되돌릴 수 없습니다.\n\n" + string.Join("\n", paths);
            if (!EditorUtility.DisplayDialog(Title, message, "삭제", "취소")) return;
            try
            {
                Delete();
                Debug.Log("Build save data deleted:\n" + string.Join("\n", paths));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // PC 빌드가 실행 중이면 파일이 잠겨 일부만 지워질 수 있습니다.
                Debug.LogError("Build save data was not fully deleted: " + error.Message);
                EditorUtility.DisplayDialog(Title, "모두 지우지 못했습니다.\n" + error.Message, "확인");
            }
        }
    }
}
