using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private readonly int maxGold;
        private readonly Action<string, int> validateMonster;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;
        private readonly Func<string, CharacterStatLevels, CharacterData> loadCharacter;

        public RunSaveStore(Func<StageSaveData, StageStartSelection> restoreStage,
            Func<string, CharacterStatLevels, CharacterData> loadCharacter, int maxGold, Action<string, int> validateMonster,
            RunMode mode = RunMode.Build)
        {
            if (maxGold < 0) throw new ArgumentOutOfRangeException(nameof(maxGold));
            this.maxGold = maxGold;
            this.validateMonster = validateMonster ?? throw new ArgumentNullException(nameof(validateMonster));
            this.restoreStage = restoreStage;
            this.loadCharacter = loadCharacter;
            directory = Path.Combine(Application.persistentDataPath, mode == RunMode.Test ? "RunProgressTest" : "RunProgress");
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestDirectoryOverride))
                directory = mode == RunMode.Test ? Path.Combine(TestDirectoryOverride, "Test") : TestDirectoryOverride;
#endif
        }

        // 런 파일 이름은 GUID이므로 이 파일은 런 목록(LoadLatest)과 런 삭제(Delete)에 포함되지 않습니다.
        private const string LayerUnlockFile = "LayerUnlock.json";

        /// <summary>
        /// 체크포인트를 저장한 뒤, 이 런에서 처치한 보스로 새 계층이 해금됐으면 해금 파일도 갱신합니다.
        /// 해금 저장이 실패하면 예외를 그대로 올려 런 저장 재시도와 함께 다시 기록합니다.
        /// </summary>
        public void Save(RunCheckpoint checkpoint)
        {
            ForRun(checkpoint.runId).Save(checkpoint);
            RecordUnlocks(checkpoint);
        }

        /// <summary>이 모드에서 해금된 가장 깊은 계층입니다. 파일이 없으면 1계층입니다.</summary>
        public int LoadUnlockedFloor()
        {
            try
            {
                var data = LayerUnlocks().Load(out bool recovered);
                if (recovered) Debug.LogWarning("계층 해금 저장 복구: 직전 정상 기록을 사용합니다.");
                return data?.unlockedFloor ?? LayerUnlockRules.FirstFloor;
            }
            catch (Exception error) when (AtomicCheckpoint<LayerUnlockData>.IsInvalid(error))
            {
                Debug.LogWarning("계층 해금 저장이 손상되어 1계층부터 해금된 것으로 봅니다: " + error.Message);
                return LayerUnlockRules.FirstFloor;
            }
        }

        // 해금은 보스를 처치했을 때만 늘어나며 줄어들지 않습니다. 이미 같거나 높으면 쓰지 않습니다.
        private void RecordUnlocks(RunCheckpoint checkpoint)
        {
            int unlocked = LayerUnlockRules.UnlockedBy(checkpoint);
            if (unlocked <= LoadUnlockedFloor()) return;
            LayerUnlocks().Save(new LayerUnlockData { unlockedFloor = unlocked });
        }

        private AtomicCheckpoint<LayerUnlockData> LayerUnlocks() =>
            new(Path.Combine(directory, LayerUnlockFile), data =>
            {
                if (data == null || data.version != LayerUnlockData.CurrentVersion ||
                    data.unlockedFloor != LayerUnlockRules.Clamp(data.unlockedFloor))
                    throw new InvalidDataException("Invalid layer unlock save.");
            });

        public RunCheckpoint Load(string runId)
        {
            var checkpoint = ForRun(runId).Load(out bool recovered);
            if (recovered) Debug.LogWarning($"런 저장 복구: {runId}의 직전 정상 체크포인트를 사용합니다.");
            checkpoint?.MigrateRetiredSkills();
            return checkpoint;
        }

        // 본 파일을 먼저 지우면 남은 백업이 이전 체크포인트로 이어지므로 이 순서를 지킵니다.
        // 없는 파일은 삭제된 것으로 보며, 실패하면 예외를 던지고 뒤 순서의 파일은 남깁니다.
        public void Delete(string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid run ID.", nameof(runId));
            foreach (string suffix in new[] { ".json.tmp", ".json.bak", ".json" })
            {
                try { File.Delete(Path.Combine(directory, runId + suffix)); }
                catch (DirectoryNotFoundException) { }
            }
        }

        public RunCheckpoint LoadLatest() => LoadLatest(out _);

        public RunCheckpoint LoadLatest(out bool quarantined)
        {
            quarantined = false;
            string[] paths;
            try { paths = Directory.GetFiles(directory, "*.json*"); }
            catch (DirectoryNotFoundException) { return null; }

            // RunTest has one resumable slot. The checkpoint files themselves are the index,
            // so a crash between initial save and opening the map cannot orphan a run.
            var files = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            foreach (string file in paths)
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

            foreach (var candidate in files.OrderByDescending(file => file.Value)
                         .ThenByDescending(file => file.Key, StringComparer.Ordinal))
            {
                RunCheckpoint checkpoint;
                try { checkpoint = Load(candidate.Key); }
                catch (Exception error) when (AtomicCheckpoint<RunCheckpoint>.IsInvalid(error))
                {
                    Quarantine(candidate.Key);
                    quarantined = true;
                    Debug.LogWarning($"손상된 런 저장을 격리했습니다: {candidate.Key}");
                    continue;
                }
                if (checkpoint == null) continue;
                // 이 기능 이전에 보스를 처치해 둔 저장도 해금에 반영합니다. 실패해도 런 저장이 남아 있어 다음 저장 때 다시 기록합니다.
                try { RecordUnlocks(checkpoint); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning("계층 해금 저장을 갱신하지 못했습니다: " + error.Message);
                }
                return checkpoint;
            }

            return null;
        }

        private void Quarantine(string runId)
        {
            string destination = Path.Combine(directory, "Corrupt", runId + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(destination);
            foreach (string suffix in new[] { ".json", ".json.bak", ".json.tmp" })
            {
                string file = runId + suffix;
                try { File.Move(Path.Combine(directory, file), Path.Combine(destination, file)); }
                catch (FileNotFoundException) { }
            }
        }

        private AtomicCheckpoint<RunCheckpoint> ForRun(string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid run ID.", nameof(runId));
            return new AtomicCheckpoint<RunCheckpoint>(Path.Combine(directory, runId + ".json"), candidate =>
            {
                if (candidate == null || candidate.runId != runId)
                    throw new InvalidDataException("Checkpoint belongs to a different run.");
                RunProgress.Validate(candidate, restoreStage, loadCharacter, maxGold, validateMonster);
            });
        }
    }
}
