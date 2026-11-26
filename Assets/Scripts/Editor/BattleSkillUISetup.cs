using System;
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
    public static class BattleSkillUISetup
    {
        private const string ScenePath = "Assets/Scenes/Battle.unity";
        private const string LoadoutPath = "Assets/Data/Generated/SampleCharacterSkillLoadout.asset";
        private const string PrefabPath = "Assets/Prefabs/BattleSkillButton.prefab";
        private const string ResourcePrefabPath = "Assets/Prefabs/CombatantResourcePanel.prefab";
        private const string FontPath = "Assets/Fonts/NotoSansKR-Battle.ttf";
        private const float ButtonSize = 232f;
        private const float GroupWidth = 1352f;
        private const float BottomMargin = 78f;
        private const float ResourceWidth = 428f;
        private const float BarHeight = 26f;
        private const float BarOffset = 40f;
        private static readonly Vector2 BottomCenter = new(0.5f, 0f);
        private static readonly Vector2 Center = new(0.5f, 0.5f);
        private static readonly string[] SampleSkills =
            { "SK_WOODLOG", "SK_FRYINGPAN", "SK_POTATO", "SK_POTLID", "SK_CARROT" };

        [MenuItem("Tools/Throwing World/Configure Battle Skill UI")]
        public static void Configure()
        {
            var font = RequireAsset<Font>(FontPath);
            var catalog = RequireAsset<SkillCatalog>(SkillDataImporter.AssetPath);
            var resourceCatalog = RequireAsset<SkillResourceCatalog>(SkillResourceImporter.AssetPath);
            if (AssetDatabase.LoadAssetAtPath<BattleSkillButton>(PrefabPath) == null) CreateButton(font);
            else ConfigureButtonPrefab();
            var prefab = RequireAsset<BattleSkillButton>(PrefabPath);
            var resourcePrefab = AssetDatabase.LoadAssetAtPath<CombatantResourceUI>(ResourcePrefabPath);
            if (resourcePrefab == null) resourcePrefab = CreateResourcePanel(font);
            var loadout = GetOrCreateSample(catalog);

            var scene = SceneManager.GetSceneByPath(ScenePath);
            var openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var initializer = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleSessionInitializer>(true)).Single();
                var session = new SerializedObject(initializer);
                var loadoutProperty = session.FindProperty("characterSkillLoadout");
                if (loadoutProperty.objectReferenceValue == null) loadoutProperty.objectReferenceValue = loadout;
                var uiProperty = session.FindProperty("skillUI");
                var ui = uiProperty.objectReferenceValue as UIManager;
                if (ui == null)
                {
                    ui = scene.GetRootGameObjects()
                        .SelectMany(root => root.GetComponentsInChildren<UIManager>(true)).SingleOrDefault();
                    if (ui == null) ui = CreateUI(scene);
                    uiProperty.objectReferenceValue = ui;
                }

                var changed = session.ApplyModifiedPropertiesWithoutUndo();
                changed |= ConfigureViews(ui, prefab, resourcePrefab, resourceCatalog);

                if (!scene.GetRootGameObjects().Any(root => root.GetComponentInChildren<EventSystem>(true) != null))
                {
                    var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                    SceneManager.MoveGameObjectToScene(events, scene);
                    changed = true;
                }

                if (changed)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException($"Could not save '{ScenePath}'.");
                }

                AssetDatabase.SaveAssets();
                Debug.Log($"Battle UI configured for '{ScenePath}' using '{LoadoutPath}', '{PrefabPath}' and '{ResourcePrefabPath}'.");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static CharacterSkillLoadout GetOrCreateSample(SkillCatalog catalog)
        {
            var loadout = AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>(LoadoutPath);
            if (loadout != null) return loadout;

            foreach (var id in SampleSkills)
            {
                if (!catalog.TryGetSkill(id, out _))
                    throw new InvalidOperationException($"Sample skill '{id}' is missing from '{catalog.name}'.");
            }

            loadout = ScriptableObject.CreateInstance<CharacterSkillLoadout>();
            var data = new SerializedObject(loadout);
            data.FindProperty("catalog").objectReferenceValue = catalog;
            var ids = data.FindProperty("skillIds");
            for (var i = 0; i < SampleSkills.Length; i++)
                ids.GetArrayElementAtIndex(i).stringValue = SampleSkills[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(loadout, LoadoutPath);
            return loadout;
        }

        private static UIManager CreateUI(Scene scene)
        {
            var root = new GameObject("BattleSkillCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UIManager));
            SceneManager.MoveGameObjectToScene(root, scene);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var safeArea = AddRect("SafeArea", root.transform, Vector2.zero, Vector2.one);
            var group = AddRect("SkillButtons", safeArea, BottomCenter, BottomCenter);
            group.pivot = BottomCenter;
            group.sizeDelta = new Vector2(GroupWidth, ButtonSize);
            group.anchoredPosition = new Vector2(0, BottomMargin);

            var ui = root.GetComponent<UIManager>();
            var data = new SerializedObject(ui);
            data.FindProperty("safeArea").objectReferenceValue = safeArea;
            data.ApplyModifiedPropertiesWithoutUndo();
            return ui;
        }

        private static bool ConfigureViews(UIManager ui, BattleSkillButton buttonPrefab,
            CombatantResourceUI resourcePrefab, SkillResourceCatalog resourceCatalog)
        {
            var data = new SerializedObject(ui);
            var safeArea = (RectTransform)data.FindProperty("safeArea").objectReferenceValue;
            if (safeArea == null) throw new InvalidOperationException("Battle Canvas is missing its Safe Area.");

            var skillProperty = data.FindProperty("characterSkillUI");
            var skills = skillProperty.objectReferenceValue as CharacterSkillUI;
            if (skills == null)
            {
                var group = safeArea.Find("SkillButtons");
                if (group == null) throw new InvalidOperationException("Safe Area is missing the skill button group.");
                if (!group.TryGetComponent(out skills)) skills = group.gameObject.AddComponent<CharacterSkillUI>();
                skillProperty.objectReferenceValue = skills;
            }

            var skillData = new SerializedObject(skills);
            var prefabProperty = skillData.FindProperty("buttonPrefab");
            if (prefabProperty.objectReferenceValue == null) prefabProperty.objectReferenceValue = buttonPrefab;
            var catalogProperty = skillData.FindProperty("skillResourceCatalog");
            if (catalogProperty.objectReferenceValue == null) catalogProperty.objectReferenceValue = resourceCatalog;
            var changed = skillData.ApplyModifiedPropertiesWithoutUndo();

            ConnectResourcePanel(data.FindProperty("characterResources"), safeArea, resourcePrefab,
                "CharacterResources", new Vector2(0f, 1f), 76f);
            ConnectResourcePanel(data.FindProperty("monsterResources"), safeArea, resourcePrefab,
                "MonsterResources", new Vector2(1f, 1f), -76f);
            return data.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        private static void ConnectResourcePanel(SerializedProperty property, RectTransform parent,
            CombatantResourceUI prefab, string name, Vector2 corner, float horizontalOffset)
        {
            if (property.objectReferenceValue != null) return;

            var existing = parent.Find(name);
            if (existing != null)
            {
                property.objectReferenceValue = existing.GetComponent<CombatantResourceUI>() ??
                    throw new InvalidOperationException($"'{name}' is missing CombatantResourceUI.");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, parent);
            instance.name = name;
            instance.SetActive(false);
            var rect = (RectTransform)instance.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = new Vector2(horizontalOffset, -194f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            property.objectReferenceValue = instance.GetComponent<CombatantResourceUI>();
        }

        private static CombatantResourceUI CreateResourcePanel(Font font)
        {
            var root = new GameObject("CombatantResourcePanel", typeof(RectTransform), typeof(CombatantResourceUI));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(ResourceWidth, BarOffset + BarHeight);
                var data = new SerializedObject(root.GetComponent<CombatantResourceUI>());
                AddResourceBar(data, rect, font, "HP", "hp", 0f, new Color32(203, 58, 60, 255));
                AddResourceBar(data, rect, font, "Stamina", "stamina", BarOffset, new Color32(36, 112, 204, 255));
                data.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, ResourcePrefabPath).GetComponent<CombatantResourceUI>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void AddResourceBar(SerializedObject data, RectTransform panel, Font font,
            string name, string field, float offset, Color fillColor)
        {
            var trackRect = AddRect(name, panel, new Vector2(0f, 1f), Vector2.one);
            trackRect.pivot = new Vector2(0.5f, 1f);
            trackRect.sizeDelta = new Vector2(0f, BarHeight);
            trackRect.anchoredPosition = new Vector2(0f, -offset);

            var track = trackRect.gameObject.AddComponent<Image>();
            track.color = new Color32(27, 30, 37, 255);
            track.raycastTarget = false;

            var fill = AddRect("Fill", trackRect, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            fill.enabled = false;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;
            fill.color = fillColor;
            fill.raycastTarget = false;

            var label = AddLabel("Value", trackRect, font, 20, Color.white, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(ResourceWidth, BarHeight));
            label.verticalOverflow = VerticalWrapMode.Overflow;
            data.FindProperty(field + "Fill").objectReferenceValue = fill;
            data.FindProperty(field + "Text").objectReferenceValue = label;
        }

        private static void ConfigureButtonPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var lane = (RectTransform)root.transform.Find("Lane");
                var seconds = root.transform.Find("CooldownSeconds").GetComponent<Text>();
                var lanePosition = new Vector2(lane.anchoredPosition.x, 82f);
                var laneSize = new Vector2(lane.sizeDelta.x, 40f);
                var timerSize = new Vector2(seconds.rectTransform.sizeDelta.x, 54f);
                var changed = lane.anchoredPosition != lanePosition || lane.sizeDelta != laneSize ||
                    seconds.rectTransform.sizeDelta != timerSize || seconds.fontSize != 48;
                if (changed)
                {
                    lane.anchoredPosition = lanePosition;
                    lane.sizeDelta = laneSize;
                    seconds.rectTransform.sizeDelta = timerSize;
                    seconds.fontSize = 48;
                }

                var data = new SerializedObject(root.GetComponent<BattleSkillButton>());
                var iconProperty = data.FindProperty("skillIcon");
                if (iconProperty.objectReferenceValue == null)
                {
                    var icon = AddSkillIcon((RectTransform)root.transform);
                    icon.transform.SetAsFirstSibling();
                    iconProperty.objectReferenceValue = icon;
                    changed |= data.ApplyModifiedPropertiesWithoutUndo();
                }

                var oldLabel = root.transform.Find("SkillName");
                if (oldLabel != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldLabel.gameObject);
                    changed = true;
                }

                if (changed && PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                    throw new InvalidOperationException($"Could not save '{PrefabPath}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void CreateButton(Font font)
        {
            var sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            if (sprite == null) throw new InvalidOperationException("Could not load the uGUI button sprite.");

            var root = new GameObject("BattleSkillButton", typeof(RectTransform), typeof(Image),
                typeof(Button), typeof(BattleSkillButton));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = Center;
                rect.sizeDelta = Vector2.one * ButtonSize;

                var image = root.GetComponent<Image>();
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 0.4f;
                image.color = new Color32(45, 67, 59, 255);

                var button = root.GetComponent<Button>();
                button.targetGraphic = image;
                button.transition = Selectable.Transition.ColorTint;
                button.interactable = false;
                var colors = button.colors;
                colors.pressedColor = new Color32(132, 198, 158, 255);
                colors.disabledColor = new Color32(207, 214, 210, 255);
                button.colors = colors;

                var white = new Color32(243, 250, 241, 255);
                var accent = new Color32(214, 240, 192, 255);
                var skillIcon = AddSkillIcon(rect);
                var lane = AddLabel("Lane", rect, font, 40, accent, TextAnchor.MiddleLeft,
                    new Vector2(-67, 82), new Vector2(52, 40));
                var cost = AddLabel("StaminaCost", rect, font, 30, accent, TextAnchor.MiddleCenter,
                    new Vector2(0, -74), new Vector2(112, 44));
                var slotNumber = AddLabel("SlotNumber", rect, font, 20, white, TextAnchor.MiddleRight,
                    new Vector2(77, -74), new Vector2(34, 44));

                var cover = AddRect("CooldownCover", rect, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
                cover.sprite = sprite;
                cover.type = Image.Type.Filled;
                cover.fillMethod = Image.FillMethod.Radial360;
                cover.fillOrigin = (int)Image.Origin360.Top;
                // Fill back from 12 o'clock so the uncovered portion grows clockwise.
                cover.fillClockwise = false;
                cover.color = new Color32(7, 16, 14, 170);
                cover.raycastTarget = false;
                cover.enabled = false;
                var seconds = AddLabel("CooldownSeconds", rect, font, 48, white, TextAnchor.MiddleCenter,
                    Vector2.zero, new Vector2(204, 54));
                seconds.enabled = false;

                var data = new SerializedObject(root.GetComponent<BattleSkillButton>());
                data.FindProperty("button").objectReferenceValue = button;
                data.FindProperty("skillIcon").objectReferenceValue = skillIcon;
                data.FindProperty("lane").objectReferenceValue = lane;
                data.FindProperty("cost").objectReferenceValue = cost;
                data.FindProperty("slotNumber").objectReferenceValue = slotNumber;
                data.FindProperty("cooldownCover").objectReferenceValue = cover;
                data.FindProperty("cooldownSeconds").objectReferenceValue = seconds;
                data.ApplyModifiedPropertiesWithoutUndo();

                if (PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                    throw new InvalidOperationException($"Could not save '{PrefabPath}'.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static Image AddSkillIcon(RectTransform parent)
        {
            var rect = AddRect("SkillIcon", parent, Center, Center);
            rect.anchoredPosition = new Vector2(0f, 4f);
            rect.sizeDelta = new Vector2(112f, 112f);
            var icon = rect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = false;
            return icon;
        }

        private static Text AddLabel(string name, RectTransform parent, Font font, int size, Color color,
            TextAnchor alignment, Vector2 position, Vector2 dimensions)
        {
            var rect = AddRect(name, parent, Center, Center);
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.supportRichText = false;
            return label;
        }

        private static RectTransform AddRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static T RequireAsset<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing '{path}'.");
    }
}
