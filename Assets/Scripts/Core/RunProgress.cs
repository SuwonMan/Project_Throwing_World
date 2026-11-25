using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    /// <summary>Builds a single write candidate and publishes it only after a successful checkpoint.</summary>
    public sealed class RunProgress
    {
        private readonly Action<RunCheckpoint> write;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;
        private readonly Func<int, int> next;
        private readonly Func<CharacterStatLevels> statCaps;
        private readonly Func<string, CharacterStatLevels, CharacterData> loadCharacter;
        private RunCheckpoint pendingWrite;
        private bool writing;
        public RunCheckpoint Saved { get; private set; }
        public RunData Current { get; private set; }
        public bool NeedsSave => pendingWrite != null;

        public RunProgress(Action<RunCheckpoint> write, Func<StageSaveData, StageStartSelection> restoreStage,
            Func<int, int> next, Func<CharacterStatLevels> statCaps,
            Func<string, CharacterStatLevels, CharacterData> loadCharacter)
        {
            this.write = write;
            this.restoreStage = restoreStage;
            this.next = next;
            this.statCaps = statCaps;
            this.loadCharacter = loadCharacter;
        }

        public bool Start(string characterId, CharacterStatLevels levels, IReadOnlyList<string> skillIds,
            Func<StageSaveData> prepare, string theme, string[] regions)
        {
            if (NeedsSave || Current?.IsActive == true) return false;
            var caps = statCaps();
            if (levels.MaxHpLevel < 1 || levels.MaxHpLevel > caps.MaxHpLevel ||
                levels.MaxStaminaLevel < 1 || levels.MaxStaminaLevel > caps.MaxStaminaLevel ||
                levels.StaminaRegenLevel < 1 || levels.StaminaRegenLevel > caps.StaminaRegenLevel)
                throw new ArgumentOutOfRangeException(nameof(levels), "Initial stat levels must be within the current caps.");
            var hero = loadCharacter(characterId, levels);
            var first = prepare();
            var candidate = new RunCheckpoint
            {
                runId = Guid.NewGuid().ToString("N"),
                characterId = hero.CharacterId,
                maxHpLevel = levels.MaxHpLevel,
                maxStaminaLevel = levels.MaxStaminaLevel,
                staminaRegenLevel = levels.StaminaRegenLevel,
                hp = hero.MaxHp,
                maxHp = hero.MaxHp,
                maxStamina = hero.MaxStamina,
                staminaRegen = hero.StaminaRegenPerSec,
                themeId = theme,
                regionIds = regions
            };
            first.themeId = theme;
            first.layer = 1;
            candidate.stages.Add(first);
            for (int i = 0; i < skillIds.Count; i++)
                candidate.slots.Add(new RunSavedSlot { skillId = skillIds[i], instanceId = i + 1 });
            return Commit(candidate);
        }

        public void Restore(RunCheckpoint checkpoint)
        {
            if (NeedsSave) throw new InvalidOperationException("Retry the outstanding save first.");
            Validate(checkpoint, restoreStage, loadCharacter);
            Publish(checkpoint);
        }

        public StatLevelChangeResult ChangeStatLevel(CharacterStat stat, int delta)
        {
            var levels = Current?.StatLevels ?? default;
            var previous = Current?.StatLevels.GetLevel(stat);
            if (NeedsSave || writing) return Unchanged(StatLevelChangeStatus.SavePending);
            if (Current?.IsActive != true) return Unchanged(StatLevelChangeStatus.NoActiveRun);
            if (Current.Phase is not (RunPhase.Shop or RunPhase.Event)) return Unchanged(StatLevelChangeStatus.InvalidPhase);
            if (!previous.HasValue) return Unchanged(StatLevelChangeStatus.InvalidStat);
            if (delta == 0) return Unchanged(StatLevelChangeStatus.ZeroDelta);

            int updated;
            CharacterData stats;
            try
            {
                var cap = statCaps().GetLevel(stat).Value;
                if (delta > 0 && previous.Value >= cap) return Unchanged(StatLevelChangeStatus.AtMaximum);
                updated = (int)Math.Clamp((long)previous.Value + delta, 1L, cap);
                if (updated == previous)
                    return Unchanged(delta > 0 ? StatLevelChangeStatus.AtMaximum : StatLevelChangeStatus.AtMinimum);

                var requested = new CharacterStatLevels(
                    stat == CharacterStat.MaxHp ? updated : levels.MaxHpLevel,
                    stat == CharacterStat.MaxStamina ? updated : levels.MaxStaminaLevel,
                    stat == CharacterStat.StaminaRegen ? updated : levels.StaminaRegenLevel);
                stats = loadCharacter(Saved.characterId, requested);
            }
            catch (Exception error)
            {
                return Unchanged(StatLevelChangeStatus.LookupFailed, error);
            }

            // Only replace the selected stat. The other values may come from a saved balance snapshot.
            var candidate = Copy();
            switch (stat)
            {
                case CharacterStat.MaxHp:
                    var purchasedHp = Current.Phase == RunPhase.Shop && updated > previous
                        ? Math.Max(0f, stats.MaxHp - candidate.maxHp) : 0f;
                    candidate.maxHpLevel = updated;
                    candidate.maxHp = stats.MaxHp;
                    candidate.hp = Math.Min(candidate.hp + purchasedHp, candidate.maxHp);
                    break;
                case CharacterStat.MaxStamina:
                    candidate.maxStaminaLevel = updated;
                    candidate.maxStamina = stats.MaxStamina;
                    break;
                case CharacterStat.StaminaRegen:
                    candidate.staminaRegenLevel = updated;
                    candidate.staminaRegen = stats.StaminaRegenPerSec;
                    break;
            }

            try
            {
                return Commit(candidate)
                    ? new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.Applied, previous, updated)
                    : Unchanged(StatLevelChangeStatus.SavePending);
            }
            catch (Exception error) when (NeedsSave)
            {
                return Unchanged(StatLevelChangeStatus.SaveFailed, error);
            }

            StatLevelChangeResult Unchanged(StatLevelChangeStatus status, Exception error = null) =>
                new(stat, delta, status, previous, error: error);
        }

        public StageContent? GetEnterableNodeType(string stageId, int row, int col)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Map || Saved.Stage.stageId != stageId) return null;
            var stage = Saved.Stage;
            var selection = restoreStage(stage);
            if (!selection.TrySelect((row, col)) || !selection.TryRequestConfirmation()) return null;
            return stage.content.Find(item => item.row == row && item.col == col)?.type;
        }

        public bool Enter(string stageId, int row, int col, float mapScrollPosition = 0f)
        {
            var nodeType = GetEnterableNodeType(stageId, row, col);
            if (!nodeType.HasValue) return false;

            var candidate = Copy();
            var target = CopyStage(candidate);
            target.mapScrollPosition = float.IsFinite(mapScrollPosition) ? Math.Clamp(mapScrollPosition, 0f, 1f) : 0f;
            target.pending = new StageSavedCoordinate(row, col);
            target.hasPending = target.contentActive = true;
            candidate.nodeType = nodeType.Value;
            candidate.contentSessionId = Guid.NewGuid().ToString("N");
            candidate.phase = nodeType.Value switch
            {
                StageContent.Shop => RunPhase.Shop,
                StageContent.Event => RunPhase.Event,
                _ => RunPhase.Battle
            };
            if (candidate.phase == RunPhase.Battle)
            {
                candidate.monsterId = RunStageRules.ChooseMonster(next);
                candidate.monsterLevel = 1;
                candidate.entryHp = candidate.hp;
            }
            return Commit(candidate);
        }

        public BattleStartData BattleStart()
        {
            if (Saved?.phase != RunPhase.Battle) return null;
            return new BattleStartData(Saved.Ticket, Saved.monsterId, Saved.monsterLevel,
                Saved.Character(Saved.entryHp), Current.Slots);
        }

        public bool ApplyBattleResult(BattleResult result)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Battle || !Saved.Ticket.Equals(result.Ticket) ||
                !float.IsFinite(result.RemainingHp) || result.RemainingHp < 0 || result.RemainingHp > Saved.maxHp ||
                result.Victory != (result.RemainingHp > 0))
                return false;

            var candidate = Copy();
            candidate.hp = result.RemainingHp;
            candidate.lastBattle = result.Victory ? "victory" : "defeat";
            candidate.phase = result.Victory ? RunPhase.Reward : RunPhase.Ended;
            if (!result.Victory) candidate.outcome = RunOutcome.Defeat;
            return Commit(candidate);
        }

        public bool Complete(RunPhase source, RunContentTicket ticket)
        {
            if (NeedsSave || Saved?.phase != source || !Saved.Ticket.Equals(ticket) ||
                (source != RunPhase.Reward && source != RunPhase.Shop && source != RunPhase.Event))
                return false;

            var selection = restoreStage(Saved.Stage);
            var coordinate = (Saved.Stage.pending.row, Saved.Stage.pending.col);
            if (!selection.TryCompleteSaved(coordinate)) return false;

            var candidate = Copy();
            var stage = CopyStage(candidate);
            stage.completed.Add(stage.pending);
            ClearContent(candidate, stage);
            candidate.phase = RunPhase.Map;
            if (ticket.NodeType == StageContent.Boss)
            {
                if (candidate.Floor < RunStageRules.FloorCount) candidate.phase = RunPhase.NextFloor;
                else
                {
                    candidate.phase = RunPhase.Ended;
                    candidate.outcome = RunOutcome.Success;
                }
            }
            return Commit(candidate);
        }

        public bool ConfirmNextFloor(string stageId)
        {
            if (NeedsSave || Saved?.phase != RunPhase.NextFloor || Saved.Stage.stageId != stageId) return false;
            var candidate = Copy();
            candidate.phase = RunPhase.PreparingFloor;
            return Commit(candidate);
        }

        public bool PrepareNextFloor(Func<StageSaveData> prepare)
        {
            if (NeedsSave || Saved?.phase != RunPhase.PreparingFloor) return false;
            var candidate = Copy();
            var nextStage = prepare();
            nextStage.themeId = candidate.themeId;
            nextStage.layer = candidate.Floor + 1;
            candidate.stages.Add(nextStage);
            candidate.phase = RunPhase.Map;
            return Commit(candidate);
        }

        public bool Abandon(string runId)
        {
            if (NeedsSave || Current?.IsActive != true || Saved.runId != runId) return false;
            var candidate = Copy();
            ClearContent(candidate, CopyStage(candidate));
            candidate.outcome = RunOutcome.Abandoned;
            candidate.phase = RunPhase.Ended;
            return Commit(candidate);
        }

        public bool Acknowledge(string runId)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Ended || Saved.runId != runId) return false;
            var candidate = Copy();
            candidate.phase = RunPhase.Main;
            return Commit(candidate);
        }

        private RunCheckpoint Copy() => Saved.CopyForChange();

        private static StageSaveData CopyStage(RunCheckpoint candidate)
        {
            var stage = candidate.Stage.CopyForProgress();
            candidate.stages[candidate.Floor - 1] = stage;
            return stage;
        }

        private static void ClearContent(RunCheckpoint candidate, StageSaveData stage)
        {
            stage.pending = null;
            stage.hasPending = stage.contentActive = false;
            candidate.contentSessionId = null;
            candidate.monsterId = null;
            candidate.monsterLevel = 0;
            candidate.entryHp = 0;
            candidate.nodeType = default;
        }

        private bool Commit(RunCheckpoint candidate)
        {
            ValidateState(candidate, restoreStage);
            pendingWrite = candidate;
            return Retry();
        }

        public bool Retry()
        {
            if (!NeedsSave || writing) return false;
            writing = true;
            try
            {
                write(pendingWrite);
                Publish(pendingWrite);
                pendingWrite = null;
                return true;
            }
            finally { writing = false; }
        }

        private void Publish(RunCheckpoint checkpoint)
        {
            Current = new RunData(checkpoint);
            Saved = checkpoint;
        }

        public static void Validate(RunCheckpoint data, Func<StageSaveData, StageStartSelection> restoreStage,
            Func<string, CharacterStatLevels, CharacterData> loadCharacter)
        {
            ValidateState(data, restoreStage);
            try
            {
                var character = loadCharacter(data.characterId, data.StatLevels);
                if (character.CharacterId != data.characterId)
                    throw new InvalidDataException($"Saved character ID '{data.characterId}' resolved to '{character.CharacterId}'.");
            }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException)
            {
                throw new InvalidDataException($"Invalid stat levels for saved character '{data.characterId}': {error.Message}", error);
            }
        }

        private static void ValidateState(RunCheckpoint data, Func<StageSaveData, StageStartSelection> restoreStage)
        {
            if (data != null && data.version > 0 && data.version != RunCheckpoint.CurrentVersion)
                throw new UnsupportedRunSaveVersionException(data.version);
            if (data == null || data.version != RunCheckpoint.CurrentVersion || !Guid.TryParseExact(data.runId, "N", out _) ||
                data.maxHpLevel < 1 || data.maxStaminaLevel < 1 || data.staminaRegenLevel < 1 ||
                data.gold < 0 || data.slots == null || data.slots.Count == 0 ||
                !RunStageRules.IsValidRoute(data.themeId, data.regionIds) ||
                data.stages == null || data.Floor < 1 || data.Floor > RunStageRules.FloorCount ||
                !Enum.IsDefined(typeof(RunPhase), data.phase) || !Enum.IsDefined(typeof(RunOutcome), data.outcome))
                throw new InvalidDataException("Invalid run checkpoint.");

            data.Character(data.hp);
            var instances = new HashSet<int>();
            foreach (var slot in data.slots)
                if (slot == null || string.IsNullOrEmpty(slot.skillId) || slot.instanceId < 1 ||
                    slot.enhancementLevel < 0 || !instances.Add(slot.instanceId))
                    throw new InvalidDataException("Invalid equipped skill instance.");

            var stageIds = new HashSet<string>();
            for (int i = 0; i < data.Floor; i++)
            {
                var stage = data.stages[i];
                if (stage == null || string.IsNullOrEmpty(stage.stageId) || !stageIds.Add(stage.stageId) ||
                    stage.layer != i + 1 || stage.themeId != data.themeId)
                    throw new InvalidDataException("Invalid floor checkpoint.");
                var selection = restoreStage(stage);
                if (i < data.Floor - 1 && !selection.IsFinished)
                    throw new InvalidDataException("An earlier floor is incomplete.");
            }

            bool terminal = data.phase is RunPhase.Ended or RunPhase.Main;
            bool defeat = data.outcome == RunOutcome.Defeat;
            bool pending = data.phase is RunPhase.Battle or RunPhase.Reward or RunPhase.Shop or RunPhase.Event || defeat;
            var current = data.Stage;
            if (terminal != (data.outcome != RunOutcome.None) || defeat != (data.hp == 0) ||
                current.hasPending != pending || current.contentActive != pending ||
                (pending && !Guid.TryParseExact(data.contentSessionId, "N", out _)))
                throw new InvalidDataException("Invalid run phase.");

            if (pending)
            {
                var node = current.content.Find(item => item.row == current.pending.row && item.col == current.pending.col);
                bool battle = data.phase is RunPhase.Battle or RunPhase.Reward || defeat;
                if (node == null || node.type != data.nodeType ||
                    (battle && ((node.type != StageContent.Battle && node.type != StageContent.Boss) ||
                        !RunStageRules.IsPrototypeMonster(data.monsterId) || data.monsterLevel != 1 ||
                        !float.IsFinite(data.entryHp) || data.entryHp <= 0 || data.entryHp > data.maxHp)) ||
                    (data.phase == RunPhase.Battle && data.hp != data.entryHp) ||
                    (data.phase == RunPhase.Reward && data.lastBattle != "victory") ||
                    (defeat && data.lastBattle != "defeat") ||
                    (data.phase == RunPhase.Shop && node.type != StageContent.Shop) ||
                    (data.phase == RunPhase.Event && node.type != StageContent.Event))
                    throw new InvalidDataException("Invalid pending content.");
            }

            bool atBoss = current.completed.Count > 0 && current.completed[current.completed.Count - 1].row == 9;
            if ((data.phase == RunPhase.Map && atBoss) ||
                ((data.phase is RunPhase.NextFloor or RunPhase.PreparingFloor) && (!atBoss || data.Floor >= RunStageRules.FloorCount)) ||
                (data.outcome == RunOutcome.Success && (!atBoss || data.Floor != RunStageRules.FloorCount)))
                throw new InvalidDataException("Invalid boss progression.");
        }
    }
}
