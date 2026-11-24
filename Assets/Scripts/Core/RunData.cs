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

        internal SkillInstanceData(string skillId, int instanceId)
        {
            SkillId = skillId;
            InstanceId = instanceId;
        }
    }

    public sealed class RunData
    {
        public CharacterData Character { get; private set; }
        public int Level { get; }
        public int Gold { get; }
        // Index + 1 is the slot ID, matching SkillManager's one-based API.
        public IReadOnlyList<SkillInstanceData> Slots { get; }
        public bool? LastVictory { get; private set; }
        public bool IsActive => LastVictory != false;

        public RunData(CharacterData character, int level, IReadOnlyList<string> skillIds)
        {
            Character = character ?? throw new ArgumentNullException(nameof(character));
            Level = level;
            var slots = new SkillInstanceData[skillIds.Count];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new SkillInstanceData(skillIds[i], i + 1);
            Slots = Array.AsReadOnly(slots);
        }

        public void ApplyBattleResult(bool victory, float hp)
        {
            if (!IsActive) throw new InvalidOperationException("The run has ended.");
            Character = new CharacterData(Character.CharacterId, Character.MaxHp, hp,
                Character.MaxStamina, Character.StaminaRegenPerSec);
            LastVictory = victory;
        }
    }
}
