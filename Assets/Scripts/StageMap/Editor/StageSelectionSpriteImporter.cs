using UnityEditor;
using UnityEngine;

// The supplied sheet is four columns by two rows, read left-to-right, top-to-bottom.
// Keep full, equal-size cells so the drawing stays aligned throughout the animation.
public sealed class StageSelectionSpriteImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (assetPath != "Assets/Resources/StageMap/SelectionCircle.png") return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 2048;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.GetSourceTextureWidthAndHeight(out int width, out int height);
        var frames = new SpriteMetaData[8];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = new SpriteMetaData
            {
                name = $"SelectionCircle_{i:D2}",
                rect = new Rect((i % 4) * width / 4f, (1 - i / 4) * height / 2f, width / 4f, height / 2f),
                alignment = (int)SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f)
            };
#pragma warning disable 0618 // Unity 6 still supports this importer API; no extra editor package dependency.
        importer.spritesheet = frames;
#pragma warning restore 0618
    }
}
