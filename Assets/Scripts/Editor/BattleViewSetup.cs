using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    public static class BattleViewSetup
    {
        private const string BattleScenePath = BattlePresentationSetup.BattleScenePath;
        private const string BuildBattleScenePath = BattlePresentationSetup.RunBattleScenePath;
        private const string DefaultPreviewMonsterId = "mon_gob_default";
        private const string GroundSpritePath = "Assets/Scenes/BattleGround.png";
        private const string SpriteMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        private const string LegacyControllerPath = "Assets/Pixem/Animation/PixemAnimator.controller";
        private const string ControllerPath = "Assets/Resources/Charactors/BattleView.controller";
        private static readonly string[] OneShotStates = { "AttackLow", "AttackMiddle", "AttackHigh", "Hit" };
        private static readonly EditorCurveBinding BodySpriteBinding =
            EditorCurveBinding.PPtrCurve("Model/Body", typeof(SpriteRenderer), "m_Sprite");

        [MenuItem("Tools/Throwing World/Configure Battle Views")]
        public static void Configure()
        {
            var monsters = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true);
            ConfigureMonsterPrefabs(monsters.Definitions);
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            var hero = catalog?.Characters.SingleOrDefault(definition => definition.Id == "pc_hero");
            if (hero != null && string.IsNullOrEmpty(hero.BattleKey) && hero.BattleViewPrefab == null && hero.AppearanceData == null)
            {
                var material = RequireSpriteMaterial();
                var heroData = ConfigureHero(material, ConfigureController());
                var serialized = new SerializedObject(catalog);
                SeedCatalogEntry(serialized, "charactors", "pc_hero", "Hero_1", heroData);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                ConfigureScene(heroData, material);
                AssetDatabase.SaveAssetIfDirty(catalog);
            }
            else if (hero?.BattleViewPrefab != null && hero.BattleKey == "Hero_1")
            {
                ConfigurePrefabView(hero.BattleKey, RequireSpriteMaterial(), ConfigureController());
            }

            var configuredPaths = monsters.Definitions.Select(definition => CombatantDataImporter.MonsterPrefabPath(definition.PrefabId))
                .ToHashSet();
            configuredPaths.Add(CombatantDataImporter.MonsterPrefabPath("Hero_1"));
            var additionalBattleViews = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(path => !configuredPaths.Contains(path))
                .Select(AssetDatabase.LoadAssetAtPath<CombatantView>).Where(view => view != null);
            foreach (var view in additionalBattleViews)
                ConfigurePrefabView(view.name, RequireSpriteMaterial(), ConfigureController());

            ConfigureMonsterPreviews();
            AssetDatabase.SaveAssets();
        }

        internal static void ConfigureMonsterPrefabs(IReadOnlyList<CombatantDefinition> definitions)
        {
            var material = RequireSpriteMaterial();
            var controller = ConfigureController();
            foreach (var group in definitions.GroupBy(definition => definition.PrefabId))
            {
                try { ConfigurePrefabView(group.Key, material, controller); }
                catch (InvalidOperationException error)
                {
                    var ids = string.Join(", ", group.Select(definition => definition.Id));
                    throw new InvalidOperationException($"{CombatantDataImporter.MonsterCsvPath} [{ids}]: {error.Message}", error);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Configured {definitions.Select(definition => definition.PrefabId).Distinct().Count()} monster battle prefabs.");
        }

        private static Material RequireSpriteMaterial() =>
            AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath) ??
                throw new InvalidOperationException("Could not load the URP 2D sprite material.");

        private static BattleCharacterData ConfigureHero(Material material, AnimatorController controller)
        {
            ConfigurePrefabView("Hero_1", material, controller);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hero_1.prefab");
            var data = ChangeDataType<BattleCharacterData>(prefab.GetComponent<PixemSaveCharacter>().CharacterData);
            var serialized = new SerializedObject(data);
            serialized.FindProperty("combatantId").stringValue = "pc_hero";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(data);
            return data;
        }

        private static void ConfigurePrefabView(string key, Material material, AnimatorController controller)
        {
            var path = CombatantDataImporter.MonsterPrefabPath(key);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var pixem = prefab != null ? prefab.GetComponent<PixemSaveCharacter>() : null;
            if (pixem == null || pixem.CharacterData == null || pixem.CharacterAnimator == null || pixem.Body == null)
                throw new InvalidOperationException($"{path} is missing a Pixem component or one of its references.");

            var overrides = ConfigureOverrides(key, controller, out var idleSprite);
            var scale = BattlePresentationSetup.LoadOrCreate().WorldSpriteScale(idleSprite.pixelsPerUnit);
            ConfigureFrameImports(overrides, idleSprite, path);

            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var modified = !contents.TryGetComponent<CombatantView>(out _);
                if (modified)
                    contents.AddComponent<CombatantView>();

                modified |= ConfigureCombatantGeometry(contents, scale);

                var contentsPixem = contents.GetComponent<PixemSaveCharacter>();
                if (contentsPixem.CharacterAnimator.runtimeAnimatorController != overrides)
                {
                    contentsPixem.CharacterAnimator.runtimeAnimatorController = overrides;
                    modified = true;
                }

                var body = contentsPixem.Body;
                if (body.sprite != idleSprite)
                {
                    body.sprite = idleSprite;
                    modified = true;
                }
                if (body.sharedMaterial != material)
                {
                    body.sharedMaterial = material;
                    modified = true;
                }

                if (modified && PrefabUtility.SaveAsPrefabAsset(contents, path) == null)
                    throw new InvalidOperationException($"Could not save '{path}'.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void ConfigureFrameImports(AnimatorOverrideController controller, Sprite idleSprite, string prefabPath)
        {
            var textures = new HashSet<string> { AssetDatabase.GetAssetPath(idleSprite) };
            foreach (var clip in controller.animationClips.Distinct())
            {
                var transformCurves = AnimationUtility.GetCurveBindings(clip);
                if (transformCurves.Any(binding => binding.type == typeof(Transform) &&
                    (binding.path is "" or "Model" or "Model/Body") &&
                    binding.propertyName.StartsWith("m_LocalScale.", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"'{prefabPath}' clip '{clip.name}' overrides the battle sprite scale.");

                var frames = AnimationUtility.GetObjectReferenceCurve(clip, BodySpriteBinding);
                if (frames == null) continue;
                foreach (var frame in frames)
                {
                    if (frame.value is not Sprite sprite) continue;
                    if (!Mathf.Approximately(sprite.pixelsPerUnit, idleSprite.pixelsPerUnit))
                        throw new InvalidOperationException($"'{prefabPath}' clip '{clip.name}' sprite '{sprite.name}' uses " +
                            $"{sprite.pixelsPerUnit} PPU. Its Idle sprite uses {idleSprite.pixelsPerUnit} PPU.");
                    if (sprite.rect.size == idleSprite.rect.size && (sprite.pivot - idleSprite.pivot).sqrMagnitude > 0.0001f)
                        throw new InvalidOperationException($"'{prefabPath}' clip '{clip.name}' sprite '{sprite.name}' has a " +
                            $"different foot pivot from '{idleSprite.name}'.");
                    textures.Add(AssetDatabase.GetAssetPath(sprite));
                }
            }

            foreach (var path in textures) BattlePixelSpriteImport.Configure(path);
        }

        private static bool ConfigureCombatantGeometry(GameObject root, float scale)
        {
            var model = root.transform.Find("Model");
            var body = model != null ? model.Find("Body") : null;
            if (body == null)
                throw new InvalidOperationException($"{root.name} requires the existing Model/Body hierarchy.");

            var size = new Vector2(1f, 2f);
            var offset = new Vector2(0f, 1f);
            var bodyScale = body.localScale;
            var modelScale = new Vector3(scale / Mathf.Abs(bodyScale.x), scale / Mathf.Abs(bodyScale.y), model.localScale.z);
            var hasHitbox = root.TryGetComponent<BoxCollider2D>(out var hitbox);
            if (hasHitbox && root.transform.localScale == Vector3.one && model.localScale == modelScale &&
                hitbox.size == size && hitbox.offset == offset) return false;

            root.transform.localScale = Vector3.one;
            model.localScale = modelScale;
            if (!hasHitbox)
            {
                hitbox = root.AddComponent<BoxCollider2D>();
                hitbox.isTrigger = true;
            }
            hitbox.size = size;
            hitbox.offset = offset;
            return true;
        }

        private static void SeedCatalogEntry(SerializedObject catalog, string list, string id, string key, PixemCharacterData_SO data)
        {
            var entries = catalog.FindProperty(list);
            for (var i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("id").stringValue != id) continue;

                var battleKey = entry.FindPropertyRelative("battleKey");
                var appearance = entry.FindPropertyRelative("appearanceData");
                var prefab = entry.FindPropertyRelative("battleViewPrefab");
                // Keep Inspector edits on subsequent runs, including an intentionally cleared prefab.
                if (battleKey.stringValue != "" || appearance.objectReferenceValue != null || prefab.objectReferenceValue != null)
                    return;

                var path = $"Assets/Prefabs/{key}.prefab";
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (source == null || !source.TryGetComponent<CombatantView>(out _))
                    throw new InvalidOperationException($"Catalog {list} '{id}' has no battle view to migrate for '{key}'.");

                battleKey.stringValue = key;
                appearance.objectReferenceValue = data;
                prefab.objectReferenceValue = source;
                return;
            }

            throw new InvalidOperationException($"Catalog {list} has no entry '{id}'.");
        }

        private static T ChangeDataType<T>(PixemCharacterData_SO source) where T : PixemCharacterData_SO
        {
            if (source is T current) return current;
            if (source.GetType() != typeof(PixemCharacterData_SO))
                throw new InvalidOperationException($"'{source.name}' already uses unexpected type {source.GetType().Name}.");

            var path = AssetDatabase.GetAssetPath(source);
            var target = ScriptableObject.CreateInstance<T>();
            try
            {
                // Both classes inherit the Pixem fields. Change the script on the same asset to preserve its references.
                var serialized = new SerializedObject(source);
                serialized.FindProperty("m_Script").objectReferenceValue = MonoScript.FromScriptableObject(target);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                return AssetDatabase.LoadAssetAtPath<T>(path) ??
                    throw new InvalidOperationException($"Could not migrate the existing SO at '{path}'.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static AnimatorOverrideController ConfigureOverrides(string key, AnimatorController controller, out Sprite idleSprite)
        {
            var characterPath = $"Assets/Resources/Charactors/{key}";
            var animationsPath = $"{characterPath}/Animations";
            var overridesPath = $"{animationsPath}/_Modified.controller";
            var overrides = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(overridesPath) ??
                throw new InvalidOperationException($"Missing Animator Override Controller at '{overridesPath}'.");

            var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            idleSprite = null;
            foreach (var slot in controller.animationClips)
            {
                var usesBattleStateName = slot.name is "Idle" or "Death" || OneShotStates.Contains(slot.name);
                var clipName = usesBattleStateName ? slot.name : slot.name + "_Modified";
                var clipPath = $"{animationsPath}/{clipName}.anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if (clip == null && !usesBattleStateName) continue;
                if (clip == null)
                    throw new InvalidOperationException($"Missing battle animation at '{clipPath}'.");
                var frames = AnimationUtility.GetObjectReferenceCurve(clip, BodySpriteBinding);
                if (frames == null || frames.Length == 0 || frames.Any(frame =>
                    frame.value is not Sprite sprite ||
                    !AssetDatabase.GetAssetPath(sprite).StartsWith(characterPath + "/", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        $"'{clipPath}' must animate Model/Body with sprites from '{characterPath}'.");
                }

                if (slot.name == "Idle")
                    idleSprite = (Sprite)frames[0].value;
                if (usesBattleStateName)
                {
                    var settings = AnimationUtility.GetAnimationClipSettings(clip);
                    var loop = slot.name == "Idle";
                    if (settings.loopTime != loop)
                    {
                        settings.loopTime = loop;
                        AnimationUtility.SetAnimationClipSettings(clip, settings);
                    }
                }

                clips.Add(new KeyValuePair<AnimationClip, AnimationClip>(slot, clip));
            }

            if (idleSprite == null)
                throw new InvalidOperationException($"No Idle sprite was assigned for '{key}'.");

            if (overrides.runtimeAnimatorController == controller)
            {
                var current = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                overrides.GetOverrides(current);
                var desired = clips.ToDictionary(clip => clip.Key, clip => clip.Value);
                if (current.All(pair => pair.Value == desired.GetValueOrDefault(pair.Key)))
                    return overrides;
            }

            // Unity keeps mappings from the old base when its controller reference changes.
            var rebuilt = new AnimatorOverrideController(controller) { name = overrides.name };
            try
            {
                rebuilt.ApplyOverrides(clips);
                EditorUtility.CopySerialized(rebuilt, overrides);
                EditorUtility.SetDirty(overrides);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rebuilt);
            }

            return overrides;
        }

        private static AnimatorController ConfigureController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                if (!AssetDatabase.CopyAsset(LegacyControllerPath, ControllerPath))
                    throw new InvalidOperationException($"Could not create the battle Animator at '{ControllerPath}'.");

                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            }

            controller.name = "BattleView";
            var machine = controller.layers[0].stateMachine;
            var idle = machine.states.Single(child => child.state.name == "Idle").state;
            machine.defaultState = idle;

            foreach (var child in machine.states)
            {
                var state = child.state;
                var stateName = state.name switch
                {
                    "AttackShoot" => "AttackLow",
                    "AttackSlash" => "AttackMiddle",
                    "AttackMagic" => "AttackHigh",
                    _ => state.name
                };
                if (state.name != stateName)
                {
                    state.name = stateName;
                    EditorUtility.SetDirty(state);
                }

                // Bind each slot to the sprite property without sharing any character artwork.
                var slot = state.motion as AnimationClip;
                if (slot == null || AssetDatabase.GetAssetPath(slot) != ControllerPath)
                {
                    slot = new AnimationClip { name = state.name };
                    AssetDatabase.AddObjectToAsset(slot, controller);
                    state.motion = slot;
                    EditorUtility.SetDirty(state);
                }
                else if (slot.name != state.name)
                {
                    slot.name = state.name;
                    EditorUtility.SetDirty(slot);
                }

                if (AnimationUtility.GetObjectReferenceCurve(slot, BodySpriteBinding) is not { Length: > 0 })
                {
                    AnimationUtility.SetObjectReferenceCurve(slot, BodySpriteBinding, new[]
                    {
                        new ObjectReferenceKeyframe { time = 0f },
                        new ObjectReferenceKeyframe { time = 1f }
                    });
                }

                var settings = AnimationUtility.GetAnimationClipSettings(slot);
                if (settings.loopTime != (state == idle))
                {
                    settings.loopTime = state == idle;
                    AnimationUtility.SetAnimationClipSettings(slot, settings);
                }

                if (!OneShotStates.Contains(state.name) || state.transitions.Any(transition =>
                    transition.destinationState == idle && transition.hasExitTime && transition.conditions.Length == 0))
                    continue;

                var exit = state.AddTransition(idle);
                exit.hasExitTime = true;
                exit.exitTime = 1f;
                exit.hasFixedDuration = true;
                exit.duration = 0f;
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        internal static void ConfigureMonsterPreviews()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            if (catalog == null || !catalog.Monsters.Any(definition => definition.Id == DefaultPreviewMonsterId))
                return;

            foreach (var path in new[] { BattleScenePath, BuildBattleScenePath })
            {
                var scene = SceneManager.GetSceneByPath(path);
                var openedByTool = !scene.isLoaded;
                if (openedByTool) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var initializer = scene.GetRootGameObjects()
                        .Select(root => root.GetComponent<BattleSessionInitializer>()).SingleOrDefault(item => item != null);
                    if (initializer == null) continue;

                    var serialized = new SerializedObject(initializer);
                    var preview = serialized.FindProperty("previewMonster");
                    var previewId = serialized.FindProperty("previewMonsterId");
                    if (!string.IsNullOrEmpty(previewId.stringValue) ||
                        preview.objectReferenceValue is not BattleMonsterData oldPreview ||
                        oldPreview.CombatantId is not ("mon_gob_001" or "mon_orc_001"))
                        continue;

                    if (scene.isDirty)
                        throw new InvalidOperationException($"'{path}' has unsaved changes. Save them before migrating the preview.");
                    previewId.stringValue = DefaultPreviewMonsterId;
                    preview.objectReferenceValue = null;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException($"Could not save '{path}'.");
                }
                finally
                {
                    if (openedByTool) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void ConfigureScene(BattleCharacterData hero, Material material)
        {
            var scene = SceneManager.GetSceneByPath(BattleScenePath);
            var openedByTool = !scene.isLoaded;
            if (openedByTool)
                scene = EditorSceneManager.OpenScene(BattleScenePath, OpenSceneMode.Additive);

            try
            {
                var camera = scene.GetRootGameObjects().Select(root => root.GetComponent<Camera>()).Single(item => item != null);
                var session = scene.GetRootGameObjects().SingleOrDefault(root => root.name == "BattleSession");
                if (session == null)
                {
                    session = new GameObject("BattleSession");
                    SceneManager.MoveGameObjectToScene(session, scene);
                }
                var newInitializer = !session.TryGetComponent<BattleSessionInitializer>(out var initializer);
                if (newInitializer)
                    initializer = session.AddComponent<BattleSessionInitializer>();

                var presentation = BattlePresentationSetup.LoadOrCreate();
                var heroSlot = ConfigureSlot(session.transform, camera, "HeroSlot", presentation, presentation.HeroFootPosition);
                var enemySlot = ConfigureSlot(session.transform, camera, "EnemySlot", presentation, presentation.MonsterFootPosition);

                ConfigureGround(scene, camera, heroSlot.position.y, material);

                var serialized = new SerializedObject(initializer);
                serialized.FindProperty("catalog").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath) ??
                    throw new InvalidOperationException("Battle requires the existing CombatantCatalog.");
                serialized.FindProperty("heroSlot").objectReferenceValue = heroSlot;
                serialized.FindProperty("enemySlot").objectReferenceValue = enemySlot;
                if (newInitializer)
                {
                    serialized.FindProperty("previewCharacter").objectReferenceValue = hero;
                    serialized.FindProperty("previewMonsterId").stringValue = DefaultPreviewMonsterId;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException($"Could not save '{BattleScenePath}'.");
            }
            finally
            {
                if (openedByTool) EditorSceneManager.CloseScene(scene, true);
            }

            var scenes = EditorBuildSettings.scenes;
            if (!scenes.Any(item => item.path == BattleScenePath))
                EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(BattleScenePath, true)).ToArray();
        }

        private static void ConfigureGround(Scene scene, Camera camera, float groundY, Material material)
        {
            var existing = scene.GetRootGameObjects().SingleOrDefault(root => root.name == "BattleGround");
            if (existing != null)
            {
                existing.GetComponent<SpriteRenderer>().sharedMaterial = material;
                return;
            }

            if (!File.Exists(GroundSpritePath))
            {
                var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                try
                {
                    pixel.SetPixel(0, 0, Color.white);
                    pixel.Apply();
                    File.WriteAllBytes(GroundSpritePath, pixel.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(pixel);
                }

                AssetDatabase.ImportAsset(GroundSpritePath, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(GroundSpritePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 1;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            var ground = new GameObject("BattleGround");
            SceneManager.MoveGameObjectToScene(ground, scene);
            ground.transform.position = new Vector3(camera.transform.position.x, groundY - camera.orthographicSize, 0.1f);
            ground.transform.localScale = new Vector3(camera.orthographicSize * 10f, camera.orthographicSize * 2f, 1f);
            var renderer = ground.AddComponent<SpriteRenderer>();
            renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(GroundSpritePath);
            renderer.sharedMaterial = material;
            renderer.sortingOrder = -10;
            renderer.color = new Color32(57, 70, 58, 255);
        }

        private static Transform ConfigureSlot(Transform parent, Camera camera, string name,
            BattlePresentation presentation, Vector2 referencePosition)
        {
            var slot = parent.Find(name);
            if (slot == null)
            {
                slot = new GameObject(name).transform;
                slot.SetParent(parent, false);
            }
            BattlePresentationSetup.PlaceSlot(slot, camera, presentation, referencePosition);
            return slot;
        }
    }
}
