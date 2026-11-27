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
        [SerializeField] private string prefabId;
        [SerializeField] private PixemCharacterData_SO appearanceData;
        [SerializeField] private GameObject battleViewPrefab;
        [SerializeField, Tooltip("Optional alias for existing battle configuration keys.")]
        private string battleKey;
        [SerializeField] private int initialMaxHpLevel;
        [SerializeField] private int initialMaxStaminaLevel;
        [SerializeField] private int initialStaminaRegenLevel;
        [SerializeField] private int initialGold;
        [SerializeField] private bool hasInitialGold;
        public int? InitialGold => hasInitialGold ? initialGold : null;
        public string Id => id;
        public string DisplayName => displayName;
        public string PatternId => patternId;
        public string PrefabId => prefabId;
        public PixemCharacterData_SO AppearanceData => appearanceData;
        public GameObject BattleViewPrefab => battleViewPrefab;
        public string BattleKey => battleKey;
        public CharacterStatLevels InitialStatLevels =>
            new CharacterStatLevels(initialMaxHpLevel, initialMaxStaminaLevel, initialStaminaRegenLevel);

        public CombatantDefinition(string id, string displayName, string patternId, CharacterStatLevels initialStatLevels = default,
            int? initialGold = null, string prefabId = null)
        {
            this.id = id;
            this.displayName = displayName;
            this.patternId = patternId;
            this.prefabId = prefabId;
            initialMaxHpLevel = initialStatLevels.MaxHpLevel;
            initialMaxStaminaLevel = initialStatLevels.MaxStaminaLevel;
            initialStaminaRegenLevel = initialStatLevels.StaminaRegenLevel;
            this.initialGold = initialGold.GetValueOrDefault();
            hasInitialGold = initialGold.HasValue;
        }

