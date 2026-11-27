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
        private readonly IReadOnlyList<string> monsterIds;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;
        private readonly Func<string, CharacterStatLevels, CharacterData> loadCharacter;

        [Serializable]
        private sealed class LegacyHeader { public int version; public int level; }

        private readonly Func<CharacterStatLevels> statCaps;

        public RunSaveStore(Func<StageSaveData, StageStartSelection> restoreStage,
            Func<string, CharacterStatLevels, CharacterData> loadCharacter, int maxGold, IReadOnlyList<string> monsterIds,
            Func<CharacterStatLevels> statCaps = null, RunMode mode = RunMode.Build)
        {
            if (maxGold < 0) throw new ArgumentOutOfRangeException(nameof(maxGold));
            this.maxGold = maxGold;
            this.monsterIds = monsterIds ?? throw new ArgumentNullException(nameof(monsterIds));
            this.statCaps = statCaps;
            this.restoreStage = restoreStage;
            this.loadCharacter = loadCharacter;
            directory = Path.Combine(Application.persistentDataPath, mode == RunMode.Test ? "RunProgressTest" : "RunProgress");
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestDirectoryOverride))
                directory = mode == RunMode.Test ? Path.Combine(TestDirectoryOverride, "Test") : TestDirectoryOverride;
#endif
        }

        public void Save(RunCheckpoint checkpoint) => ForRun(checkpoint.runId).Save(checkpoint);

        public RunCheckpoint Load(string runId)
        {
            var storage = ForRun(runId);
            if (statCaps != null)
                foreach (string suffix in new[] { ".json", ".json.bak", ".json.tmp" })
                {
                    string file = Path.Combine(directory, runId + suffix);
                    if (!File.Exists(file)) continue;
                    try { UpgradeLegacyFile(file, runId); }
                    catch (IncompatibleRunMonsterException) when (suffix != ".json")
                    {
                        // A stale backup must not block an intact primary.
                    }
                }
            return LoadCurrent(runId, storage);
        }

        private RunCheckpoint LoadCurrent(string runId, AtomicCheckpoint<RunCheckpoint> storage)
        {
            var checkpoint = storage.Load(out bool recovered);
            if (recovered) Debug.LogWarning($"런 저장 복구: {runId}의 직전 정상 체크포인트를 사용합니다.");
            checkpoint?.MigrateRetiredSkills();
            return checkpoint;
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
                if (checkpoint != null) return checkpoint;
            }

            return null;
        }

        private void UpgradeLegacyFile(string file, string runId)
        {
            string payload;
            try { payload = AtomicCheckpoint<RunCheckpoint>.ReadVerifiedPayload(file); }
            catch (Exception error) when (AtomicCheckpoint<RunCheckpoint>.IsInvalid(error)) { return; }
            var header = JsonUtility.FromJson<LegacyHeader>(payload);
            if (header == null || header.version != 1) return;

            var data = JsonUtility.FromJson<RunCheckpoint>(payload);
            if (data.runId != runId) throw new InvalidDataException("Legacy checkpoint ID mismatch.");
            var caps = statCaps();
            data.maxHpLevel = Math.Clamp(header.level, 1, caps.MaxHpLevel);
            data.maxStaminaLevel = Math.Clamp(header.level, 1, caps.MaxStaminaLevel);
            data.staminaRegenLevel = Math.Clamp(header.level, 1, caps.StaminaRegenLevel);
            data.version = RunCheckpoint.CurrentVersion;
            RunProgress.Validate(data, restoreStage, loadCharacter, maxGold, monsterIds);
            data.MigrateRetiredSkills();

            // 별도 파일을 다시 읽어 검증한 뒤에만 기존 파일을 원자적으로 교체합니다.
            string temp = file + ".upgrade";
            var verified = new AtomicCheckpoint<RunCheckpoint>(temp, candidate =>
                RunProgress.Validate(candidate, restoreStage, loadCharacter, maxGold, monsterIds));
            try
            {
                verified.Save(data);
                var reread = verified.Load(out bool recovered);
                if (recovered || reread?.runId != runId || reread.version != RunCheckpoint.CurrentVersion)
                    throw new IOException("Could not verify the upgraded checkpoint.");
                File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(file));
                File.Replace(temp, file, null);
            }
            finally
            {
                File.Delete(temp);
                File.Delete(temp + ".tmp");
                File.Delete(temp + ".bak");
            }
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
                // Incompatible version-1 backups are deliberately left in their original format.
                if (candidate.version == 1 && !string.IsNullOrWhiteSpace(candidate.monsterId) &&
                    !monsterIds.Contains(candidate.monsterId))
                    throw new IncompatibleRunMonsterException(candidate.monsterId);
                RunProgress.Validate(candidate, restoreStage, loadCharacter, maxGold, monsterIds);
            });
        }
    }
}
