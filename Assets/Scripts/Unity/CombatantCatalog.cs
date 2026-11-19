using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class CombatantDefinition
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField] private string patternId;
        public string Id => id;
        public string DisplayName => displayName;
        public string PatternId => patternId;
        public CombatantDefinition(string id, string displayName, string patternId)
        { this.id = id; this.displayName = displayName; this.patternId = patternId; }
    }

    [Serializable]
    public sealed class CombatantLevel
    {
        [SerializeField] private string id;
        [SerializeField] private int level;
        [SerializeField] private int maxHp;
        [SerializeField] private int maxStamina;
        [SerializeField] private float staminaRegenPerSec;
        public string Id => id;
        public int Level => level;
        public int MaxHp => maxHp;
        public int MaxStamina => maxStamina;
        public float StaminaRegenPerSec => staminaRegenPerSec;
        public CombatantLevel(string id, int level, int maxHp, int maxStamina, float regen)
        { this.id = id; this.level = level; this.maxHp = maxHp; this.maxStamina = maxStamina; staminaRegenPerSec = regen; }
    }

    public sealed class CombatantCatalog : ScriptableObject
    {
        [SerializeField] private CombatantDefinition[] characters = Array.Empty<CombatantDefinition>();
        [SerializeField] private CombatantDefinition[] monsters = Array.Empty<CombatantDefinition>();
        [SerializeField] private CombatantLevel[] characterLevels = Array.Empty<CombatantLevel>();
        [SerializeField] private CombatantLevel[] monsterLevels = Array.Empty<CombatantLevel>();
        public IReadOnlyList<CombatantDefinition> Characters => Array.AsReadOnly(characters);
        public IReadOnlyList<CombatantDefinition> Monsters => Array.AsReadOnly(monsters);
        public IReadOnlyList<CombatantLevel> CharacterLevels => Array.AsReadOnly(characterLevels);
        public IReadOnlyList<CombatantLevel> MonsterLevels => Array.AsReadOnly(monsterLevels);

        public CharacterData LoadCharacter(string id, int level, float currentHp)
        {
            FindDefinition(characters, id);
            var stats = FindLevel(characterLevels, id, level);
            return new CharacterData(id, stats.MaxHp, currentHp, stats.MaxStamina, stats.StaminaRegenPerSec);
        }

        public MonsterData LoadMonster(string id, int level)
        {
            var definition = FindDefinition(monsters, id);
            var stats = FindLevel(monsterLevels, id, level);
            return new MonsterData(id, definition.PatternId, stats.MaxHp, stats.MaxStamina, stats.StaminaRegenPerSec);
        }

        private static CombatantDefinition FindDefinition(CombatantDefinition[] definitions, string id)
        {
            foreach (var definition in definitions) if (definition.Id == id) return definition;
            throw new KeyNotFoundException($"Combatant ID not found: {id}");
        }

        private static CombatantLevel FindLevel(CombatantLevel[] levels, string id, int level)
        {
            foreach (var stats in levels) if (stats.Id == id && stats.Level == level) return stats;
            throw new KeyNotFoundException($"Combatant stats not found: {id}, level {level}. No fallback is allowed.");
        }

#if UNITY_EDITOR
        public void SetImportedData(CombatantDefinition[] characterData, CombatantLevel[] characterStats,
            CombatantDefinition[] monsterData, CombatantLevel[] monsterStats)
        {
            characters = (CombatantDefinition[])characterData.Clone();
            characterLevels = (CombatantLevel[])characterStats.Clone();
            monsters = (CombatantDefinition[])monsterData.Clone();
            monsterLevels = (CombatantLevel[])monsterStats.Clone();
        }
#endif
    }
}