#if UNITY_EDITOR
        internal void SetPatternId(string value) => patternId = value;

        public void SetMonsterPresentation(GameObject prefab, PixemCharacterData_SO appearance)
        {
            battleViewPrefab = prefab;
            appearanceData = appearance;
        }

        internal CombatantDefinition WithBattlePresentationFrom(CombatantDefinition previous)
        {
            return new CombatantDefinition(id, displayName, patternId, InitialStatLevels, InitialGold, prefabId)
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
        [SerializeField] private int maxHpLevel;
        [SerializeField] private int maxStaminaLevel;
        [SerializeField] private int maxStaminaRegenLevel;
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

        public int GetInitialCharacterGold(string id)
        {
            var definition = FindCharacter(id);
            return definition.InitialGold ?? throw new InvalidOperationException(
                $"{Describe(CharactorsList, definition.Id)}: missing initial_gold. Import Charactor.csv.");
        }

        public CharacterStatLevels GetInitialCharacterStatLevels(string id)
        {
            var definition = FindCharacter(id);
            if (!Array.Exists(characterLevels, stats => stats.Id == definition.Id))
                throw new KeyNotFoundException($"{Describe(CharactorsList, definition.Id)}: no character level stats.");

            var levels = definition.InitialStatLevels;
            if (levels.MaxHpLevel < 1 || levels.MaxStaminaLevel < 1 || levels.StaminaRegenLevel < 1)
                throw new InvalidOperationException($"{Describe(CharactorsList, definition.Id)}: invalid initial stat levels. Import Charactor.csv.");
            return levels;
        }

        public CharacterStatLevels GetMaxCharacterStatLevels()
        {
            if (maxHpLevel < 1 || maxStaminaLevel < 1 || maxStaminaRegenLevel < 1)
                throw new InvalidOperationException($"Catalog '{name}' / status_config: invalid character stat level caps. Import Charactor.csv.");
            return new CharacterStatLevels(maxHpLevel, maxStaminaLevel, maxStaminaRegenLevel);
        }

        public CharacterData LoadCharacter(string id, CharacterStatLevels levels, float? currentHp = null)
        {
            var definition = FindCharacter(id);
            return ReadCharacterStats(definition.Id, levels, GetMaxCharacterStatLevels(), currentHp);
        }

        // RunProgress enforces growth caps. A saved level still references its catalog row after a cap is lowered.
        public CharacterData LoadRunCharacter(string id, CharacterStatLevels levels) =>
            ReadCharacterStats(FindCharacter(id).Id, levels, null, null);

        private CharacterData ReadCharacterStats(string id, CharacterStatLevels levels, CharacterStatLevels? caps, float? currentHp)
        {
            var maxHp = FindCharacterStatLevel(id, "max_hp", levels.MaxHpLevel, caps?.MaxHpLevel).MaxHp;
            var maxStamina = FindCharacterStatLevel(id, "max_stamina", levels.MaxStaminaLevel, caps?.MaxStaminaLevel).MaxStamina;
            var regen = FindCharacterStatLevel(id, "stamina_recovery_per_sec", levels.StaminaRegenLevel, caps?.StaminaRegenLevel).StaminaRegenPerSec;
            return new CharacterData(id, maxHp, currentHp ?? maxHp, maxStamina, regen);
        }

        public MonsterData LoadMonster(string id, int level) => LoadMonster(FindMonster(id), level);

        internal MonsterData LoadMonster(CombatantDefinition definition, int level)
        {
            var stats = FindLevel(monsterLevels, definition.Id, level, Describe(MonstersList, definition.Id));
            return new MonsterData(definition.Id, definition.PatternId, stats.MaxHp, stats.MaxStamina, stats.StaminaRegenPerSec);
        }

        internal CombatantDefinition FindCharacter(string key) => FindDefinition(charactors, CharactorsList, key);
        internal CombatantDefinition FindMonster(string id) =>
            Array.Find(monsters, definition => definition.Id == id) ??
                throw new KeyNotFoundException($"{Describe(MonstersList, id)}: monster ID not found.");

        public IReadOnlyList<string> GetEncounterMonsterIds()
        {
            if (monsters.Length == 0)
                throw new InvalidOperationException($"Catalog '{name}': no monsters are available for run encounters.");

            var ids = new string[monsters.Length];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < monsters.Length; i++)
            {
                var definition = monsters[i];
                var context = Describe(MonstersList, definition.Id);
                if (string.IsNullOrWhiteSpace(definition.Id) || !seen.Add(definition.Id))
                    throw new InvalidOperationException($"{context}: missing or duplicate monster ID.");
                var data = LoadMonster(definition, RunStageRules.EncounterMonsterLevel);
                if (string.IsNullOrWhiteSpace(data.PatternId) || MonsterPatterns == null)
                    throw new InvalidOperationException($"{context}: missing pattern ID or MonsterPatternCatalog.");
                MonsterPatterns.ResolveSkills(MonsterPatterns.Find(data));
                BattleSessionInitializer.ValidateView(definition, definition.BattleViewPrefab, context);
                ids[i] = definition.Id;
            }
            return Array.AsReadOnly(ids);
        }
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

        private CombatantLevel FindCharacterStatLevel(string id, string stat, int level, int? maxLevel)
        {
            var context = $"{Describe(CharactorsList, id)} / {stat}";
            if (maxLevel.HasValue && (level < 1 || level > maxLevel.Value))
                throw new ArgumentOutOfRangeException(nameof(level), level, $"{context}: expected a level from 1 to {maxLevel}.");
            return FindLevel(characterLevels, id, level, context);
        }

#if UNITY_EDITOR
        public void SetImportedData(CombatantDefinition[] characterData, CombatantLevel[] characterStats,
            CharacterStatLevels characterStatCaps, CombatantDefinition[] monsterData, CombatantLevel[] monsterStats)
        {
            var updatedCharactors = MergeDefinitions(charactors, characterData);
            var updatedMonsters = (CombatantDefinition[])monsterData.Clone();
            var updatedCharacterLevels = (CombatantLevel[])characterStats.Clone();
            var updatedMonsterLevels = (CombatantLevel[])monsterStats.Clone();

            charactors = updatedCharactors;
            characterLevels = updatedCharacterLevels;
            maxHpLevel = characterStatCaps.MaxHpLevel;
            maxStaminaLevel = characterStatCaps.MaxStaminaLevel;
            maxStaminaRegenLevel = characterStatCaps.StaminaRegenLevel;
            monsters = updatedMonsters;
            monsterLevels = updatedMonsterLevels;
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
