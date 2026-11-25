using System;
using System.Collections.Generic;
using System.IO;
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

        public static void ImportFiles(string characterCsvPath, string monsterCsvPath, string assetPath, int maxGold)
        {
            // Validate both source files completely before touching any existing asset.
            var characters = CombatantCsvReader.ReadFile(characterCsvPath, false, maxGold);
            var monsters = CombatantCsvReader.ReadFile(monsterCsvPath, true);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && !(existing is CombatantCatalog)) throw new InvalidOperationException("Unexpected asset type at " + assetPath);
            var catalog = existing as CombatantCatalog;
            if (catalog != null)
            {
                // Keep a removed definition rather than silently deleting data from a referenced asset.
                EnsureNoRemovedIds(catalog.Characters, characters.Definitions);
                EnsureNoRemovedIds(catalog.Monsters, monsters.Definitions);
                EnsureNoRemovedLevels(catalog.CharacterLevels, characters.Levels);
                EnsureNoRemovedLevels(catalog.MonsterLevels, monsters.Levels);
            }
            foreach (var warning in characters.Warnings) Debug.LogWarning($"{characterCsvPath}: {warning}");
            foreach (var warning in monsters.Warnings) Debug.LogWarning($"{monsterCsvPath}: {warning}");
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
            if (isNew) AssetDatabase.CreateAsset(catalog, assetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Combatant import complete: {characters.Definitions.Count} characters / {characters.Levels.Count} levels; {monsters.Definitions.Count} monsters / {monsters.Levels.Count} levels.");
        }

        private static void EnsureNoRemovedIds(IReadOnlyList<CombatantDefinition> oldData, List<CombatantDefinition> newData)
        {
            foreach (var oldItem in oldData)
                if (!newData.Exists(item => item.Id == oldItem.Id))
                    throw new InvalidOperationException("Removed CSV ID requires review; existing catalog preserved: " + oldItem.Id);
        }

        private static void EnsureNoRemovedLevels(IReadOnlyList<CombatantLevel> oldData, List<CombatantLevel> newData)
        {
            foreach (var oldItem in oldData)
                if (!newData.Exists(item => item.Id == oldItem.Id && item.Level == oldItem.Level))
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
                var monster = catalog.LoadMonster("mon_gob_001", 1);
                var currentHp = hero.MaxHp / 2;
                initializer.Initialize(hero.CharacterId, levels, currentHp, monster.MonsterId, 1);
                if (initializer.Character.State.CurrentHp != currentHp || initializer.Character.State.MaxHp != hero.MaxHp ||
                    initializer.Character.State.CurrentStamina != hero.MaxStamina ||
                    initializer.Character.State.StaminaRegenPerSec != hero.StaminaRegenPerSec ||
                    initializer.Monster.State.CurrentHp != monster.MaxHp ||
                    initializer.Monster.State.CurrentStamina != monster.MaxStamina ||
                    heroSlot.childCount != 1 || enemySlot.childCount != 1)
                    throw new InvalidOperationException("Combatant creation verification failed.");
                Debug.Log($"Combatant creation verified: {hero.CharacterId} HP {currentHp}/{hero.MaxHp}, " +
                    $"stamina {hero.MaxStamina}, regen {hero.StaminaRegenPerSec}/s; {monster.MonsterId} HP {monster.MaxHp}.");
                initializer.DisposePartial();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void ImportAndVerify() { Import(); VerifyCreation(); }
    }
}
