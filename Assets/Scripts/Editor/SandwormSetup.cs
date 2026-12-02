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
    // 샌드웜의 파츠 PNG로 BattleTest 미리보기용 클립·Controller·Prefab을 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 동작 값은 이 파일이 원본입니다. 좌표는 원본 64x70 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고 각도는 Unity와 같이 반시계가 +입니다.
    // 몸통 마디는 Base > Middle > Neck > Head로 중첩해, 마디를 관절에서 돌려도 위 마디가 함께 따라옵니다.
    public static class SandwormSetup
    {
        private const string Folder = "Assets/Art/Monsters/Sandworm";
        private const string SpriteFolder = Folder + "/Sprites";
        private const string AnimationFolder = Folder + "/Animations";
        private const string ControllerPath = AnimationFolder + "/Sandworm.controller";
        private const string PrefabPath = Folder + "/Sandworm_Preview.prefab";
        private const string SpriteMaterialPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        // 세 라인을 모두 쓰는 몬스터를 빌려야 세 가지 발사 모션을 볼 수 있습니다.
        private const string PreviewDataMonsterId = "mon_troll_default";
        private const float PixelsPerUnit = 32f;
        // 원본 1픽셀 = 6 화면 픽셀 (sourcePixelScale 4 × 1.5, 1920x1080 기준)
        private const float DefaultVisualScale = 1.5f;
        private const int FrameRate = 60;
        private const float IdleLength = 1.6f;
        private const float AttackLength = 44f / FrameRate;
        private const float HitLength = 0.3f;
        private const float DeathLength = 1.3f;
        // 대기 자세에서 겹쳐 넘어가는 시간과, 발사가 끝나고 대기로 섞이는 시간입니다.
        private const float AttackBlendIn = 0.08f;
        private const float AttackBlendOut = 0.25f;
        private const float DeathBlendIn = 0.1f;
        // 돌의 아랫선이 바닥입니다.
        private static readonly Vector2 FootOrigin = new(35f, 64f);

        private sealed class Part
        {
            internal string Name, Parent; // Parent가 null이면 WormRig 바로 아래입니다.
            internal Vector2 Placement; // PNG의 원본 배치. PNG는 사방에 1px 여백이 있습니다.
            internal Vector2 Pivot;
            internal int Order;
            internal bool Animated;
        }

        // 부모를 자식보다 먼저 적습니다. Order는 뒤에서 앞 순서이며, 돌(Rocks)은 움직이지 않습니다.
        private static Part[] CreateParts() => new[]
        {
            NewPart("Base", null, 23, 43, 28f, 62f, 0, true),
            NewPart("Rocks", null, 12, 54, 35f, 64f, 1, false),
            NewPart("Middle", "Base", 24, 26, 38f, 52f, 2, true),
            NewPart("Neck", "Middle", 23, 16, 37.5f, 36f, 3, true),
            NewPart("Head", "Neck", 10, 2, 34f, 27f, 4, true)
        };

        private static Part NewPart(string name, string parent, float x, float y, float pivotX, float pivotY,
            int order, bool animated) => new()
        {
            Name = name, Parent = parent, Placement = new Vector2(x, y), Pivot = new Vector2(pivotX, pivotY),
            Order = order, Animated = animated
        };

        [MenuItem("Tools/Throwing World/Configure Sandworm Preview")]
        public static void Configure()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath) ??
                throw new InvalidOperationException("Could not load the URP 2D sprite material.");
            var parts = CreateParts();
            var sprites = parts.ToDictionary(part => part.Name, ImportSprite);
            if (!AssetDatabase.IsValidFolder(AnimationFolder))
                AssetDatabase.CreateFolder(Folder, "Animations");

            var clips = new Dictionary<string, AnimationClip>
            {
                ["Idle"] = SaveClip("Idle", parts, IdleLength, IdlePose, true),
                ["AttackHigh"] = SaveClip("AttackHigh", parts, AttackLength,
                    Attack(3f, 8f, -30f, new Vector2(-2f, -3f)), false),
                ["AttackMiddle"] = SaveClip("AttackMiddle", parts, AttackLength,
                    Attack(17f, 15f, -12f, new Vector2(-4f, 0f)), false),
                ["AttackLow"] = SaveClip("AttackLow", parts, AttackLength,
                    Attack(23f, 23f, 6f, new Vector2(-3f, 1f)), false),
                ["Hit"] = SaveClip("Hit", parts, HitLength, Eased(HitKeys()), false),
                ["Death"] = SaveClip("Death", parts, DeathLength, DeathPose, false)
            };
            var prefab = SavePrefab(parts, sprites, SaveController(clips), clips, material);
            AddToBattleTest(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"Sandworm preview configured: {PrefabPath}");
        }

        // ---- 동작 ----

        private sealed class Pose
        {
            private readonly Dictionary<string, Vector3> values = new(); // x, y(아래 +), 각도
            internal Vector3 this[string part]
            {
                get => values.TryGetValue(part, out var value) ? value : Vector3.zero;
                set => values[part] = value;
            }
        }

        private static readonly string[] Moving = { "Base", "Middle", "Neck", "Head" };

        private readonly struct Key
        {
            internal readonly float Time;
            internal readonly Pose Pose;
            internal readonly Func<float, float> Ease; // 이 키로 들어오는 보간 (Eased에서만 사용)

            internal Key(float time, Pose pose, Func<float, float> ease = null)
            {
                Time = time;
                Pose = pose;
                Ease = ease ?? Smooth;
            }
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);
        private static float EaseOut(float u) => 1f - (1f - u) * (1f - u) * (1f - u);

        private static Pose P(Vector3 body = default, Vector3 middle = default, Vector3 neck = default,
            Vector3 head = default) => new()
        {
            ["Base"] = body, ["Middle"] = middle, ["Neck"] = neck, ["Head"] = head
        };

        private static Vector3 V(float x, float y, float angle) => new(x, y, angle);
        private static Vector3 Turn(float angle) => new(0f, 0f, angle);

        // 몸 중간 → 목 → 머리 순으로 늦게 따라가는 물결입니다.
        private static Pose IdlePose(float time)
        {
            float Phase(float delay) => 2f * Mathf.PI * (time / IdleLength - delay);
            float Sway(float delay) => Mathf.Sin(Phase(delay));
            float Wave(float delay) => (1f - Mathf.Cos(Phase(delay))) / 2f;
            return P(
                middle: V(0f, 0.9f * Wave(0f), 2.5f * Sway(0f)),
                neck: V(0f, 0.5f * Wave(0.12f), 3.5f * Sway(0.14f)),
                head: V(0f, 0.6f * Wave(0.24f), -4.5f * Sway(0.24f)));
        }

        // 기본 자세에서 출발합니다. 목과 머리가 조금 늦게 움직여 내지르는 힘이 몸을 타고 올라갑니다.
        private static Func<float, Pose> Attack(float middle, float neck, float head, Vector2 headShift)
        {
            Pose Full(float amount) => P(
                middle: Turn(middle) * amount,
                neck: Turn(neck) * amount,
                head: V(headShift.x * 0.35f, headShift.y * 0.35f, head) * amount);
            var keys = new[]
            {
                new Key(0f, P()),
                new Key(0.14f, Full(1f)),
                new Key(0.25f, Full(1.07f)),
                new Key(0.43f, P(middle: Turn(-7f), neck: Turn(-7f), head: Turn(-5f))),
                new Key(0.57f, P(middle: Turn(2f), neck: Turn(2f), head: Turn(2f))),
                new Key(0.68f, P())
            };
            return time =>
            {
                var pose = new Pose();
                pose["Middle"] = Spline(keys, "Middle", time);
                pose["Neck"] = Spline(keys, "Neck", time - 0.025f);
                pose["Head"] = Spline(keys, "Head", time - 0.05f);
                return pose;
            };
        }

        private static Key[] HitKeys() => new[]
        {
            new Key(0f, P(middle: Turn(-8f), neck: Turn(-8f), head: Turn(-12f))),
            new Key(0.07f, P(middle: Turn(-12f), neck: Turn(-13f), head: Turn(-19f)), EaseOut),
            new Key(0.2f, P(middle: Turn(4f), neck: Turn(5f), head: Turn(8f))),
            new Key(0.3f, P())
        };

        // 뒤로 젖혔다가 밑동부터 차례로 기울어 앞으로 넘어집니다. 마디는 관절에서 돌리기만 하고 따로 옮기지 않아
        // 몸이 분리되지 않습니다. Base만 원본 1픽셀 앞으로 밀립니다.
        private static Pose DeathPose(float time)
        {
            const float reelEnd = 0.46f;
            var reel = new[]
            {
                new Key(0f, P()),
                new Key(0.2f, P(Turn(-3f), Turn(-8f), Turn(-9f), Turn(-16f))),
                new Key(reelEnd, P(Turn(-4f), Turn(-6f), Turn(-10f), Turn(-24f)))
            };
            // 검색으로 고른 자세라, 별도의 바닥 보정 없이 머리가 바닥에 닿습니다.
            var down = P(V(-1f, 0f, 12f), Turn(34f), Turn(30f), Turn(-10f));
            var fallLag = new[] { 0f, 0.03f, 0.07f, 0.11f };
            var bounce = new[] { -2f, -3f, -4f, -6f };

            var pose = new Pose();
            for (var i = 0; i < Moving.Length; i++)
            {
                var name = Moving[i];
                var from = Spline(reel, name, Mathf.Min(time, reelEnd));
                var start = reelEnd + fallLag[i];
                var end = 0.98f + fallLag[i] * 0.5f;
                var value = Vector3.Lerp(from, down[name], Mathf.Pow(Mathf.Clamp01((time - start) / (end - start)), 2.2f));
                var rebound = (time - end) / 0.2f;
                if (rebound > 0f && rebound < 1f) value.z += bounce[i] * Mathf.Sin(Mathf.PI * rebound);
                pose[name] = value;
            }
            return pose;
        }

        private static Func<float, Pose> Eased(Key[] keys) => time =>
        {
            var next = 1;
            while (next < keys.Length - 1 && time >= keys[next].Time) next++;
            var from = keys[next - 1];
            var to = keys[next];
            var u = to.Ease(Mathf.Clamp01((time - from.Time) / (to.Time - from.Time)));
            var pose = new Pose();
            foreach (var name in Moving) pose[name] = Vector3.LerpUnclamped(from.Pose[name], to.Pose[name], u);
            return pose;
        };

        private static Vector3 Spline(Key[] keys, string part, float time) => new(
            Spline(keys, part, 0, time), Spline(keys, part, 1, time), Spline(keys, part, 2, time));

        // 단조 3차 보간: 키를 지날 때 속도가 이어져 자세마다 멈추지 않고, 키 값을 넘어서지 않습니다.
        private static float Spline(Key[] keys, string part, int axis, float time)
        {
            var last = keys.Length - 1;
            float Time(int i) => keys[i].Time;
            float Value(int i) => keys[i].Pose[part][axis];
            if (time <= Time(0)) return Value(0);
            if (time >= Time(last)) return Value(last);

            float Slope(int i) => (Value(i + 1) - Value(i)) / (Time(i + 1) - Time(i));
            float Tangent(int i)
            {
                if (i == 0 || i == last) return 0f;
                float before = Slope(i - 1), after = Slope(i);
                if (before * after <= 0f) return 0f;
                float h0 = Time(i) - Time(i - 1), h1 = Time(i + 1) - Time(i);
                float w0 = 2f * h1 + h0, w1 = h1 + 2f * h0;
                return (w0 + w1) / (w0 / before + w1 / after);
            }

            var index = 0;
            while (time >= Time(index + 1)) index++;
            var h = Time(index + 1) - Time(index);
            var u = (time - Time(index)) / h;
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * Value(index) + (u3 - 2f * u2 + u) * h * Tangent(index) +
                (-2f * u3 + 3f * u2) * Value(index + 1) + (u3 - u2) * h * Tangent(index + 1);
        }

        // ---- 에셋 ----

        private static Sprite ImportSprite(Part part)
        {
            var path = $"{SpriteFolder}/{part.Name.ToLowerInvariant()}.png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing sandworm part: {path}");

            var texture = new Texture2D(2, 2);
            int width, height;
            try
            {
                texture.LoadImage(File.ReadAllBytes(path));
                width = texture.width;
                height = texture.height;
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
                throw new InvalidOperationException($"Could not import sandworm sprite: {path}");
        }

        // WormRig 기준 클립 경로입니다.
        private static string PartPath(Part[] parts, Part part) =>
            part.Parent == null
                ? part.Name
                : PartPath(parts, parts.Single(item => item.Name == part.Parent)) + "/" + part.Name;

        // 부모(상위 마디 또는 발 원점) 기준의 Unity 로컬 좌표입니다.
        private static Vector2 LocalPosition(Part[] parts, Part part, Vector2 offset)
        {
            var parent = part.Parent == null ? FootOrigin : parts.Single(item => item.Name == part.Parent).Pivot;
            var delta = part.Pivot - parent + offset;
            return new Vector2(delta.x, -delta.y) / PixelsPerUnit;
        }

        private static AnimationClip SaveClip(string name, Part[] parts, float length, Func<float, Pose> motion, bool loop)
        {
            var path = $"{AnimationFolder}/{name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            var isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            clip.ClearCurves();
            clip.frameRate = FrameRate;

            var frames = Mathf.RoundToInt(length * FrameRate);
            var samples = new Pose[frames + 1];
            for (var i = 0; i <= frames; i++)
                samples[i] = motion(i == frames ? length : (float)i / FrameRate);

            foreach (var part in parts.Where(item => item.Animated))
            {
                var partPath = PartPath(parts, part);
                var positions = samples.Select(pose => LocalPosition(parts, part, pose[part.Name])).ToArray();
                SetCurve(clip, partPath, "m_LocalPosition.x", positions.Select(value => value.x).ToArray());
                SetCurve(clip, partPath, "m_LocalPosition.y", positions.Select(value => value.y).ToArray());
                SetCurve(clip, partPath, "m_LocalPosition.z", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.x", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.y", new float[frames + 1]);
                SetCurve(clip, partPath, "localEulerAnglesRaw.z", samples.Select(pose => pose[part.Name].z).ToArray());
            }

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.stopTime = length;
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

        private static AnimatorController SaveController(IReadOnlyDictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) ??
                AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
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
                exit.duration = name == "Hit" ? 0f : AttackBlendOut;
                EditorUtility.SetDirty(exit);
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        // Root(CombatantView·히트박스) / Model(고정 보정) / VisualScale(사용자 배율) / FootPivot / WormRig(Animator)
        private static GameObject SavePrefab(Part[] parts, IReadOnlyDictionary<string, Sprite> sprites,
            RuntimeAnimatorController controller, IReadOnlyDictionary<string, AnimationClip> clips, Material material)
        {
            var isNew = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null;
            var preview = isNew ? EditorSceneManager.NewPreviewScene() : default;
            GameObject root;
            if (isNew)
            {
                root = new GameObject(Path.GetFileNameWithoutExtension(PrefabPath));
                SceneManager.MoveGameObjectToScene(root, preview);
            }
            else root = PrefabUtility.LoadPrefabContents(PrefabPath);

            try
            {
                var model = Child(root.transform, "Model");
                var visual = Child(model, "VisualScale");
                var rig = Child(Child(visual, "FootPivot"), "WormRig");
                var correction = BattlePresentationSetup.LoadOrCreate().WorldSpriteScale(PixelsPerUnit);
                model.localScale = new Vector3(correction, correction, 1f);
                // 파츠의 정렬 순서가 다른 전투원이나 투사체와 섞이지 않게 묶습니다.
                GetOrAdd<SortingGroup>(rig.gameObject);

                var nodes = new Dictionary<string, Transform>();
                foreach (var part in parts)
                {
                    var node = Child(part.Parent == null ? rig : nodes[part.Parent], part.Name);
                    nodes[part.Name] = node;
                    node.localPosition = LocalPosition(parts, part, Vector2.zero);
                    var renderer = GetOrAdd<SpriteRenderer>(node.gameObject);
                    renderer.sprite = sprites[part.Name];
                    renderer.sortingOrder = part.Order;
                    renderer.sharedMaterial = material;
                }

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
                    data => data.FindProperty("monsterId").stringValue = PreviewDataMonsterId);
                // SpumCombatantVisual은 Animator·배율 Transform·여섯 클립만 참조하므로 샌드웜에도 사용합니다.
                Assign(GetOrAdd<SpumCombatantVisual>(root), data =>
                {
                    data.FindProperty("animator").objectReferenceValue = animator;
                    data.FindProperty("scaleRoot").objectReferenceValue = visual;
                    foreach (var pair in clips)
                        data.FindProperty(char.ToLowerInvariant(pair.Key[0]) + pair.Key.Substring(1))
                            .objectReferenceValue = pair.Value;
                    data.FindProperty("attackBlendSeconds").floatValue = AttackBlendIn;
                    data.FindProperty("deathBlendSeconds").floatValue = DeathBlendIn;
                });

                var issue = root.GetComponent<CombatantView>().FindPrefabIssue();
                if (issue != null) throw new InvalidOperationException($"{PrefabPath}: {issue}");
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) ??
                    throw new InvalidOperationException($"Could not save '{PrefabPath}'.");
            }
            finally
            {
                if (isNew) EditorSceneManager.ClosePreviewScene(preview);
                else PrefabUtility.UnloadPrefabContents(root);
            }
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
        private static void AddToBattleTest(GameObject prefab)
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
                    throw new InvalidOperationException("Save the BattleTest scene before adding the sandworm preview.");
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
