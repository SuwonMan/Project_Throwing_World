using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class StageSaveMenu
{
    [MenuItem("Tools/Stage Map/Archive Current Stage Save (Edit Mode)")]
    private static void Archive()
    {
        if (Application.isPlaying) { Debug.LogWarning("Play를 종료한 뒤 실행하세요."); return; }
        var maps = UnityEngine.Object.FindObjectsByType<NodeMapStartGenerator>(FindObjectsSortMode.None);
        if (maps.Length != 1) { Debug.LogWarning("지도 생성기가 하나인 테스트 씬에서 실행하세요."); return; }
        string path = maps[0].StageSavePath;
        if (!File.Exists(path) && !File.Exists(path + ".tmp") && !File.Exists(path + ".bak") && !File.Exists(path + ".abandoned")) { Debug.Log("보관할 저장 파일이 없습니다."); return; }
        string archive = Path.Combine(Path.GetDirectoryName(path), "Archive", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(archive);
        foreach (string source in new[] { path, path + ".tmp", path + ".bak", path + ".abandoned" })
            if (File.Exists(source)) File.Move(source, Path.Combine(archive, Path.GetFileName(source)));
        Debug.Log("기존 저장을 삭제하지 않고 보관했습니다: " + archive + " · 다음 Play에서 새 지도를 만듭니다.");
    }
}
