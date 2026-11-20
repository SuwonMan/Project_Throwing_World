using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class SkillDefinition
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField] private int attackPower;
        [SerializeField] private int initialDurability;
        [SerializeField] private int laneId;
        [SerializeField] private float maxCooldownSec;
        [SerializeField] private float staminaCost;

        public string Id => id;
        public string DisplayName => displayName;
        public int AttackPower => attackPower;
        public int InitialDurability => initialDurability;
        public int LaneId => laneId;
        public float MaxCooldownSec => maxCooldownSec;
        public float StaminaCost => staminaCost;

        public SkillDefinition(string id, string displayName, int attackPower, int initialDurability,
            int laneId, float maxCooldownSec, float staminaCost)
        {
            this.id = id;
            this.displayName = displayName;
            this.attackPower = attackPower;
            this.initialDurability = initialDurability;
            this.laneId = laneId;
            this.maxCooldownSec = maxCooldownSec;
            this.staminaCost = staminaCost;
        }
    }

    public sealed class SkillCatalog : ScriptableObject
    {
        [SerializeField] private SkillDefinition[] skills = Array.Empty<SkillDefinition>();

        public IReadOnlyList<SkillDefinition> Skills => Array.AsReadOnly(skills);

        public bool TryGetSkill(string skillId, out SkillDefinition definition)
        {
            if (!string.IsNullOrWhiteSpace(skillId))
            {
                foreach (var skill in skills)
                {
                    if (skill != null && skill.Id == skillId)
                    {
                        definition = skill;
                        return true;
                    }
                }
            }

            definition = null;
            return false;
        }

#if UNITY_EDITOR
        public void SetImportedData(SkillDefinition[] definitions)
        {
            skills = (SkillDefinition[])definitions.Clone();
        }
#endif
    }
}
