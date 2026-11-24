using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class RunSaveStore
    {
#if UNITY_EDITOR
        public static string TestDirectoryOverride;
#endif
        private readonly string directory;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;

        public RunSaveStore(Func<StageSaveData, StageStartSelection> restoreStage)
        {
            this.restoreStage = restoreStage;
            directory = Path.Combine(Application.persistentDataPath, "RunProgress");
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestDirectoryOverride)) directory = TestDirectoryOverride;
#endif
        }

        public void Save(RunCheckpoint checkpoint) => ForRun(checkpoint.runId).Save(checkpoint);

        public RunCheckpoint Load(string runId)
        {
            var checkpoint = ForRun(runId).Load(out bool recovered);
            if (recovered) Debug.LogWarning($"런 저장 복구: {runId}의 직전 정상 체크포인트를 사용합니다.");
            return checkpoint;
        }

        public RunCheckpoint LoadLatest()
        {
            if (!Directory.Exists(directory)) return null;
            // RunTest has one resumable slot. The checkpoint files themselves are the index,
            // so a crash between initial save and opening the map cannot orphan a run.
            var files = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            foreach (string file in Directory.EnumerateFiles(directory, "*.json*"))
            {
                string name = Path.GetFileName(file);
                int suffix = name.IndexOf(".json", StringComparison.Ordinal);
                if (suffix < 0 || !Guid.TryParseExact(name.Substring(0, suffix), "N", out _) ||
                    (name.Substring(suffix) is not (".json" or ".json.bak"))) continue;
                string runId = name.Substring(0, suffix);
                var stamp = File.GetLastWriteTimeUtc(file);
                if (!files.TryGetValue(runId, out var previous) || stamp > previous)
                    files[runId] = stamp;
            }

            string latest = null;
            DateTime time = DateTime.MinValue;
            foreach (var file in files)
                if (file.Value > time || (file.Value == time && string.CompareOrdinal(file.Key, latest) > 0))
                {
                    time = file.Value;
                    latest = file.Key;
                }

            return latest == null ? null : Load(latest);
        }

        private AtomicCheckpoint<RunCheckpoint> ForRun(string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid run ID.", nameof(runId));
            return new AtomicCheckpoint<RunCheckpoint>(Path.Combine(directory, runId + ".json"), candidate =>
            {
                RunProgress.Validate(candidate, restoreStage);
                if (candidate.runId != runId) throw new InvalidDataException("Checkpoint belongs to a different run.");
            });
        }
    }
}
