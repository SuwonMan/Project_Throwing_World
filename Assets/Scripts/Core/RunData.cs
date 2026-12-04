using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public sealed class SkillInstanceData
    {
        public string SkillId { get; }
        public int InstanceId { get; }
        public int EnhancementLevel { get; }
        public string CombinationId { get; }
        public SkillAcquisition Source { get; }

        internal SkillInstanceData(string skillId, int instanceId, int enhancementLevel = 0, string combinationId = null,
            SkillAcquisition source = SkillAcquisition.Legacy)
        {
            SkillId = skillId;
            InstanceId = instanceId;
            EnhancementLevel = enhancementLevel;
            CombinationId = string.IsNullOrEmpty(combinationId) ? null : combinationId;
            Source = source;
        }
    }

    public sealed class RunData
    {
        public string RunId { get; }
        public CharacterData Character { get; private set; }
        public CharacterStatLevels StatLevels { get; }
        public int Gold { get; }
        public BattleGoldReward? GoldReward { get; }
        public string ThemeId { get; }
        public string RegionId { get; }
        public string StageId { get; }
        private readonly IReadOnlyList<RunSavedMonsterPool> monsterPools;
        public int Floor { get; }
        public RunPhase Phase { get; }
        public RunOutcome Outcome { get; }
        /// <summary>계층을 해금하고 끝난 성공 런이 연 계층입니다. 0이면 해금 없이 끝났거나 진행 중입니다.</summary>
        public int UnlockedFloor { get; }
        public RunContentTicket Content { get; }
        /// <summary>지금 노드의 전투 몬스터 ID입니다. 전투·보상 단계에서만 값이 있고 노드를 마치면 null입니다.</summary>
        public string MonsterId { get; }
        public IReadOnlyList<string> CompletedNodeIds { get; } = Array.Empty<string>();
        // Index + 1 is the slot ID, matching SkillManager's one-based API.
        public IReadOnlyList<SkillInstanceData> Slots { get; }
        public bool? LastVictory { get; private set; }
        public bool IsActive => RunId == null ? LastVictory != false : Outcome == RunOutcome.None;

        public RunData(CharacterData character, CharacterStatLevels statLevels, IReadOnlyList<string> skillIds, int initialGold)
        {
            Character = character ?? throw new ArgumentNullException(nameof(character));
            if (statLevels.MaxHpLevel < 1 || statLevels.MaxStaminaLevel < 1 || statLevels.StaminaRegenLevel < 1)
                throw new ArgumentOutOfRangeException(nameof(statLevels));
            if (initialGold < 0) throw new ArgumentOutOfRangeException(nameof(initialGold));
            StatLevels = statLevels;
            Gold = initialGold;
            var slots = new SkillInstanceData[skillIds.Count];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new SkillInstanceData(skillIds[i], i + 1);
            Slots = Array.AsReadOnly(slots);
        }

        internal RunData(RunCheckpoint saved)
        {
            RunId = saved.runId;
            Character = saved.Character(saved.hp);
            StatLevels = saved.StatLevels;
            Gold = saved.gold;
            if (!string.IsNullOrEmpty(saved.rewardGoldRuleId))
                GoldReward = new BattleGoldReward(saved.rewardGoldRuleId, saved.rewardGold, saved.rewardGoldTaken);
            ThemeId = saved.themeId;
            Floor = saved.Floor;
            RegionId = saved.RegionId;
            StageId = saved.Stage.stageId;
            monsterPools = saved.monsterPools.AsReadOnly();
            Phase = saved.phase;
            Outcome = saved.outcome;
            UnlockedFloor = saved.unlockedFloor;
            Content = saved.Ticket;
            MonsterId = string.IsNullOrEmpty(saved.monsterId) ? null : saved.monsterId;
            CompletedNodeIds = Array.AsReadOnly(saved.Stage.completed.ConvertAll(node =>
                RunCheckpoint.NodeId(StageId, node.row, node.col)).ToArray());
            Slots = Array.AsReadOnly(saved.slots.ConvertAll(slot =>
                new SkillInstanceData(slot.skillId, slot.instanceId, slot.enhancementLevel, slot.combinationId, slot.source)).ToArray());
            LastVictory = saved.lastBattle == "victory" ? true : saved.lastBattle == "defeat" ? false : null;
        }

        public (string PoolId, IReadOnlyList<MonsterPoolEntry> Original, IReadOnlyList<MonsterPoolEntry> Remaining)?
            GetMonsterPool(MonsterBattleType type)
        {
            if (monsterPools != null)
                foreach (var pool in monsterPools)
                    if (pool.battleType == type)
                        return (pool.poolId, pool.original.AsReadOnly(), pool.remaining.AsReadOnly());
            return null;
        }

        public void ApplyBattleResult(bool victory, float hp)
        {
            if (RunId != null || !IsActive) throw new InvalidOperationException("The run cannot accept a direct battle result.");
            Character = new CharacterData(Character.CharacterId, Character.MaxHp, hp,
                Character.MaxStamina, Character.StaminaRegenPerSec);
            LastVictory = victory;
        }
    }
}
