using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Editor
{
    public static class MapGoldSetup
    {
        private const string FontPath = "Assets/Fonts/NotoSansKR-Battle.ttf";

        [MenuItem("Tools/Throwing World/Install Map Gold HUD")]
        public static void Install()
        {
            string path = RunTestSceneSetup.StageTestScenePath;
            var scene = SceneManager.GetSceneByPath(path);
            bool openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException("Save the map scene before installing its gold label.");
                Configure(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save " + path);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Configure(Scene scene)
        {
            Canvas canvas = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<Canvas>(out var candidate) ||
                    candidate.transform.Find("MapScrollView") == null) continue;
                canvas = candidate;
                break;
            }
            if (canvas == null) throw new InvalidOperationException("The stage map Canvas was not found.");
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null || !font.HasCharacter('골') || !font.HasCharacter('드'))
                throw new InvalidOperationException("The map gold label needs the project's Korean font.");

            var existing = canvas.transform.Find("Run Gold");
            var label = existing != null ? existing.gameObject : new GameObject("Run Gold", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            label.transform.SetAsLastSibling();
            var text = label.GetComponent<Text>() ?? label.AddComponent<Text>();
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(24, -24);
            rect.sizeDelta = new Vector2(260, 48);
            text.font = font;
            text.fontSize = 32;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = new Color32(47, 34, 22, 255);
            text.text = "골드 —";
            text.raycastTarget = false;
            var outline = label.GetComponent<Outline>() ?? label.AddComponent<Outline>();
            outline.effectColor = new Color32(255, 242, 211, 255);
            outline.effectDistance = new Vector2(1, -1);
            if (label.GetComponent<MapGoldView>() == null) label.AddComponent<MapGoldView>();
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }
}
