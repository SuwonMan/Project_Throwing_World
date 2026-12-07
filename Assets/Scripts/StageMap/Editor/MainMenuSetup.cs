using System;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// 빌드 메인 화면과 공통 팝업을 구성합니다. 다시 실행하면 참조만 다시 연결하고,
/// 배치 값은 오브젝트를 새로 만들 때만 적용하므로 에디터에서 조정한 값은 유지됩니다.
/// </summary>
public static class MainMenuSetup
{
    public const string ArtFolder = "Assets/Art/MainMenu/";
    public const string PopupPath = "Assets/Prefabs/MainMenuPopup.prefab";

    // 배치 기준값은 1672×941 시안 원본에서 잰 픽셀 경계(좌상단 원점)입니다.
    private const float MenuScale = 1920f / 1672f;
    private const float MenuOffsetY = (941f * MenuScale - 1080f) / 2f;
    private static readonly Rect LogoSource = Rect.MinMaxRect(900, 137, 1556, 323);
    private static readonly Rect NewGameSource = Rect.MinMaxRect(1210, 351, 1556, 429);
    private static readonly Rect ResumeSource = Rect.MinMaxRect(1210, 454, 1556, 531);
    // 설정 버튼(2026-12-04 추가)은 이어하기와 종료 사이에 같은 간격으로 놓고, 종료를 한 칸 아래로 옮깁니다.
    private static readonly Rect SettingsSource = Rect.MinMaxRect(1210, 554, 1556, 631);
    private static readonly Rect QuitSource = Rect.MinMaxRect(1210, 654, 1556, 731);

    // 팝업 기준값은 1837×856 원본의 픽셀 경계이며, 나무판 너비를 기준 화면의 70%로 환산합니다.
    private static readonly Rect BoardSource = Rect.MinMaxRect(56, 22, 1782, 814);
    private const float PopupWidth = 1920f * 0.7f;
    private static readonly Rect BodySource = Rect.MinMaxRect(170, 212, 1670, 516);
    private static readonly Rect LeftSource = Rect.MinMaxRect(239, 541, 883, 716);
    private static readonly Rect RightSource = Rect.MinMaxRect(954, 541, 1599, 716);

    private static readonly Color32 TextColor = new(62, 27, 18, 255);

