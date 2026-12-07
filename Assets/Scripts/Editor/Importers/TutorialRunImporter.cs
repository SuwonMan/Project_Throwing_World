using System;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class TutorialRunImporter
    {
        public const string CsvPath = "Assets/Data/TutorialRun.csv";
        public const string AssetPath = "Assets/Resources/TutorialRunData.asset";
        private const string SkillCatalogPath = "Assets/Data/Generated/SkillCatalog.asset";
        private const string CombatantCatalogPath = "Assets/Data/Generated/CombatantCatalog.asset";

        [MenuItem("Tools/Throwing World/Import Tutorial Run CSV")]
        public static void Import() => ImportFiles(CsvPath, AssetPath);

        public static void ImportFiles(string csvPath, string assetPath)
        {
            var skills = AssetDatabase.LoadAssetAtPath<SkillCatalog>(SkillCatalogPath)
                ?? throw new InvalidOperationException("Missing " + SkillCatalogPath);
            var combatants = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantCatalogPath)
                ?? throw new InvalidOperationException("Missing " + CombatantCatalogPath);
            var content = TutorialRunCsvReader.ReadFile(csvPath, id => skills.TryGetSkill(id, out _),
                combatants.ValidateEncounterMonster);

            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && existing is not TutorialRunData)
                throw new InvalidOperationException("Unexpected asset type at " + assetPath);
            var asset = existing as TutorialRunData ?? ScriptableObject.CreateInstance<TutorialRunData>();
            asset.SetImportedData(content);
            if (existing == null) AssetDatabase.CreateAsset(asset, assetPath);
            else EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"Tutorial run import complete: {content.steps.Length} steps, {content.nodes.Length} nodes.");
        }
    }
}
