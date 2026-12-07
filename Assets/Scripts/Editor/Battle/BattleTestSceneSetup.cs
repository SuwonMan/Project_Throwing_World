using System;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    public static class BattleTestSceneSetup
    {
        internal const string ScenePath = RunTestSceneSetup.TestFolder + "BattleTest.unity";

        [MenuItem("Tools/Throwing World/Configure Battle Test Stats")]
        public static void Configure()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException("Save the BattleTest scene before configuring its controls.");
                var menu = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleTestMenu>(true)).Single();
                ConfigureMenu(menu);
                BattlePresentationSetup.ConfigureTestOverlay(menu);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + ScenePath);
            }
            finally
            {
                if (opened)
                {
                    if (previous.IsValid()) SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        internal static void ConfigurePresentation()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            var openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException($"Save '{ScenePath}' before configuring its battle area.");
                var menu = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleTestMenu>(true)).Single();
                if (BattlePresentationSetup.ConfigureTestOverlay(menu) && !EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException($"Could not save '{ScenePath}'.");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void ConfigureMenu(BattleTestMenu menu)
        {
            var layout = (RectTransform)menu.transform;
            layout.sizeDelta = new Vector2(892, 326);
            var data = new SerializedObject(menu);
            // Reuse the original dropdown and template when updating an existing scene.
            var hpField = layout.Find("maxHpLevel") ?? layout.Cast<Transform>().Single(field =>
                field.name.EndsWith("Level", StringComparison.Ordinal) && field.name != "monsterLevel");
            var hp = hpField.GetComponent<Dropdown>();
            var hpLabel = layout.Find(hpField.name + "Label").GetComponent<Text>();
            Field("maxHpLevel", "HP level", hp, hpLabel, 196, 106);
            AddField("maxStaminaLevel", "Stamina level", 312, 124);
            AddField("staminaRegenLevel", "Regen level", 446, 116);
            Position("character", "characterLabel", 12, 174);
            Position("monster", "monsterLabel", 572, 190);
            Position("monsterLevel", "monsterLevelLabel", 772, 106);

            Place((RectTransform)layout.Find("CountField"), 104, -94, 216, 84);
            for (int i = 0; i < 5; i++)
            {
                int cell = i + 1;
                Place((RectTransform)layout.Find("SlotField" + cell), 104 + cell % 3 * 226,
                    cell < 3 ? -94 : -180, 216, 84);
            }

            var error = layout.Find("Battle Test Input Error")?.GetComponent<Text>();
            if (error == null)
            {
                error = UnityEngine.Object.Instantiate(hpLabel, layout);
                error.name = "Battle Test Input Error";
                error.color = new Color32(255, 182, 146, 255);
                error.raycastTarget = false;
                error.alignment = TextAnchor.UpperLeft;
                error.fontSize = 20;
            }
            error.text = "";
            Place(error.rectTransform, 12, -272, 866, 48);
            data.FindProperty("inputError").objectReferenceValue = error;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);

            void AddField(string key, string caption, float x, float width)
            {
                var dropdown = layout.Find(key)?.GetComponent<Dropdown>() ?? UnityEngine.Object.Instantiate(hp, layout);
                var label = layout.Find(key + "Label")?.GetComponent<Text>() ?? UnityEngine.Object.Instantiate(hpLabel, layout);
                Field(key, caption, dropdown, label, x, width);
            }

            void Field(string key, string caption, Dropdown dropdown, Text label, float x, float width)
            {
                dropdown.name = key;
                label.name = key + "Label";
                label.text = caption;
                label.fontSize = 20;
                Position(key, label.name, x, width);
                data.FindProperty(key).objectReferenceValue = dropdown;
            }

            void Position(string field, string label, float x, float width)
            {
                Place((RectTransform)layout.Find(field), x, -40, width, 48);
                Place((RectTransform)layout.Find(label), x, -4, width, 36);
            }
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
