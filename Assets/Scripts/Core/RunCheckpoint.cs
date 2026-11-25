using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    [Serializable]
    public sealed class RunCheckpoint
    {
        public const int CurrentVersion = 2;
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
        public RunPhase phase;
        public RunOutcome outcome;
        public string contentSessionId;
        public StageContent nodeType;
        public string monsterId;
        public int monsterLevel;
        public float entryHp;
        public string lastBattle;
        // Earlier v2 saves omit these fields. A pending Reward with no rule is prepared on resume.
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
            return copy;
        }

        public static string NodeId(string stageId, int row, int col) => FormattableString.Invariant($"{stageId}:{row},{col}");
        public CharacterData Character(float currentHp) => new(characterId, maxHp, currentHp, maxStamina, staminaRegen);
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

    [Serializable]
    public sealed class RunSavedSlot
    {
        public string skillId;
        public int instanceId;
        public int enhancementLevel;
        public string combinationId;
    }
}
