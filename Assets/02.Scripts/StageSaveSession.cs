using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEngine;

/// <summary>Stage-only checkpoint. Keeps the previous verified checkpoint for interrupted writes.</summary>
public sealed class StageSaveSession
{
#if UNITY_EDITOR
    public static string TestDirectoryOverride;
#endif
    public static string DirectoryPath
    {
        get
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestDirectoryOverride)) return TestDirectoryOverride;
#endif
            return Path.Combine(Application.persistentDataPath, "StageProgress");
        }
    }
    public string FilePath { get; }
    public StageSaveData Data { get; private set; }

    public StageSaveSession(string path) { FilePath = path; }

    public Action<StageSaveData> ValidateSnapshot { get; set; }
    public bool LoadedExisting { get; private set; }
    public bool RecoveredBackup { get; private set; }
    public StageSaveData CopyData() => JsonUtility.FromJson<StageSaveData>(JsonUtility.ToJson(Data));

    private AtomicCheckpoint<StageSaveData> FileStore => new(FilePath, Validate);

    private void Validate(StageSaveData data)
    {
        if (data == null || data.version != 1 || string.IsNullOrEmpty(data.stageId))
            throw new InvalidDataException("Unsupported or incomplete stage save.");
        StageResumeRules.Validate(data);
        StageRunProgress.Validate(data);
        ValidateSnapshot?.Invoke(data);
    }

    public StageSaveData Load()
    {
        Data = null; LoadedExisting = false; RecoveredBackup = false;
        Data = FileStore.Load(out bool recovered);
        RecoveredBackup = recovered;
        if (RecoveredBackup)
            Debug.LogWarning("스테이지 저장 복구: 직전 정상 저장을 사용합니다. " + FilePath);
        if (Data == null)
        {
            if (File.Exists(FilePath + ".abandoned"))
                throw new IOException("No verified stage checkpoint is available.");
            return null;
        }
        if (File.Exists(FilePath + ".abandoned")) Data.abandoned = true;
        LoadedExisting = true;
        return Data;
    }

    public void Abandon()
    {
        // A durable tombstone also prevents an older backup from resurrecting an abandoned run.
        using (var file = new FileStream(FilePath + ".abandoned", FileMode.Create, FileAccess.Write, FileShare.None))
        { file.WriteByte(1); file.Flush(true); }
        var candidate = CopyData(); candidate.abandoned = true; StageRunProgress.UpdateCompletion(candidate); Save(candidate);
    }

    public void Save(StageSaveData candidate)
    {
        FileStore.Save(candidate);
        Data = candidate;
    }

    public void SaveProgress(StageStartSelection selection, string outcome = null)
    {
        var candidate = JsonUtility.FromJson<StageSaveData>(JsonUtility.ToJson(Data));
        candidate.completed = new List<StageSavedCoordinate>();
        foreach (var node in candidate.content)
            if (selection.IsCompleted((node.row, node.col)))
                candidate.completed.Add(new StageSavedCoordinate(node.row, node.col));
        candidate.completed.Sort((a, b) => a.row.CompareTo(b.row));
        candidate.pending = selection.Requested.HasValue
            ? new StageSavedCoordinate(selection.Requested.Value.row, selection.Requested.Value.col) : null;
        candidate.hasPending = selection.Requested.HasValue;
        candidate.contentActive = selection.ContentActive;
        candidate.resultPending = candidate.pending == null && Data.followUpComplete && Data.outcome == "victory";
        candidate.outcome = candidate.pending == null && !candidate.resultPending ? null : outcome ?? Data.outcome;
        if (candidate.outcome == null) candidate.followUpComplete = false;
        StageRunProgress.UpdateCompletion(candidate);
        StageRunProgress.Validate(candidate);
        Save(candidate);
    }

}