    [MenuItem("Tools/Throwing World/Configure Build Main Menu")]
    public static void Configure()
    {
        string path = RunScenes.BuildFolder + RunScenes.Build.Main + ".unity";
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.isLoaded;
        if (openedHere)
        {
            bool replaceUntitled = string.IsNullOrEmpty(previous.path) && !previous.isDirty;
            scene = EditorSceneManager.OpenScene(path, replaceUntitled ? OpenSceneMode.Single : OpenSceneMode.Additive);
            if (replaceUntitled) openedHere = false;
        }
        SceneManager.SetActiveScene(scene);
        try
        {
            ConfigureActiveScene();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Build main menu configured.");
    }

    [MenuItem("Tools/Throwing World/Apply Landscape Orientation")]
    public static void ApplyLandscapeOrientation()
    {
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        // PlayerSettings API만으로는 배치 실행에서 파일에 저장되지 않을 수 있습니다.
        foreach (var settings in AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset"))
            EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("Landscape-only orientation applied.");
    }

    /// <summary>열려 있는 BuildRun 씬의 임시 런 메뉴를 메인 화면으로 바꿉니다.</summary>
    public static void ConfigureActiveScene()
    {
        ImportArt();
        var popup = ConfigurePopup();
        var view = FindInScene<BuildMainView>() ?? MigrateTemporaryMenu();
        var root = view.gameObject;

        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        // 어떤 가로 비율에서도 기준 화면의 구성이 잘리지 않습니다.
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var background = Child(root.transform, "Background", out _, typeof(Image), typeof(AspectRatioFitter));
        var backgroundSprite = LoadSprite("Background");
        background.GetComponent<Image>().sprite = backgroundSprite;
        var fitter = background.GetComponent<AspectRatioFitter>();
        // 모드가 None이면 비율을 현재 크기로 덮어쓰므로 모드를 먼저 정합니다.
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = backgroundSprite.rect.width / backgroundSprite.rect.height;
        background.SetAsFirstSibling();

        var safeArea = Child(root.transform, "SafeArea", out bool createdSafeArea, typeof(SafeAreaFitter));
        if (createdSafeArea) Stretch(safeArea);

        var logo = Child(safeArea, "Logo", out bool createdLogo, typeof(Image));
        if (createdLogo) PlaceMenu(logo, LogoSource);
        var logoImage = logo.GetComponent<Image>();
        logoImage.sprite = LoadSprite("Logo");
        logoImage.raycastTarget = false;

        var data = new SerializedObject(view);
        data.FindProperty("newGameButton").objectReferenceValue =
            MenuButton(safeArea, "New Game", "ButtonNewGame", NewGameSource);
        data.FindProperty("resumeButton").objectReferenceValue =
            MenuButton(safeArea, "Continue", "ButtonResume", ResumeSource);
        data.FindProperty("settingsButton").objectReferenceValue =
            MenuButton(safeArea, "Settings", "ButtonSettings", SettingsSource, out bool createdSettings);
        // 설정 버튼을 처음 만드는 실행에서만 종료를 아래로 옮겨, 에디터에서 조정한 배치는 다시 덮어쓰지 않습니다.
        data.FindProperty("quitButton").objectReferenceValue =
            MenuButton(safeArea, "Quit", "ButtonQuit", QuitSource, out _, createdSettings);
        data.FindProperty("popupPrefab").objectReferenceValue = popup;
        data.ApplyModifiedPropertiesWithoutUndo();

        var bridge = root.GetComponent<RunStageBridge>();
        if (bridge == null) bridge = root.AddComponent<RunStageBridge>();
        var binding = new SerializedObject(bridge);
        var map = binding.FindProperty("fallbackMap");
        if (map.objectReferenceValue == null)
            map.objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/StageMap/FallbackMap_D2.csv");
        binding.ApplyModifiedPropertiesWithoutUndo();

        var events = FindInScene<EventSystem>();
        if (events == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        else if (events.GetComponent<InputSystemUIInputModule>() == null)
            events.gameObject.AddComponent<InputSystemUIInputModule>();

        EditorSceneManager.MarkSceneDirty(root.scene);
    }

    // 임시 메뉴(RunTestView)의 설정을 새 뷰로 옮기고 임시 버튼을 제거합니다.
    private static BuildMainView MigrateTemporaryMenu()
    {
        var old = FindInScene<RunTestView>();
        if (old == null) throw new InvalidOperationException("BuildRun needs a RunTestView or a BuildMainView.");
        var root = old.gameObject;
        var source = new SerializedObject(old);
        string[] fields = { "catalog", "goldCatalog", "hero", "loadout", "prototypePanel" };
        var references = Array.ConvertAll(fields, field => source.FindProperty(field).objectReferenceValue);
        int subSlots = source.FindProperty("subSlots").intValue;

        Object.DestroyImmediate(old);
        for (int i = root.transform.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        root.name = "Main Menu";

        var view = root.AddComponent<BuildMainView>();
        var target = new SerializedObject(view);
        for (int i = 0; i < fields.Length; i++)
            target.FindProperty(fields[i]).objectReferenceValue = references[i];
        target.FindProperty("subSlots").intValue = subSlots;
        target.ApplyModifiedPropertiesWithoutUndo();
        return view;
    }

    private static MainMenuPopup ConfigurePopup()
    {
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath) != null;
        var root = exists ? PrefabUtility.LoadPrefabContents(PopupPath)
            : new GameObject("MainMenuPopup", typeof(RectTransform), typeof(Image), typeof(MainMenuPopup));
        try
        {
            if (!exists)
            {
                Stretch((RectTransform)root.transform);
                // 화면 전체를 덮어 팝업 뒤의 메인 버튼 입력을 막습니다.
                root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
            }

            var safeArea = Child(root.transform, "SafeArea", out bool createdSafeArea, typeof(SafeAreaFitter));
            if (createdSafeArea) Stretch(safeArea);

            float scale = PopupWidth / BoardSource.width;
            var board = Child(safeArea, "Board", out bool createdBoard, typeof(Image));
            if (createdBoard) Center(board, Vector2.zero, BoardSource.size * scale);
            board.GetComponent<Image>().sprite = LoadSprite("PopupBoard");

            // PF스타더스트는 같은 크기에서 글자가 작게 그려져 시안보다 큰 값을 씁니다.
            var body = Label(board, "Body", 108, out bool createdBody);
            if (createdBody) PlaceOnBoard(body.rectTransform, BodySource, scale);

            var left = PopupButton(board, "PopupLeft", "PopupButtonLeft", LeftSource, scale, out var leftLabel);
            var right = PopupButton(board, "PopupRight", "PopupButtonRight", RightSource, scale, out var rightLabel);

            var data = new SerializedObject(root.GetComponent<MainMenuPopup>());
            data.FindProperty("body").objectReferenceValue = body;
            data.FindProperty("leftButton").objectReferenceValue = left;
            data.FindProperty("rightButton").objectReferenceValue = right;
            data.FindProperty("leftLabel").objectReferenceValue = leftLabel;
            data.FindProperty("rightLabel").objectReferenceValue = rightLabel;
            data.ApplyModifiedPropertiesWithoutUndo();

            if (!PrefabUtility.SaveAsPrefabAsset(root, PopupPath))
                throw new InvalidOperationException("Could not save " + PopupPath);
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath).GetComponent<MainMenuPopup>();
    }

    private static PointerOnlyButton MenuButton(Transform parent, string name, string sprite, Rect source) =>
        MenuButton(parent, name, sprite, source, out _);

    private static PointerOnlyButton MenuButton(Transform parent, string name, string sprite, Rect source,
        out bool created, bool replace = false)
    {
        var rect = Child(parent, name, out created, typeof(Image), typeof(PointerOnlyButton));
        if (created || replace) PlaceMenu(rect, source);
        return SetUpButton(rect, sprite);
    }

    private static PointerOnlyButton PopupButton(Transform board, string name, string sprite, Rect source,
        float scale, out Text label)
    {
        var rect = Child(board, name, out bool created, typeof(Image), typeof(PointerOnlyButton));
        if (created) PlaceOnBoard(rect, source, scale);
        label = Label(rect, "Label", 104, out bool createdLabel);
        if (createdLabel)
        {
            Stretch(label.rectTransform);
            // 아래쪽 그림자 띠를 뺀 버튼 면의 가운데에 맞춥니다.
            label.rectTransform.offsetMin = new Vector2(24f, 14f);
            label.rectTransform.offsetMax = new Vector2(-24f, -6f);
        }
        return SetUpButton(rect, sprite);
    }

    private static PointerOnlyButton SetUpButton(RectTransform rect, string sprite)
    {
        var image = rect.GetComponent<Image>();
        image.sprite = LoadSprite(sprite);
        var button = rect.GetComponent<PointerOnlyButton>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        return button;
    }

    private static Text Label(Transform parent, string name, int size, out bool created)
    {
        var rect = Child(parent, name, out created, typeof(Text));
        var text = rect.GetComponent<Text>();
        if (created)
        {
            text.alignment = TextAnchor.MiddleCenter;
            text.color = TextColor;
            text.fontSize = size;
            text.raycastTarget = false;
            // 긴 본문은 영역 안에서 줄바꿈하고 글자를 줄입니다.
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 24;
            text.resizeTextMaxSize = size;
        }
        text.font = GameFont.Current ?? throw new InvalidOperationException("Missing the project game font.");
        return text;
    }

    private static RectTransform Child(Transform parent, string name, out bool created, params Type[] components)
    {
        var child = parent.Find(name);
        created = child == null;
        if (!created) return (RectTransform)child;
        var types = new Type[components.Length + 1];
        types[0] = typeof(RectTransform);
        components.CopyTo(types, 1);
        var rect = (RectTransform)new GameObject(name, types).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Center(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // 로고와 메뉴는 Safe Area의 오른쪽 가운데를 기준으로 시안의 여백을 유지합니다.
    private static void PlaceMenu(RectTransform rect, Rect source)
    {
        var center = source.center * MenuScale;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(center.x - 1920f, 540f - (center.y - MenuOffsetY));
        rect.sizeDelta = source.size * MenuScale;
    }

    private static void PlaceOnBoard(RectTransform rect, Rect source, float scale)
    {
        var offset = (source.center - BoardSource.center) * scale;
        Center(rect, new Vector2(offset.x, -offset.y), source.size * scale);
    }

    private static Sprite LoadSprite(string name) =>
        AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + name + ".png") ??
        throw new InvalidOperationException($"Missing main menu art: {ArtFolder}{name}.png");

    // 정식 레이어를 같은 파일 이름으로 덮어써도 GUID와 이 설정이 유지됩니다.
    private static void ImportArt()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArtFolder.TrimEnd('/') }))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single &&
                !importer.mipmapEnabled && importer.alphaIsTransparency && importer.npotScale == TextureImporterNPOTScale.None &&
                importer.wrapMode == TextureWrapMode.Clamp &&
                importer.textureCompression == TextureImporterCompression.Uncompressed) continue;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }

    private static T FindInScene<T>() where T : Component
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            var value = root.GetComponentInChildren<T>(true);
            if (value != null) return value;
        }
        return null;
    }
}
