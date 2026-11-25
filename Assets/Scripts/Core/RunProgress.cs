using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    /// <summary>Builds a single write candidate and publishes it only after a successful checkpoint.</summary>
    public sealed class RunProgress
    {
        private readonly Action<RunCheckpoint> write;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;
        private readonly Func<int, int> next;
        private RunCheckpoint pendingWrite;
        private bool writing;
        public RunCheckpoint Saved { get; private set; }
        public RunData Current { get; private set; }
        public bool NeedsSave => pendingWrite != null;

        public RunProgress(Action<RunCheckpoint> write, Func<StageSaveData, StageStartSelection> restoreStage,
            Func<int, int> next)
        {
            this.write = write;
            this.restoreStage = restoreStage;
            this.next = next;
        }

        public bool Start(CharacterData hero, int level, IReadOnlyList<string> skillIds, StageSaveData first,
            string theme, string[] regions, int subSlots = RunSkillData.DefaultSubSlots)
        {
            if (NeedsSave || Current?.IsActive == true) return false;
            var candidate = new RunCheckpoint
            {
                runId = Guid.NewGuid().ToString("N"),
                characterId = hero.CharacterId,
                level = level,
                hp = hero.CurrentHp,
                maxHp = hero.MaxHp,
                maxStamina = hero.MaxStamina,
                staminaRegen = hero.StaminaRegenPerSec,
                rewardSubSlots = subSlots,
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
            Validate(checkpoint, restoreStage);
            Publish(checkpoint);
        }

        public bool Enter(string stageId, int row, int col, float mapScrollPosition = 0f)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Map || Saved.Stage.stageId != stageId) return false;
            var stage = Saved.Stage;
            var selection = restoreStage(stage);
            if (!selection.TrySelect((row, col)) || !selection.TryRequestConfirmation()) return false;
            var node = stage.content.Find(item => item.row == row && item.col == col);
            if (node == null) return false;

            var candidate = Copy();
            var target = CopyStage(candidate);
            target.mapScrollPosition = float.IsFinite(mapScrollPosition) ? Math.Clamp(mapScrollPosition, 0f, 1f) : 0f;
            target.pending = new StageSavedCoordinate(row, col);
            target.hasPending = target.contentActive = true;
            candidate.nodeType = node.type;
            candidate.contentSessionId = Guid.NewGuid().ToString("N");
            candidate.phase = node.type switch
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
                Saved.Character(Saved.entryHp), Current.Level, Current.Slots, Saved.RewardSnapshot());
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
            // 마지막 보스 승리는 HP와 노드 완료, 런 성공을 한 번에 저장합니다.
            if (result.Victory && candidate.Floor == RunStageRules.FloorCount && candidate.nodeType == StageContent.Boss)
                return CompleteNode(candidate, result.Ticket);
            if (!result.Victory) candidate.outcome = RunOutcome.Defeat;
            return Commit(candidate);
        }

        // 이전 버전에서 마지막 보상창을 열어 둔 저장도 선택한 장비를 보존하며 마무리합니다.
        public bool FinishFinalBossReward()
        {
            if (NeedsSave || Saved?.phase != RunPhase.Reward || Saved.Floor != RunStageRules.FloorCount ||
                Saved.nodeType != StageContent.Boss) return false;
            var reward = Saved.RewardSnapshot();
            if (reward.pending == null) return CompleteNode(Copy(), Saved.Ticket);
            NodeRewardRules.SkipRemaining(reward);
            return SaveReward(Saved.Ticket, reward);
        }

        public bool Complete(RunPhase source, RunContentTicket ticket)
        {
            if (NeedsSave || Saved?.phase != source || !Saved.Ticket.Equals(ticket) ||
                (source != RunPhase.Reward && source != RunPhase.Shop && source != RunPhase.Event))
                return false;

            if (source == RunPhase.Reward && !string.IsNullOrEmpty(Saved.pendingReward?.node)) return false;
            return CompleteNode(Copy(), ticket);
        }

        // 모든 선택이 끝난 경우에만 장비 변경과 노드 완료를 같은 파일에 씁니다.
        public bool SaveReward(RunContentTicket ticket, RewardRun reward)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Reward || !Saved.Ticket.Equals(ticket) ||
                reward.session != Saved.runId || reward.gold < 0) return false;
            var candidate = Copy();
            candidate.gold = reward.gold;
            candidate.pendingReward = reward.pending?.Copy();
            if (reward.pending != null)
                return reward.pending.node == ticket.NodeId && Commit(candidate);

            var previous = Saved.pendingReward;
            if (previous?.node != ticket.NodeId || !reward.completed.Contains(ticket.NodeId)) return false;
            candidate.acquiredRewards = new List<string>(reward.acquired);
            candidate.slots = new List<RunSavedSlot>(Saved.slots);
            candidate.subs = new List<RunSavedSub>(Saved.subs ?? new List<RunSavedSub>());
            int id = Math.Max(candidate.slots.Max(s => s.instanceId),
                candidate.subs.Select(s => s.instanceId).DefaultIfEmpty().Max());
            foreach (var group in previous.groups.Take(previous.nextGroup))
            {
                int slot = group.replaceSlot;
                if (slot < candidate.slots.Count)
                    candidate.slots[slot] = new RunSavedSlot { instanceId = checked(++id), skillId = group.selected };
                else
                {
                    candidate.subs.RemoveAll(s => s.index == slot);
                    candidate.subs.Add(new RunSavedSub { index = slot, instanceId = checked(++id), skillId = group.selected });
                }
            }
            return CompleteNode(candidate, ticket);
        }

        private bool CompleteNode(RunCheckpoint candidate, RunContentTicket ticket)
        {
            var selection = restoreStage(Saved.Stage);
            var coordinate = (Saved.Stage.pending.row, Saved.Stage.pending.col);
            if (!selection.TryCompleteSaved(coordinate)) return false;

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
            candidate.pendingReward = null;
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
            Validate(candidate, restoreStage);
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

        public static void Validate(RunCheckpoint data, Func<StageSaveData, StageStartSelection> restoreStage)
        {
            if (data == null || data.version != 1 || !Guid.TryParseExact(data.runId, "N", out _) ||
                data.level < 1 || data.gold < 0 || data.slots == null || data.slots.Count == 0 ||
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

            if (data.SubSlotCount < 3 || data.SubSlotCount > 5)
                throw new InvalidDataException("Invalid reward sub slot count.");
            bool IsSubSlot(int index)
            {
                for (int main = 0; main < data.slots.Count; main++)
                    for (int sub = 0; sub < data.SubSlotCount; sub++)
                        if (RunSkillData.SubIndex(main, sub) == index) return true;
                return false;
            }
            if (data.subs != null)
            {
                var indexes = new HashSet<int>();
                foreach (var sub in data.subs)
                    if (sub == null || !IsSubSlot(sub.index) ||
                        string.IsNullOrEmpty(sub.skillId) || sub.instanceId < 1 ||
                        !instances.Add(sub.instanceId) || !indexes.Add(sub.index))
                        throw new InvalidDataException("Invalid equipped sub skill.");
            }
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

            var reward = data.pendingReward;
            if (!string.IsNullOrEmpty(reward?.node))
            {
                if (data.phase != RunPhase.Reward || reward.node != data.Ticket.NodeId ||
                    reward.floor != data.Floor || reward.hp != data.hp || reward.gold < 0 ||
                    reward.groups == null || reward.nextGroup < 0 || reward.nextGroup > reward.groups.Count)
                    throw new InvalidDataException("Invalid pending reward.");
                for (int i = 0; i < reward.groups.Count; i++)
                {
                    var group = reward.groups[i];
                    if (group?.choices == null || group.choices.Count == 0 ||
                        (i < reward.nextGroup && (!group.choices.Contains(group.selected) ||
                            !(group.replaceSlot >= 0 && group.replaceSlot < data.slots.Count || IsSubSlot(group.replaceSlot)))))
                        throw new InvalidDataException("Invalid pending reward selection.");
                }
            }

            bool atBoss = current.completed.Count > 0 && current.completed[current.completed.Count - 1].row == 9;
            if ((data.phase == RunPhase.Map && atBoss) ||
                ((data.phase is RunPhase.NextFloor or RunPhase.PreparingFloor) && (!atBoss || data.Floor >= RunStageRules.FloorCount)) ||
                (data.outcome == RunOutcome.Success && (!atBoss || data.Floor != RunStageRules.FloorCount)))
                throw new InvalidDataException("Invalid boss progression.");
        }
    }
}
