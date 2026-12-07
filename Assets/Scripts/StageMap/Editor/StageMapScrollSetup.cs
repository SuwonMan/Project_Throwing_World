using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 수평 지도 씬 구성(기획서 7.2.1·7.2.7·7.2.8·7.2.10)을 두 지도 씬에 똑같이 적용합니다.
/// 구조 단계(Canvas Match, 가로 ScrollRect, Content 크기)는 항상 적용하고,
/// 3분할 양피지 단계는 리소스 세 장이 모두 있을 때만 적용합니다. 다시 실행해도 같은 결과가 됩니다.
/// </summary>
public static class StageMapScrollSetup
{
    public static readonly string[] MapScenes =
    {
        "Assets/Scenes/Tests/StageSystem_Test.unity",
        "Assets/Scenes/RunBuild/BuildRunMap.unity"
    };
    public const string ParchmentFolder = "Assets/Resources/StageMap/";
    public static readonly string[] ParchmentPieces = { "Parchment_Left", "Parchment_Center", "Parchment_Right" };
    private const string ParchmentRoot = "MapParchment";

    [MenuItem("Tools/Stage Map/Apply Horizontal Map (Both Scenes)")]
    public static void ApplyBothScenes()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before applying the map layout.");
        var sprites = PrepareParchment();
        foreach (var path in MapScenes)
            WithScene(path, true, scene => Configure(scene, sprites));
        Debug.Log(sprites == null
            ? "수평 지도 구조를 두 씬에 적용했습니다. 3분할 양피지 리소스가 없어 양피지는 건너뛰었습니다."
            : "수평 지도 구조와 3분할 양피지를 두 씬에 적용했습니다.");
        ValidateBothScenes();
    }

    /// <summary>두 지도 씬의 핵심 값을 비교합니다. 다르면 예외를 던집니다.</summary>
    [MenuItem("Tools/Stage Map/Validate Horizontal Map Scenes")]
    public static void ValidateBothScenes()
    {
        var snapshots = new List<string>();
        foreach (var path in MapScenes)
            WithScene(path, false, scene => snapshots.Add(Snapshot(scene)));
        if (snapshots[0] != snapshots[1])
            throw new InvalidOperationException("두 지도 씬 구성이 다릅니다.\n" + MapScenes[0] + "\n" + snapshots[0] + "\n" + MapScenes[1] + "\n" + snapshots[1]);
        Debug.Log("두 지도 씬 구성이 같습니다.\n" + snapshots[0]);
    }

    // 양피지 임포트 설정을 확정값으로 맞춥니다. 세 장이 모두 있을 때만 스프라이트를 돌려줍니다.
    private static Sprite[] PrepareParchment()
    {
        var sprites = new Sprite[ParchmentPieces.Length];
        for (int i = 0; i < ParchmentPieces.Length; i++)
        {
            string path = ParchmentFolder + ParchmentPieces[i] + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            {
                Debug.LogWarning("3분할 양피지 리소스가 없습니다: " + path);
                return null;
            }
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                           importer.filterMode != FilterMode.Point || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                           !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) || importer.mipmapEnabled ||
                           settings.spriteMeshType != SpriteMeshType.FullRect || !importer.alphaIsTransparency;
            if (changed)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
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
            sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprites[i] == null) throw new InvalidOperationException("양피지 스프라이트를 읽지 못했습니다: " + path);
        }
        return sprites;
    }

    private static void WithScene(string path, bool save, Action<Scene> work)
    {
        var scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (save && scene.isDirty) throw new InvalidOperationException("저장하지 않은 변경이 있는 씬입니다. 먼저 저장해 주세요: " + path);
            work(scene);
            if (save && !EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("씬을 저장하지 못했습니다: " + path);
        }
        finally
        {
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static Canvas FindMapCanvas(Scene scene)
    {
        Canvas found = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root.TryGetComponent<Canvas>(out var canvas) || canvas.transform.Find("MapScrollView") == null) continue;
            if (found != null) throw new InvalidOperationException("지도 Canvas가 둘 이상입니다: " + scene.path);
            found = canvas;
        }
        if (found == null) throw new InvalidOperationException("MapScrollView가 있는 Canvas를 찾지 못했습니다: " + scene.path);
        return found;
    }

    private static void Configure(Scene scene, Sprite[] parchment)
    {
        var canvas = FindMapCanvas(scene);
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) throw new InvalidOperationException("지도 Canvas에 CanvasScaler가 없습니다: " + scene.path);
        Undo.RecordObject(scaler, "Horizontal map scaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;

        // 지도 영역은 상단 HUD 높이를 뺀 나머지 전체입니다.
        var view = (RectTransform)canvas.transform.Find("MapScrollView");
        Undo.RecordObject(view, "Horizontal map view");
        view.anchorMin = Vector2.zero;
        view.anchorMax = Vector2.one;
        view.offsetMin = Vector2.zero;
        view.offsetMax = new Vector2(0, -StageMapLayout.HudHeight);

        var scroll = view.GetComponent<ScrollRect>();
        if (scroll == null || scroll.content == null || scroll.viewport == null)
            throw new InvalidOperationException("MapScrollView의 ScrollRect·Viewport·Content 연결이 없습니다: " + scene.path);
        Undo.RecordObject(scroll, "Horizontal map scroll");
        foreach (var bar in new[] { scroll.horizontalScrollbar, scroll.verticalScrollbar })
            if (bar != null) { Undo.RecordObject(bar.gameObject, "Hide map scrollbar"); bar.gameObject.SetActive(false); }
        scroll.horizontalScrollbar = null;
        scroll.verticalScrollbar = null;
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;

        var content = scroll.content;
        if (content.TryGetComponent<AspectRatioFitter>(out var fitter)) Undo.DestroyObjectImmediate(fitter);
        Undo.RecordObject(content, "Horizontal map content");
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(0, 1);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(StageMapLayout.ContentWidth(0f), StageMapLayout.ContentHeight);

        // 보스 노드 크기는 기획 확정값 130입니다(씬에 직렬화된 이전 값 200을 덮어씁니다).
        var generator = content.GetComponent<NodeMapStartGenerator>();
        if (generator == null) throw new InvalidOperationException("Content에 NodeMapStartGenerator가 없습니다: " + scene.path);
        var settings = new SerializedObject(generator);
        var bossSize = settings.FindProperty("_bossNodeSize");
        if (!Mathf.Approximately(bossSize.floatValue, StageMapLayout.BossNodeSize))
        {
            bossSize.floatValue = StageMapLayout.BossNodeSize;
            settings.ApplyModifiedProperties();
        }

        ConfigureParchment(content, parchment);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    private static void ConfigureParchment(RectTransform content, Sprite[] pieces)
    {
        var root = content.Find(ParchmentRoot) as RectTransform;
        if (root == null)
        {
            if (pieces == null) return;
            var created = new GameObject(ParchmentRoot, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(created, "Create parchment");
            created.layer = content.gameObject.layer;
            Undo.SetTransformParent(created.transform, content, "Parent parchment");
            root = (RectTransform)created.transform;
        }
        Undo.RecordObject(root, "Fit parchment");
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        root.localScale = Vector3.one;
        root.SetAsFirstSibling();

        // 세로 지도용 단일 양피지는 끕니다(구조를 지우지 않아 되돌릴 수 있습니다).
        if (root.TryGetComponent<Image>(out var old) && old.enabled) { Undo.RecordObject(old, "Disable vertical parchment"); old.enabled = false; }
        var oldRaw = root.Find("ParchmentTexture");
        if (oldRaw != null && oldRaw.gameObject.activeSelf) { Undo.RecordObject(oldRaw.gameObject, "Disable vertical parchment"); oldRaw.gameObject.SetActive(false); }
        if (pieces == null) return;

        float edge = StageMapLayout.ParchmentEdgeWidth;
        Piece(root, pieces[0], new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(edge, 0), Vector2.zero, Vector2.zero, Image.Type.Simple);
        Piece(root, pieces[1], Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(edge, 0), new Vector2(-edge, 0), Image.Type.Tiled);
        Piece(root, pieces[2], new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(edge, 0), Vector2.zero, Vector2.zero, Image.Type.Simple);
    }

    private static void Piece(RectTransform root, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 size, Vector2 offsetMin, Vector2 offsetMax, Image.Type type)
    {
        var rect = root.Find(sprite.name) as RectTransform;
        if (rect == null)
        {
            var created = new GameObject(sprite.name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(created, "Create parchment piece");
            created.layer = root.gameObject.layer;
            Undo.SetTransformParent(created.transform, root, "Parent parchment piece");
            rect = (RectTransform)created.transform;
        }
        Undo.RecordObject(rect, "Fit parchment piece");
        rect.localScale = Vector3.one;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        if (anchorMin.x == anchorMax.x)
        {
            rect.sizeDelta = new Vector2(size.x, 0);
            rect.anchoredPosition = Vector2.zero;
        }
        else
        {
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
        var image = rect.GetComponent<Image>();
        if (image == null) image = Undo.AddComponent<Image>(rect.gameObject);
        else Undo.RecordObject(image, "Set parchment piece");
        image.enabled = true;
        image.sprite = sprite;
        image.type = type;
        image.color = Color.white;
        image.preserveAspect = false;
        image.raycastTarget = false;
        image.pixelsPerUnitMultiplier = 1f;
    }

    // 두 씬 비교용 요약입니다. 오브젝트 ID처럼 씬마다 다른 값은 넣지 않습니다.
    private static string Snapshot(Scene scene)
    {
        var canvas = FindMapCanvas(scene);
        var scaler = canvas.GetComponent<CanvasScaler>();
        var view = (RectTransform)canvas.transform.Find("MapScrollView");
        var scroll = view.GetComponent<ScrollRect>();
        var content = scroll.content;
        var lines = new List<string>
        {
            $"scaler={scaler.uiScaleMode},{scaler.referenceResolution},{scaler.screenMatchMode},{scaler.matchWidthOrHeight}",
            $"view={view.anchorMin},{view.anchorMax},{view.offsetMin},{view.offsetMax}",
            $"scroll=h{scroll.horizontal},v{scroll.vertical},{scroll.movementType},inertia{scroll.inertia},{scroll.decelerationRate},{scroll.scrollSensitivity}",
            $"content={content.name},{content.anchorMin},{content.pivot},{content.sizeDelta},fitter{content.GetComponent<AspectRatioFitter>() != null}",
            $"bossNode={(content.TryGetComponent<NodeMapStartGenerator>(out var generator) ? new SerializedObject(generator).FindProperty("_bossNodeSize").floatValue.ToString() : "none")}"
        };
        var root = content.Find(ParchmentRoot);
        if (root != null)
        {
            var old = root.GetComponent<Image>();
            lines.Add($"parchment=index{root.GetSiblingIndex()},oldImage{(old != null && old.enabled)}");
            foreach (var name in ParchmentPieces)
            {
                var piece = root.Find(name) as RectTransform;
                var image = piece != null ? piece.GetComponent<Image>() : null;
                lines.Add(piece == null ? name + "=none"
                    : $"{name}={piece.anchorMin},{piece.anchorMax},{piece.offsetMin},{piece.offsetMax},{(image != null ? image.type + "," + (image.sprite != null ? image.sprite.name : "null") + ",raycast" + image.raycastTarget : "noImage")}");
            }
        }
        return string.Join("\n", lines);
    }
}
