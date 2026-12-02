using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class CombatantDataImporter
    {
        public const string AssetPath = "Assets/Data/Generated/CombatantCatalog.asset";
        public const string CharacterCsvPath = "Assets/Data/Charactor.csv";
        public const string MonsterCsvPath = "Assets/Data/Monster.csv";

        [MenuItem("Tools/Throwing World/Import Combatant CSV")]
        public static void Import() => ImportFiles(CharacterCsvPath, MonsterCsvPath, AssetPath,
            GoldCsvReader.ReadFile(GoldDataImporter.CsvPath).MaxGold);

        [MenuItem("Tools/Throwing World/Migrate Prototype Monster Catalog")]
        public static void MigratePrototypeMonsters()
        {
            ImportFiles(CharacterCsvPath, MonsterCsvPath, AssetPath,
                GoldCsvReader.ReadFile(GoldDataImporter.CsvPath).MaxGold, migratePrototype: true);
            BattleViewSetup.ConfigureMonsterPreviews();
        }

        public static void ImportFiles(string characterCsvPath, string monsterCsvPath, string assetPath, int maxGold) =>
            ImportFiles(characterCsvPath, monsterCsvPath, assetPath, maxGold, migratePrototype: false);

        private static void ImportFiles(string characterCsvPath, string monsterCsvPath, string assetPath,
            int maxGold, bool migratePrototype)
        {
            // Validate all source tables and references before replacing any catalog data.
            var characters = CombatantCsvReader.ReadFile(characterCsvPath, false, maxGold);
            var monsters = CombatantCsvReader.ReadFile(monsterCsvPath, true);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && !(existing is CombatantCatalog)) throw new InvalidOperationException("Unexpected asset type at " + assetPath);
            var catalog = existing as CombatantCatalog;
            if (catalog != null)
            {
                // Only the explicitly approved prototype IDs can be removed by the migration.
                EnsureNoRemovedIds(catalog.Characters, characters.Definitions);
                EnsureNoRemovedLevels(catalog.CharacterLevels, characters.Levels);
                EnsureNoRemovedIds(catalog.Monsters, monsters.Definitions, migratePrototype);
                EnsureNoRemovedLevels(catalog.MonsterLevels, monsters.Levels, migratePrototype);
            }
            var patterns = MonsterPatternImporter.Prepare(MonsterPatternImporter.Master, MonsterPatternImporter.Slots,
                MonsterPatternImporter.Transitions, monsterCsvPath, monsters.Definitions);
            foreach (var definition in monsters.Definitions)
                LinkMonsterPrefab(monsterCsvPath, definition);
            foreach (var warning in characters.Warnings) Debug.LogWarning($"{characterCsvPath}: {warning}");
            var isNew = catalog == null;
            if (isNew)
            {
                var folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                catalog = ScriptableObject.CreateInstance<CombatantCatalog>();
            }

            catalog.SetImportedData(characters.Definitions.ToArray(), characters.Levels.ToArray(),
                characters.CharacterStatCaps, monsters.Definitions.ToArray(), monsters.Levels.ToArray());
            catalog.SetMonsterPatterns(MonsterPatternImporter.Save(patterns),
                monsters.Definitions.ToDictionary(definition => definition.Id, definition => definition.PatternId));
            if (isNew) AssetDatabase.CreateAsset(catalog, assetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Combatant import complete: {characters.Definitions.Count} characters / {characters.Levels.Count} levels; {monsters.Definitions.Count} monsters / {monsters.Levels.Count} levels.");
        }

        // 전투 몬스터는 CombatantVisual(SPUM 또는 파츠 조립) 외형만 사용합니다. 기존 시트 프리팹은 BattleTest의 레거시 미리보기 전용입니다.
        private static void LinkMonsterPrefab(string csvPath, CombatantDefinition definition)
        {
            var context = $"{csvPath} [{definition.Id}] prefab_id '{definition.PrefabId}'";
            string path;
            try { path = MonsterPrefabLocator.Find(definition.PrefabId); }
            catch (InvalidOperationException error) { throw new FormatException($"{context}: {error.Message}"); }
            var prefab = path == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new FormatException(
                    $"{context}: prefab not found (looked for {definition.PrefabId}.prefab under {string.Join(", ", MonsterPrefabLocator.SearchFolders)}).");
            context += $" ({path})";
            if (!prefab.TryGetComponent<CombatantVisual>(out _))
                throw new FormatException($"{context}: missing CombatantVisual. Monster prefabs must use an animated view.");
            var view = prefab.GetComponent<CombatantView>();
            var issue = view == null ? "missing root CombatantView" : view.FindPrefabIssue();
            if (issue != null) throw new FormatException($"{context}: {issue}");
            // 애니메이션 외형은 Pixem AppearanceData를 사용하지 않습니다.
            definition.SetMonsterPresentation(prefab, null);
        }

        private static bool IsReplacedPrototypeId(string id) => id is "mon_gob_001" or "mon_orc_001";

        private static void EnsureNoRemovedIds(IReadOnlyList<CombatantDefinition> oldData,
            List<CombatantDefinition> newData, bool migratePrototype = false)
        {
            foreach (var oldItem in oldData)
                if (!(migratePrototype && IsReplacedPrototypeId(oldItem.Id)) && !newData.Exists(item => item.Id == oldItem.Id))
                    throw new InvalidOperationException("Removed CSV ID requires review; existing catalog preserved: " + oldItem.Id);
        }

        private static void EnsureNoRemovedLevels(IReadOnlyList<CombatantLevel> oldData,
            List<CombatantLevel> newData, bool migratePrototype = false)
        {
            foreach (var oldItem in oldData)
                if (!(migratePrototype && IsReplacedPrototypeId(oldItem.Id)) &&
                    !newData.Exists(item => item.Id == oldItem.Id && item.Level == oldItem.Level))
                    throw new InvalidOperationException($"Removed CSV level requires review; existing catalog preserved: {oldItem.Id}, level {oldItem.Level}");
        }

        [MenuItem("Tools/Throwing World/Verify Combatant Creation")]
        public static void VerifyCreation()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(AssetPath);
            var root = new GameObject("CombatantCreationVerification");
            try
            {
                var initializer = root.AddComponent<BattleSessionInitializer>();
                initializer.SetCatalog(catalog);
                var heroSlot = new GameObject("HeroSlot").transform;
                heroSlot.SetParent(root.transform);
                var enemySlot = new GameObject("EnemySlot").transform;
                enemySlot.SetParent(root.transform);
                initializer.SetSlots(heroSlot, enemySlot);
                var serialized = new SerializedObject(initializer);
                serialized.FindProperty("feedbackPrefab").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<BattleFeedback>("Assets/Prefabs/BattleFeedback.prefab");
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var levels = catalog.GetInitialCharacterStatLevels("pc_hero");
                var hero = catalog.LoadCharacter("pc_hero", levels);
                var currentHp = hero.MaxHp / 2;
                foreach (var entry in catalog.MonsterLevels)
                {
                    var id = entry.Id;
                    var monster = catalog.LoadMonster(id, entry.Level);
                    initializer.Initialize(hero.CharacterId, levels, currentHp, id, entry.Level);
                    if (initializer.Character.State.CurrentHp != currentHp || initializer.Character.State.MaxHp != hero.MaxHp ||
                        initializer.Character.State.CurrentStamina != hero.MaxStamina ||
                        initializer.Character.State.StaminaRegenPerSec != hero.StaminaRegenPerSec ||
                        initializer.Monster.UnitId != id || initializer.Monster.State.CurrentHp != monster.MaxHp ||
                        initializer.Monster.State.CurrentStamina != monster.MaxStamina ||
                        initializer.Monster.State.StaminaRegenPerSec != monster.StaminaRegenPerSec ||
                        initializer.MonsterPattern.Id != monster.PatternId ||
                        heroSlot.childCount != 1 || enemySlot.childCount != 1)
                        throw new InvalidOperationException($"Combatant creation verification failed for '{id}'.");
                    Debug.Log($"Combatant creation verified: {monster.MonsterId} HP {monster.MaxHp}, " +
                        $"stamina {monster.MaxStamina}, pattern {initializer.MonsterPattern.Id}, {initializer.MonsterSkills.Count} slots.");
                    initializer.DisposePartial();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void ImportAndVerify() { Import(); VerifyCreation(); }
    }
}
