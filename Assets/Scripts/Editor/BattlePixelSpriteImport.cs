using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    internal static class BattlePixelSpriteImport
    {
        internal static void Configure(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Battle sprite '{path}' requires a TextureImporter.");

            importer.GetSourceTextureWidthAndHeight(out var width, out var height);
            var minimumMaxSize = Mathf.NextPowerOfTwo(Mathf.Max(width, height));
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            var defaults = importer.GetDefaultPlatformTextureSettings();
            var android = importer.GetPlatformTextureSettings("Android");
            var changeDefaults = defaults.maxTextureSize < minimumMaxSize ||
                defaults.textureCompression != TextureImporterCompression.Uncompressed || defaults.crunchedCompression ||
                defaults.format != TextureImporterFormat.Automatic;
            var changeAndroid = android.overridden && (android.maxTextureSize < minimumMaxSize ||
                android.format != TextureImporterFormat.RGBA32 || android.crunchedCompression ||
                android.textureCompression != TextureImporterCompression.Uncompressed);
            if (!changeDefaults && !changeAndroid && settings.textureType == TextureImporterType.Sprite &&
                settings.spriteMeshType == SpriteMeshType.FullRect && settings.filterMode == FilterMode.Point &&
                !settings.mipmapEnabled && settings.wrapModeU == TextureWrapMode.Clamp &&
                settings.wrapModeV == TextureWrapMode.Clamp && settings.wrapModeW == TextureWrapMode.Clamp &&
                settings.npotScale == TextureImporterNPOTScale.None)
                return;

            var originalSprites = SpriteIdentities(path);
            settings.textureType = TextureImporterType.Sprite;
            if (importer.spriteImportMode == SpriteImportMode.None)
                settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.filterMode = FilterMode.Point;
            settings.mipmapEnabled = false;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);

            if (changeDefaults)
            {
                defaults.maxTextureSize = Mathf.Max(defaults.maxTextureSize, minimumMaxSize);
                defaults.textureCompression = TextureImporterCompression.Uncompressed;
                defaults.crunchedCompression = false;
                defaults.format = TextureImporterFormat.Automatic;
                importer.SetPlatformTextureSettings(defaults);
            }
            if (changeAndroid)
            {
                android.maxTextureSize = Mathf.Max(android.maxTextureSize, minimumMaxSize);
                android.format = TextureImporterFormat.RGBA32;
                android.textureCompression = TextureImporterCompression.Uncompressed;
                android.crunchedCompression = false;
                importer.SetPlatformTextureSettings(android);
            }
            importer.SaveAndReimport();

            if (originalSprites.Length > 0 && !originalSprites.SequenceEqual(SpriteIdentities(path)))
                throw new InvalidOperationException($"Importing '{path}' changed its sprite identities or authored slices.");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture.width != width || texture.height != height)
                throw new InvalidOperationException($"Importing '{path}' changed its texture dimensions.");
        }

        private static (long Id, string Name, Rect Rect, Vector2 Pivot)[] SpriteIdentities(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Select(sprite =>
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out _, out long id);
                return (Id: id, Name: sprite.name, Rect: sprite.rect, Pivot: sprite.pivot);
            }).OrderBy(sprite => sprite.Id).ToArray();
    }
}
