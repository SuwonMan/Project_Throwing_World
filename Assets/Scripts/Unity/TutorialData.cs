using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class TutorialBattleConfig
    {
        [SerializeField] private string characterId;
        [SerializeField] private string monsterId;
        [SerializeField] private int monsterLevel;
        [SerializeField] private int characterMaxHp;
        [SerializeField] private int characterMaxStamina;
        [SerializeField] private float characterStaminaRecoveryPerSec;
        [SerializeField] private int monsterMaxHp;
        [SerializeField] private string slot1SkillId;
        [SerializeField] private float slot1CooldownSec;
        [SerializeField] private string slot2SkillId;
        [SerializeField] private int slotCount;
        [SerializeField] private string monsterSkillId;
        [SerializeField] private string rewardSkillId;

        public string CharacterId => characterId;
        public string MonsterId => monsterId;
        public int MonsterLevel => monsterLevel;
        public int CharacterMaxHp => characterMaxHp;
        public int CharacterMaxStamina => characterMaxStamina;
        public float CharacterStaminaRecoveryPerSec => characterStaminaRecoveryPerSec;
        public int MonsterMaxHp => monsterMaxHp;
        public string Slot1SkillId => slot1SkillId;
        public float Slot1CooldownSec => slot1CooldownSec;
        public string Slot2SkillId => slot2SkillId;
        public int SlotCount => slotCount;
        public string MonsterSkillId => monsterSkillId;
        public string RewardSkillId => rewardSkillId;

        public TutorialBattleConfig(string characterId, string monsterId, int monsterLevel, int characterMaxHp,
            int characterMaxStamina, float characterStaminaRecoveryPerSec, int monsterMaxHp, string slot1SkillId,
            float slot1CooldownSec, string slot2SkillId, int slotCount, string monsterSkillId, string rewardSkillId)
        {
            this.characterId = characterId;
            this.monsterId = monsterId;
            this.monsterLevel = monsterLevel;
            this.characterMaxHp = characterMaxHp;
            this.characterMaxStamina = characterMaxStamina;
            this.characterStaminaRecoveryPerSec = characterStaminaRecoveryPerSec;
            this.monsterMaxHp = monsterMaxHp;
            this.slot1SkillId = slot1SkillId;
            this.slot1CooldownSec = slot1CooldownSec;
            this.slot2SkillId = slot2SkillId;
            this.slotCount = slotCount;
            this.monsterSkillId = monsterSkillId;
            this.rewardSkillId = rewardSkillId;
        }
    }

    [Serializable]
    public sealed class TutorialStepRecord
    {
        [SerializeField] private string stepId;
        [SerializeField] private int stepOrder;
        [SerializeField] private string speaker;
        [SerializeField] private string portraitId;
        [SerializeField] private string text;
        [SerializeField] private string timeMode;
        [SerializeField] private string targetId;
        [SerializeField] private string completion;
        [SerializeField] private string entryAction;
        [SerializeField] private string entryArg;
        [SerializeField] private float entryDelaySec;

        public string StepId => stepId;
        public int StepOrder => stepOrder;
        public string Speaker => speaker;
        public string PortraitId => portraitId;
        public string Text => text;
        public string TimeMode => timeMode;
        public string TargetId => targetId;
        public string Completion => completion;
        public string EntryAction => entryAction;
        public string EntryArg => entryArg;
        public float EntryDelaySec => entryDelaySec;

        public TutorialStepRecord(string stepId, int stepOrder, string speaker, string portraitId, string text,
            string timeMode, string targetId, string completion, string entryAction, string entryArg,
            float entryDelaySec)
        {
            this.stepId = stepId;
            this.stepOrder = stepOrder;
            this.speaker = speaker;
            this.portraitId = portraitId;
            this.text = text;
            this.timeMode = timeMode;
            this.targetId = targetId;
            this.completion = completion;
            this.entryAction = entryAction;
            this.entryArg = entryArg;
            this.entryDelaySec = entryDelaySec;
        }
    }

    public sealed class TutorialData : ScriptableObject
    {
        [SerializeField] private TutorialBattleConfig battle;
        [SerializeField] private TutorialStepRecord[] steps = Array.Empty<TutorialStepRecord>();

        public TutorialBattleConfig Battle => battle;

        public IReadOnlyList<TutorialStep> CreateSteps()
        {
            var result = new List<TutorialStep>(steps.Length);
            foreach (var r in steps)
                result.Add(new TutorialStep(r.StepId, r.StepOrder, r.Speaker, r.PortraitId, r.Text,
                    TutorialStepParser.ParseTime(r.TimeMode), r.TargetId,
                    TutorialStepParser.ParseCompletion(r.Completion),
                    TutorialStepParser.ParseAction(r.EntryAction), r.EntryDelaySec));
            return result;
        }

        public static TutorialData Load() => Resources.Load<TutorialData>("TutorialData");

#if UNITY_EDITOR
        public void SetImportedData(TutorialBattleConfig battleConfig, TutorialStepRecord[] stepRecords)
        {
            battle = battleConfig;
            steps = stepRecords;
        }
#endif
    }
}
