using System.IO;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 튜토리얼 완료 기록입니다. 기록이 없으면 새 게임이 튜토리얼부터 시작합니다.
    /// 런 저장 폴더 바깥의 옆에 두어 런 저장·계층 해금 파일의 삭제·격리·실패와 섞이지 않습니다.
    /// </summary>
    public static class TutorialRecord
    {
        public static string FilePath => RunSaveStore.DirectoryFor(RunMode.Build) + "TutorialCompleted.txt";

        public static bool Completed => File.Exists(FilePath);

        public static void MarkCompleted()
        {
            var path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "1");
        }
    }
}
