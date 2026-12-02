using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    [Serializable]
    public sealed class RunCheckpoint
    {
        public const int CurrentVersion = 3;
        public int version = CurrentVersion;
        public string runId;
        public string characterId;
        public int maxHpLevel;
        public int maxStaminaLevel;
        public int staminaRegenLevel;
        public float hp;
        public float maxHp;
        public float maxStamina;
        public float staminaRegen;
        public int gold;
        public List<RunSavedSlot> slots = new();
        public string themeId;
        public string[] regionIds;
        public List<StageSaveData> stages = new();
        public List<RunSavedMonsterPool> monsterPools;
        public RunPhase phase;
        public RunOutcome outcome;
        public string contentSessionId;
        public StageContent nodeType;
        public string monsterId;
        public int monsterLevel;
        public float entryHp;
        public string lastBattle;
        // 예전 체크포인트에는 서브 장착과 보상 기록이 없어서 빈 목록으로 시작합니다.
        public int rewardSubSlots;
        public int SubSlotCount => rewardSubSlots == 0 ? RunSkillData.DefaultSubSlots : rewardSubSlots;
        public List<RunSavedSub> subs = new();
        public List<string> acquiredRewards = new();
        public List<string> initialUnlocks = new();
        public List<ShopFloor> shopFloors = new();
        public List<ShopStock> shops = new();
        public NodeReward pendingReward;
        // 이벤트 결과가 정해지면 바로 저장합니다. 결과 확인 전에 종료해도 재개 시 같은 결과·금액·무기를 보여 줍니다.
        // 예전 저장에는 없으므로 빈 값이면 결과 전 상태입니다. Event 단계에서만 값이 있습니다.
        public string eventResultId;
        public int eventResultGold;
        public string eventResultWeapon;
        // 계층 해금(LayerUnlockRules): 런 시작 때 해금된 가장 깊은 계층입니다. 예전 저장은 0이며 제한 없이 이어갑니다.
        public int floorLimit;
        // 해금으로 끝난 런이 새로 연 계층입니다. 0이면 해금 없이 끝났거나 진행 중입니다. 결과는 Success입니다.
        public int unlockedFloor;

        // 저장에서 읽은 장비의 ID만 교체합니다. 슬롯의 인스턴스 번호와 강화 수치는 그대로 사용합니다.
        public void MigrateRetiredSkills()
        {
            foreach (var slot in slots) slot.skillId = RunSkillData.CurrentSkillId(slot.skillId);
            if (subs != null)
                foreach (var sub in subs) sub.skillId = RunSkillData.CurrentSkillId(sub.skillId);
            RunSkillData.MigrateIds(acquiredRewards);
            RunSkillData.MigrateIds(initialUnlocks);
            RewardRun.MigratePending(pendingReward);
        }

        public RewardRun RewardSnapshot()
        {
            var run = new RewardRun {
                session = runId, gold = gold, hp = hp, capacity = RunSkillData.StorageSlots,
                mainSlots = slots.Count, subSlots = SubSlotCount,
                acquired = new List<string>(acquiredRewards ?? new List<string>()),
                initialUnlocks = new List<string>(initialUnlocks ?? new List<string>()),
                pending = string.IsNullOrEmpty(pendingReward?.node) ? null : pendingReward.Copy()
            };
            for (int i = 0; i < slots.Count; i++) run.Equip(i, slots[i].skillId, slots[i].source);
            if (subs != null)
                foreach (var sub in subs) run.Equip(sub.index, sub.skillId, sub.source);
            return run;
        }
        // A pending reward with no saved rule is prepared on resume.
        public string rewardGoldRuleId;
        public int rewardGold;
        public bool rewardGoldTaken;

        public int Floor => stages.Count;
        public CharacterStatLevels StatLevels => new(maxHpLevel, maxStaminaLevel, staminaRegenLevel);
        public StageSaveData Stage => stages[Floor - 1];
        public string RegionId => regionIds[Floor - 1];
        public RunContentTicket Ticket => new(runId, contentSessionId,
            Stage.hasPending ? NodeId(Stage.stageId, Stage.pending.row, Stage.pending.col) : null, nodeType);

        internal RunCheckpoint CopyForChange()
        {
            var copy = (RunCheckpoint)MemberwiseClone();
            copy.stages = new List<StageSaveData>(stages);
            copy.monsterPools = new List<RunSavedMonsterPool>(monsterPools);
            return copy;
        }

        public static string NodeId(string stageId, int row, int col) => FormattableString.Invariant($"{stageId}:{row},{col}");
        public CharacterData Character(float currentHp) => new(characterId, maxHp, currentHp, maxStamina, staminaRegen);
    }

    public sealed class IncompatibleRunMonsterException : NotSupportedException
    {
        public string MonsterId { get; }
        public int MonsterLevel { get; }

        public IncompatibleRunMonsterException(string monsterId, int level, Exception inner)
            : base($"Saved monster '{monsterId}' level {level} is unavailable in the current catalog.", inner)
        {
            MonsterId = monsterId;
            MonsterLevel = level;
        }
    }

    public sealed class UnsupportedRunSaveVersionException : NotSupportedException
    {
        public int Version { get; }

        public UnsupportedRunSaveVersionException(int version)
            : base($"Run checkpoint version {version} is unsupported. Expected {RunCheckpoint.CurrentVersion}.")
        {
            Version = version;
        }
    }

    public enum SkillAcquisition { Legacy, Starting, BattleReward, Shop }

    [Serializable]
    public sealed class RunSavedSub
    {
        public int index;
        public int instanceId;
        public string skillId;
        public SkillAcquisition source;
    }

    [Serializable]
    public sealed class RunSavedSlot
    {
        public string skillId;
        public int instanceId;
        public int enhancementLevel;
        public string combinationId;
        public SkillAcquisition source;
    }
}
