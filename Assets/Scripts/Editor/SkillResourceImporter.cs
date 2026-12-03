using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ThrowingWorld.Editor
{
    public static class SkillResourceImporter
    {
        private const string GeneratedFolder = "Assets/Data/Generated";
        private const string SpritePrefix = "SPR_";
        private const string DefaultFileName = "DefaultProjectileSprite.png";
        private const int DefaultWidth = 1312;
        private const int DefaultSize = 1199;
        private const float DefaultPixelsPerUnit = 100f;
        private static readonly char[] InvalidNameCharacters = "<>:\"/\\|?*".ToCharArray();

        // Pixels at or below this 8-bit alpha are ignored when measuring a weapon's visible area.
        public const byte SilhouetteAlphaThreshold = 8;

        public const string ResourceCsvPath = "Assets/Data/Skill_Resource.csv";
        public const string SpriteFolder = "Assets/Resources/Skills/Sprites";
        public const string AssetPath = GeneratedFolder + "/SkillResourceCatalog.asset";

        [MenuItem("Tools/Throwing World/Import Skill Resources")]
        public static void Import()
        {
            ImportFiles(SkillDataImporter.MasterCsvPath, ResourceCsvPath, SpriteFolder, AssetPath);
        }

        // 무기 PNG를 전투 화면과 같은 픽셀 아트 설정(Point, 무압축, Full Rect)으로 맞춥니다.
        // 대체 이미지는 픽셀 아트가 아니므로 제외합니다. 새 PNG를 추가한 뒤 실행합니다.
        [MenuItem("Tools/Throwing World/Configure Skill Pixel Sprites")]
        public static void ConfigurePixelSprites()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Configure skill sprites in Edit Mode.");

            var paths = FindPngPaths(SpriteFolder);
            paths.Remove($"{SpriteFolder}/{DefaultFileName}");
            foreach (var path in paths)
                BattlePixelSpriteImport.Configure(path);
            Debug.Log($"Skill pixel sprites configured: {paths.Count} PNGs in {SpriteFolder}.");
        }

        public static void ImportFiles(string masterPath, string resourcePath, string spriteFolder, string assetPath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Import skill resources in Edit Mode.");

            var records = SkillCsvReader.ReadResources(masterPath, resourcePath);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if ((existing != null && !(existing is SkillResourceCatalog)) || (existing == null && File.Exists(assetPath)))
                throw new InvalidOperationException("Expected an available path or a SkillResourceCatalog at " + assetPath);

            var defaultSprite = PrepareSprites(spriteFolder, out var pngPaths);

            var entries = new SkillResourceEntry[records.Count];
            var connected = 0;
            for (var i = 0; i < records.Count; i++)
            {
                var (line, values) = records[i];
                var sprite = ResolveSprite(resourcePath, line, values[0], values[1], spriteFolder, pngPaths);
                if (sprite != null)
                    connected++;
                entries[i] = new SkillResourceEntry(values[0], values[1], values[2], values[3], values[4], values[5], sprite);
            }

            // Measure every PNG before touching the catalog so a failure keeps the saved asset.
            var silhouettes = MeasureSilhouettes(entries);

            var catalog = existing as SkillResourceCatalog;
            if (catalog != null)
            {
                catalog.SetImportedData(entries, defaultSprite, silhouettes);
                EditorUtility.SetDirty(catalog);
            }
            else
            {
                if (assetPath == AssetPath && !AssetDatabase.IsValidFolder(GeneratedFolder))
                    AssetDatabase.CreateFolder("Assets/Data", "Generated");

                catalog = ScriptableObject.CreateInstance<SkillResourceCatalog>();
                catalog.SetImportedData(entries, defaultSprite, silhouettes);
                AssetDatabase.CreateAsset(catalog, assetPath);
            }

            AssetDatabase.SaveAssetIfDirty(catalog);
            if (!AssetDatabase.Contains(catalog))
                throw new IOException($"Could not save the skill resource catalog at '{assetPath}'.");
            Debug.Log($"Skill resource import complete: {entries.Length} records, {connected} Sprites linked, " +
                $"{entries.Length - connected} missing. Saved to {assetPath}.");
        }

        private static SkillSpriteSilhouette[] MeasureSilhouettes(SkillResourceEntry[] entries)
        {
            var records = new List<SkillSpriteSilhouette>();
            var measured = new HashSet<Sprite>();
            foreach (var entry in entries)
            {
                var sprite = entry.ProjectileSprite;
                if (sprite != null && measured.Add(sprite))
                    records.Add(new SkillSpriteSilhouette(sprite, MeasureSilhouette(AssetDatabase.GetAssetPath(sprite))));
            }
            return records.ToArray();
        }

        // Reads the PNG file itself: imported textures are not readable and may be downscaled.
        private static Rect MeasureSilhouette(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path)))
                    throw new InvalidOperationException($"Could not decode the skill Sprite PNG at '{path}'.");
                return MeasureSilhouette(texture.GetPixels32(), texture.width, texture.height);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        // Pixels use Unity's order (first row at the bottom), which LoadImage produces from top-down PNG rows.
        // Returns a 0..1 rectangle, or an empty one when no pixel exceeds the alpha threshold.
        public static Rect MeasureSilhouette(Color32[] pixels, int width, int height)
        {
            int left = width, bottom = height, right = -1, top = -1;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].a <= SilhouetteAlphaThreshold)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    bottom = Math.Min(bottom, y);
                    top = y;
                }
            }

            return right < 0 ? Rect.zero : new Rect((float)left / width, (float)bottom / height,
                (float)(right - left + 1) / width, (float)(top - bottom + 1) / height);
        }

        internal static Sprite PrepareSprites(string spriteFolder, out HashSet<string> pngPaths)
        {
            var defaultPath = $"{spriteFolder}/{DefaultFileName}";
            EnsureDefaultPng(defaultPath);
            pngPaths = FindPngPaths(spriteFolder);
            return ImportSprites(pngPaths, defaultPath);
        }

        private static HashSet<string> FindPngPaths(string spriteFolder)
        {
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in Directory.EnumerateFiles(spriteFolder, "*", SearchOption.AllDirectories))
            {
                if (Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
                    paths.Add(path.Replace('\\', '/'));
            }
            return paths;
        }

        private static void EnsureDefaultPng(string path)
        {
            if (!File.Exists(path))
            {
                var texture = new Texture2D(DefaultWidth, DefaultSize, TextureFormat.RGBA32, false);
                try
                {
                    var pixels = new Color32[DefaultWidth * DefaultSize];
                    var black = new Color32(0, 0, 0, 255);
                    var leftMargin = (DefaultWidth - DefaultSize) / 2;
                    for (var y = 0; y < DefaultSize; y++)
                        Array.Fill(pixels, black, y * DefaultWidth + leftMargin, DefaultSize);
                    texture.SetPixels32(pixels);
                    texture.Apply();
                    var png = texture.EncodeToPNG();
                    if (png == null || png.Length == 0)
                        throw new IOException($"Could not encode the default projectile PNG at '{path}'.");
                    File.WriteAllBytes(path, png);
                }
                finally
                {
                    Object.DestroyImmediate(texture);
                }

                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
        }

        private static Sprite ImportSprites(HashSet<string> pngPaths, string defaultPath)
        {
            if (!(GetTextureImporter(defaultPath) is TextureImporter defaultImporter))
                throw new InvalidOperationException($"Could not load the default projectile PNG at '{defaultPath}'.");
            defaultImporter.GetSourceTextureWidthAndHeight(out var width, out var height);
            if (width != DefaultWidth || height != DefaultSize)
                throw new InvalidOperationException($"Expected a {DefaultWidth}×{DefaultSize} default projectile PNG at '{defaultPath}'.");

            var changes = new List<(string Path, TextureImporterSettings Settings, TextureImporterCompression Compression)>();
            var changedPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in pngPaths)
            {
                var importer = path == defaultPath ? defaultImporter : GetTextureImporter(path);
                if (importer == null)
                    continue;

                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                if (settings.textureType == TextureImporterType.Sprite && settings.spriteMode == (int)SpriteImportMode.Single &&
                    (path != defaultPath || HasDefaultSettings(settings, importer)))
                    continue;

                changes.Add((path, settings, importer.textureCompression));
                changedPaths.Add(path);
            }

            var migration = new SkillSpriteReferenceMigration(changedPaths);
            var attempted = 0;
            try
            {
                foreach (var (path, _, _) in changes)
                {
                    attempted++;
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    settings.textureType = TextureImporterType.Sprite;
                    settings.spriteMode = (int)SpriteImportMode.Single;
                    if (path == defaultPath)
                    {
                        settings.spritePixelsPerUnit = DefaultPixelsPerUnit;
                        settings.spriteAlignment = (int)SpriteAlignment.Center;
                        settings.spritePivot = new Vector2(0.5f, 0.5f);
                        settings.filterMode = FilterMode.Bilinear;
                        settings.npotScale = TextureImporterNPOTScale.None;
                        settings.alphaSource = TextureImporterAlphaSource.FromInput;
                        settings.mipmapEnabled = false;
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                    }
                    importer.SetTextureSettings(settings);
                    importer.SaveAndReimport();
                }

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(defaultPath);
                if (sprite == null || sprite.rect.width != DefaultWidth || sprite.rect.height != DefaultSize)
                    throw new InvalidOperationException($"Could not load the full-size default projectile Sprite at '{defaultPath}'.");

                migration.RebindAndVerify(useSingleSprites: true);
                return sprite;
            }
            catch
            {
                if (attempted > 0)
                {
                    try
                    {
                        for (var i = 0; i < attempted; i++)
                        {
                            var (path, settings, compression) = changes[i];
                            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                            importer.SetTextureSettings(settings);
                            if (path == defaultPath)
                                importer.textureCompression = compression;
                            importer.SaveAndReimport();
                        }
                        migration.RebindAndVerify(useSingleSprites: false);
                    }
                    catch (Exception rollbackError)
                    {
                        Debug.LogError($"Could not restore the original skill Sprite imports and references. {rollbackError}");
                    }
                }
                throw;
            }
        }

        private static TextureImporter GetTextureImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null && File.Exists(path))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                importer = AssetImporter.GetAtPath(path) as TextureImporter;
            }
            return importer;
        }

        private static bool HasDefaultSettings(TextureImporterSettings settings, TextureImporter importer)
        {
            return settings.spritePixelsPerUnit == DefaultPixelsPerUnit &&
                settings.spriteAlignment == (int)SpriteAlignment.Center &&
                settings.spritePivot == new Vector2(0.5f, 0.5f) &&
                settings.filterMode == FilterMode.Bilinear && settings.npotScale == TextureImporterNPOTScale.None &&
                settings.alphaSource == TextureImporterAlphaSource.FromInput && !settings.mipmapEnabled &&
                importer.textureCompression == TextureImporterCompression.Uncompressed;
        }

        internal static Sprite ResolveSprite(string csvPath, int line, string skillId, string spriteId, string spriteFolder,
            HashSet<string> pngPaths, string idColumn = "skill_id")
        {
            string reason;
            string expectedPath = null;
            if (string.IsNullOrWhiteSpace(spriteId))
            {
                reason = "projectile_sprite_id is empty";
            }
            else if (!spriteId.StartsWith(SpritePrefix, StringComparison.Ordinal) ||
                !IsValidSpriteName(spriteId.Substring(SpritePrefix.Length)))
            {
                reason = "expected SPR_<name> with a valid PNG filename";
            }
            else
            {
                expectedPath = $"{spriteFolder}/{spriteId}.png";
                // 초기 배포본은 낡은 곤봉 파일 이름의 P와 R이 뒤바뀌어 있습니다.
                // 해당 파일만 있는 프로젝트에서도 같은 스프라이트를 표에 연결합니다.
                if (spriteId == "SPR_OLDCLUB" && !pngPaths.Contains(expectedPath) &&
                    pngPaths.Contains($"{spriteFolder}/SRP_OLDCLUB.png"))
                    expectedPath = $"{spriteFolder}/SRP_OLDCLUB.png";
                if (pngPaths.Contains(expectedPath) && File.Exists(expectedPath))
                {
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(expectedPath);
                    if (sprite != null)
                        return sprite;
                    reason = "no Sprite could be loaded from the PNG";
                }
                else
                {
                    reason = "PNG file not found";
                }
            }

            var pathHint = expectedPath == null ? "" : $" Expected path: '{expectedPath}'.";
            Debug.LogWarning($"{Path.GetFileName(csvPath)} line {line}, {idColumn} '{skillId}', " +
                $"projectile_sprite_id '{spriteId}': {reason}.{pathHint}");
            return null;
        }

        private static bool IsValidSpriteName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(InvalidNameCharacters) >= 0)
                return false;
            foreach (var character in name)
            {
                if (char.IsControl(character))
                    return false;
            }
            return true;
        }
    }
}
