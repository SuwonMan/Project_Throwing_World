using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class StageMapScrollSetup
{
    [MenuItem("Tools/Stage Map/Apply Parchment Scroll")]
    private static void Apply()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != "Assets/Scenes/Tests/StageSystem_Test.unity")
        {
            Debug.LogWarning("Open StageSystem_Test in Edit Mode first.");
            return;
        }

        var prefabPath = AssetDatabase.GUIDToAssetPath("54b187319d77dc34293b36a74d4a915e");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Canvas canvas = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var candidate in root.GetComponentsInChildren<Canvas>(true))
            {
                if (!candidate.isRootCanvas) continue;
                if (canvas != null)
                {
                    Debug.LogWarning("Multiple root canvases in StageSystem_Test. Select the map Canvas and run again.");
                    canvas = Selection.activeGameObject?.GetComponentInParent<Canvas>()?.rootCanvas;
                    if (canvas == null || canvas.gameObject.scene != scene) return;
                    goto FoundCanvas;
                }
                canvas = candidate;
            }
        }
        FoundCanvas:
        if (canvas == null) { Debug.LogWarning("StageSystem_Test has no Canvas."); return; }
        var texturePath = AssetDatabase.GUIDToAssetPath("a14dbaa3cebad8145976977a0d81e1b6");
        if (string.IsNullOrEmpty(texturePath)) texturePath = "Assets/04.Sprites/지도 양피지.png";
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null) { Debug.LogWarning("Parchment PNG missing: " + texturePath); return; }
        var generator = canvas.GetComponent<NodeMapStartGenerator>();
        var existingView = canvas.transform.Find("MapScrollView") ?? canvas.transform.Find("Scroll View");
        var installed = existingView?.Find("Viewport/Content")?.GetComponent<NodeMapStartGenerator>();
        var source = installed != null ? installed : generator;
        var prefabRef = source == null ? null : new SerializedObject(source).FindProperty("_nodePrefab")?.objectReferenceValue;
        if (prefabRef == null) prefabRef = prefab == null ? null : prefab.GetComponent<RectTransform>();
        if (prefabRef == null) { Debug.LogWarning("MapNode prefab or RectTransform missing: " + prefabPath); return; }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply parchment scroll");
        var view = EnsureRect(existingView == null ? "MapScrollView" : existingView.name, canvas.transform);
        Stretch(view);
        var scroll = Ensure<ScrollRect>(view.gameObject);
        var viewport = EnsureRect("Viewport", view);
        Stretch(viewport);
        var dragArea = Ensure<Image>(viewport.gameObject);
        dragArea.raycastTarget = true;
        dragArea.color = Color.clear;
        Ensure<RectMask2D>(viewport.gameObject);

        var content = EnsureRect("Content", viewport);
        content.anchorMin = Vector2.zero;
        content.anchorMax = Vector2.right;
        content.pivot = new Vector2(0.5f, 0f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        var ratio = Ensure<AspectRatioFitter>(content.gameObject);
        ratio.aspectRatio = (float)texture.width / texture.height;
        ratio.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;

        var existing = (content.Find("MapParchment") ?? canvas.transform.Find("MapParchment")) as RectTransform;
        var background = existing != null ? existing : EnsureRect("MapParchment", content);
        if (existing != null && existing.parent != content)
        {
            Undo.SetTransformParent(existing, content, "Move parchment");
            Undo.RecordObject(existing, "Fit parchment");
        }
        Stretch(background);
        background.SetAsFirstSibling();
        var paper = AssetDatabase.LoadAssetAtPath<Sprite>(texturePath);
        var oldImage = background.GetComponent<Image>();
        if (oldImage != null && paper != null)
        {
            Undo.RecordObject(oldImage, "Set parchment sprite");
            oldImage.enabled = true;
            oldImage.sprite = paper;
            oldImage.color = Color.white;
            oldImage.type = Image.Type.Simple;
            oldImage.raycastTarget = false;
        }
        else
        {
            var surface = oldImage == null ? background : EnsureRect("ParchmentTexture", background);
            if (oldImage != null)
            {
                Undo.RecordObject(oldImage, "Use full parchment texture");
                oldImage.enabled = false;
                Stretch(surface);
            }
            var raw = Ensure<RawImage>(surface.gameObject);
            raw.texture = texture;
            raw.raycastTarget = false;
        }
        foreach (var bar in new[] { scroll.horizontalScrollbar, scroll.verticalScrollbar })
        {
            if (bar == null) continue;
            Undo.RecordObject(bar.gameObject, "Hide map scrollbar");
            bar.gameObject.SetActive(false);
        }
        scroll.horizontalScrollbar = null;
        scroll.verticalScrollbar = null;
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 45f;

        var moved = Ensure<NodeMapStartGenerator>(content.gameObject);
        if (generator != null && installed == null) EditorUtility.CopySerialized(generator, moved);
        var settings = new SerializedObject(moved);
        settings.FindProperty("_nodePrefab").objectReferenceValue = prefabRef;
        settings.ApplyModifiedProperties();
        moved.enabled = true;
        if (generator != null) Undo.DestroyObjectImmediate(generator);
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = view.gameObject;
        Debug.Log("Parchment scroll applied. Save the scene and press Play.");
    }

    private static T Ensure<T>(GameObject obj) where T : Component
    {
        var component = obj.GetComponent<T>();
        if (component == null) return Undo.AddComponent<T>(obj);
        Undo.RecordObject(component, "Configure map UI");
        return component;
    }

    private static RectTransform EnsureRect(string name, Transform parent)
    {
        if (parent.Find(name) is RectTransform current)
        {
            Undo.RecordObject(current, "Fit map UI");
            return current;
        }
        var obj = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(obj, "Create map UI");
        obj.layer = parent.gameObject.layer;
        Undo.SetTransformParent(obj.transform, parent, "Parent map UI");
        obj.transform.localScale = Vector3.one;
        obj.transform.localRotation = Quaternion.identity;
        obj.transform.localPosition = Vector3.zero;
        return (RectTransform)obj.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
