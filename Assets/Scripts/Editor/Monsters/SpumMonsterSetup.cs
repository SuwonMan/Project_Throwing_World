using System;
using System.Collections.Generic;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    // SPUM 원본은 읽기만 하고, 게임용 Controller와 Prefab을 별도 경로에 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 몬스터 ID와 외형의 연결은 Monster.csv의 prefab_id가 원본입니다. 여기서는 prefab_id와 SPUM 원본만 연결합니다.
    public static class SpumMonsterSetup
    {
        internal const string SourceFolder = "Assets/SPUM/Resources/Units";
        internal const string OutputFolder = "Assets/Prefabs/SpumBattle";
        private const string SpriteMaterialPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        private const string FootPivotName = "FootPivot";
        private static readonly string[] OneShotStates = { "AttackHigh", "AttackMiddle", "AttackLow", "Hit" };

        // 말을 탄 유닛은 계층, 클립, 발 위치가 달라 Controller를 따로 둡니다.
        internal sealed class Rig
        {
            internal string ControllerPath;
            // 원본 Idle에서 가장 낮은 발바닥과 Animator 원점의 간격(캐릭터 원본 픽셀 단위)입니다.
            internal float FootGapSourcePixels;
            // SPUM_Prefabs.ATTACK_List의 순서에 의존하지 않고 실제 클립 파일을 지정합니다.
            internal (string state, string field, string path)[] Motions;
        }

        private const string UnitClips = "Assets/SPUM/Resources/Addons/Legacy/0_Unit/1_Animation/";
        private const string HorseClips = "Assets/SPUM/Resources/Addons/Legacy/1_Horse/1_Animation/";

        internal static readonly Rig Unit = new()
        {
            ControllerPath = OutputFolder + "/SpumBattleView.controller",
            FootGapSourcePixels = 0.5f,
            Motions = new[]
            {
                ("Idle", "idle", UnitClips + "00_Idle/0_idle.anim"),
                ("AttackHigh", "attackHigh", UnitClips + "02_Attack/02_MagicAttack/0_Attack_Magic.anim"),
                ("AttackMiddle", "attackMiddle", UnitClips + "02_Attack/00_MeleeAttack/0_Attack_Normal.anim"),
                ("AttackLow", "attackLow", UnitClips + "02_Attack/01_LongRangeAttack/0_Attack_Bow.anim"),
                ("Hit", "hit", UnitClips + "03_Damaged/0_Damaged.anim"),
                ("Death", "death", UnitClips + "04_Death/0_Die.anim")
            }
        };

        internal static readonly Rig Horse = new()
        {
            ControllerPath = OutputFolder + "/SpumHorseBattleView.controller",
            // 말의 Idle은 가장 낮은 픽셀이 원점보다 배율 2에서 3px 아래입니다.
            FootGapSourcePixels = -0.375f,
            Motions = new[]
            {
                ("Idle", "idle", HorseClips + "00_Idle/0_idle.anim"),
                ("AttackHigh", "attackHigh", HorseClips + "02_Attack/02_MagicAttack/2_Attack_Magic.anim"),
                ("AttackMiddle", "attackMiddle", HorseClips + "02_Attack/00_MeleeAttack/2_Attack_Normal.anim"),
                ("AttackLow", "attackLow", HorseClips + "02_Attack/01_LongRangeAttack/2_Attack_Bow.anim"),
                ("Hit", "hit", HorseClips + "03_Damaged/3_damaged.anim"),
                ("Death", "death", HorseClips + "04_Death/4_Death.anim")
            }
        };

        internal static readonly IReadOnlyList<(string prefabId, string source, Rig rig)> Monsters = new[]
        {
            ("SPUM_Goblin_Default", "MOB_GOB_DEFAULT", Unit),
            ("SPUM_Kobold_Default", "MOB_KOBOLD_DEFAULT", Unit),
            ("SPUM_Bandit_Default", "MOB_BANDIT_DEFAULT", Unit),
            ("SPUM_Goblin_Archer", "MOB_GOB_ARCHER", Unit),
            ("SPUM_Kobold_Archer", "MOB_KOBOLD_ARCHER", Unit),
            ("SPUM_Bandit_Archer", "MOB_BANDIT_ARCHER", Horse),
            ("SPUM_Troll_Default", "MOB_TROLL_DEFAULT", Unit),
            ("SPUM_Goblin_King", "MOB_GOB_KING", Unit),
            ("SPUM_DevilSL_Default", "MOB_DEVILSL_DEFAULT", Horse),
            ("SPUM_DevilSC_Default", "MOB_DEVELSC_DEFAULT", Unit),
            ("SPUM_Lizardman_Default", "MOB_LIZARDMAN_DEFAULT", Unit),
            ("SPUM_Lizardman_Soldier", "MOB_LIZARDMAN_SOLDIER", Unit)
        };

        // 기존 시트 방식은 BattleTest의 레거시 미리보기에만 남깁니다.
        internal static readonly IReadOnlyList<string> LegacyPreviewNames = new[]
        {
            "Goblin_1", "Kobold_1", "Bandit_1", "GoblinArcher_1", "KoboldArcher_1", "BanditArcher_1", "Troll_1", "DevilSL_1"
        };

        internal static string PrefabPath(string prefabId) => $"{OutputFolder}/{prefabId}.prefab";
        internal static string SourcePath(string source) => $"{SourceFolder}/{source}.prefab";
        internal static string LegacyPrefabPath(string name) => $"Assets/Prefabs/{name}.prefab";

        [MenuItem("Tools/Throwing World/Configure SPUM Monsters")]
        public static void Configure()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath) ??
                throw new InvalidOperationException("Could not load the URP 2D sprite material.");
            // 모든 원본을 먼저 검사해, 일부만 생성되는 상황을 막습니다.
            var inputs = Monsters.Select(monster =>
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath(monster.source)) ??
                    throw new InvalidOperationException($"SPUM source prefab not found: {SourcePath(monster.source)}");
                var clips = LoadClips(monster.rig);
                ValidateSource(source, clips);
                return (monster, source, clips);
            }).ToArray();

            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/Prefabs", "SpumBattle");
            var controllers = inputs.GroupBy(input => input.monster.rig)
                .ToDictionary(group => group.Key, group => ConfigureController(group.Key, group.First().clips));
            foreach (var (monster, source, clips) in inputs)
            {
                var prefab = ConfigurePrefab(monster.prefabId, monster.rig, source, controllers[monster.rig], clips, material);
                ConfigureTextureImports(prefab);
            }
            ConfigureTestScene();
            AssetDatabase.SaveAssets();
        }

        // SPUM 일부 텍스처는 Android에서 16비트나 손실 압축 형식이 됩니다. 16비트 형식은 sRGB 샘플링이 없어
        // Linear 색 공간에서 색이 밝게 뜨고(짙은 초록 → 옅은 청록), 압축은 작은 픽셀 아트의 색을 바꿉니다.
        // 몬스터가 쓰는 텍스처만 Android에서 RGBA32 비압축으로 맞춥니다. PNG 원본은 수정하지 않습니다.
        private static void ConfigureTextureImports(GameObject prefab)
        {
            var paths = prefab.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(renderer => renderer.sprite != null)
                .Select(renderer => AssetDatabase.GetAssetPath(renderer.sprite.texture)).Distinct();
            foreach (var path in paths)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (KeepsSourceColorsOnAndroid(importer)) continue;

                var android = importer.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.format = TextureImporterFormat.RGBA32;
                android.textureCompression = TextureImporterCompression.Uncompressed;
                android.crunchedCompression = false;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
                Debug.Log($"SPUM texture Android format changed to RGBA32: {path}");
            }
        }

        internal static bool KeepsSourceColorsOnAndroid(TextureImporter importer)
        {
            var android = importer.GetPlatformTextureSettings("Android");
            if (android.overridden)
                return android.format is TextureImporterFormat.RGBA32 or TextureImporterFormat.RGB24;
            var fallback = importer.GetDefaultPlatformTextureSettings();
            return fallback.textureCompression == TextureImporterCompression.Uncompressed &&
                fallback.format is TextureImporterFormat.Automatic or TextureImporterFormat.RGBA32 or
                    TextureImporterFormat.RGB24;
        }

        private static Dictionary<string, AnimationClip> LoadClips(Rig rig) => rig.Motions.ToDictionary(
            motion => motion.state,
            motion => AssetDatabase.LoadAssetAtPath<AnimationClip>(motion.path) ??
                throw new InvalidOperationException($"Missing SPUM {motion.state} clip: {motion.path}"));

        // 원본마다 Animator 노드 이름이 UnitRoot 또는 HorseRoot입니다.
        private static Animator RequireSourceAnimator(GameObject source)
        {
            var animators = source.GetComponentsInChildren<Animator>(true);
            if (animators.Length != 1 || animators[0].transform.parent != source.transform)
                throw new InvalidOperationException($"{source.name}: expected one Animator directly below the SPUM root.");
            return animators[0];
        }

        private static void ValidateSource(GameObject source, IReadOnlyDictionary<string, AnimationClip> clips)
        {
            foreach (var node in source.GetComponentsInChildren<Transform>(true))
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject) != 0)
                    throw new InvalidOperationException($"{source.name}: missing script on '{node.name}'.");

            foreach (var component in source.GetComponentsInChildren<Component>(true))
            {
                var property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                        throw new InvalidOperationException(
                            $"{source.name}: broken reference {component.name}.{component.GetType().Name}.{property.propertyPath}");
            }

            var animatorRoot = RequireSourceAnimator(source).gameObject;

            foreach (var (state, clip) in clips.Select(pair => (pair.Key, pair.Value)))
            {
                // 투사체·사운드는 전투 규칙이 발생시키므로 클립 이벤트가 있으면 중복 가능성을 검토해야 합니다.
                if (AnimationUtility.GetAnimationEvents(clip).Length != 0)
                    throw new InvalidOperationException($"SPUM {state} clip '{clip.name}' has animation events. Review them first.");
                // 공격과 피격은 첫 반복이 끝나면 Controller가 Idle로 보내므로 원본의 반복 설정과 무관합니다.
                // 말의 활 공격과 피격 원본은 반복 설정이지만 수정하지 않습니다.
                var loops = AnimationUtility.GetAnimationClipSettings(clip).loopTime;
                if ((state == "Idle" && !loops) || (state == "Death" && loops))
                    throw new InvalidOperationException($"SPUM {state} clip '{clip.name}' has unexpected loop settings.");

                var bindings = AnimationUtility.GetCurveBindings(clip)
                    .Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)).ToArray();
                var unresolved = bindings.Where(binding =>
                        AnimationUtility.GetAnimatedObject(animatorRoot, binding) == null)
                    .Select(binding => $"{binding.path}:{binding.propertyName}").ToArray();
                if (unresolved.Length != 0)
                    Debug.LogWarning($"{source.name}: SPUM {state} clip '{clip.name}' has {unresolved.Length}/{bindings.Length} bindings " +
                        $"that do not resolve on this unit: {string.Join(", ", unresolved.Take(12))}");
                else
                    Debug.Log($"{source.name}: SPUM {state} clip '{clip.name}': {clip.length:F3}s, all {bindings.Length} bindings resolve.");
            }
        }

        private static AnimatorController ConfigureController(Rig rig, IReadOnlyDictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(rig.ControllerPath) ??
                AnimatorController.CreateAnimatorControllerAtPath(rig.ControllerPath);
            var machine = controller.layers[0].stateMachine;
            var states = rig.Motions.ToDictionary(motion => motion.state, motion =>
            {
                var state = machine.states.Select(child => child.state).SingleOrDefault(item => item.name == motion.state)
                    ?? machine.AddState(motion.state);
                if (state.motion != clips[motion.state] || !state.writeDefaultValues || state.speed != 1f)
                {
                    state.motion = clips[motion.state];
                    state.writeDefaultValues = true;
                    state.speed = 1f;
                    EditorUtility.SetDirty(state);
                }
                return state;
            });
            var idle = states["Idle"];
            if (machine.defaultState != idle) machine.defaultState = idle;

            // 공격과 피격은 끝나면 Idle로 돌아갑니다. 사망은 마지막 자세를 유지합니다.
            foreach (var name in OneShotStates)
            {
                var state = states[name];
                if (state.transitions.Length != 0) continue;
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

        private static GameObject ConfigurePrefab(string prefabId, Rig rig, GameObject source,
            RuntimeAnimatorController controller, IReadOnlyDictionary<string, AnimationClip> clips, Material material)
        {
            var path = PrefabPath(prefabId);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                var preview = EditorSceneManager.NewPreviewScene();
                try
                {
                    var created = BuildHierarchy(prefabId, source, preview);
                    ApplySettings(path, created, rig, controller, clips, material);
                    return PrefabUtility.SaveAsPrefabAsset(created, path) ??
                        throw new InvalidOperationException($"Could not save '{path}'.");
                }
                finally { EditorSceneManager.ClosePreviewScene(preview); }
            }

            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ApplySettings(path, contents, rig, controller, clips, material);
                return PrefabUtility.SaveAsPrefabAsset(contents, path) ??
                    throw new InvalidOperationException($"Could not save '{path}'.");
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }

        // Root(CombatantView·히트박스) / Model(고정 보정) / VisualScale(사용자 배율·방향) / FootPivot(발 정렬) / UnitRoot·HorseRoot(SPUM Animator)
        // 일부 클립이 Animator Transform을 움직이므로 발 정렬은 부모인 FootPivot에 둡니다.
        private static GameObject BuildHierarchy(string prefabId, GameObject source, Scene preview)
        {
            var root = new GameObject(prefabId);
            SceneManager.MoveGameObjectToScene(root, preview);
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            var visual = new GameObject("VisualScale").transform;
            visual.SetParent(model, false);

            var foot = new GameObject(FootPivotName).transform;
            foot.SetParent(visual, false);

            var copy = UnityEngine.Object.Instantiate(source);
            try
            {
                var animatorRoot = RequireSourceAnimator(copy).transform;
                animatorRoot.SetParent(null, false);
                SceneManager.MoveGameObjectToScene(animatorRoot.gameObject, preview);
                animatorRoot.SetParent(foot, false);
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }

            // SpritePos는 Editor에서만 위치를 스냅하고, SPUM_MatchingList는 캐릭터 편집용입니다.
            // 게임용 사본에서만 제거해 Editor와 Player의 동작을 같게 합니다.
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour.GetType().Name is "SpritePos" or "SPUM_MatchingList")
                    UnityEngine.Object.DestroyImmediate(behaviour);

            var view = root.AddComponent<CombatantView>();
            // Goblin_1과 같은 값입니다. 몬스터는 faceRight=true로 생성되어 원본 방향을 그대로 사용합니다.
            var settings = new SerializedObject(view);
            settings.FindProperty("spriteFacesRight").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        private static void ApplySettings(string path, GameObject root, Rig rig, RuntimeAnimatorController controller,
            IReadOnlyDictionary<string, AnimationClip> clips, Material material)
        {
            var model = root.transform.Find("Model");
            var visual = model != null ? model.Find("VisualScale") : null;
            var foot = visual != null ? visual.Find(FootPivotName) : null;
            var animator = foot != null && foot.childCount == 1 ? foot.GetChild(0).GetComponent<Animator>() : null;
            if (animator == null)
                throw new InvalidOperationException($"{path}: expected Model/VisualScale/{FootPivotName}/<SPUM Animator>.");
            // 캐릭터의 Root는 두 계열에 모두 있고 원본 배율이 0.8입니다. 말 부위의 원본 배율은 1.0입니다.
            var spumRoot = animator.GetComponentsInChildren<Transform>(true).Single(part => part.name == "Root");

            // 기존 전투원과 같은 기준(캐릭터 원본 1픽셀 = sourcePixelScale 화면 픽셀)에 Root의 authored 배율을 보정합니다.
            // 사용자 배율(CombatantView.visualScale)은 VisualScale에 별도로 곱합니다.
            var body = spumRoot.GetComponentsInChildren<SpriteRenderer>(true)
                .Single(renderer => renderer.name == "Body" && renderer.sprite != null);
            var pixelsPerUnit = body.sprite.pixelsPerUnit;
            var authored = spumRoot.localScale.x;
            var correction = BattlePresentationSetup.LoadOrCreate().WorldSpriteScale(pixelsPerUnit) / authored;
            root.transform.localScale = Vector3.one;
            model.localScale = new Vector3(correction, correction, 1f);
            // VisualScale의 자식이므로 발 정렬도 사용자 배율을 따라갑니다. Model의 위치는 외형 오프셋 조절용으로 남깁니다.
            foot.localPosition = new Vector3(0f, -rig.FootGapSourcePixels / pixelsPerUnit * authored, 0f);

            if (!root.TryGetComponent<BoxCollider2D>(out var hitbox)) hitbox = root.AddComponent<BoxCollider2D>();
            hitbox.isTrigger = true;
            hitbox.size = new Vector2(1f, 2f);
            hitbox.offset = new Vector2(0f, 1f);

            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            // 일부 클립은 Animator Transform을 옮깁니다. 비활성화할 때 기본 자세를 복원하지 않으면
            // 재활성화 시 옮겨진 값이 새 기본값이 되어 Idle에서도 외형이 밀립니다.
            animator.writeDefaultValuesOnDisable = true;

            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
                renderer.sharedMaterial = material;

            if (!root.TryGetComponent<CombatantVisual>(out var spum)) spum = root.AddComponent<CombatantVisual>();
            var settings = new SerializedObject(spum);
            settings.FindProperty("animator").objectReferenceValue = animator;
            settings.FindProperty("scaleRoot").objectReferenceValue = visual;
            foreach (var motion in rig.Motions)
                settings.FindProperty(motion.field).objectReferenceValue = clips[motion.state];
            settings.ApplyModifiedPropertiesWithoutUndo();

            var issue = root.GetComponent<CombatantView>().FindPrefabIssue();
            if (issue != null) throw new InvalidOperationException($"{path}: {issue}");
            Debug.Log($"{root.name} fixed correction: {pixelsPerUnit} PPU, authored Root scale {authored}, Model scale {correction:F6}.");
        }

        // 카탈로그 몬스터(SPUM, 파츠 조립)는 드롭다운에 몬스터 목록으로 나오므로 미리보기 목록에서 뺍니다.
        private static bool IsCatalogMonsterPrefab(string path) => MonsterPrefabLocator.SearchFolders.Any(folder =>
            path.StartsWith(folder + "/", StringComparison.Ordinal));

        // BattleTest의 미리보기 목록에는 기존 시트 프리팹(레거시)을 둡니다. SPUM은 카탈로그 몬스터로 표시됩니다.
        private static void ConfigureTestScene()
        {
            var legacy = LegacyPreviewNames.Select(name =>
                AssetDatabase.LoadAssetAtPath<GameObject>(LegacyPrefabPath(name)) ??
                    throw new InvalidOperationException($"Missing legacy battle prefab: {LegacyPrefabPath(name)}")).ToArray();
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(BattleTestSceneSetup.ScenePath);
            var opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(BattleTestSceneSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                var menu = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleTestMenu>(true)).Single();
                var data = new SerializedObject(menu);
                var previews = data.FindProperty("monsterPreviewPrefabs");
                var current = Enumerable.Range(0, previews.arraySize)
                    .Select(i => (GameObject)previews.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                // 레거시를 정해진 순서로 두고, 직접 추가한 다른 항목은 뒤에 보존합니다.
                var desired = legacy.Concat(current.Where(item => item != null && !legacy.Contains(item) &&
                    !IsCatalogMonsterPrefab(AssetDatabase.GetAssetPath(item)))).ToArray();
                if (current.SequenceEqual(desired)) return;

                if (scene.isDirty)
                    throw new InvalidOperationException("Save the BattleTest scene before configuring its legacy previews.");
                previews.arraySize = desired.Length;
                for (var i = 0; i < desired.Length; i++)
                    previews.GetArrayElementAtIndex(i).objectReferenceValue = desired[i];
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save " + BattleTestSceneSetup.ScenePath);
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
    }
}
