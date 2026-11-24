using System;
using System.Collections.Generic;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    public static class RunTestSceneSetup
    {
        public const string ScenesFolder = "Assets/Scenes/";
        public const string TestFolder = ScenesFolder + "Tests/";
        public const string StageTestScenePath = TestFolder + "StageSystem_Test.unity";
        private const string Battle = ScenesFolder + "Battle.unity";
        private const string Lobby = TestFolder + GameManager.Lobby + ".unity";
        private const string Arena = TestFolder + GameManager.Arena + ".unity";

        [MenuItem("Tools/Throwing World/Create Run Test Scenes")]
        public static void Create()
        {
            EnsureTestFolder();
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(Arena) &&
                !AssetDatabase.CopyAsset(Battle, Arena))
                throw new InvalidOperationException("Could not duplicate Battle.");
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(Lobby)) CreateLobby();

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (string path in new[] { Lobby, Arena })
            {
                var existing = scenes.FirstOrDefault(scene => scene.path == path);
                if (existing == null) scenes.Add(new EditorBuildSettingsScene(path, true));
                else existing.enabled = true;
            }
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        public static void EnsureTestFolder()
        {
            if (!AssetDatabase.IsValidFolder(ScenesFolder + "Tests"))
                AssetDatabase.CreateFolder("Assets/Scenes", "Tests");
        }

        private static void CreateLobby()
        {
            var previous = SceneManager.GetActiveScene();
            if (Application.isBatchMode && string.IsNullOrEmpty(previous.path) && !previous.isDirty)
                previous = EditorSceneManager.OpenScene(Battle);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(24, 31, 43, 255);
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                var canvas = new GameObject("Run Test", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;

                var view = new SerializedObject(canvas.AddComponent<RunTestView>());
                void Bind(string field, UnityEngine.Object value)
                {
                    if (!value) throw new InvalidOperationException("Missing " + field);
                    view.FindProperty(field).objectReferenceValue = value;
                }
                Bind("hero", AssetDatabase.LoadAssetAtPath<BattleCharacterData>("Assets/Resources/Charactors/Hero_1/CharacterData_2.asset"));
                Bind("catalog", AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset"));
                Bind("loadout", AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>("Assets/Data/Generated/SampleCharacterSkillLoadout.asset"));
                Bind("startRun", MakeButton(canvas.transform, "Run Start", 0.06f, 0.27f));
                Bind("enterBattle", MakeButton(canvas.transform, "Enter Battle", 0.29f, 0.50f));
                var status = Label(canvas.transform, "Run Data", 34);
                Place(status.rectTransform, 0.06f, 0.22f, 0.95f, 0.90f);
                status.alignment = TextAnchor.UpperLeft;
                status.resizeTextForBestFit = true;
                status.resizeTextMinSize = 18;
                status.resizeTextMaxSize = 34;
                view.FindProperty("status").objectReferenceValue = status;
                view.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene, Lobby)) throw new InvalidOperationException("Could not save RunTest.");
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Button MakeButton(Transform parent, string name, float left, float right)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, left, 0.07f, right, 0.17f);
            go.GetComponent<Image>().color = new Color32(65, 101, 133, 255);
            var button = go.GetComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            var label = Label(go.transform, "Label", 36);
            label.text = name;
            label.alignment = TextAnchor.MiddleCenter;
            Place(label.rectTransform, 0, 0, 1, 1);
            return button;
        }

        private static Text Label(Transform parent, string name, int size)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.raycastTarget = false;
            return label;
        }

        private static void Place(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
