using System;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// 지도 HUD 이미지(Resources/StageMap)의 임포트 설정을 맞춥니다: 버튼 아이콘(Backpack_Icon·Setting_Icon·Pause_Icon), 볼륨 막대 손잡이(Slidehandle_Icon),
/// 초상화 틀(Player_HUD_Pannel), 체력 구간별 얼굴(PlayerTransformHP_Icon, 가로 3칸 → _0·_1·_2).
/// 원본은 1254×1254 캔버스에 그림이 가운데 일부만 차지하므로, 불투명 영역 둘레의 정사각형 한 칸만 스프라이트로 잘라
/// 88 버튼 안에서 두 아이콘이 같은 비율로 보이게 합니다. 표시 크기가 88이라 텍스처는 512까지만 씁니다.
/// HUD 패널(HUD_Panel, 1920×120 픽셀 그림)은 Point·무압축 단일 스프라이트로, 좌우 장식 40을 보존하는 9분할 테두리를 줍니다.
/// 이벤트 선택지 버튼(EventPannel_Choose_Icon)도 같은 방식의 9분할 단일 스프라이트입니다.
/// 재실행해도 결과가 같으면 다시 임포트하지 않습니다.
/// </summary>
public static class StageMapHudIconImporter
{
    public const string Folder = "Assets/Resources/StageMap/";
    // (파일 이름, 가로 칸 수, 최대 텍스처 크기). 표시 크기는 버튼 88, 초상화 104입니다.
    private static readonly (string name, int columns, int maxSize)[] Sheets =
    {
        ("Backpack_Icon", 1, 512), ("Setting_Icon", 1, 512),
        // 전투 일시정지 버튼도 같은 88 버튼 규격으로 씁니다.
        ("Pause_Icon", 1, 512),
        // 볼륨 막대 손잡이(72 칸)도 그림 둘레 정사각형 한 칸으로 자릅니다. 세로로 긴 그림은 비율 유지로 표시합니다.
        ("Slidehandle_Icon", 1, 512),
        ("Player_HUD_Pannel", 1, 512),
        ("PlayerTransformHP_Icon", 3, 1024)
    };
    private const float Margin = 1.06f;
    public const string Panel = "HUD_Panel";
    private static readonly Vector4 PanelBorder = new Vector4(40, 0, 40, 0);
    // 이벤트 선택지 버튼(1600×160): 금색 모서리 장식(가로 48·세로 32)을 보존하는 9분할입니다. 부드러운 그림이라 Bilinear입니다.
    public const string EventChoice = "EventPannel_Choose_Icon";
    private static readonly Vector4 EventChoiceBorder = new Vector4(48, 32, 48, 32);

    [MenuItem("Tools/Stage Map/Import HUD Images")]
    public static void Import()
    {
        foreach (var (name, columns, maxSize) in Sheets)
        {
            string path = Folder + name + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            {
                Debug.LogWarning("HUD 리소스가 없습니다. 기본 표시(글자·단색)로 대체됩니다: " + path);
                continue;
            }
            bool changed = ApplySettings(importer, maxSize);
            changed |= ApplyCells(importer, name, path, columns);
            if (changed) importer.SaveAndReimport();
        }
        ImportSliced(Panel, PanelBorder, FilterMode.Point);
        ImportSliced(EventChoice, EventChoiceBorder, FilterMode.Bilinear);
        // 지도 체력 막대 테두리(434×32): 검은 3px 테두리를 보존하는 9분할입니다. 막대 폭이 240~360으로 바뀌므로 가로로 늘어납니다.
        ImportSliced(HpFrame, HpFrameBorder, FilterMode.Point);
        // 금색·회색 버튼 판(계속하기·이벤트 확인): 투명 여백을 잘라내고 모서리 계단 장식을 보존하는 9분할입니다.
        foreach (var name in ButtonPanels) ImportCropped(name, ButtonPanelBorder);
    }

    public const string HpFrame = "Status_Bar_Icon";
    private static readonly Vector4 HpFrameBorder = Vector4.one * 4f;

    // 금색 판(Panel_Gold): 일시정지 창 "계속하기". 회색 판(Panel_Gray): 이벤트 결과 "확인" 버튼. 원본은 2172×724 캔버스에 판이 가운데 일부만 차지합니다.
    public static readonly string[] ButtonPanels = { "Panel_Gold", "Panel_Gray" };
    private const float ButtonPanelCorner = 110f;
    private static readonly Vector4 ButtonPanelBorder = Vector4.one * ButtonPanelCorner;

    // 불투명 영역만 한 칸으로 잘라(Multiple 한 칸) 9분할 테두리를 줍니다. 픽셀 그림이라 Point·무압축입니다. 같은 설정이면 다시 임포트하지 않습니다.
    private static void ImportCropped(string name, Vector4 border)
    {
        string path = Folder + name + ".png";
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
        {
            Debug.LogWarning("버튼 판 이미지가 없습니다. 단색으로 표시됩니다: " + path);
            return;
        }
        var source = new Texture2D(2, 2);
        try
        {
            if (!source.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException("PNG를 읽지 못했습니다: " + path);
            var crop = OpaqueBounds(source);

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Multiple ||
                           importer.filterMode != FilterMode.Point || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                           !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) || importer.mipmapEnabled ||
                           !importer.alphaIsTransparency || settings.spriteMeshType != SpriteMeshType.FullRect;
            if (changed)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Multiple;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.spritePixelsPerUnit = 100f;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var rects = provider.GetSpriteRects();
            if (rects.Length == 1 && rects[0].name == name && rects[0].rect == crop && rects[0].border == border) return;
            provider.SetSpriteRects(new[]
            {
                new SpriteRect
                {
                    name = name, rect = crop, alignment = SpriteAlignment.Center, pivot = new Vector2(0.5f, 0.5f), border = border,
                    spriteID = rects.Length > 0 ? rects[0].spriteID : GUID.Generate()
                }
            });
            provider.Apply();
            importer.SaveAndReimport();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(source);
        }
    }

