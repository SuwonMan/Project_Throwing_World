using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    /// <summary>Builds a single write candidate and publishes it only after a successful checkpoint.</summary>
    public sealed partial class RunProgress
    {
        private readonly Action<RunCheckpoint> write;
        private readonly Func<StageSaveData, StageStartSelection> restoreStage;
        private readonly Func<int, int> next;
        private readonly Func<string, MonsterBattleType, (string Id, IReadOnlyList<MonsterPoolEntry> Items)> findMonsterPool;
        private readonly Action<string, int> validateMonster;
        private readonly Action<string> warnMonsterPool;
        private readonly Func<CharacterStatLevels> statCaps;
        private readonly Func<string, CharacterStatLevels, CharacterData> loadCharacter;
        private readonly int maxGold;
        private readonly Func<int, StageContent, (string RuleId, int Amount)> rollBattleGold;
        private RunCheckpoint pendingWrite;
        private bool writing;
        public RunCheckpoint Saved { get; private set; }
        public RunData Current { get; private set; }
        public bool NeedsSave => pendingWrite != null;
        public bool HasPendingGoldChange { get; private set; }

        public RunProgress(Action<RunCheckpoint> write, Func<StageSaveData, StageStartSelection> restoreStage,
            Func<int, int> next,
            Func<string, MonsterBattleType, (string Id, IReadOnlyList<MonsterPoolEntry> Items)> findMonsterPool,
            Action<string, int> validateMonster, Func<CharacterStatLevels> statCaps,
            Func<string, CharacterStatLevels, CharacterData> loadCharacter, int maxGold,
            Func<int, StageContent, (string RuleId, int Amount)> rollBattleGold, ShopRules shopRules = null,
            Action<string> warnMonsterPool = null, FixedShop fixedShop = null)
        {
            this.fixedShop = fixedShop;
            this.rollBattleGold = rollBattleGold ?? throw new ArgumentNullException(nameof(rollBattleGold));
            if (maxGold < 0) throw new ArgumentOutOfRangeException(nameof(maxGold));
            this.maxGold = maxGold;
            this.write = write;
            this.restoreStage = restoreStage;
            this.next = next;
            this.findMonsterPool = findMonsterPool ?? throw new ArgumentNullException(nameof(findMonsterPool));
            this.validateMonster = validateMonster ?? throw new ArgumentNullException(nameof(validateMonster));
            this.warnMonsterPool = warnMonsterPool;
            this.statCaps = statCaps;
            this.loadCharacter = loadCharacter;
            this.shopRules = shopRules;
        }

        public bool Start(string characterId, CharacterStatLevels levels, int initialGold, IReadOnlyList<string> skillIds,
            Func<StageSaveData> prepare, string theme, string[] regions, int subSlots = RunSkillData.DefaultSubSlots,
            IEnumerable<string> unlockedSkills = null, int floorLimit = RunStageRules.FloorCount, int startFloor = 1)
        {
            if (NeedsSave || Current?.IsActive == true) return false;
            if (floorLimit < LayerUnlockRules.FirstFloor || floorLimit > RunStageRules.FloorCount)
                throw new ArgumentOutOfRangeException(nameof(floorLimit));
            // 테스트 런 전용: 2계층 이상에서 시작하면 이전 계층은 클리어한 지도로 채웁니다. 시작 무기·능력치·골드는 1계층과 같습니다.
            if (startFloor < LayerUnlockRules.FirstFloor || startFloor > floorLimit)
                throw new ArgumentOutOfRangeException(nameof(startFloor));
            if (initialGold < 0 || initialGold > maxGold)
                throw new ArgumentOutOfRangeException(nameof(initialGold), $"Initial gold must be between 0 and {maxGold}.");
            if (!RunStageRules.IsValidRoute(theme, regions)) throw new ArgumentException("Invalid run route.", nameof(regions));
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
                gold = initialGold,
                hp = hero.MaxHp,
                maxHp = hero.MaxHp,
                maxStamina = hero.MaxStamina,
                staminaRegen = hero.StaminaRegenPerSec,
                rewardSubSlots = subSlots,
                themeId = theme,
                regionIds = (string[])regions.Clone(),
                floorLimit = floorLimit
            };
            first.themeId = theme;
            first.layer = 1;
            candidate.stages.Add(first);
            for (int floor = 2; floor <= startFloor; floor++)
            {
                StageRunProgress.MarkCleared(candidate.Stage);
                var skipped = prepare();
                skipped.themeId = theme;
                skipped.layer = floor;
                candidate.stages.Add(skipped);
            }
            PrepareMonsterPools(candidate);
            if (unlockedSkills != null)
                candidate.initialUnlocks = unlockedSkills.Select(RunSkillData.CurrentSkillId).Distinct().ToList();
            PrepareShopFloor(candidate);
            for (int i = 0; i < skillIds.Count; i++)
                candidate.slots.Add(new RunSavedSlot { skillId = skillIds[i], instanceId = i + 1, source = SkillAcquisition.Starting });
            if (startFloor > 1) ExpandMainSlots(candidate);
            return Commit(candidate);
        }

        public void Restore(RunCheckpoint checkpoint)
        {
            if (NeedsSave) throw new InvalidOperationException("Retry the outstanding save first.");
            Validate(checkpoint, restoreStage, loadCharacter, maxGold, validateMonster);
            var restored = checkpoint.CopyForChange();
            restored.monsterPools = checkpoint.monsterPools.ConvertAll(pool => pool.CopyForRestore());
            Publish(restored);
        }

        public RunGoldChangeResult ChangeGold(RunContentTicket ticket, int delta)
        {
            var status = CheckGoldRequest(ticket);
            return status == RunGoldChangeStatus.Applied ? SaveGoldChange(delta) : new RunGoldChangeResult(status);
        }

        public RunGoldChangeResult TakeBattleGold(RunContentTicket ticket)
        {
            var status = CheckGoldRequest(ticket);
            if (status != RunGoldChangeStatus.Applied) return new RunGoldChangeResult(status);
            if (Current.Phase != RunPhase.Reward) return new RunGoldChangeResult(RunGoldChangeStatus.InvalidPhase);
            if (Current.GoldReward is not { } reward) return new RunGoldChangeResult(RunGoldChangeStatus.RewardUnavailable);
            if (reward.Taken) return new RunGoldChangeResult(RunGoldChangeStatus.RewardAlreadyTaken);

            return SaveGoldChange(reward.Amount, takeBattleGold: true);
        }

        private RunGoldChangeStatus CheckGoldRequest(RunContentTicket ticket)
        {
            if (NeedsSave || writing) return RunGoldChangeStatus.SavePending;
            if (Current?.IsActive != true) return RunGoldChangeStatus.NoActiveRun;
            if (Current.Phase is not (RunPhase.Reward or RunPhase.Shop or RunPhase.Event))
                return RunGoldChangeStatus.InvalidPhase;
            return Saved.Ticket.Equals(ticket) ? RunGoldChangeStatus.Applied : RunGoldChangeStatus.InvalidContent;
        }

        private RunGoldChangeResult SaveGoldChange(int delta, bool takeBattleGold = false)
        {
            var change = GoldRules.Calculate(Current.Gold, delta, maxGold);
            var candidate = Copy();
            candidate.gold = change.After;
            if (takeBattleGold)
            {
                candidate.rewardGoldTaken = true;
                if (!string.IsNullOrEmpty(candidate.pendingReward?.node))
                {
                    candidate.pendingReward = candidate.pendingReward.Copy();
                    candidate.pendingReward.goldTaken = true;
                }
            }
            try
            {
                return Commit(candidate, goldChange: true)
                    ? new RunGoldChangeResult(RunGoldChangeStatus.Applied, change)
                    : new RunGoldChangeResult(RunGoldChangeStatus.SavePending);
            }
            catch (Exception error) when (NeedsSave)
            {
                return new RunGoldChangeResult(RunGoldChangeStatus.SaveFailed, error: error);
            }
        }

        public StatLevelChangeResult ChangeStatLevel(CharacterStat stat, int delta) => ChangeStatLevel(stat, delta, null, 0);

        private StatLevelChangeResult ChangeStatLevel(CharacterStat stat, int delta, ShopStock purchase, int price)
        {
            var previous = Current?.StatLevels.GetLevel(stat);
            if (NeedsSave || writing) return Unchanged(StatLevelChangeStatus.SavePending);
            if (Current?.IsActive != true) return Unchanged(StatLevelChangeStatus.NoActiveRun);
            if (Current.Phase is not (RunPhase.Shop or RunPhase.Event)) return Unchanged(StatLevelChangeStatus.InvalidPhase);
            if (!previous.HasValue) return Unchanged(StatLevelChangeStatus.InvalidStat);
            if (delta == 0) return Unchanged(StatLevelChangeStatus.ZeroDelta);

            var candidate = Copy();
            int updated;
            try
            {
                var applied = ApplyStatLevel(candidate, stat, delta, addGainedHp: Current.Phase == RunPhase.Shop);
                if (!applied.HasValue)
                    return Unchanged(delta > 0 ? StatLevelChangeStatus.AtMaximum : StatLevelChangeStatus.AtMinimum);
                updated = applied.Value;
            }
            catch (Exception error)
            {
                return Unchanged(StatLevelChangeStatus.LookupFailed, error);
            }

            if (purchase != null)
            {
                var stock = purchase.Copy();
                stock.statPurchases = stock.StatPurchaseCount + 1;
                stock.statPurchased = true;
                stock.purchasedStat = stat;
                RecordPurchase(candidate, stock, price);
            }

            try
            {
                return Commit(candidate, goldChange: purchase != null, shopPurchase: purchase != null)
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

        // 상점(ChangeStatLevel)과 이벤트(CompleteEvent)가 함께 쓰는 능력치 레벨 변경입니다.
        // 레벨을 delta만큼 1~상한(statCaps) 사이로 바꾸고 레벨 표(loadCharacter)의 값을 candidate에 넣습니다.
        // 레벨이 그대로면(이미 상한·하한) candidate를 건드리지 않고 null을 돌려줍니다. 표 조회 실패는 예외로 그대로 올립니다.
        // addGainedHp: 최대 체력이 오르면 오른 만큼 현재 체력도 올립니다(상점 구매·이벤트 결과).
        // false면 현재 체력을 유지하고 새 최대 체력을 넘지 않게만 맞춥니다(이벤트 중 능력치 테스트 조정).
        private int? ApplyStatLevel(RunCheckpoint candidate, CharacterStat stat, int delta, bool addGainedHp)
        {
            var levels = candidate.StatLevels;
            int previous = levels.GetLevel(stat) ?? throw new ArgumentOutOfRangeException(nameof(stat));
            int cap = statCaps().GetLevel(stat) ?? throw new ArgumentOutOfRangeException(nameof(stat));
            if (delta > 0 && previous >= cap) return null;
            int updated = (int)Math.Clamp((long)previous + delta, 1L, cap);
            if (updated == previous) return null;

            var requested = new CharacterStatLevels(
                stat == CharacterStat.MaxHp ? updated : levels.MaxHpLevel,
                stat == CharacterStat.MaxStamina ? updated : levels.MaxStaminaLevel,
                stat == CharacterStat.StaminaRegen ? updated : levels.StaminaRegenLevel);
            var stats = loadCharacter(Saved.characterId, requested);

            // Only replace the selected stat. The other values may come from a saved balance snapshot.
            switch (stat)
            {
                case CharacterStat.MaxHp:
                    var gainedHp = addGainedHp && updated > previous ? Math.Max(0f, stats.MaxHp - candidate.maxHp) : 0f;
                    candidate.maxHpLevel = updated;
                    candidate.maxHp = stats.MaxHp;
                    candidate.hp = Math.Min(candidate.hp + gainedHp, candidate.maxHp);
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
            return updated;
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
                var battleType = nodeType == StageContent.Boss ? MonsterBattleType.BOSS : MonsterBattleType.NORMAL;
                int poolIndex = candidate.monsterPools.FindIndex(pool => pool.battleType == battleType);
                var monster = RunStageRules.ChooseMonster(candidate.monsterPools[poolIndex], next, out var updated);
                candidate.monsterPools[poolIndex] = updated;
                candidate.monsterId = monster.MonsterId;
                candidate.monsterLevel = monster.MonsterLevel;
                candidate.entryHp = candidate.hp;
            }
            else if (candidate.phase == RunPhase.Shop)
                PrepareShopStock(candidate);
            return Commit(candidate);
        }

        public BattleStartData BattleStart()
        {
            if (Saved?.phase != RunPhase.Battle) return null;
            return new BattleStartData(Saved.Ticket, Saved.monsterId, Saved.monsterLevel,
                Saved.Character(Saved.entryHp), Current.Slots, Saved.RewardSnapshot());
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
            if (result.Victory) SetBattleGoldReward(candidate);
            else candidate.outcome = RunOutcome.Defeat;
            return Commit(candidate);
        }

        // 이전 버전에서 마지막 보상창을 열어 둔 저장도 선택한 장비를 보존하며 마무리합니다.
        public bool FinishFinalBossReward()
        {
            if (NeedsSave || Saved?.phase != RunPhase.Reward || Saved.Floor != RunStageRules.FloorCount ||
                Saved.nodeType != StageContent.Boss) return false;
            var reward = Saved.RewardSnapshot();
            if (reward.pending == null) return CompleteNode(Copy(), Saved.Ticket);
            NodeRewardRules.SkipRemaining(reward, maxGold);
            return SaveReward(Saved.Ticket, reward);
        }

        // Prepare gold when a pending reward checkpoint has no saved amount.
        public bool PrepareBattleGoldReward(RunContentTicket ticket)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Reward || !Saved.Ticket.Equals(ticket) ||
                Current.GoldReward.HasValue) return false;

            var candidate = Copy();
            if (!string.IsNullOrEmpty(candidate.pendingReward?.node))
            {
                candidate.rewardGoldRuleId = candidate.pendingReward.goldRule;
                candidate.rewardGold = candidate.pendingReward.gold;
                candidate.rewardGoldTaken = candidate.pendingReward.goldTaken;
            }
            else SetBattleGoldReward(candidate);
            return Commit(candidate);
        }

        private void SetBattleGoldReward(RunCheckpoint candidate)
        {
            // 이벤트 전투는 이벤트 전투 규칙이 생기기 전까지 일반 전투 보상을 받습니다.
            var rewardNode = candidate.nodeType == StageContent.Event ? StageContent.Battle : candidate.nodeType;
            var (ruleId, amount) = rollBattleGold(candidate.Floor, rewardNode);
            if (string.IsNullOrWhiteSpace(ruleId) || amount < 0)
                throw new InvalidOperationException("Invalid battle gold reward.");
            candidate.rewardGoldRuleId = ruleId;
            candidate.rewardGold = amount;
        }

        public bool Complete(RunPhase source, RunContentTicket ticket)
        {
            if (NeedsSave || Saved?.phase != source || !Saved.Ticket.Equals(ticket) ||
                (source != RunPhase.Reward && source != RunPhase.Shop && source != RunPhase.Event) ||
                (source == RunPhase.Reward && !Current.GoldReward.HasValue))
                return false;

            if (source == RunPhase.Reward && !string.IsNullOrEmpty(Saved.pendingReward?.node)) return false;
            return CompleteNode(Copy(), ticket);
        }

        // 모든 선택이 끝난 경우에만 장비 변경과 노드 완료를 같은 파일에 씁니다.
        public bool SaveReward(RunContentTicket ticket, RewardRun reward)
        {
            if (NeedsSave || Saved?.phase != RunPhase.Reward || !Saved.Ticket.Equals(ticket) ||
                reward.session != Saved.runId || reward.gold < 0 || reward.gold > maxGold) return false;
            var candidate = Copy();
            candidate.gold = reward.gold;
            candidate.pendingReward = reward.pending?.Copy();
            if (reward.pending != null) candidate.rewardGoldTaken = reward.pending.goldTaken;
            if (reward.pending != null)
                return reward.pending.node == ticket.NodeId && Commit(candidate);

            var previous = Saved.pendingReward;
            if (previous?.node != ticket.NodeId || !reward.completed.Contains(ticket.NodeId)) return false;
            candidate.acquiredRewards = new List<string>(reward.acquired);
            CopyEquipment(candidate);
            int id = LastEquipmentId(candidate);
            foreach (var group in previous.groups.Take(previous.nextGroup))
                Equip(candidate, group.replaceSlot, group.selected, checked(++id), SkillAcquisition.BattleReward);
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
                if (candidate.Floor < LayerUnlockRules.EffectiveLimit(candidate.floorLimit)) candidate.phase = RunPhase.NextFloor;
                else
                {
                    // 해금된 가장 깊은 계층의 보스: 다음 계층을 해금하고 런을 성공으로 마칩니다. 최종 계층은 해금할 계층이 없습니다.
                    candidate.phase = RunPhase.Ended;
                    candidate.outcome = RunOutcome.Success;
                    if (candidate.Floor < RunStageRules.FloorCount) candidate.unlockedFloor = candidate.Floor + 1;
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
            PrepareMonsterPools(candidate);
            PrepareShopFloor(candidate);
            ExpandMainSlots(candidate);
            // 다음 계층으로 넘어갈 때 체력을 최대 체력까지 회복합니다(2026-12-07 기획 확인). 지도·몬스터 풀과 한 번에 저장하므로
            // 저장을 다시 시도하거나 PreparingFloor에서 이어도 같은 값을 다시 쓸 뿐입니다. 마지막 해금 계층의 보스는 런이 끝나 여기에 오지 않습니다.
            candidate.hp = candidate.maxHp;
            candidate.phase = RunPhase.Map;
            return Commit(candidate);
        }

        // 지금 계층의 메인 칸 수(RunSkillData.MainSlotsForFloor)만큼 빈 메인 칸을 뒤에 붙입니다. 칸을 줄이지는 않습니다.
        // 빈 칸은 skillId가 비어 있고 instanceId가 0입니다.
        private static void ExpandMainSlots(RunCheckpoint candidate)
        {
            int target = RunSkillData.MainSlotsForFloor(candidate.Floor);
            if (candidate.slots.Count >= target) return;
            candidate.slots = new List<RunSavedSlot>(candidate.slots);
            while (candidate.slots.Count < target)
                candidate.slots.Add(new RunSavedSlot { skillId = string.Empty });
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

        private void PrepareMonsterPools(RunCheckpoint candidate) =>
            candidate.monsterPools = RunStageRules.CreateMonsterPools(candidate.Stage.stageId, candidate.RegionId,
                findMonsterPool, validateMonster, warnMonsterPool);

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
            candidate.rewardGoldRuleId = null;
            candidate.rewardGold = 0;
            candidate.rewardGoldTaken = false;
            candidate.nodeType = default;
            ClearEventResult(candidate);
        }

        private bool Commit(RunCheckpoint candidate, bool goldChange = false, bool shopPurchase = false)
        {
            ValidateState(candidate, restoreStage, validateMonster);
            pendingWrite = candidate;
            HasPendingGoldChange = goldChange;
            HasPendingShopPurchase = shopPurchase;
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
                HasPendingGoldChange = false;
                HasPendingShopPurchase = false;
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
            Func<string, CharacterStatLevels, CharacterData> loadCharacter, int maxGold, Action<string, int> validateMonster)
        {
            ValidateState(data, restoreStage, validateMonster);
            if (data.gold > maxGold) throw new RunGoldLimitException(data.gold, maxGold);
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

        private static void ValidateState(RunCheckpoint data, Func<StageSaveData, StageStartSelection> restoreStage,
            Action<string, int> validateMonster)
        {
            if (data != null && data.version > 0 && data.version != RunCheckpoint.CurrentVersion)
                throw new UnsupportedRunSaveVersionException(data.version);
            if (data == null || data.version != RunCheckpoint.CurrentVersion || !Guid.TryParseExact(data.runId, "N", out _) ||
                data.maxHpLevel < 1 || data.maxStaminaLevel < 1 || data.staminaRegenLevel < 1 ||
                data.gold < 0 || data.slots == null || data.slots.Count == 0 ||
                !RunStageRules.IsValidRoute(data.themeId, data.regionIds) ||
                data.stages == null || data.Floor < 1 || data.Floor > RunStageRules.FloorCount ||
                !LayerUnlockRules.IsValidLimit(data.floorLimit) || data.Floor > LayerUnlockRules.EffectiveLimit(data.floorLimit) ||
                !Enum.IsDefined(typeof(RunPhase), data.phase) || !Enum.IsDefined(typeof(RunOutcome), data.outcome))
                throw new InvalidDataException("Invalid run checkpoint.");

            bool hasGoldReward = !string.IsNullOrEmpty(data.rewardGoldRuleId);
            if (hasGoldReward
                    ? data.phase != RunPhase.Reward || string.IsNullOrWhiteSpace(data.rewardGoldRuleId) || data.rewardGold < 0
                    : data.rewardGold != 0 || data.rewardGoldTaken)
                throw new InvalidDataException("Invalid battle gold reward checkpoint.");

            data.Character(data.hp);
            var instances = new HashSet<int>();
            foreach (var slot in data.slots)
            {
                // 계층이 올라 늘어난 빈 메인 칸입니다(ExpandMainSlots). 인스턴스 번호와 강화 수치가 없어야 합니다.
                if (slot != null && string.IsNullOrEmpty(slot.skillId))
                {
                    if (slot.instanceId != 0 || slot.enhancementLevel != 0)
                        throw new InvalidDataException("Invalid empty main slot.");
                    continue;
                }
                if (slot == null || slot.instanceId < 1 ||
                    slot.enhancementLevel < 0 || !instances.Add(slot.instanceId) ||
                    !Enum.IsDefined(typeof(SkillAcquisition), slot.source))
                    throw new InvalidDataException("Invalid equipped skill instance.");
            }
            if (data.slots.Count > RunSkillData.MaxMainSlots || data.slots.TrueForAll(slot => string.IsNullOrEmpty(slot.skillId)))
                throw new InvalidDataException("Invalid main slot count.");

            if (data.SubSlotCount < 3 || data.SubSlotCount > 5)
                throw new InvalidDataException("Invalid reward sub slot count.");
            bool IsSubSlot(int index)
            {
                for (int main = 0; main < data.slots.Count; main++)
                    for (int sub = 0; sub < RunSkillData.MaxSubSlots; sub++)
                        if (RunSkillData.SubIndex(main, sub) == index) return true;
                return false;
            }
            if (data.subs != null)
            {
                var indexes = new HashSet<int>();
                foreach (var sub in data.subs)
                    if (sub == null || !IsSubSlot(sub.index) ||
                        string.IsNullOrEmpty(sub.skillId) || sub.instanceId < 1 ||
                        !instances.Add(sub.instanceId) || !indexes.Add(sub.index) ||
                        !Enum.IsDefined(typeof(SkillAcquisition), sub.source))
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
            RunStageRules.ValidateMonsterPools(data, validateMonster);
            ValidateShopState(data);
            ValidateEventResult(data);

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
                    // 이벤트 노드도 결과가 전투면 같은 노드에서 일반 전투·보상 단계를 거칩니다(RunProgress.Event).
                    (battle && ((node.type != StageContent.Battle && node.type != StageContent.Boss && node.type != StageContent.Event) ||
                        string.IsNullOrWhiteSpace(data.monsterId) || data.monsterLevel < 1 ||
                        !float.IsFinite(data.entryHp) || data.entryHp <= 0 || data.entryHp > data.maxHp)) ||
                    (data.phase == RunPhase.Battle && data.hp != data.entryHp) ||
                    (data.phase == RunPhase.Reward && data.lastBattle != "victory") ||
                    (defeat && data.lastBattle != "defeat") ||
                    (data.phase == RunPhase.Shop && node.type != StageContent.Shop) ||
                    (data.phase == RunPhase.Event && node.type != StageContent.Event))
                    throw new InvalidDataException("Invalid pending content.");
                if (battle)
                {
                    RunStageRules.ValidateSavedMonster(data.monsterId, data.monsterLevel, validateMonster);
                    var type = data.nodeType == StageContent.Boss ? MonsterBattleType.BOSS : MonsterBattleType.NORMAL;
                    var pool = data.monsterPools.Find(item => item.battleType == type);
                    var selected = new MonsterPoolEntry(data.monsterId, data.monsterLevel);
                    if (!pool.original.Contains(selected) || pool.remaining.Contains(selected))
                        throw new InvalidDataException("Saved encounter does not match the drawn monster pool.");
                }
            }

            if ((!pending || data.phase is RunPhase.Shop or RunPhase.Event) &&
                (!string.IsNullOrEmpty(data.monsterId) || data.monsterLevel != 0))
                throw new InvalidDataException("Unexpected saved monster outside a battle encounter.");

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
            int limit = LayerUnlockRules.EffectiveLimit(data.floorLimit);
            // 해금으로 끝난 성공 런은 진입 제한 계층의 보스를 처치하고 바로 다음 계층을 연 경우뿐입니다.
            bool unlockSuccess = data.unlockedFloor != 0;
            if (unlockSuccess && (data.outcome != RunOutcome.Success || data.Floor != limit ||
                    data.Floor >= RunStageRules.FloorCount || data.unlockedFloor != data.Floor + 1))
                throw new InvalidDataException("Invalid layer unlock result.");
            if ((data.phase == RunPhase.Map && atBoss) ||
                ((data.phase is RunPhase.NextFloor or RunPhase.PreparingFloor) && (!atBoss || data.Floor >= limit)) ||
                (data.outcome == RunOutcome.Success && (!atBoss || (data.Floor != RunStageRules.FloorCount && !unlockSuccess))))
                throw new InvalidDataException("Invalid boss progression.");
        }
    }
}
