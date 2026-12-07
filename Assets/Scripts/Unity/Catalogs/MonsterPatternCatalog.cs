using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class MonsterPatternSlot
    {
        [field: SerializeField] public string SlotId { get; private set; }
        [field: SerializeField] public string SkillId { get; private set; }
        [field: SerializeField] public float InitialWeight { get; private set; }
        public MonsterPatternSlot(string slotId, string skillId, float initialWeight)
        {
            SlotId = slotId;
            SkillId = skillId;
            InitialWeight = initialWeight;
        }
    }

    [Serializable]
    public sealed class MonsterPatternTransition
    {
        [field: SerializeField] public string PreviousSlotId { get; private set; }
        [field: SerializeField] public string NextSlotId { get; private set; }
        [field: SerializeField] public float Weight { get; private set; }
        public MonsterPatternTransition(string previousSlotId, string nextSlotId, float weight)
        {
            PreviousSlotId = previousSlotId;
            NextSlotId = nextSlotId;
            Weight = weight;
        }
    }

    [Serializable]
    public sealed class MonsterPattern
    {
        [field: SerializeField] public string Id { get; private set; }
        [field: SerializeField] public float MinSelectionIntervalSeconds { get; private set; }
        [field: SerializeField] public float MaxSelectionIntervalSeconds { get; private set; }
        [field: SerializeField] public float RecoveryEnterRatio { get; private set; }
        [field: SerializeField] public float RecoveryExitRatio { get; private set; }
        [SerializeField] private MonsterPatternSlot[] slots;
        [SerializeField] private MonsterPatternTransition[] transitions;
        public IReadOnlyList<MonsterPatternSlot> Slots => Array.AsReadOnly(slots);
        public IReadOnlyList<MonsterPatternTransition> Transitions => Array.AsReadOnly(transitions);

        public MonsterSkillPattern CreateDecisions(System.Random random)
        {
            var indices = new Dictionary<string, int>();
            var initial = new float[slots.Length];
            var weights = new float[slots.Length, slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                indices.Add(slots[i].SlotId, i);
                initial[i] = slots[i].InitialWeight;
            }
            foreach (var edge in transitions)
                weights[indices[edge.PreviousSlotId], indices[edge.NextSlotId]] = edge.Weight;
            return new MonsterSkillPattern(initial, weights, RecoveryEnterRatio, RecoveryExitRatio,
                () => MinSelectionIntervalSeconds + random.NextDouble() * (MaxSelectionIntervalSeconds - MinSelectionIntervalSeconds),
                random.NextDouble);
        }

        public MonsterPattern(string id, float minSeconds, float maxSeconds, float enter, float exit,
            MonsterPatternSlot[] slots, MonsterPatternTransition[] transitions)
        {
            Id = id;
            MinSelectionIntervalSeconds = minSeconds;
            MaxSelectionIntervalSeconds = maxSeconds;
            RecoveryEnterRatio = enter;
            RecoveryExitRatio = exit;
            this.slots = slots;
            this.transitions = transitions;
        }
    }

    public sealed class ResolvedMonsterSkill
    {
        public SkillDefinition Skill { get; }
        public ProjectileDefinition Projectile { get; }
        public Sprite Sprite { get; }
        public float Size { get; }
        internal ResolvedMonsterSkill(SkillDefinition skill, ProjectileDefinition projectile, Sprite sprite, float size)
        {
            Skill = skill;
            Projectile = projectile;
            Sprite = sprite;
            Size = size;
        }
    }

    public sealed class MonsterPatternCatalog : ScriptableObject
    {
        [SerializeField] private MonsterPattern[] patterns = Array.Empty<MonsterPattern>();
        [SerializeField] private SkillCatalog skills;
        [SerializeField] private ProjectileCatalog projectiles;
        [SerializeField] private ProjectileResourceCatalog resources;
        public IReadOnlyList<MonsterPattern> Patterns => Array.AsReadOnly(patterns);

        public MonsterPattern Find(MonsterData monster)
        {
            var id = monster.PatternId;
            return Array.Find(patterns, item => item.Id == id) ??
                throw new KeyNotFoundException($"Monster.csv [{monster.MonsterId}]: missing Pattern.csv pattern '{id}'.");
        }

        public IReadOnlyDictionary<string, ResolvedMonsterSkill> ResolveSkills(MonsterPattern pattern)
        {
            var result = new Dictionary<string, ResolvedMonsterSkill>();
            foreach (var slot in pattern.Slots)
            {
                var context = $"PatternSlot.csv slot [{pattern.Id}/{slot.SlotId}/{slot.SkillId}]";
                if (skills == null || !skills.TryGetSkill(slot.SkillId, out var skill))
                    throw new InvalidOperationException($"{context}: missing SkillCatalog definition.");
                if (projectiles == null || !projectiles.TryGetProjectile(skill.ProjectileId, out var projectile))
                    throw new InvalidOperationException($"{context}: missing projectile '{skill.ProjectileId}'.");
                if (resources == null || !resources.TryGetResource(projectile.Id, out var resource) ||
                    !float.IsFinite(resource.ProjectileSize) || resource.ProjectileSize <= 0)
                    throw new InvalidOperationException($"{context}: missing or invalid projectile resource '{projectile.Id}'.");
                var sprite = resources.GetProjectileSpriteOrDefault(projectile.Id);
                if (sprite == null)
                    throw new InvalidOperationException($"{context}: missing projectile sprite '{projectile.Id}'.");
                result.Add(slot.SlotId, new ResolvedMonsterSkill(skill, projectile, sprite, resource.ProjectileSize));
            }
            return result;
        }

#if UNITY_EDITOR
        public void SetImportedData(MonsterPattern[] values, SkillCatalog skillCatalog,
            ProjectileCatalog projectileCatalog, ProjectileResourceCatalog resourceCatalog)
        {
            patterns = values;
            skills = skillCatalog;
            projectiles = projectileCatalog;
            resources = resourceCatalog;
        }
#endif
    }
}