    // 알파 127 초과 픽셀을 감싸는 사각형(원본 픽셀 좌표, 왼쪽 아래 원점)입니다.
    private static Rect OpaqueBounds(Texture2D texture)
    {
        var pixels = texture.GetPixels32();
        int w = texture.width, h = texture.height, minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (pixels[y * w + x].a > 127)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        return maxX < 0 ? new Rect(0, 0, w, h) : new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    // 9분할 단일 스프라이트(무압축·FullRect)로 맞춥니다. 같은 설정이면 다시 임포트하지 않습니다.
    private static void ImportSliced(string name, Vector4 border, FilterMode filter)
    {
        string path = Folder + name + ".png";
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
        {
            Debug.LogWarning("9분할 이미지가 없습니다. 단색으로 표시됩니다: " + path);
            return;
        }
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                       importer.filterMode != filter || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                       !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) || importer.mipmapEnabled ||
                       !importer.alphaIsTransparency || importer.spriteBorder != border ||
                       settings.spriteMeshType != SpriteMeshType.FullRect;
        if (!changed) return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = filter;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.spriteBorder = border;
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }

    private static bool ApplySettings(TextureImporter importer, int maxSize)
    {
        bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Multiple ||
                       importer.mipmapEnabled || !importer.alphaIsTransparency || importer.maxTextureSize != maxSize ||
                       importer.filterMode != FilterMode.Bilinear;
        if (changed)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = maxSize;
            importer.filterMode = FilterMode.Bilinear;
        }
        // 플랫폼별 덮어쓰기가 켜져 있으면 그쪽 최대 크기도 같이 맞춥니다.
        foreach (var platform in new[] { "Android", "Standalone" })
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            if (!settings.overridden || settings.maxTextureSize == maxSize) continue;
            settings.maxTextureSize = maxSize;
            importer.SetPlatformTextureSettings(settings);
            changed = true;
        }
        return changed;
    }

    // 원본 PNG(원본 픽셀 좌표, 왼쪽 아래 원점)를 가로 columns칸으로 나눠, 칸마다 불투명 영역 둘레의 정사각형으로 자릅니다.
    // 여러 칸이면 모두 같은 크기(가장 큰 그림 기준)라 바꿔 끼워도 크기가 튀지 않습니다. 한 칸이면 스프라이트 이름은 파일 이름입니다.
    private static bool ApplyCells(TextureImporter importer, string name, string path, int columns)
    {
        var source = new Texture2D(2, 2);
        try
        {
            if (!source.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException("PNG를 읽지 못했습니다: " + path);
            var cells = SquareCells(source, columns);

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var rects = provider.GetSpriteRects();
            bool same = rects.Length == columns;
            for (int i = 0; same && i < columns; i++)
                same = rects[i].name == CellName(name, i, columns) && rects[i].rect == cells[i] && rects[i].alignment == SpriteAlignment.Center;
            if (same) return false;

            var sprites = new SpriteRect[columns];
            for (int i = 0; i < columns; i++)
                sprites[i] = new SpriteRect
                {
                    name = CellName(name, i, columns),
                    rect = cells[i],
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    border = Vector4.zero,
                    spriteID = i < rects.Length ? rects[i].spriteID : GUID.Generate()
                };
            provider.SetSpriteRects(sprites);
            provider.Apply();
            return true;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(source);
        }
    }

    private static string CellName(string name, int index, int columns) => columns == 1 ? name : name + "_" + index;

    private static Rect[] SquareCells(Texture2D texture, int columns)
    {
        var pixels = texture.GetPixels32();
        int w = texture.width, h = texture.height, columnWidth = w / columns;
        var bounds = new RectInt[columns];
        int largest = 0;
        for (int c = 0; c < columns; c++)
        {
            int from = c * columnWidth, to = c == columns - 1 ? w : from + columnWidth;
            int minX = to, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = from; x < to; x++)
                    if (pixels[y * w + x].a > 127)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
            bounds[c] = maxX < 0 ? new RectInt(from, 0, to - from, h) : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            largest = Mathf.Max(largest, bounds[c].width, bounds[c].height);
        }

        float side = Mathf.Min(Mathf.Ceil(largest * Margin), Mathf.Min(columnWidth, h));
        var cells = new Rect[columns];
        for (int c = 0; c < columns; c++)
        {
            float cx = bounds[c].x + bounds[c].width / 2f, cy = bounds[c].y + bounds[c].height / 2f;
            float x0 = Mathf.Clamp(Mathf.Round(cx - side / 2f), c * columnWidth, (c + 1) * columnWidth - side);
            float y0 = Mathf.Clamp(Mathf.Round(cy - side / 2f), 0f, h - side);
            cells[c] = new Rect(x0, y0, side, side);
        }
        return cells;
    }
}
