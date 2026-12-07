using System;
using System.Linq;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class RunIntegrationSceneSetup
{
    private const string PanelPath = "Assets/Prefabs/RunPrototypePanel.prefab";

    [MenuItem("Tools/Throwing World/Configure Run Integration Scenes")]
    public static void Create()
    {
        var active = SceneManager.GetActiveScene();
        if (Application.isBatchMode && string.IsNullOrEmpty(active.path) && !active.isDirty)
            EditorSceneManager.OpenScene(RunTestSceneSetup.ScenesFolder + "SampleScene.unity");
        RunTestSceneSetup.Create();
        RunTestSceneSetup.CreateContentScenes();
        var panel = MakePanel();
        ConfigureRewardPanelFont();
        EditScene(RunScenes.TestPath(RunScenes.Test.Lobby), () => ConfigureLobby(panel));
        EditScene(RunScenes.TestPath(RunScenes.Test.Intermission), () => ConfigureScreen(panel));
        EditScene(RunScenes.TestPath(RunScenes.Test.Main), () => ConfigureScreen(panel, "RunTest"));

        if (!AssetDatabase.IsValidFolder(RunScenes.BuildFolder.TrimEnd('/')))
            AssetDatabase.CreateFolder("Assets/Scenes", "RunBuild");

        var sourceScenes = RunScenes.Test.InBuildOrder();
        var buildScenes = RunScenes.Build.InBuildOrder();
        // 빌드는 BuildRun이 메인 화면을 겸하므로 테스트의 RunMain에 대응하는 빌드 씬이 없습니다.
        // 빌드의 이벤트 씬은 이미 있는 CommonEvent이므로 복사하지 않습니다.
        var test = RunScenes.Test;
        var build = RunScenes.Build;
        var copies = new[]
        {
            (test.Lobby, build.Lobby), (test.Map, build.Map), (test.Battle, build.Battle),
            (test.Shop, build.Shop), (test.Intermission, build.Intermission)
        };
        foreach (var (testScene, buildScene) in copies)
        {
            string source = RunScenes.TestPath(testScene);
            string destination = BuildPath(buildScene);
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(destination) && !AssetDatabase.CopyAsset(source, destination))
                throw new InvalidOperationException($"Could not copy {source} to {destination}.");
        }

        EditScene(BuildPath(RunScenes.Build.Lobby), MainMenuSetup.ConfigureActiveScene);

        // Keep the existing standalone scene entries available for their own workflows.
        var retained = EditorBuildSettings.scenes.Where(scene =>
            !buildScenes.Any(name => scene.path == BuildPath(name)) &&
            !sourceScenes.Where(name => name != RunScenes.Test.Battle && name != RunScenes.Test.Map)
                .Any(name => scene.path == RunScenes.TestPath(name)) &&
            !ObsoleteRunScenes.Contains(scene.path, StringComparer.Ordinal));
        EditorBuildSettings.scenes = buildScenes.Select(name => new EditorBuildSettingsScene(BuildPath(name), true))
            .Concat(retained).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("Build run and Editor test run scenes configured.");
    }

    private static string BuildPath(string name) => RunScenes.BuildPath(name);

    private static readonly string[] ObsoleteRunScenes =
    {
        "Assets/Scenes/Tests/RunShopTest.unity",
        "Assets/Scenes/Tests/RunEventTest.unity",
        "Assets/Scenes/Tests/RunRewardTest.unity",
        // 씬 파일은 남기지만 메인 화면이 BuildRun으로 옮겨져 빌드에서 제외합니다.
        "Assets/Scenes/RunBuild/BuildRunMain.unity",
        // 씬 파일은 남기지만 빌드의 이벤트 씬이 CommonEvent로 바뀌어 제외합니다.
        "Assets/Scenes/RunBuild/BuildRunEvent.unity"
    };

    private static void EditScene(string path, Action edit)
    {
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.isLoaded;
        if (openedHere)
            scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path)
                ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            edit();
            if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Could not save " + path);
        }
        finally
        {
            if (previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static RunPrototypePanel MakePanel()
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath);
        if (existing != null) return existing.GetComponent<RunPrototypePanel>();
        var root = new GameObject("Run Prototype Panel", typeof(Canvas), typeof(CanvasScaler),
            typeof(GraphicRaycaster), typeof(Image), typeof(RunPrototypePanel));
        try
        {
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root.GetComponent<Image>().color = new Color32(20, 26, 38, 218);
            var message = Label(root.transform, "Run Message", 42, .13f, .50f, .87f, .78f);
            var next = MakeButton(root.transform, "Next", "다음", .40f, .32f, .60f, .45f);
            var secondary = MakeButton(root.transform, "Secondary", "메인으로", .40f, .16f, .60f, .29f);
            message.gameObject.SetActive(false);
            secondary.gameObject.SetActive(false);
            var serialized = new SerializedObject(root.GetComponent<RunPrototypePanel>());
            serialized.FindProperty("message").objectReferenceValue = message;
            serialized.FindProperty("next").objectReferenceValue = next;
            serialized.FindProperty("secondary").objectReferenceValue = secondary;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, PanelPath).GetComponent<RunPrototypePanel>();
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    public static void ConfigureRewardPanelFont()
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansKR-Battle.ttf");
        if (font == null || !font.HasCharacter('골'))
            throw new InvalidOperationException("The reward panel needs the project's Korean font.");
        var root = PrefabUtility.LoadPrefabContents(PanelPath);
        try
        {
            bool changed = false;
            foreach (var label in root.GetComponentsInChildren<Text>(true))
            {
                if (label.font == font) continue;
                label.font = font;
                changed = true;
            }
            if (changed && !PrefabUtility.SaveAsPrefabAsset(root, PanelPath))
                throw new InvalidOperationException("Could not save the reward panel font.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ConfigureLobby(RunPrototypePanel panel)
    {
        var view = FindInScene<RunTestView>();
        var serialized = new SerializedObject(view);
        serialized.FindProperty("mode").intValue = (int)RunMode.Test;
        var legacy = (Button)serialized.FindProperty("startRun").objectReferenceValue;
        legacy.name = "Battle Test Start";
        legacy.GetComponentInChildren<Text>().text = legacy.name;
        var status = ((Text)serialized.FindProperty("status").objectReferenceValue).rectTransform;
        status.anchorMax = new Vector2(status.anchorMax.x, .84f);
        BindLobbyButton("fullStart", "Run Start", .06f, .27f);
        BindLobbyButton("resumeRun", "Resume Run", .29f, .50f);
        BindLobbyButton("abandonRun", "Abandon Run", .52f, .73f);
        serialized.FindProperty("prototypePanel").objectReferenceValue = panel;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        var bridge = view.GetComponent<RunStageBridge>() ?? view.gameObject.AddComponent<RunStageBridge>();
        var binding = new SerializedObject(bridge);
        binding.FindProperty("fallbackMap").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/StageMap/FallbackMap_D2.csv");
        binding.ApplyModifiedPropertiesWithoutUndo();

        void BindLobbyButton(string field, string caption, float left, float right)
        {
            var property = serialized.FindProperty(field);
            if (property.objectReferenceValue == null)
                property.objectReferenceValue = MakeButton(view.transform, caption, caption, left, .87f, right, .97f);
        }
    }

    private static void ConfigureScreen(RunPrototypePanel prefab, string menuLabel = null)
    {
        if (FindInScene<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        if (FindInScene<Camera>() == null)
        {
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(20, 26, 38, 255);
        }

        var panel = FindInScene<RunPrototypePanel>();
        if (panel == null)
            panel = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, SceneManager.GetActiveScene()))
                .GetComponent<RunPrototypePanel>();
        var serialized = new SerializedObject(panel);
        serialized.FindProperty("standalone").boolValue = false;
        var button = (Button)serialized.FindProperty("next").objectReferenceValue;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (menuLabel != null)
        {
            button.GetComponentInChildren<Text>().text = menuLabel;
            if (button.onClick.GetPersistentEventCount() == 0)
                UnityEventTools.AddPersistentListener(button.onClick, panel.OpenRunTest);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button.GetComponentInChildren<Text>());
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

    private static Button MakeButton(Transform parent, string name, string caption, float x1, float y1, float x2, float y2)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x1, y1, x2, y2);
        var image = go.GetComponent<Image>();
        image.color = new Color32(65, 101, 133, 255);
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        Label(go.transform, "Label", 36, 0, 0, 1, 1).text = caption;
        return button;
    }

    private static Text Label(Transform parent, string name, int size, float x1, float y1, float x2, float y2)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        Place(text.rectTransform, x1, y1, x2, y2);
        text.raycastTarget = false;
        text.alignment = TextAnchor.MiddleCenter;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        return text;
    }

    private static void Place(RectTransform rect, float x1, float y1, float x2, float y2)
    {
        rect.anchorMin = new Vector2(x1, y1);
        rect.anchorMax = new Vector2(x2, y2);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
