using System;
using System.IO;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// 계층 클리어 씬(테스트 RunIntermission, 빌드 BuildRunIntermission)을 구성합니다(2026-12-04).
/// 검은 바탕과 연출용 그림(RunClearBackdrop)을 패널 뒤에 두고, 안내 문구와 두 버튼은 프리팹 기본 배치(가운데)로 되돌립니다.
/// 버튼은 금색 판(진입)과 회색 판(메인으로)을 입히며, 패널 전체를 덮던 어두운 바탕은 투명하게 해 검은 화면이 보이게 합니다.
/// 패널은 다른 씬과 공유하는 프리팹이므로 프리팹은 건드리지 않고 이 두 씬의 인스턴스 값만 바꿉니다.
/// 다시 실행해도 같은 결과이며, 이미 같은 값이면 씬을 저장하지 않습니다. 튜토리얼 씬은 대상이 아닙니다.
/// </summary>
public static class RunClearSceneSetup
{
    private const string GoldPath = "Assets/Resources/StageMap/Panel_Gold.png";
    private const string GrayPath = "Assets/Resources/StageMap/Panel_Gray.png";
    private const string BackdropName = "Clear Backdrop";
    private const int BackdropSortingOrder = 100; // 패널 캔버스(150)보다 뒤입니다.

    private static readonly Vector2 ReferenceSize = new Vector2(1920f, 1080f);

    private static string[] ScenePaths => new[]
    {
        RunScenes.TestPath(RunScenes.Test.Intermission),
        RunScenes.BuildFolder + RunScenes.Build.Intermission + ".unity"
    };

    [MenuItem("Tools/Throwing World/Configure Run Clear Scenes")]
    public static void Configure()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var gold = LoadSprite(GoldPath);
        var gray = LoadSprite(GrayPath);
        foreach (string path in ScenePaths) Edit(path, gold, gray);
        AssetDatabase.SaveAssets();
        Debug.Log("Run clear scenes configured.");
    }

    private static void Edit(string path, Sprite gold, Sprite gray)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Run clear scene is missing.", path);
        var scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (ConfigureScene(scene, gold, gray) && !EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save " + path);
        }
        finally
        {
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static bool ConfigureScene(Scene scene, Sprite gold, Sprite gray)
    {
        var panel = RunPrototypePanel.Find(scene) ?? throw new InvalidOperationException(scene.name + " needs its run panel.");
        var root = (RectTransform)panel.transform;
        bool changed = false;

        var background = panel.GetComponent<Image>();
        if (background.color.a != 0f)
        {
            var color = background.color;
            color.a = 0f;
            background.color = color;
            Record(background);
            changed = true;
        }

        // 이전 실행에서 옮겼던 문구·버튼 배치와 글씨 설정은 프리팹 기본값(가운데 배치)으로 되돌립니다.
        var message = root.Find("Run Message");
        changed |= RevertToPrefab(message.GetComponent<RectTransform>());
        changed |= RevertToPrefab(message.GetComponent<Text>());
        var outline = message.GetComponent<Outline>();
        if (outline != null)
        {
            if (PrefabUtility.IsAddedComponentOverride(outline)) PrefabUtility.RevertAddedComponent(outline, InteractionMode.AutomatedAction);
            else Object.DestroyImmediate(outline, true);
            changed = true;
        }

        changed |= SkinButton(root.Find("Next"), gold);
        changed |= SkinButton(root.Find("Secondary"), gray);
        changed |= EnsureBackdrop(scene);
        if (changed) EditorSceneManager.MarkSceneDirty(scene);
        return changed;
    }

    private static bool SkinButton(Transform button, Sprite sprite)
    {
        var rect = (RectTransform)button;
        bool changed = RevertToPrefab(rect);
        var image = button.GetComponent<Image>();
        // 기준 해상도에서 버튼이 차지하는 크기로 9분할 비율을 정합니다(이벤트 버튼과 같은 방식).
        var size = new Vector2(ReferenceSize.x * (rect.anchorMax.x - rect.anchorMin.x),
            ReferenceSize.y * (rect.anchorMax.y - rect.anchorMin.y)) + rect.sizeDelta;
        float multiplier = Mathf.Max(sprite.rect.width / size.x, sprite.rect.height / size.y);
        if (image.sprite != sprite || image.type != Image.Type.Sliced || image.color != Color.white ||
            !Mathf.Approximately(image.pixelsPerUnitMultiplier, multiplier))
        {
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = multiplier;
            Record(image);
            changed = true;
        }
        return changed;
    }

    // 프리팹 인스턴스에 덮어쓴 값이 있으면 프리팹 기본값으로 되돌립니다. 덮어쓴 값이 없으면 아무것도 하지 않습니다.
    private static bool RevertToPrefab(Component component)
    {
        if (!PrefabUtility.IsPartOfPrefabInstance(component)) return false;
        var instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(component.gameObject);
        var modifications = PrefabUtility.GetObjectOverrides(instanceRoot, false)
            .Where(entry => entry.instanceObject == component).ToArray();
        if (modifications.Length == 0) return false;
        PrefabUtility.RevertObjectOverride(component, InteractionMode.AutomatedAction);
        return true;
    }

    private static bool EnsureBackdrop(Scene scene)
    {
        var existing = scene.GetRootGameObjects().FirstOrDefault(root => root.name == BackdropName);
        bool created = existing == null;
        var go = existing;
        if (created)
        {
            go = new GameObject(BackdropName, typeof(Canvas), typeof(CanvasScaler), typeof(RunClearBackdrop));
            SceneManager.MoveGameObjectToScene(go, scene);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = BackdropSortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceSize;
            scaler.matchWidthOrHeight = 0.5f;

            var child = new GameObject("Image", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            child.transform.SetParent(go.transform, false);
            var childImage = child.GetComponent<Image>();
            childImage.raycastTarget = false;
            childImage.color = new Color(1f, 1f, 1f, 0f); // 그림이 정해지기 전에는 보이지 않습니다.
            // 모드를 먼저 정해야 비율이 현재 크기로 덮어써지지 않습니다. 비율은 그림이 정해지면 RunClearBackdrop이 맞춥니다.
            child.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        }

        // 연출 전후의 검은 화면입니다. 그림은 이 위에서 나타났다 사라집니다. 이전 실행으로 만든 오브젝트에도 한 번만 더합니다.
        bool blackAdded = false;
        if (go.transform.Find("Black") == null)
        {
            var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(go.transform, false);
            black.transform.SetAsFirstSibling();
            var blackRect = (RectTransform)black.transform;
            blackRect.anchorMin = Vector2.zero;
            blackRect.anchorMax = Vector2.one;
            blackRect.offsetMin = blackRect.offsetMax = Vector2.zero;
            var blackImage = black.GetComponent<Image>();
            blackImage.color = Color.black;
            blackImage.raycastTarget = false;
            blackAdded = true;
        }

        var image = go.transform.Find("Image");
        var data = new SerializedObject(go.GetComponent<RunClearBackdrop>());
        data.FindProperty("image").objectReferenceValue = image.GetComponent<Image>();
        data.FindProperty("fitter").objectReferenceValue = image.GetComponent<AspectRatioFitter>();
        bool linked = data.ApplyModifiedPropertiesWithoutUndo();
        return created || blackAdded || linked;
    }

    private static Sprite LoadSprite(string path) =>
        AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault() ??
        throw new InvalidOperationException($"Missing sprite: {path}. Run Tools/Stage Map/Import HUD Images first.");

    private static void Record(Object target)
    {
        if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        EditorUtility.SetDirty(target);
    }
}
