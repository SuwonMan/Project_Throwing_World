using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// 앱 아이콘 텍스처를 Player Settings의 기본 아이콘으로 지정한다.
/// 재실행해도 같은 결과가 되도록 작성되어 있다.
/// </summary>
public static class AppIconSetup
{
    private const string IconPath = "Assets/Art/AppIcon/AppIcon.png";

    [MenuItem("Tools/Throwing World/Apply App Icon")]
    public static void Apply()
    {
        var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"[AppIconSetup] 아이콘 텍스처를 찾을 수 없습니다: {IconPath}");
            return;
        }

        bool changed = false;
        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; changed = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
        if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
        if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; changed = true; }
        if (changed)
        {
            importer.SaveAndReimport();
        }

        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();

        Debug.Log($"[AppIconSetup] 기본 앱 아이콘을 {IconPath} 로 지정했습니다.");
    }
}
