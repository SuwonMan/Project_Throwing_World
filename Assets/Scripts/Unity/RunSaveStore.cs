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
            directory = DirectoryFor(mode);
        }

        /// <summary>빌드 런의 저장 폴더입니다. 개발용 삭제 도구가 씁니다.</summary>
        public static string BuildDirectory => DirectoryFor(RunMode.Build);

        internal static string DirectoryFor(RunMode mode)
        {
            var path = Path.Combine(Application.persistentDataPath, mode == RunMode.Test ? "RunProgressTest" : "RunProgress");
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestDirectoryOverride))
                path = mode == RunMode.Test ? Path.Combine(TestDirectoryOverride, "Test") : TestDirectoryOverride;
#endif
            return path;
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

        /// <summary>
        /// 이 모드에서 해금된 가장 깊은 계층입니다. 해금 파일이 없거나(이전 버전·첫 실행·쓰다 만 .tmp만 남음),
        /// 손상됐거나, 백업에서 복구됐으면 남아 있는 모든 런 저장의 보스 처치 기록과 비교해 다시 기록합니다.
        /// 손상 파일은 지우지 않고 격리합니다. 일시적인 IO·권한 오류는 그대로 올려 재시도하게 합니다.
        /// </summary>
        public int LoadUnlockedFloor()
        {
            string path = Path.Combine(directory, LayerUnlockFile);
            int stored = LayerUnlockRules.FirstFloor;
            bool recovered = false, corrupt = false;
            // 본 파일·백업 없이 .tmp만 있으면 기록이 없는 것으로 봅니다. 다시 계산한 값을 저장할 때 .tmp를 덮어씁니다.
            if (File.Exists(path) || File.Exists(path + ".bak"))
            {
                try
                {
                    var data = LayerUnlocks().Load(out recovered);
                    if (data != null && !recovered) return data.unlockedFloor;
                    if (data != null) stored = data.unlockedFloor;
                }
                catch (Exception error) when (AtomicCheckpoint<LayerUnlockData>.IsInvalid(error))
                {
                    corrupt = true;
                    Debug.LogWarning("계층 해금 저장이 손상되어 격리하고 런 저장 기록으로 다시 계산합니다: " + error.Message);
                }
            }
            if (recovered) Debug.LogWarning("계층 해금 저장을 백업에서 복구했습니다. 남은 런 기록과 비교해 다시 기록합니다.");
            if (corrupt) QuarantineLayerUnlocks();
            int rebuilt = Math.Max(stored, UnlockedByRemainingRuns());
            // 손상을 1로 본 값 위에 낮은 값을 덮어쓰지 않도록, 런 기록으로 확인한 값만 기록합니다.
            if (recovered || rebuilt > LayerUnlockRules.FirstFloor)
                LayerUnlocks().Save(new LayerUnlockData { unlockedFloor = rebuilt });
            return rebuilt;
        }

        // 해금은 보스를 처치했을 때만 늘어나며 줄어들지 않습니다. 이미 같거나 높으면 쓰지 않습니다.
        private void RecordUnlocks(RunCheckpoint checkpoint)
        {
            int unlocked = LayerUnlockRules.UnlockedBy(checkpoint);
            // 대부분의 저장은 보스 처치 전이라 해금 파일을 읽지 않고 끝냅니다.
            if (unlocked <= LayerUnlockRules.FirstFloor || unlocked <= LoadUnlockedFloor()) return;
            LayerUnlocks().Save(new LayerUnlockData { unlockedFloor = unlocked });
        }

        // 남아 있는 런 저장의 보스 처치 기록으로 해금된 가장 깊은 계층을 구합니다.
        // 일시적으로 읽지 못한 런이 있으면 예외를 올려, 그 런을 뺀 낮은 값을 확정하지 않습니다.
        private int UnlockedByRemainingRuns()
        {
            int unlocked = LayerUnlockRules.FirstFloor;
            foreach (string runId in RunIds())
                unlocked = Math.Max(unlocked, LayerUnlockRules.UnlockedBy(ReadForUnlocks(runId)));
            return unlocked;
        }

        // 해금 계산용 런 읽기입니다. 손상·지원 안 함·파일 없음은 근거 없음(null)으로 보고,
        // 일시적인 IO·권한 오류는 그대로 올립니다. 본 파일이 잠겨 읽히지 않을 때 오래된 백업으로 해금을
        // 낮게 잡지 않도록, 백업은 본 파일이 손상된 경우에만 씁니다(엄격 읽기).
        private RunCheckpoint ReadForUnlocks(string runId)
        {
            string path = Path.Combine(directory, runId + ".json");
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return null;
            try { return ForRun(runId).Load(out _, backupOnlyWhenInvalid: true); }
            catch (Exception error) when (AtomicCheckpoint<RunCheckpoint>.IsInvalid(error) || error is NotSupportedException)
            {
                Debug.LogWarning($"해금 계산에서 읽을 수 없는 런 저장을 제외합니다({runId}): {error.Message}");
                return null;
            }
        }

        private void QuarantineLayerUnlocks()
        {
            string destination = Path.Combine(directory, "Corrupt", "LayerUnlock_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(destination);
            foreach (string suffix in new[] { "", ".bak", ".tmp" })
            {
                string file = LayerUnlockFile + suffix;
                try { File.Move(Path.Combine(directory, file), Path.Combine(destination, file)); }
                catch (FileNotFoundException) { }
            }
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
        // 런을 지우기 전에 그 런의 보스 처치 기록을 해금에 반영합니다. 기록에 실패하면 런을 지우지 않습니다.
        public void Delete(string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid run ID.", nameof(runId));
            // 손상·지원 안 함인 런은 해금 근거가 없으므로 그대로 지웁니다. 일시적으로 읽지 못하거나
            // 해금 파일 기록이 실패하면 예외를 올려 아무것도 지우지 않고 멈춥니다(새 게임의 삭제 재시도 화면).
            var checkpoint = ReadForUnlocks(runId);
            if (checkpoint != null) RecordUnlocks(checkpoint);
            foreach (string suffix in new[] { ".json.tmp", ".json.bak", ".json" })
            {
                try { File.Delete(Path.Combine(directory, runId + suffix)); }
                catch (DirectoryNotFoundException) { }
            }
        }

        /// <summary>
        /// 테스트 도구(Layer Reset): 이 모드의 런 저장과 계층 해금 파일을 지우지 않고 Archive/LayerReset_*로 옮깁니다.
        /// 해금은 남은 런의 보스 처치 기록으로 다시 계산되므로 런 저장도 함께 옮겨야 1계층으로 돌아갑니다.
        /// 옮긴 폴더 경로를 돌려주며, 옮길 파일이 없으면 null입니다. 일부만 옮기고 실패하면 예외를 올리며, 다시 실행하면 남은 파일을 옮깁니다.
        /// 중간에 멈춰도 남은 상태가 일관되도록 오래된 런부터 옮겨 이어하기 대상 런을 마지막에 옮기고,
        /// 런마다 .tmp → .bak → 본 파일 순서(Delete와 같음)로 옮기며,
        /// 해금 파일은 모든 런을 옮긴 뒤 같은 순서로 마지막에 옮깁니다. 그래서 본 파일 없이 백업만 남아 오래된
        /// 런이 되살아나거나, 런이 남은 채 해금 파일만 사라지는 상태가 생기지 않습니다.
        /// </summary>
        public string ArchiveRunsAndLayerUnlocks()
        {
            string[] paths;
            try { paths = Directory.GetFiles(directory); }
            catch (DirectoryNotFoundException) { return null; }
            int Order(string name) => name.EndsWith(".tmp", StringComparison.Ordinal) ? 0 : name.EndsWith(".bak", StringComparison.Ordinal) ? 1 : 2;
            var runs = new List<string>();
            var unlocks = new List<string>();
            foreach (string file in paths)
            {
                string name = Path.GetFileName(file);
                int suffix = name.IndexOf(".json", StringComparison.Ordinal);
                if (name.StartsWith(LayerUnlockFile, StringComparison.Ordinal)) unlocks.Add(file);
                else if (suffix > 0 && Guid.TryParseExact(name.Substring(0, suffix), "N", out _)) runs.Add(file);
            }
            // 런 사이 순서: 오래된 런부터 옮기고, 이어하기 대상(LoadLatest와 같은 최근 순서의 첫 런)을 마지막에 옮깁니다.
            // 중간에 멈춰도 이어하기 대상이 예전 런으로 바뀌지 않습니다. 해금을 갱신하는 LoadLatest는 부르지 않습니다.
            var newestFirst = RunIds();
            int Recency(string file)
            {
                int index = newestFirst.IndexOf(Path.GetFileName(file).Substring(0, 32));
                return index < 0 ? int.MaxValue : index; // .tmp만 남은 런은 이어하기 대상이 아니므로 가장 먼저 옮깁니다.
            }
            var files = runs.OrderByDescending(Recency)
                .ThenBy(file => Path.GetFileName(file).Substring(0, 32), StringComparer.Ordinal)
                .ThenBy(file => Order(Path.GetFileName(file)))
                .Concat(unlocks.OrderBy(file => Order(Path.GetFileName(file)))).ToArray();
            if (files.Length == 0) return null;
            string destination = Path.Combine(directory, "Archive",
                "LayerReset_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(destination);
            foreach (string file in files) File.Move(file, Path.Combine(destination, Path.GetFileName(file)));
            return destination;
        }

        public RunCheckpoint LoadLatest() => LoadLatest(out _);

        public RunCheckpoint LoadLatest(out bool quarantined)
        {
            quarantined = false;
            foreach (string runId in RunIds())
            {
                RunCheckpoint checkpoint;
                try { checkpoint = Load(runId); }
                catch (Exception error) when (AtomicCheckpoint<RunCheckpoint>.IsInvalid(error))
                {
                    Quarantine(runId);
                    quarantined = true;
                    Debug.LogWarning($"손상된 런 저장을 격리했습니다: {runId}");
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

        // RunTest has one resumable slot. The checkpoint files themselves are the index,
        // so a crash between initial save and opening the map cannot orphan a run. Newest first.
        private List<string> RunIds()
        {
            string[] paths;
            try { paths = Directory.GetFiles(directory, "*.json*"); }
            catch (DirectoryNotFoundException) { return new List<string>(); }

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
            return files.OrderByDescending(file => file.Value)
                .ThenByDescending(file => file.Key, StringComparer.Ordinal)
                .Select(file => file.Key).ToList();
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
