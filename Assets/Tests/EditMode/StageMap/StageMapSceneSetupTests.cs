using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// 수평 지도 씬 구성(기획서 7.2.1·7.2.7·7.2.8·7.2.10)이 두 지도 씬에 똑같이 적용됐는지 확인합니다.
// 씬은 Tools/Stage Map/Apply Horizontal Map (Both Scenes) 메뉴가 Editor API로 구성합니다.
public class StageMapSceneSetupTests
{
    private static readonly string[] MapScenes =
    {
        "Assets/Scenes/Tests/StageSystem_Test.unity",
        "Assets/Scenes/RunBuild/BuildRunMap.unity"
    };
    private static readonly string[] ParchmentPieces = { "Parchment_Left", "Parchment_Center", "Parchment_Right" };
    private const string ParchmentFolder = "Assets/Resources/StageMap/";

    [TestCaseSource(nameof(MapScenes))]
    public void MapSceneUsesTheHorizontalScrollLayout(string path)
    {
        // 저장된 구성값만 검사합니다. 씬을 추가로 열 때 URP 2D가 남기는 전역 조명 중복 로그는 이 검사와 무관합니다.
        LogAssert.ignoreFailingMessages = true;
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var canvas = scene.GetRootGameObjects().Select(r => r.GetComponent<Canvas>())
                .Single(c => c != null && c.transform.Find("MapScrollView") != null);
            var scaler = canvas.GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920, 1080)));
            Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(1f), "Height-based scaling (Match = 1).");

            var view = (RectTransform)canvas.transform.Find("MapScrollView");
            Assert.That(view.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(view.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(view.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(view.offsetMax, Is.EqualTo(new Vector2(0, -120)), "The top 120 belongs to the HUD.");

            var scroll = view.GetComponent<ScrollRect>();
            Assert.That(scroll.horizontal, Is.True);
            Assert.That(scroll.vertical, Is.False);
            Assert.That(scroll.movementType, Is.EqualTo(ScrollRect.MovementType.Clamped));
            Assert.That(scroll.inertia, Is.True);
            Assert.That(scroll.decelerationRate, Is.EqualTo(0.135f).Within(0.0001f), "Existing deceleration is kept.");
            Assert.That(scroll.horizontalScrollbar, Is.Null);
            Assert.That(scroll.verticalScrollbar, Is.Null);

            var content = scroll.content;
            Assert.That(content.name, Is.EqualTo("Content"));
            Assert.That(content.GetComponent<AspectRatioFitter>(), Is.Null, "The vertical aspect fitter is removed.");
            Assert.That(content.anchorMin, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(content.anchorMax, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(content.pivot, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(content.sizeDelta, Is.EqualTo(new Vector2(2920, 960)));
            var generator = content.GetComponent("NodeMapStartGenerator");
            Assert.That(generator, Is.Not.Null, "The map generator stays on Content.");
            Assert.That(new SerializedObject(generator).FindProperty("_bossNodeSize").floatValue, Is.EqualTo(130f),
                "Boss node is 130x130 (planning 7.2.1).");

            var parchment = (RectTransform)content.Find("MapParchment");
            Assert.That(parchment, Is.Not.Null);
            Assert.That(parchment.GetSiblingIndex(), Is.EqualTo(0), "Parchment draws behind paths and nodes.");
            var old = parchment.GetComponent<Image>();
            Assert.That(old == null || !old.enabled, Is.True, "The old vertical parchment image is off.");

            var left = PieceImage(parchment, "Parchment_Left");
            var center = PieceImage(parchment, "Parchment_Center");
            var right = PieceImage(parchment, "Parchment_Right");
            Assert.That(left.rectTransform.anchorMin, Is.EqualTo(new Vector2(0, 0)));
            Assert.That(left.rectTransform.anchorMax, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(left.rectTransform.sizeDelta.x, Is.EqualTo(180f));
            Assert.That(right.rectTransform.anchorMin, Is.EqualTo(new Vector2(1, 0)));
            Assert.That(right.rectTransform.anchorMax, Is.EqualTo(new Vector2(1, 1)));
            Assert.That(right.rectTransform.sizeDelta.x, Is.EqualTo(180f));
            Assert.That(center.type, Is.EqualTo(Image.Type.Tiled), "The center piece repeats.");
            Assert.That(center.rectTransform.offsetMin.x, Is.EqualTo(180f));
            Assert.That(center.rectTransform.offsetMax.x, Is.EqualTo(-180f));
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void ParchmentPiecesImportAsUncompressedPointSprites()
    {
        foreach (var piece in ParchmentPieces)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(ParchmentFolder + piece + ".png");
            Assert.That(importer, Is.Not.Null, piece);
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite), piece);
            Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point), piece);
            Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), piece);
            Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100f), piece);
            Assert.That(importer.mipmapEnabled, Is.False, piece);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), piece);
        }
    }

    private static Image PieceImage(Transform parchment, string name)
    {
        var piece = parchment.Find(name);
        Assert.That(piece, Is.Not.Null, name);
        var image = piece.GetComponent<Image>();
        Assert.That(image, Is.Not.Null, name);
        Assert.That(image.enabled, Is.True, name);
        Assert.That(image.raycastTarget, Is.False, name + " has no input.");
        Assert.That(image.sprite, Is.Not.Null, name);
        Assert.That(image.sprite.name, Is.EqualTo(name));
        return image;
    }
}
