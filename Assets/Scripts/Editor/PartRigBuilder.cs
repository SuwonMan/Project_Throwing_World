using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    // 한 파츠의 배치 정보입니다. 좌표는 원본 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고, 파츠 PNG는 사방에 1px 여백이 있습니다.
    internal sealed class RigPart
    {
        internal string Name, File;
        internal string Parent; // null이면 리그 바로 아래입니다. 부모를 자식보다 먼저 나열해야 합니다.
        internal Vector2 Placement; // 원본 이미지 속 PNG의 왼쪽 위
        internal Vector2 Pivot;
        internal int Order; // 뒤에서 앞 순서
        internal bool Animated = true;
        internal Vector2[] Pixels; // 불투명 픽셀 중심의 원본 좌표. 스프라이트를 가져올 때 채웁니다.
    }

    // 파츠별 x, y(아래가 +), 각도(Unity와 같이 반시계가 +)입니다.
    internal sealed class RigPose
    {
        private readonly Dictionary<string, Vector3> values = new();

        internal Vector3 this[string part]
        {
            get => values.TryGetValue(part, out var value) ? value : Vector3.zero;
            set => values[part] = value;
        }
    }

    internal sealed class RigMotion
    {
        internal string State; // Controller 상태 이름 (Idle, AttackHigh, ...)
        internal float Length;
        internal Func<float, RigPose> Pose;
        internal bool Loop;
    }

    internal sealed class RigSpec
    {
        internal string Name; // 에셋 이름과 폴더 이름입니다. 예: SiegeGolem
        internal string RigObjectName;
        internal string Label; // 로그에 쓰는 이름
        internal RigPart[] Parts;
        internal Vector2 FootOrigin; // 발바닥 중앙의 원본 좌표
        internal string PreviewDataMonsterId; // 정식 데이터가 생기기 전 BattleTest에서 빌려 올 몬스터
        internal float AttackBlendIn, DeathBlendIn, AttackBlendOut;
        internal float ShadowCenterX, ShadowWidth; // 그림자의 중심 x와 너비(원본 픽셀)
        internal Action<RigPose> AdjustSample; // 각 프레임을 클립에 쓰기 전에 보정합니다. 선택 사항입니다.

        internal string Folder => "Assets/Art/Monsters/" + Name;
        internal string SpriteFolder => Folder + "/Sprites";
        internal string AnimationFolder => Folder + "/Animations";
        internal string ControllerPath => AnimationFolder + "/" + Name + ".controller";
        internal string PrefabPath => Folder + "/" + Name + "_Preview.prefab";
    }

    // 파츠 PNG를 Transform으로 움직이는 몬스터의 클립·Controller·Prefab을 만듭니다.
    // 몬스터마다 다른 부분(파츠 표, 동작 값, 발 위치)은 RigSpec과 RigMotion으로 받습니다. 다시 실행해도 같은 에셋을 갱신합니다.
    internal static class PartRigBuilder
    {
        internal const float PixelsPerUnit = 32f;
        internal const int FrameRate = 60;
        // 원본 1픽셀 = 6 화면 픽셀 (sourcePixelScale 4 × 1.5, 1920x1080 기준)
        private const float DefaultVisualScale = 1.5f;
        // SPUM 전투원 프리팹의 SortingGroup 값입니다. 투사체(1)보다 앞에 그려지는 것도 같습니다.
        private const int SortingGroupOrder = 5;
        // SPUM 전투원의 바닥 그림자 스프라이트와 모양(너비:높이)·색입니다.
        private const string ShadowSpritePath = "Assets/SPUM/Core/Basic_Resources/Ect/Shadow.png";
        private const float ShadowHeightRatio = 0.3f;
        private const int ShadowSortingOrder = -50;
        private static readonly Color ShadowColor = new(0f, 0f, 0f, 0.56078434f);
        private const string SpriteMaterialPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

        internal static void Configure(RigSpec spec, IReadOnlyList<RigMotion> motions)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath) ??
                throw new InvalidOperationException("Could not load the URP 2D sprite material.");
            var shadow = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowSpritePath) ??
                throw new InvalidOperationException($"Could not load the shadow sprite: {ShadowSpritePath}");
            var sprites = spec.Parts.ToDictionary(part => part.Name, part => ImportSprite(spec, part));
            if (!AssetDatabase.IsValidFolder(spec.AnimationFolder))
                AssetDatabase.CreateFolder(spec.Folder, "Animations");

            var clips = motions.ToDictionary(motion => motion.State, motion => SaveClip(spec, motion));
            var prefab = SavePrefab(spec, sprites, shadow, SaveController(spec, clips), clips, material);
            AddToBattleTest(spec, prefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"{spec.Label} preview configured: {spec.PrefabPath}");
        }

        // 아래가 +Y인 원본 좌표에서 화면 기준 반시계로 회전합니다.
        internal static Vector2 Rotate(Vector2 value, float degrees)
        {
            var radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
            return new Vector2(value.x * cos + value.y * sin, -value.x * sin + value.y * cos);
        }

        private static Sprite ImportSprite(RigSpec spec, RigPart part)
        {
            var path = $"{spec.SpriteFolder}/{part.File}.png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing {spec.Label} part: {path}");

            var texture = new Texture2D(2, 2);
            int width, height;
            try
            {
                texture.LoadImage(File.ReadAllBytes(path));
                width = texture.width;
                height = texture.height;
                var colors = texture.GetPixels32();
                var origin = part.Placement - Vector2.one;
                var opaque = new List<Vector2>();
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                        if (colors[y * width + x].a > 127)
                            opaque.Add(origin + new Vector2(x + 0.5f, height - y - 0.5f));
                part.Pixels = opaque.ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }

            var local = part.Pivot - (part.Placement - Vector2.one);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Sprite;
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = PixelsPerUnit;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = new Vector2(local.x / width, 1f - local.y / height);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.filterMode = FilterMode.Point;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.mipmapEnabled = false;
            settings.alphaIsTransparency = true;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);
            // Android에서도 작은 픽셀 아트의 색이 바뀌지 않도록 압축하지 않습니다.
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path) ??
                throw new InvalidOperationException($"Could not import {spec.Label} sprite: {path}");
        }

        // 리그 기준 클립 경로입니다.
        private static string PartPath(RigSpec spec, RigPart part) =>
            part.Parent == null
                ? part.Name
                : PartPath(spec, spec.Parts.Single(item => item.Name == part.Parent)) + "/" + part.Name;

        // 부모(상위 파츠 또는 발 원점) 기준의 Unity 로컬 좌표입니다.
        private static Vector2 LocalPosition(RigSpec spec, RigPart part, Vector2 offset)
        {
            var parent = part.Parent == null
                ? spec.FootOrigin
                : spec.Parts.Single(item => item.Name == part.Parent).Pivot;
            var delta = part.Pivot - parent + offset;
            return new Vector2(delta.x, -delta.y) / PixelsPerUnit;
        }

        private static AnimationClip SaveClip(RigSpec spec, RigMotion motion)
        {
            var path = $"{spec.AnimationFolder}/{motion.State}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            var isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            clip.ClearCurves();
            clip.frameRate = FrameRate;

            var frames = Mathf.RoundToInt(motion.Length * FrameRate);
            var samples = new RigPose[frames + 1];
            for (var i = 0; i <= frames; i++)
            {
                samples[i] = motion.Pose(i == frames ? motion.Length : (float)i / FrameRate);
                spec.AdjustSample?.Invoke(samples[i]);
            }

            foreach (var part in spec.Parts.Where(item => item.Animated))
            {
                var partPath = PartPath(spec, part);
                var positions = samples.Select(pose => LocalPosition(spec, part, pose[part.Name])).ToArray();
                SetCurve(clip, partPath, "m_LocalPosition.x", positions.Select(value => value.x).ToArray());
                SetCurve(clip, partPath, "m_LocalPosition.y", positions.Select(value => value.y).ToArray());
                SetCurve(clip, partPath, "m_LocalPosition.z", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.x", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.y", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.z", samples.Select(pose => pose[part.Name].z).ToArray());
            }

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = motion.Loop;
            settings.stopTime = motion.Length;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (isNew) AssetDatabase.CreateAsset(clip, path);
            else EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void SetCurve(AnimationClip clip, string path, string property, float[] values)
        {
            var curve = new AnimationCurve(values.Select((value, i) => new Keyframe((float)i / FrameRate, value)).ToArray());
            for (var i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
        }

        private static AnimatorController SaveController(RigSpec spec, IReadOnlyDictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(spec.ControllerPath) ??
                AnimatorController.CreateAnimatorControllerAtPath(spec.ControllerPath);
            var machine = controller.layers[0].stateMachine;
            var states = clips.ToDictionary(pair => pair.Key, pair =>
            {
                var state = machine.states.Select(child => child.state).SingleOrDefault(item => item.name == pair.Key)
                    ?? machine.AddState(pair.Key);
                state.motion = pair.Value;
                state.writeDefaultValues = true;
                EditorUtility.SetDirty(state);
                return state;
            });
            machine.defaultState = states["Idle"];
            // 발사와 피격은 끝나면 Idle로 돌아갑니다. 발사만 섞이며 돌아가고, 사망은 마지막 자세를 유지합니다.
            foreach (var name in new[] { "AttackHigh", "AttackMiddle", "AttackLow", "Hit" })
            {
                var exit = states[name].transitions.SingleOrDefault() ?? states[name].AddTransition(states["Idle"]);
                exit.hasExitTime = true;
                exit.exitTime = 1f;
                exit.hasFixedDuration = true;
                exit.duration = name == "Hit" ? 0f : spec.AttackBlendOut;
                EditorUtility.SetDirty(exit);
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        // Root(CombatantView·히트박스) / Model(고정 보정) / VisualScale(사용자 배율) / FootPivot / 리그(Animator)
        // 히트박스는 루트에 고정된 1×2이고 외형(Model 아래)과 무관합니다. 외형의 크기·위치·그림자는 판정에 영향을 주지 않습니다.
        private static GameObject SavePrefab(RigSpec spec, IReadOnlyDictionary<string, Sprite> sprites, Sprite shadowSprite,
            RuntimeAnimatorController controller, IReadOnlyDictionary<string, AnimationClip> clips, Material material)
        {
            var isNew = AssetDatabase.LoadAssetAtPath<GameObject>(spec.PrefabPath) == null;
            var preview = isNew ? EditorSceneManager.NewPreviewScene() : default;
            GameObject root;
            if (isNew)
            {
                root = new GameObject(Path.GetFileNameWithoutExtension(spec.PrefabPath));
                SceneManager.MoveGameObjectToScene(root, preview);
            }
            else root = PrefabUtility.LoadPrefabContents(spec.PrefabPath);

            try
            {
                var model = Child(root.transform, "Model");
                var visual = Child(model, "VisualScale");
                var rig = Child(Child(visual, "FootPivot"), spec.RigObjectName);
                var correction = BattlePresentationSetup.LoadOrCreate().WorldSpriteScale(PixelsPerUnit);
                model.localScale = new Vector3(correction, correction, 1f);
                // 파츠와 그림자의 정렬 순서가 다른 전투원이나 투사체와 섞이지 않게 묶습니다.
                GetOrAdd<SortingGroup>(rig.gameObject).sortingOrder = SortingGroupOrder;

                var nodes = new Dictionary<string, Transform>();
                foreach (var part in spec.Parts)
                {
                    var node = Child(part.Parent == null ? rig : nodes[part.Parent], part.Name);
                    nodes[part.Name] = node;
                    node.localPosition = LocalPosition(spec, part, Vector2.zero);
                    var renderer = GetOrAdd<SpriteRenderer>(node.gameObject);
                    renderer.sprite = sprites[part.Name];
                    renderer.sortingOrder = part.Order;
                    renderer.sharedMaterial = material;
                }
                ConfigureShadow(spec, Child(rig, "Shadow"), shadowSprite, material);

                var animator = GetOrAdd<Animator>(rig.gameObject);
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.writeDefaultValuesOnDisable = true;

                var hitbox = GetOrAdd<BoxCollider2D>(root);
                hitbox.isTrigger = true;
                hitbox.size = new Vector2(1f, 2f);
                hitbox.offset = new Vector2(0f, 1f);

                if (!root.TryGetComponent<CombatantView>(out var view))
                {
                    view = root.AddComponent<CombatantView>();
                    // SPUM 몬스터와 같은 값입니다. faceRight=true로 생성되어 원본 방향(왼쪽 보기)을 그대로 씁니다.
                    Assign(view, data =>
                    {
                        data.FindProperty("spriteFacesRight").boolValue = true;
                        data.FindProperty("visualScale").floatValue = DefaultVisualScale;
                    });
                }

                Assign(GetOrAdd<BattlePreviewMonsterSource>(root),
                    data => data.FindProperty("monsterId").stringValue = spec.PreviewDataMonsterId);
                // CombatantVisual은 Animator·배율 Transform·여섯 클립만 참조합니다.
                Assign(GetOrAdd<CombatantVisual>(root), data =>
                {
                    data.FindProperty("animator").objectReferenceValue = animator;
                    data.FindProperty("scaleRoot").objectReferenceValue = visual;
                    foreach (var pair in clips)
                        data.FindProperty(char.ToLowerInvariant(pair.Key[0]) + pair.Key.Substring(1))
                            .objectReferenceValue = pair.Value;
                    data.FindProperty("attackBlendSeconds").floatValue = spec.AttackBlendIn;
                    data.FindProperty("deathBlendSeconds").floatValue = spec.DeathBlendIn;
                });

                var issue = root.GetComponent<CombatantView>().FindPrefabIssue();
                if (issue != null) throw new InvalidOperationException($"{spec.PrefabPath}: {issue}");
                return PrefabUtility.SaveAsPrefabAsset(root, spec.PrefabPath) ??
                    throw new InvalidOperationException($"Could not save '{spec.PrefabPath}'.");
            }
            finally
            {
                if (isNew) EditorSceneManager.ClosePreviewScene(preview);
                else PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // SPUM 전투원과 같은 그림자 스프라이트를 발 아래에 깝니다. 움직이는 파츠가 아니므로 클립이 건드리지 않습니다.
        private static void ConfigureShadow(RigSpec spec, Transform shadow, Sprite sprite, Material material)
        {
            var width = spec.ShadowWidth / PixelsPerUnit / sprite.bounds.size.x;
            shadow.localPosition = new Vector3((spec.ShadowCenterX - spec.FootOrigin.x) / PixelsPerUnit,
                0.5f / PixelsPerUnit, 0f);
            shadow.localScale = new Vector3(width, width * ShadowHeightRatio, 1f);
            var renderer = GetOrAdd<SpriteRenderer>(shadow.gameObject);
            renderer.sprite = sprite;
            renderer.color = ShadowColor;
            renderer.sortingOrder = ShadowSortingOrder;
            renderer.sharedMaterial = material;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = parent.Find(name);
            if (child != null) return child;
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component =>
            target.TryGetComponent<T>(out var component) ? component : target.AddComponent<T>();

        private static void Assign(UnityEngine.Object target, Action<SerializedObject> write)
        {
            using var data = new SerializedObject(target);
            write(data);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // BattleTest의 미리보기 목록에 추가만 합니다. 기존 항목과 순서는 바꾸지 않습니다.
        private static void AddToBattleTest(RigSpec spec, GameObject prefab)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(BattleTestSceneSetup.ScenePath);
            var opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(BattleTestSceneSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                var menu = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleTestMenu>(true)).Single();
                using var data = new SerializedObject(menu);
                var previews = data.FindProperty("monsterPreviewPrefabs");
                for (var i = 0; i < previews.arraySize; i++)
                    if (previews.GetArrayElementAtIndex(i).objectReferenceValue == prefab) return;

                if (scene.isDirty)
                    throw new InvalidOperationException($"Save the BattleTest scene before adding the {spec.Label} preview.");
                previews.arraySize++;
                previews.GetArrayElementAtIndex(previews.arraySize - 1).objectReferenceValue = prefab;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save " + BattleTestSceneSetup.ScenePath);
            }
            finally
            {
                if (opened)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    if (SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
    }
}
