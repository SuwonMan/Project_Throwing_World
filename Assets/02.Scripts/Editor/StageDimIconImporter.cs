using UnityEditor;
using UnityEngine;

// 지금 고를 수 없는 노드에 쓰는 회색 아이콘 시트입니다. 원본 '지도 배치 아이콘.png'와 크기·배치가 같으므로
// 원본의 Node_* 영역을 그대로 잘라 같은 크기·중심으로 맞춥니다(자동 분할 조각은 쓰지 않습니다).
public sealed class StageDimIconImporter : AssetPostprocessor
{
    public const string SheetPath = "Assets/Resources/StageMap/지도 배치 미선택 아이콘.png";

    private static readonly (string name, Rect rect)[] Cells =
    {
        ("Node_Battle_Dim", new Rect(263, 435, 540, 420)),
        ("Node_Event_Dim", new Rect(924, 445, 540, 420)),
        ("Node_Shop_Dim", new Rect(247, 6, 540, 420)),
        ("Node_Boss_Dim", new Rect(953, 22, 540, 420)),
    };

    private void OnPreprocessTexture()
    {
        if (assetPath != SheetPath) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        var sprites = new SpriteMetaData[Cells.Length];
        for (int i = 0; i < Cells.Length; i++)
            sprites[i] = new SpriteMetaData
            {
                name = Cells[i].name,
                rect = Cells[i].rect,
                alignment = (int)SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f)
            };
#pragma warning disable 0618 // Same importer API as StageSelectionSpriteImporter; no extra editor package dependency.
        importer.spritesheet = sprites;
#pragma warning restore 0618
    }

    // 이미 들여온 시트에 위 분할을 적용할 때 한 번 실행합니다. 배치 실행: -executeMethod StageDimIconImporter.Reimport
    [MenuItem("Tools/Throwing World/Reimport Map Dim Icons")]
    public static void Reimport() => AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceUpdate);
}
