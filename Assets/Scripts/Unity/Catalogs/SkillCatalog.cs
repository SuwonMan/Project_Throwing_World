using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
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
        [SerializeField] private string projectileId;
        [SerializeField] private int rarity;

        public string Id => id;
        public string DisplayName => displayName;
        public int AttackPower => attackPower;
        public int InitialDurability => initialDurability;
        public int LaneId => laneId;
        public float MaxCooldownSec => maxCooldownSec;
        public float StaminaCost => staminaCost;
        public string ProjectileId => projectileId;
        // 1 노말 / 2 레어 / 3 레전더리. 0은 등급을 아직 가져오지 않은 예전 데이터입니다.
        public int Rarity => rarity;
        internal float? ArrivalTimeOverride { get; set; }

        public SkillDefinition(string id, string displayName, int attackPower, int initialDurability,
            int laneId, float maxCooldownSec, float staminaCost)
            : this(id, displayName, attackPower, initialDurability, laneId, maxCooldownSec, staminaCost, null)
        {
        }

        public SkillDefinition(string id, string displayName, int attackPower, int initialDurability,
            int laneId, float maxCooldownSec, float staminaCost, string projectileId, int rarity = 0)
        {
            this.rarity = rarity;
            this.id = id;
            this.displayName = displayName;
            this.attackPower = attackPower;
            this.initialDurability = initialDurability;
            this.laneId = laneId;
            this.maxCooldownSec = maxCooldownSec;
            this.staminaCost = staminaCost;
            this.projectileId = projectileId;
        }
    }

    public sealed class SkillCatalog : ScriptableObject
    {
        [SerializeField] private SkillDefinition[] skills = Array.Empty<SkillDefinition>();

        public IReadOnlyList<SkillDefinition> Skills => Array.AsReadOnly(skills);

        private void OnEnable()
        {
            // 서브 슬롯 칸 수 규칙(RunSkillData)이 스킬 등급을 조회할 수 있게 연결합니다.
            RunSkillData.RarityOf = id => TryGetSkill(id, out var skill) ? skill.Rarity : 0;
        }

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
                var alias = ShopCatalog.Load()?.FindAlias(skillId);
                if (alias != null && TryGetSkill(alias.sourceSkillId, out var source))
                {
                    definition = new SkillDefinition(alias.skillId, alias.displayName, source.AttackPower,
                        source.InitialDurability, source.LaneId, source.MaxCooldownSec, source.StaminaCost,
                        source.ProjectileId, source.Rarity);
                    return true;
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
