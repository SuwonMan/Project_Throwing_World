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
        private const string LoadoutPath = "Assets/Data/Generated/SampleCharacterSkillLoadout.asset";
        private const string PrefabPath = "Assets/Prefabs/BattleSkillButton.prefab";
        // 스킬 버튼 프레임(48×48, 2026-12-04 사용자 제작). 이전 BronzeSkillSlotFrame.png는 지우지 않고 그대로 둡니다.
        private const string ButtonFramePath = "Assets/Resources/StageMap/SkillButton_Icon.png";
        // 체력·스태미나 막대 두 개를 함께 두르는 테두리(434×72, 2026-12-04 사용자 제작). 칸마다 3px 테두리라 안쪽은 428×26으로 기존 막대와 같습니다.
        private const string ResourceFramePath = "Assets/Resources/StageMap/Status_2Bar_Icon.png";
        private const float ResourceFrameBorder = 3f;
        private const string ResourcePrefabPath = "Assets/Prefabs/CombatantResourcePanel.prefab";
        private const string FontPath = "Assets/Fonts/NotoSansKR-Battle.ttf";
        private const float ResourceWidth = 428f;
        private const string NameFontPath = "Assets/Fonts/PFStardust-ExtraBold.ttf";
        private const float BarHeight = 26f;
        private const float BarOffset = 40f;
        private const float NameHeight = 56f;
        private const int NameFontSize = 40;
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
            var presentation = BattlePresentationSetup.LoadOrCreate();
            ConfigureSkillIcons(resourceCatalog, presentation);
            if (AssetDatabase.LoadAssetAtPath<BattleSkillButton>(PrefabPath) == null) CreateButton(font, presentation);
            else ConfigureButtonPrefab(font, presentation);
            var prefab = RequireAsset<BattleSkillButton>(PrefabPath);
            var resourcePrefab = AssetDatabase.LoadAssetAtPath<CombatantResourceUI>(ResourcePrefabPath);
            if (resourcePrefab == null) resourcePrefab = CreateResourcePanel(font);
            ConfigureResourcePanelPrefab();
            var loadout = GetOrCreateSample(catalog);

            ConfigureScene(BattlePresentationSetup.BattleScenePath, presentation, prefab, resourcePrefab, resourceCatalog, loadout);
            ConfigureScene(BattlePresentationSetup.RunBattleScenePath, presentation, prefab, resourcePrefab, resourceCatalog, loadout);
            BattleTestSceneSetup.ConfigurePresentation();
            AssetDatabase.SaveAssets();
        }

        internal static void ConfigureSkillIcons(SkillResourceCatalog catalog, BattlePresentation presentation)
        {
            // Fitted icons accept any size and leave the weapon imports, shared with projectiles, unchanged.
            if (presentation.FitSkillIcons) return;

            foreach (var group in catalog.Entries.Where(entry => entry?.ProjectileSprite != null)
                         .GroupBy(entry => entry.ProjectileSprite))
            {
                var sprite = group.Key;
                var path = AssetDatabase.GetAssetPath(sprite);
                var size = sprite.rect.size;
                if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                    importer.spriteImportMode == SpriteImportMode.Single)
                {
                    importer.GetSourceTextureWidthAndHeight(out var width, out var height);
                    size = new Vector2(width, height);
                }
                if (presentation.FitsSkillButton(presentation.IconSize(size)))
                    BattlePixelSpriteImport.Configure(path);
                else
                    Debug.LogWarning($"Battle skill icon '{path}' ({size.x}×{size.y}) exceeds the 4× button limit for " +
                        $"{string.Join(", ", group.Select(entry => entry.SkillId))}. The button uses the skill name.");
            }
        }

        private static void ConfigureScene(string path, BattlePresentation presentation, BattleSkillButton prefab,
            CombatantResourceUI resourcePrefab, SkillResourceCatalog resourceCatalog, CharacterSkillLoadout loadout)
        {
            var scene = SceneManager.GetSceneByPath(path);
            var openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException($"Save '{path}' before configuring its battle layout.");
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
                    if (ui == null) ui = CreateUI(scene, presentation, loadout.SlotCount);
                    uiProperty.objectReferenceValue = ui;
                }

                var slotCount = ((CharacterSkillLoadout)loadoutProperty.objectReferenceValue).SlotCount;
                var changed = session.ApplyModifiedPropertiesWithoutUndo();
                changed |= ConfigureViews(ui, prefab, resourcePrefab, resourceCatalog, presentation, slotCount);
                changed |= BattlePresentationSetup.ConfigureScene(scene, initializer, ui, presentation);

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
                        throw new InvalidOperationException($"Could not save '{path}'.");
                }

                Debug.Log($"Battle UI configured for '{path}' using '{LoadoutPath}', '{PrefabPath}' and '{ResourcePrefabPath}'.");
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

        private static UIManager CreateUI(Scene scene, BattlePresentation presentation, int slotCount)
        {
            var root = new GameObject("BattleSkillCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UIManager));
            SceneManager.MoveGameObjectToScene(root, scene);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = presentation.ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;

            var safeArea = AddRect("SafeArea", root.transform, Vector2.zero, Vector2.one);
            var group = AddRect("SkillButtons", safeArea, BottomCenter, BottomCenter);
            group.pivot = BottomCenter;
            group.sizeDelta = new Vector2(presentation.SkillGroupWidth(slotCount), presentation.SkillButtonSize.y);
            group.anchoredPosition = new Vector2(0, presentation.SkillButtonBottomMargin);

            var ui = root.GetComponent<UIManager>();
            var data = new SerializedObject(ui);
            data.FindProperty("safeArea").objectReferenceValue = safeArea;
            data.ApplyModifiedPropertiesWithoutUndo();
            return ui;
        }

        private static bool ConfigureViews(UIManager ui, BattleSkillButton buttonPrefab,
            CombatantResourceUI resourcePrefab, SkillResourceCatalog resourceCatalog, BattlePresentation presentation, int slotCount)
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
            var rect = (RectTransform)skills.transform;
            changed |= SetRect(rect, new Vector2(0f, presentation.SkillButtonBottomMargin),
                new Vector2(presentation.SkillGroupWidth(slotCount), presentation.SkillButtonSize.y));
            if (rect.anchorMin != BottomCenter || rect.anchorMax != BottomCenter || rect.pivot != BottomCenter ||
                rect.localScale != Vector3.one)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = BottomCenter;
                rect.localScale = Vector3.one;
                changed = true;
            }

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
                ConfigureNameLabel(root);
                return PrefabUtility.SaveAsPrefabAsset(root, ResourcePrefabPath).GetComponent<CombatantResourceUI>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // 씬의 전투 HUD는 이 프리팹의 인스턴스이므로 프리팹만 갱신하면 됩니다.
        [MenuItem("Tools/Throwing World/Configure Combatant Name Labels")]
        public static void ConfigureResourcePanelPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(ResourcePrefabPath);
            try
            {
                var changed = ConfigureNameLabel(root);
                changed |= ConfigureResourceFrame(root);
                if (changed && PrefabUtility.SaveAsPrefabAsset(root, ResourcePrefabPath) == null)
                    throw new InvalidOperationException($"Could not save '{ResourcePrefabPath}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 막대 그룹 뒤에 테두리 그림을 덮습니다. 패널 크기와 막대 배치는 그대로 두고, 테두리만 사방 3px 밖으로 나옵니다. 이미 같으면 저장하지 않습니다.
        private static bool ConfigureResourceFrame(GameObject root)
        {
            if (AssetImporter.GetAtPath(ResourceFramePath) is not TextureImporter importer)
            {
                Debug.LogWarning("Resource frame art is missing; bars keep no frame: " + ResourceFramePath);
                return false;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.SaveAndReimport();
            }
            BattlePixelSpriteImport.Configure(ResourceFramePath);
            var sprite = RequireAsset<Sprite>(ResourceFramePath);

            var frame = root.transform.Find("Frame")?.GetComponent<Image>();
            var changed = frame == null;
            if (changed)
            {
                var rect = AddRect("Frame", root.transform, Vector2.zero, Vector2.one);
                frame = rect.gameObject.AddComponent<Image>();
            }
            var frameRect = frame.rectTransform;
            var min = new Vector2(-ResourceFrameBorder, -ResourceFrameBorder);
            var max = new Vector2(ResourceFrameBorder, ResourceFrameBorder);
            if (frameRect.offsetMin != min || frameRect.offsetMax != max || frame.sprite != sprite || frame.raycastTarget || frame.color != Color.white)
            {
                frameRect.anchorMin = Vector2.zero;
                frameRect.anchorMax = Vector2.one;
                frameRect.offsetMin = min;
                frameRect.offsetMax = max;
                frame.sprite = sprite;
                frame.color = Color.white;
                frame.raycastTarget = false;
                changed = true;
            }
            return changed;
        }

        private static bool ConfigureNameLabel(GameObject root)
        {
            var font = RequireAsset<Font>(NameFontPath);
            var data = new SerializedObject(root.GetComponent<CombatantResourceUI>());
            var property = data.FindProperty("nameText");
            var label = property.objectReferenceValue as Text;
            var changed = false;
            if (label == null)
            {
                label = root.transform.Find("Name")?.GetComponent<Text>();
                if (label == null)
                {
                    // 바 그룹 바로 위, 바와 같은 폭. 패널 루트와 기존 바의 배치는 바꾸지 않습니다.
                    var rect = AddRect("Name", root.transform, new Vector2(0f, 1f), Vector2.one);
                    rect.pivot = new Vector2(0.5f, 0f);
                    rect.sizeDelta = new Vector2(0f, NameHeight);
                    rect.anchoredPosition = Vector2.zero;
                    label = rect.gameObject.AddComponent<Text>();
                    label.fontSize = NameFontSize;
                    label.alignment = TextAnchor.MiddleLeft;
                    label.resizeTextForBestFit = false;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow;
                    label.verticalOverflow = VerticalWrapMode.Overflow;
                    label.raycastTarget = false;
                    label.supportRichText = false;
                    label.text = string.Empty;
                }
                property.objectReferenceValue = label;
                changed = true;
            }

            if (label.font != font || label.color != Color.black)
            {
                label.font = font;
                label.color = Color.black;
                changed = true;
            }
            data.FindProperty("nameFont").objectReferenceValue = font;
            return data.ApplyModifiedPropertiesWithoutUndo() || changed;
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

        private static void ConfigureButtonPrefab(Font font, BattlePresentation presentation)
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (ConfigureButtonLayout(root, font, presentation) && PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                    throw new InvalidOperationException($"Could not save '{PrefabPath}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool ConfigureButtonLayout(GameObject root, Font font, BattlePresentation presentation)
        {
            var rect = (RectTransform)root.transform;
            var changed = SetRect(rect, Vector2.zero, presentation.SkillButtonSize);
            var image = root.GetComponent<Image>();
            if (image.sprite != null)
            {
                var path = AssetDatabase.GetAssetPath(image.sprite);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter) ||
                    presentation.IconSize(image.sprite.rect.size) != presentation.SkillButtonSize)
                {
                    Debug.LogWarning($"Battle button background '{image.sprite.name}' requires a matching pixel-art sprite. Using a solid color.");
                    image.sprite = null;
                    changed = true;
                }
                else
                {
                    BattlePixelSpriteImport.Configure(path);
                }
            }
            if (image.type != Image.Type.Simple)
            {
                image.type = Image.Type.Simple;
                changed = true;
            }

            var data = new SerializedObject(root.GetComponent<BattleSkillButton>());
            var spriteProperty = data.FindProperty("skillIcon");
            var icon = spriteProperty.objectReferenceValue as Image;
            if (icon == null)
            {
                icon = AddSkillIcon(rect);
                icon.transform.SetAsFirstSibling();
                spriteProperty.objectReferenceValue = icon;
            }
            changed |= SetRect(icon.rectTransform, Vector2.zero, Vector2.zero);

            var nameProperty = data.FindProperty("skillNameFallback");
            if (nameProperty.objectReferenceValue == null)
            {
                var label = root.transform.Find("SkillName")?.GetComponent<Text>();
                if (label == null)
                    label = AddLabel("SkillName", rect, font, 24, Color.white, TextAnchor.MiddleCenter,
                        Vector2.zero, new Vector2(176f, 64f));
                label.enabled = false;
                label.transform.SetSiblingIndex(icon.transform.GetSiblingIndex() + 1);
                nameProperty.objectReferenceValue = label;
            }

            changed |= PlaceLabel("Lane", -64, 64, 32, 40);
            // The arrow glyph can be wider than its rectangle, depending on the font.
            var arrow = root.transform.Find("Lane").GetComponent<Text>();
            if (arrow.horizontalOverflow != HorizontalWrapMode.Overflow)
            {
                arrow.horizontalOverflow = HorizontalWrapMode.Overflow;
                changed = true;
            }
            changed |= PlaceLabel("StaminaCost", 0, -64, 96, 40);
            changed |= PlaceLabel("SlotNumber", 56, -64, 48, 40);
            changed |= PlaceLabel("CooldownSeconds", 0, 0, 176, 56);
            var cover = (Image)data.FindProperty("cooldownCover").objectReferenceValue;
            if (cover.sprite != null)
            {
                cover.sprite = null;
                changed = true;
            }
            changed |= ConfigureButtonFrame(rect, image, presentation);
            return data.ApplyModifiedPropertiesWithoutUndo() || changed;

            bool PlaceLabel(string name, float x, float y, float width, float height)
            {
                var label = root.transform.Find(name).GetComponent<Text>();
                var resized = SetRect(label.rectTransform,
                    new Vector2(presentation.SnapToGrid(x), presentation.SnapToGrid(y)),
                    new Vector2(presentation.SnapToGrid(width), presentation.SnapToGrid(height)));
                if (label.verticalOverflow == VerticalWrapMode.Overflow) return resized;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                return true;
            }
        }

        private static bool ConfigureButtonFrame(RectTransform button, Image background, BattlePresentation presentation)
        {
            if (AssetImporter.GetAtPath(ButtonFramePath) is not TextureImporter importer) return false;
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.SaveAndReimport();
            }
            BattlePixelSpriteImport.Configure(ButtonFramePath);
            var sprite = RequireAsset<Sprite>(ButtonFramePath);
            if (presentation.IconSize(sprite.rect.size) != presentation.SkillButtonSize)
                throw new InvalidOperationException($"'{ButtonFramePath}' must match the skill button at {presentation.SourcePixelScale}×.");

            var frame = button.Find("SkillFrame")?.GetComponent<Image>();
            var added = frame == null;
            if (added)
            {
                var rect = AddRect("SkillFrame", button, Vector2.zero, Vector2.one);
                rect.SetAsFirstSibling();
                frame = rect.gameObject.AddComponent<Image>();
                frame.raycastTarget = false;
            }

            // 프레임의 둥근 모서리 밖으로 최상위 단색이 검은 선처럼 비치므로 투명하게 둡니다(2026-12-04).
            // 그림이 없는 단색 바탕만 대상이며, Button의 클릭 판정 대상(Graphic)은 알파 0이어도 그대로 유지됩니다.
            var changed = added;
            if (background.sprite == null && background.color.a != 0f)
            {
                var color = background.color;
                color.a = 0f;
                background.color = color;
                changed = true;
            }

            if (frame.sprite == sprite) return changed;
            frame.sprite = sprite;
            return true;
        }

        private static bool SetRect(RectTransform rect, Vector2 position, Vector2 size)
        {
            if (rect.anchoredPosition == position && rect.sizeDelta == size) return false;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return true;
        }

        private static void CreateButton(Font font, BattlePresentation presentation)
        {
            var root = new GameObject("BattleSkillButton", typeof(RectTransform), typeof(Image),
                typeof(Button), typeof(BattleSkillButton));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = Center;
                rect.sizeDelta = presentation.SkillButtonSize;

                var image = root.GetComponent<Image>();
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

                ConfigureButtonLayout(root, font, presentation);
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
