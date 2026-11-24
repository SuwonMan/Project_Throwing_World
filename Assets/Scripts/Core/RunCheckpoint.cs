using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    [Serializable]
    public sealed class RunCheckpoint
    {
        public int version = 1;
        public string runId;
        public string characterId;
        public int level;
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

        public int Floor => stages.Count;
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

    [Serializable]
    public sealed class RunSavedSlot
    {
        public string skillId;
        public int instanceId;
        public int enhancementLevel;
        public string combinationId;
    }
}
