using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class ProjectileDataImporter
    {
        private const string GeneratedFolder = "Assets/Data/Generated";
        public const string ProjectileCsvPath = "Assets/Data/Projectile.csv";
        public const string ResourceCsvPath = "Assets/Data/Projectile_Resource.csv";
        public const string AssetPath = GeneratedFolder + "/ProjectileCatalog.asset";
        public const string ResourceAssetPath = GeneratedFolder + "/ProjectileResourceCatalog.asset";

        [MenuItem("Tools/Throwing World/Import Projectile CSV")]
        public static void Import()
        {
            ImportFiles(ProjectileCsvPath, ResourceCsvPath, SkillResourceImporter.SpriteFolder, AssetPath, ResourceAssetPath);
        }

        public static void ImportFiles(string projectilePath, string resourcePath, string spriteFolder,
            string assetPath, string resourceAssetPath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Import projectiles in Edit Mode.");
            if (string.Equals(assetPath, resourceAssetPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Projectile catalogs require distinct asset paths.");

            // Validate both complete CSVs and destinations before touching either catalog or any Sprite.
            var (definitions, records) = ProjectileCsvReader.ReadFiles(projectilePath, resourcePath);
            var catalog = LoadExisting<ProjectileCatalog>(assetPath);
            var resources = LoadExisting<ProjectileResourceCatalog>(resourceAssetPath);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var definition in definitions)
                ids.Add(definition.Id);
            if (catalog != null)
                foreach (var previous in catalog.Projectiles)
                    EnsureNotRemoved(ids, previous.Id, projectilePath);
            if (resources != null)
                foreach (var previous in resources.Entries)
                    EnsureNotRemoved(ids, previous.ProjectileId, resourcePath);

            var defaultSprite = SkillResourceImporter.PrepareSprites(spriteFolder, out var pngPaths);
            var entries = new ProjectileResourceEntry[records.Count];
            var connected = 0;
            for (var i = 0; i < records.Count; i++)
            {
                var (line, entry) = records[i];
                var sprite = SkillResourceImporter.ResolveSprite(resourcePath, line, entry.ProjectileId,
                    entry.ProjectileSpriteId, spriteFolder, pngPaths, "projectile_Id");
                if (sprite != null)
                    connected++;
                entries[i] = new ProjectileResourceEntry(entry.ProjectileId, entry.ProjectileSpriteId,
                    entry.ProjectileSize, entry.CollisionEffectId, entry.FlightSoundId, entry.CollisionSoundId, sprite);
            }

            if ((assetPath == AssetPath || resourceAssetPath == ResourceAssetPath) && !AssetDatabase.IsValidFolder(GeneratedFolder))
                AssetDatabase.CreateFolder("Assets/Data", "Generated");
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ProjectileCatalog>();
                AssetDatabase.CreateAsset(catalog, assetPath);
            }
            if (resources == null)
            {
                resources = ScriptableObject.CreateInstance<ProjectileResourceCatalog>();
                AssetDatabase.CreateAsset(resources, resourceAssetPath);
            }
            catalog.SetImportedData(definitions);
            resources.SetImportedData(entries, defaultSprite);
            EditorUtility.SetDirty(catalog);
            EditorUtility.SetDirty(resources);
            AssetDatabase.SaveAssetIfDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(resources);
            Debug.Log($"Projectile import complete: {definitions.Length} projectiles, {connected} Sprites linked, " +
                $"{entries.Length - connected} missing. Saved to {assetPath} and {resourceAssetPath}.");
        }

        private static T LoadExisting<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if ((existing != null && !(existing is T)) || (existing == null && File.Exists(path)))
                throw new InvalidOperationException($"Expected an available path or a {typeof(T).Name} at {path}");
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent) && parent != GeneratedFolder)
                throw new InvalidOperationException($"Asset folder does not exist: {parent}");
            return existing as T;
        }

        private static void EnsureNotRemoved(HashSet<string> ids, string id, string csvPath)
        {
            if (!ids.Contains(id) && !ThrowingWorld.Core.RunSkillData.IsRetiredProjectile(id))
                throw new InvalidOperationException($"Removed projectile ID '{id}' in {Path.GetFileName(csvPath)} " +
                    "requires review; both existing catalogs preserved.");
        }
    }
}
