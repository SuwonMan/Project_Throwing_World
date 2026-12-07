using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class SkillDataImporter
    {
        private const string GeneratedFolder = "Assets/Data/Generated";
        public const string MasterCsvPath = "Assets/Data/Skill_Master.csv";
        public const string StatusCsvPath = "Assets/Data/Skill_Status.csv";
        public const string AssetPath = GeneratedFolder + "/SkillCatalog.asset";

        [MenuItem("Tools/Throwing World/Import Skill CSV")]
        public static void Import()
        {
            ImportFiles(MasterCsvPath, StatusCsvPath, AssetPath);
        }

        public static void ImportFiles(string masterCsvPath, string statusCsvPath, string assetPath)
            => ImportFiles(masterCsvPath, statusCsvPath, assetPath, ProjectileDataImporter.ProjectileCsvPath);

        public static void ImportFiles(string masterCsvPath, string statusCsvPath, string assetPath, string projectileCsvPath)
        {
            var definitions = SkillCsvReader.ReadFiles(masterCsvPath, statusCsvPath, projectileCsvPath);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if ((existing != null && !(existing is SkillCatalog)) || (existing == null && File.Exists(assetPath)))
                throw new InvalidOperationException("Expected an available path or a SkillCatalog at " + assetPath);

            var catalog = existing as SkillCatalog;
            if (catalog != null)
            {
                EnsureNoRemovedIds(catalog, definitions, masterCsvPath, statusCsvPath);
                catalog.SetImportedData(definitions);
                EditorUtility.SetDirty(catalog);
            }
            else
            {
                if (assetPath == AssetPath && !AssetDatabase.IsValidFolder(GeneratedFolder))
                    AssetDatabase.CreateFolder("Assets/Data", "Generated");

                catalog = ScriptableObject.CreateInstance<SkillCatalog>();
                catalog.SetImportedData(definitions);
                AssetDatabase.CreateAsset(catalog, assetPath);
            }

            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Skill import complete: {definitions.Length} skills saved to {assetPath}.");
        }

        private static void EnsureNoRemovedIds(SkillCatalog catalog, SkillDefinition[] definitions,
            string masterCsvPath, string statusCsvPath)
        {
            var importedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var definition in definitions)
                importedIds.Add(definition.Id);

            var removedIds = new List<string>();
            foreach (var previous in catalog.Skills)
            {
                if (!importedIds.Contains(previous.Id) && !ThrowingWorld.Core.RunSkillData.IsRetiredSkill(previous.Id))
                    removedIds.Add(previous.Id);
            }

            if (removedIds.Count > 0)
                throw new InvalidOperationException(
                    $"Removed skill IDs in {Path.GetFileName(masterCsvPath)} and {Path.GetFileName(statusCsvPath)} " +
                    $"require review; existing catalog preserved: {string.Join(", ", removedIds)}");
        }
    }
}
