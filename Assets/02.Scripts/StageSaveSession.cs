using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ThrowingWorld.StageMap;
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
    [Serializable] private sealed class Envelope { public string payload; public string sha256; }
    public string FilePath { get; }
    public StageSaveData Data { get; private set; }

    public StageSaveSession(string path) { FilePath = path; }

    public Action<StageSaveData> ValidateSnapshot { get; set; }
    public bool LoadedExisting { get; private set; }
    public bool RecoveredBackup { get; private set; }
    public StageSaveData CopyData() => JsonUtility.FromJson<StageSaveData>(JsonUtility.ToJson(Data));

    private StageSaveData Read(string path)
    {
        var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path, Encoding.UTF8));
        if (envelope == null || string.IsNullOrEmpty(envelope.payload) || envelope.sha256 != Hash(envelope.payload))
            throw new InvalidDataException("Stage save checksum mismatch.");
        var data = JsonUtility.FromJson<StageSaveData>(envelope.payload);
        if (data == null || data.version != 1 || string.IsNullOrEmpty(data.stageId))
            throw new InvalidDataException("Unsupported or incomplete stage save.");
        StageResumeRules.Validate(data);
        StageRunProgress.Validate(data);
        ValidateSnapshot?.Invoke(data);
        return data;
    }

    public StageSaveData Load()
    {
        Data = null; LoadedExisting = false; RecoveredBackup = false;
        Exception primaryError = null;
        if (File.Exists(FilePath))
        {
            try { Data = Read(FilePath); }
            catch (Exception error) { primaryError = error; }
        }
        if (Data == null && File.Exists(FilePath + ".bak"))
        {
            Data = Read(FilePath + ".bak");
            RecoveredBackup = true;
            Debug.LogWarning("스테이지 저장 복구: 직전 정상 저장을 사용합니다. " + FilePath);
        }
        if (Data == null)
        {
            if (primaryError != null) throw primaryError;
            if (File.Exists(FilePath + ".tmp") || File.Exists(FilePath + ".abandoned"))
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
        string payload = JsonUtility.ToJson(candidate);
        string json = JsonUtility.ToJson(new Envelope { payload = payload, sha256 = Hash(payload) });
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        string temporary = FilePath + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
        try
        {
            if (File.Exists(FilePath))
            {
                bool validPrimary = false;
                try { Read(FilePath); validPrimary = true; } catch (InvalidDataException) { } catch (ArgumentException) { }
                File.Replace(temporary, FilePath, validPrimary ? FilePath + ".bak" : null);
            }
            else File.Move(temporary, FilePath);
        }
        catch (IOException)
        {
            // A platform may report an error after replacement. Accept only the exact committed payload.
            bool committed = false;
            try { committed = JsonUtility.ToJson(Read(FilePath)) == payload; } catch (Exception) { }
            if (!committed) throw;
        }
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

    private static string Hash(string payload)
    {
        using (var hash = SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }
}
