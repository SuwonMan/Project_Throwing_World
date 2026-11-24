using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class CombatantDefinition
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField] private string patternId;
        [SerializeField] private PixemCharacterData_SO appearanceData;
        [SerializeField] private GameObject battleViewPrefab;
        [SerializeField, Tooltip("Optional alias for existing battle configuration keys.")]
        private string battleKey;
        public string Id => id;
        public string DisplayName => displayName;
        public string PatternId => patternId;
        public PixemCharacterData_SO AppearanceData => appearanceData;
        public GameObject BattleViewPrefab => battleViewPrefab;
        public string BattleKey => battleKey;
        public CombatantDefinition(string id, string displayName, string patternId)
        { this.id = id; this.displayName = displayName; this.patternId = patternId; }

#if UNITY_EDITOR
        internal void SetPatternId(string value) => patternId = value;

        internal CombatantDefinition WithBattlePresentationFrom(CombatantDefinition previous)
        {
            return new CombatantDefinition(id, displayName, patternId)
            {
                appearanceData = previous.appearanceData,
                battleViewPrefab = previous.battleViewPrefab,
                battleKey = previous.battleKey
            };
        }
#endif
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
        internal const string CharactorsList = "Charactors";
        internal const string MonstersList = "Monsters";

        [SerializeField, FormerlySerializedAs("characters")]
        private CombatantDefinition[] charactors = Array.Empty<CombatantDefinition>();
        [SerializeField] private CombatantDefinition[] monsters = Array.Empty<CombatantDefinition>();
        [SerializeField] private CombatantLevel[] characterLevels = Array.Empty<CombatantLevel>();
        [SerializeField] private CombatantLevel[] monsterLevels = Array.Empty<CombatantLevel>();
        [field: SerializeField] public MonsterPatternCatalog MonsterPatterns { get; private set; }
#if UNITY_EDITOR
        public void SetMonsterPatterns(MonsterPatternCatalog patterns, IReadOnlyDictionary<string, string> assignments)
        {
            foreach (var monster in monsters) monster.SetPatternId(assignments[monster.Id]);
            MonsterPatterns = patterns;
        }
#endif

        public IReadOnlyList<CombatantDefinition> Characters => Array.AsReadOnly(charactors);
        public IReadOnlyList<CombatantDefinition> Monsters => Array.AsReadOnly(monsters);
        public IReadOnlyList<CombatantLevel> CharacterLevels => Array.AsReadOnly(characterLevels);
        public IReadOnlyList<CombatantLevel> MonsterLevels => Array.AsReadOnly(monsterLevels);

        public CharacterData LoadCharacter(string id, int level, float currentHp)
            => LoadCharacter(FindCharacter(id), level, currentHp);

        internal CharacterData LoadCharacter(CombatantDefinition definition, int level, float? currentHp)
        {
            var stats = FindLevel(characterLevels, definition.Id, level, Describe(CharactorsList, definition.Id));
            return new CharacterData(definition.Id, stats.MaxHp, currentHp ?? stats.MaxHp, stats.MaxStamina, stats.StaminaRegenPerSec);
        }

        public MonsterData LoadMonster(string id, int level) => LoadMonster(FindMonster(id), level);

        internal MonsterData LoadMonster(CombatantDefinition definition, int level)
        {
            var stats = FindLevel(monsterLevels, definition.Id, level, Describe(MonstersList, definition.Id));
            return new MonsterData(definition.Id, definition.PatternId, stats.MaxHp, stats.MaxStamina, stats.StaminaRegenPerSec);
        }

        internal CombatantDefinition FindCharacter(string key) => FindDefinition(charactors, CharactorsList, key);
        internal CombatantDefinition FindMonster(string key) => FindDefinition(monsters, MonstersList, key);
        internal CombatantDefinition FindCharacter(BattleCharacterData data) => FindDefinition(charactors, CharactorsList, data);
        internal CombatantDefinition FindMonster(BattleMonsterData data) => FindDefinition(monsters, MonstersList, data);

        internal string Describe(string list, string identifier) => $"Catalog '{name}' / {list} / '{identifier}'";

        private CombatantDefinition FindDefinition(CombatantDefinition[] definitions, string list, string key)
        {
            CombatantDefinition alias = null;
            var duplicateAlias = false;
            if (!string.IsNullOrWhiteSpace(key))
            {
                foreach (var definition in definitions)
                {
                    if (definition.Id == key) return definition;
                    if (definition.BattleKey != key) continue;

                    duplicateAlias = alias != null;
                    alias = definition;
                }
            }

            if (duplicateAlias)
                throw new InvalidOperationException($"{Describe(list, key)}: battle key matches multiple entries.");
            return alias ?? throw new KeyNotFoundException($"{Describe(list, key)}: combatant entry not found.");
        }

        private CombatantDefinition FindDefinition(CombatantDefinition[] definitions, string list, PixemCharacterData_SO data)
        {
            if (data == null)
                throw new InvalidOperationException($"{Describe(list, "missing appearance SO")}: select a combatant.");

            var identifier = string.IsNullOrWhiteSpace(data.CombatantId) ? data.name : data.CombatantId;
            CombatantDefinition match = null;
            foreach (var definition in definitions)
            {
                if (definition.AppearanceData != data) continue;
                if (match != null)
                    throw new InvalidOperationException(
                        $"{Describe(list, identifier)}: appearance SO '{data.name}' is shared by '{match.Id}' and '{definition.Id}'. Use a unit ID.");
                match = definition;
            }

            return match ?? throw new KeyNotFoundException(
                $"{Describe(list, identifier)}: appearance SO '{data.name}' is not linked to an entry.");
        }

        private static CombatantLevel FindLevel(CombatantLevel[] levels, string id, int level, string context)
        {
            foreach (var stats in levels) if (stats.Id == id && stats.Level == level) return stats;
            throw new KeyNotFoundException($"{context}: no stats for level {level}.");
        }

#if UNITY_EDITOR
        public void SetImportedData(CombatantDefinition[] characterData, CombatantLevel[] characterStats,
            CombatantDefinition[] monsterData, CombatantLevel[] monsterStats)
        {
            var updatedCharactors = MergeDefinitions(charactors, characterData);
            var updatedMonsters = MergeDefinitions(monsters, monsterData);

            charactors = updatedCharactors;
            characterLevels = (CombatantLevel[])characterStats.Clone();
            monsters = updatedMonsters;
            monsterLevels = (CombatantLevel[])monsterStats.Clone();
        }

        private static CombatantDefinition[] MergeDefinitions(CombatantDefinition[] previous, CombatantDefinition[] imported)
        {
            var byId = new Dictionary<string, CombatantDefinition>();
            foreach (var definition in previous)
                byId.Add(definition.Id, definition);

            var merged = (CombatantDefinition[])imported.Clone();
            for (var i = 0; i < merged.Length; i++)
            {
                if (byId.TryGetValue(merged[i].Id, out var old))
                    merged[i] = merged[i].WithBattlePresentationFrom(old);
            }

            return merged;
        }
#endif
    }
}
