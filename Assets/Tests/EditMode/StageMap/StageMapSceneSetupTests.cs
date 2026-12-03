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

    // HUD 버튼 아이콘(상태창 = 가방, 환경 설정 = 톱니바퀴, 전투 일시정지, 볼륨 막대 손잡이). 원본 캔버스의 투명 여백이 커서,
    // 임포트 도구가 그림 둘레의 정사각형 한 칸만 스프라이트로 잘라 88 버튼 안에서 아이콘들이 같은 비율로 보이게 합니다.
    [TestCase("Backpack_Icon")]
    [TestCase("Setting_Icon")]
    [TestCase("Pause_Icon")]
    [TestCase("Slidehandle_Icon")]
    public void HudIconImportsAsOneSquareSpriteAroundTheArt(string name)
    {
        string path = ParchmentFolder + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.That(importer, Is.Not.Null, path);
        Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
        Assert.That(importer.mipmapEnabled, Is.False);
        Assert.That(importer.maxTextureSize, Is.LessThanOrEqualTo(512), "The icon is shown at 88; a 1254 texture is not needed on Android.");

        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        Assert.That(sprites.Length, Is.EqualTo(1));
        Assert.That(sprites[0].name, Is.EqualTo(name));

        // 원본 PNG에서 불투명 영역을 직접 구해, 스프라이트 칸이 그것을 모두 덮고 여백은 작게 남는지 봅니다(원본 픽셀 기준).
        var source = new Texture2D(2, 2);
        Assert.That(source.LoadImage(System.IO.File.ReadAllBytes(path)), Is.True);
        var art = OpaqueBounds(source);
        Object.DestroyImmediate(source);
        importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out _);
        float toSource = (float)sourceWidth / sprites[0].texture.width;
        var rect = sprites[0].rect;
        var cell = new Rect(rect.x * toSource, rect.y * toSource, rect.width * toSource, rect.height * toSource);
        Assert.That(cell.width, Is.EqualTo(cell.height).Within(toSource + 0.5f), "Square cell so both icons share a scale.");
        Assert.That(cell.xMin, Is.LessThanOrEqualTo(art.xMin + toSource));
        Assert.That(cell.yMin, Is.LessThanOrEqualTo(art.yMin + toSource));
        Assert.That(cell.xMax, Is.GreaterThanOrEqualTo(art.xMax - toSource));
        Assert.That(cell.yMax, Is.GreaterThanOrEqualTo(art.yMax - toSource));
        Assert.That(cell.width, Is.LessThanOrEqualTo(Mathf.Max(art.width, art.height) * 1.15f), "Only a small margin around the art.");
    }

    // HUD 패널(1920×120): 좌우 장식 40을 보존하고 가운데만 가로로 늘어나는 9분할. 픽셀 그림이라 Point·무압축.
    [Test]
    public void HudPanelImportsAsAPointSlicedSprite()
    {
        string path = ParchmentFolder + "HUD_Panel.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.That(importer, Is.Not.Null, path);
        Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
        Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
        Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
        Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed));
        Assert.That(importer.mipmapEnabled, Is.False);
        Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100f));
        Assert.That(importer.spriteBorder, Is.EqualTo(new Vector4(40, 0, 40, 0)), "Left/right ornaments are kept; the HUD height equals the source height.");
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), "Sliced images need a full-rect mesh.");
    }

    // 이벤트 선택지 버튼 그림(EventPannel_Choose_Icon, 1600×160): 금색 모서리를 보존하는 9분할 단일 스프라이트.
    [Test]
    public void EventChoiceArtImportsAsASlicedSprite()
    {
        string path = ParchmentFolder + "EventPannel_Choose_Icon.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.That(importer, Is.Not.Null, path);
        Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
        Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
        Assert.That(importer.mipmapEnabled, Is.False);
        Assert.That(importer.spriteBorder, Is.EqualTo(new Vector4(48, 32, 48, 32)), "Gold corner ornaments are kept.");
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), "Sliced images need a full-rect mesh.");
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Count(), Is.EqualTo(1));
    }

    // 초상화 틀(Player_HUD_Pannel): 그림 둘레 정사각형 한 칸.
    [Test]
    public void PortraitFrameImportsAsOneSquareSpriteAroundTheArt()
    {
        var (sprites, toSource, path) = LoadSprites("Player_HUD_Pannel");
        Assert.That(sprites.Select(s => s.name), Is.EqualTo(new[] { "Player_HUD_Pannel" }));
        AssertCovers(path, sprites[0].rect, toSource, 0, 1);
    }

    // 체력 구간별 얼굴(PlayerTransformHP_Icon, 가로 3칸): 왼쪽부터 _0(51~100%), _1(11~50%), _2(10% 이하).
    // 세 칸은 같은 크기라 구간이 바뀌어도 얼굴 크기가 튀지 않습니다.
    [Test]
    public void PortraitFacesImportAsThreeEqualSquaresLeftToRight()
    {
        var (sprites, toSource, path) = LoadSprites("PlayerTransformHP_Icon");
        var ordered = sprites.OrderBy(s => s.name).ToArray();
        Assert.That(ordered.Select(s => s.name), Is.EqualTo(new[] { "PlayerTransformHP_Icon_0", "PlayerTransformHP_Icon_1", "PlayerTransformHP_Icon_2" }));
        for (int i = 0; i < 3; i++)
        {
            Assert.That(ordered[i].rect.size, Is.EqualTo(ordered[0].rect.size), "Same size for every stage.");
            AssertCovers(path, ordered[i].rect, toSource, i, 3);
        }
        Assert.That(ordered[0].rect.x, Is.LessThan(ordered[1].rect.x));
        Assert.That(ordered[1].rect.x, Is.LessThan(ordered[2].rect.x));
    }

    private static (Sprite[] sprites, float toSource, string path) LoadSprites(string name)
    {
        string path = ParchmentFolder + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.That(importer, Is.Not.Null, path);
        Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
        Assert.That(importer.maxTextureSize, Is.LessThanOrEqualTo(1024));
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        Assert.That(sprites, Is.Not.Empty);
        importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out _);
        return (sprites, (float)sourceWidth / sprites[0].texture.width, path);
    }

    // 원본 PNG의 해당 칸(가로 columns 등분 중 column번째)에 있는 불투명 영역을, 스프라이트 칸이 덮는지 봅니다.
    private static void AssertCovers(string path, Rect rect, float toSource, int column, int columns)
    {
        var source = new Texture2D(2, 2);
        Assert.That(source.LoadImage(System.IO.File.ReadAllBytes(path)), Is.True);
        int width = source.width / columns;
        var art = OpaqueBounds(source, column * width, (column + 1) * width);
        Object.DestroyImmediate(source);
        var cell = new Rect(rect.x * toSource, rect.y * toSource, rect.width * toSource, rect.height * toSource);
        Assert.That(cell.width, Is.EqualTo(cell.height).Within(toSource + 0.5f), "Square cell.");
        Assert.That(cell.xMin, Is.LessThanOrEqualTo(art.xMin + toSource), path);
        Assert.That(cell.yMin, Is.LessThanOrEqualTo(art.yMin + toSource), path);
        Assert.That(cell.xMax, Is.GreaterThanOrEqualTo(art.xMax - toSource), path);
        Assert.That(cell.yMax, Is.GreaterThanOrEqualTo(art.yMax - toSource), path);
        Assert.That(cell.width, Is.LessThanOrEqualTo(Mathf.Max(art.width, art.height) * 1.15f), "Only a small margin.");
    }

    private static Rect OpaqueBounds(Texture2D texture, int fromX = 0, int toX = int.MaxValue)
    {
        var pixels = texture.GetPixels32();
        int w = texture.width, h = texture.height, minX = w, minY = h, maxX = -1, maxY = -1;
        toX = Mathf.Min(toX, w);
        for (int y = 0; y < h; y++)
            for (int x = fromX; x < toX; x++)
                if (pixels[y * w + x].a > 127)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        return Rect.MinMaxRect(minX, minY, maxX + 1, maxY + 1);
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
