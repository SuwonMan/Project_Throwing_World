using System;
using System.Collections.Generic;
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
        public static void Import()
        {
            // Validate both source files completely before touching any existing asset.
            var characters = CombatantCsvReader.ReadFile(CharacterCsvPath, false);
            var monsters = CombatantCsvReader.ReadFile(MonsterCsvPath, true);
            var existing = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            if (existing != null && !(existing is CombatantCatalog)) throw new InvalidOperationException("Unexpected asset type at " + AssetPath);
            var catalog = existing as CombatantCatalog;
            if (catalog != null)
            {
                // Keep a removed definition rather than silently deleting data from a referenced asset.
                EnsureNoRemovedIds(catalog.Characters, characters.Definitions);
                EnsureNoRemovedIds(catalog.Monsters, monsters.Definitions);
                EnsureNoRemovedLevels(catalog.CharacterLevels, characters.Levels);
                EnsureNoRemovedLevels(catalog.MonsterLevels, monsters.Levels);
            }
            foreach (var warning in characters.Warnings) Debug.LogWarning(warning);
            foreach (var warning in monsters.Warnings) Debug.LogWarning(warning);
            if (!AssetDatabase.IsValidFolder("Assets/Data/Generated")) AssetDatabase.CreateFolder("Assets/Data", "Generated");
            var isNew = catalog == null;
            if (isNew) catalog = ScriptableObject.CreateInstance<CombatantCatalog>();
            catalog.SetImportedData(characters.Definitions.ToArray(), characters.Levels.ToArray(), monsters.Definitions.ToArray(), monsters.Levels.ToArray());
            if (isNew) AssetDatabase.CreateAsset(catalog, AssetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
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
                // Explicit test input, not a default for a new or continuing run.
                initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1);
                if (initializer.Character.State.CurrentHp != 23 || initializer.Character.State.CurrentStamina != 100 ||
                    initializer.Monster.State.CurrentHp != 50 || initializer.Monster.State.CurrentStamina != 50 || heroSlot.childCount != 1 || enemySlot.childCount != 1)
                    throw new InvalidOperationException("Combatant creation verification failed.");
                Debug.Log("Combatant creation verified: character HP 23/50, stamina 100/100; monster HP 50/50, stamina 50/50. Temporary objects removed.");
                initializer.DisposePartial();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void ImportAndVerify() { Import(); VerifyCreation(); }
    }
}
