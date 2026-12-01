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
    // 공성 골렘의 파츠 PNG로 BattleTest 미리보기용 클립·Controller·Prefab을 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 동작 값은 이 파일이 원본입니다. 좌표는 원본 70x64 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고 각도는 Unity와 같이 반시계가 +입니다.
    public static class SiegeGolemSetup
    {
        private const string Folder = "Assets/Art/Monsters/SiegeGolem";
        private const string SpriteFolder = Folder + "/Sprites";
        private const string AnimationFolder = Folder + "/Animations";
        private const string ControllerPath = AnimationFolder + "/SiegeGolem.controller";
        private const string PrefabPath = Folder + "/SiegeGolem_Preview.prefab";
        private const string SpriteMaterialPath =
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        // 세 라인을 모두 쓰는 몬스터를 빌려야 세 가지 발사 모션을 볼 수 있습니다.
        private const string PreviewDataMonsterId = "mon_troll_default";
        private const float PixelsPerUnit = 32f;
        // 원본 1픽셀 = 6 화면 픽셀 (sourcePixelScale 4 × 1.5, 1920x1080 기준)
        private const float DefaultVisualScale = 1.5f;
        private const int FrameRate = 60;
        private static readonly Vector2 FootOrigin = new(31f, 59f);

        private sealed class Part
        {
            internal string Name, File;
            internal Vector2 Placement; // README의 원본 배치. 보정 PNG는 사방에 1px 여백이 있습니다.
            internal Vector2 Pivot;
            internal int Order;
            internal bool OnTorso;
            internal Vector2[] Pixels;
        }

        // Order는 뒤에서 앞 순서입니다. 던지는 팔(ArmRam)은 머리와 몸통 앞에 그립니다.
        private static Part[] CreateParts() => new[]
        {
            NewPart("Torso", "torso", 16, 25, 28.5f, 43.5f, 3, false),
            NewPart("LegFar", "leg_far", 30, 41, 35.5f, 47.5f, 0, false),
            NewPart("LegNear", "leg_near", 11, 40, 22.5f, 44.5f, 2, false),
            NewPart("ArmFar", "arm_far", 4, 25, 15.5f, 30.5f, 1, true),
            NewPart("ArmRam", "arm_ram", 32, 13, 39.5f, 26.5f, 5, true),
            NewPart("Head", "head", 12, 6, 25.5f, 33.5f, 4, true)
        };

        private static Part NewPart(string name, string file, float x, float y, float pivotX, float pivotY, int order,
            bool onTorso) => new()
        {
            Name = name, File = file, Placement = new Vector2(x, y), Pivot = new Vector2(pivotX, pivotY),
            Order = order, OnTorso = onTorso
        };

        [MenuItem("Tools/Throwing World/Configure Siege Golem Preview")]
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
                ["Idle"] = SaveClip("Idle", parts, 1.2f, IdlePose, true),
                ["AttackHigh"] = SaveClip("AttackHigh", parts, 0.5f, Keyed(AttackKeys(-98f, -6f, 4f)), false),
                ["AttackMiddle"] = SaveClip("AttackMiddle", parts, 0.5f, Keyed(AttackKeys(-70f, -1f, 7f)), false),
                ["AttackLow"] = SaveClip("AttackLow", parts, 0.5f, Keyed(AttackKeys(-42f, -5f, 11f)), false),
                ["Hit"] = SaveClip("Hit", parts, 0.3f, Keyed(HitKeys()), false),
                ["Death"] = SaveClip("Death", parts, 1f, Keyed(DeathKeys()), false)
            };
            var prefab = SavePrefab(parts, sprites, SaveController(clips), clips, material);
            AddToBattleTest(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"Siege golem preview configured: {PrefabPath}");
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

        private readonly struct Key
        {
            internal readonly float Time;
            internal readonly Pose Pose;
            internal readonly Func<float, float> Ease; // 이 키로 들어오는 보간

            internal Key(float time, Pose pose, Func<float, float> ease = null)
            {
                Time = time;
                Pose = pose;
                Ease = ease ?? Smooth;
            }
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);
        private static float EaseOut(float u) => 1f - (1f - u) * (1f - u) * (1f - u);
        private static float Fall(float u) => u * u;

        private static Pose P(Vector3 torso = default, Vector3 head = default, Vector3 ram = default,
            Vector3 far = default, Vector3 legNear = default, Vector3 legFar = default) => new()
        {
            ["Torso"] = torso, ["Head"] = head, ["ArmRam"] = ram, ["ArmFar"] = far,
            ["LegNear"] = legNear, ["LegFar"] = legFar
        };

        private static Vector3 V(float x, float y, float angle) => new(x, y, angle);

        private static Pose IdlePose(float time)
        {
            float Wave(float delay) => (1f - Mathf.Cos(2f * Mathf.PI * (time / 1.2f - delay))) / 2f;
            return P(
                torso: V(0f, 1.3f * Wave(0f), 0f),
                head: V(0f, 0.8f * (Wave(0.14f) - Wave(0f)), 0f),
                ram: V(0f, 1.1f * (Wave(0.12f) - Wave(0f)), -2.5f * Wave(0.1f)),
                far: V(0f, 1.2f * (Wave(0.2f) - Wave(0f)), 5f * Wave(0.18f)));
        }

        // 투사체가 t=0에 나가므로 첫 키부터 팔이 대부분 뻗어 있습니다.
        private static Key[] AttackKeys(float swing, float lift, float lean)
        {
            var start = P(V(-1f, 1f, lean * 0.7f), V(0f, 0f, 0f), V(-10f, lift * 0.75f, swing * 0.75f), V(2f, 0f, -10f));
            var full = P(V(-2f, 1f, lean), V(-1f, 0f, -lean * 0.5f), V(-15f, lift, swing), V(3f, 0f, -14f));
            var recoil = P(V(3f, 1f, -5f), V(2f, 1f, -7f), V(0f, Mathf.Min(lift * 0.5f, 0f) - 5f, swing * 0.55f),
                V(-1f, 0f, 10f));
            var back = P(V(1f, 1f, -1f), V(0f, 0f, -1f), V(0f, -1f, swing * 0.15f), V(0f, 0f, 3f));
            return new[]
            {
                new Key(0f, start), new Key(0.06f, full, EaseOut), new Key(0.2f, full),
                new Key(0.3f, recoil, EaseOut), new Key(0.4f, back), new Key(0.5f, P())
            };
        }

        private static Key[] HitKeys() => new[]
        {
            new Key(0f, P(V(3f, 0f, -6f), V(2f, -1f, -10f), V(-1f, 0f, 3f), V(2f, -1f, -16f))),
            new Key(0.07f, P(V(5f, 1f, -10f), V(3f, -1f, -15f), V(-2f, 0f, 5f), V(3f, -2f, -25f)), EaseOut),
            new Key(0.2f, P(V(2f, 2f, -4f), V(0f, 1f, 3f), V(-1f, 0f, 1f), V(0f, 0f, -6f))),
            new Key(0.3f, P())
        };

        private static Key[] DeathKeys() => new[]
        {
            new Key(0f, P()),
            new Key(0.12f, P(V(3f, 0f, -9f), V(2f, -1f, -14f), V(1f, 0f, 10f), V(2f, -1f, -20f)), EaseOut),
            new Key(0.34f, P(V(-1f, 3f, 7f), V(-1f, 1f, 10f), V(0f, 1f, -8f), V(-1f, 1f, 14f))),
            new Key(0.42f, P(V(-1f, 4f, 8f), V(-2f, 1f, 14f), V(1f, 1f, -6f), V(-2f, 1f, 18f))),
            new Key(0.74f, P(V(-8f, 19f, 10f), V(-15f, 30f, 22f), V(8f, 22f, 62f), V(-7f, 24f, 70f),
                V(-4f, 3f, 18f), V(3f, 3f, -22f)), Fall),
            new Key(0.84f, P(V(-9f, 17f, 9f), V(-18f, 24f, 30f), V(9f, 26f, 74f), V(-9f, 20f, 82f),
                V(-4f, 3f, 20f), V(3f, 3f, -24f)), EaseOut),
            new Key(1f, P(V(-10f, 19f, 9f), V(-20f, 34f, 27f), V(10f, 36f, 82f), V(-10f, 26f, 90f),
                V(-5f, 4f, 22f), V(4f, 4f, -26f)), Fall)
        };

        private static Func<float, Pose> Keyed(Key[] keys) => time =>
        {
            var next = 1;
            while (next < keys.Length - 1 && time >= keys[next].Time) next++;
            var from = keys[next - 1];
            var to = keys[next];
            var u = to.Ease(Mathf.Clamp01((time - from.Time) / (to.Time - from.Time)));
            var pose = new Pose();
            foreach (var name in new[] { "Torso", "Head", "ArmRam", "ArmFar", "LegNear", "LegFar" })
                pose[name] = Vector3.LerpUnclamped(from.Pose[name], to.Pose[name], u);
            return pose;
        };

        // 아래가 +Y인 원본 좌표에서 화면 기준 반시계로 회전합니다.
        private static Vector2 Rotate(Vector2 value, float degrees)
        {
            var radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
            return new Vector2(value.x * cos + value.y * sin, -value.x * sin + value.y * cos);
        }

        // 바닥(발바닥 선)을 뚫는 파츠를 그만큼 올립니다. Torso를 먼저 처리해야 자식 파츠의 계산이 맞습니다.
        private static void KeepAboveGround(Part[] parts, Pose pose)
        {
            var torso = parts.Single(part => part.Name == "Torso");
            foreach (var part in parts)
            {
                var own = pose[part.Name];
                var lowest = float.MinValue;
                foreach (var pixel in part.Pixels)
                {
                    var point = part.Pivot + Rotate(pixel - part.Pivot, own.z) + (Vector2)own;
                    if (part.OnTorso)
                    {
                        var parent = pose[torso.Name];
                        point = torso.Pivot + Rotate(point - torso.Pivot, parent.z) + (Vector2)parent;
                    }
                    lowest = Mathf.Max(lowest, point.y + 0.5f);
                }

                var over = lowest - FootOrigin.y;
                if (over <= 0.05f) continue;
                var shift = new Vector2(0f, -over);
                if (part.OnTorso) shift = Rotate(shift, -pose[torso.Name].z);
                pose[part.Name] = own + (Vector3)shift;
            }
        }

        // ---- 에셋 ----

        private static Sprite ImportSprite(Part part)
        {
            var path = $"{SpriteFolder}/{part.File}.png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing golem part: {path}");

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
                throw new InvalidOperationException($"Could not import golem sprite: {path}");
        }

        private static string PartPath(Part part) =>
            part.OnTorso ? "Torso/" + part.Name : part.Name;

        // 부모(Torso 또는 발 원점) 기준의 Unity 로컬 좌표입니다.
        private static Vector2 LocalPosition(Part[] parts, Part part, Vector2 offset)
        {
            var parent = part.OnTorso ? parts.Single(item => item.Name == "Torso").Pivot : FootOrigin;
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
            {
                samples[i] = motion(i == frames ? length : (float)i / FrameRate);
                KeepAboveGround(parts, samples[i]);
            }

            foreach (var part in parts)
            {
                var positions = samples.Select(pose => LocalPosition(parts, part, pose[part.Name])).ToArray();
                SetCurve(clip, part, "m_LocalPosition.x", positions.Select(value => value.x).ToArray());
                SetCurve(clip, part, "m_LocalPosition.y", positions.Select(value => value.y).ToArray());
                SetCurve(clip, part, "m_LocalPosition.z", new float[frames + 1]);
                SetCurve(clip, part, "localEulerAnglesRaw.x", new float[frames + 1]);
                SetCurve(clip, part, "localEulerAnglesRaw.y", new float[frames + 1]);
                SetCurve(clip, part, "localEulerAnglesRaw.z", samples.Select(pose => pose[part.Name].z).ToArray());
            }

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.stopTime = length;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            if (isNew) AssetDatabase.CreateAsset(clip, path);
            else EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void SetCurve(AnimationClip clip, Part part, string property, float[] values)
        {
            var curve = new AnimationCurve(values.Select((value, i) => new Keyframe((float)i / FrameRate, value)).ToArray());
            for (var i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve(PartPath(part), typeof(Transform), property), curve);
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
            // 발사와 피격은 끝나면 Idle로 돌아갑니다. 사망은 마지막 자세를 유지합니다.
            foreach (var name in new[] { "AttackHigh", "AttackMiddle", "AttackLow", "Hit" })
            {
                if (states[name].transitions.Length != 0) continue;
                var exit = states[name].AddTransition(states["Idle"]);
                exit.hasExitTime = true;
                exit.exitTime = 1f;
                exit.hasFixedDuration = true;
                exit.duration = 0f;
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        // Root(CombatantView·히트박스) / Model(고정 보정) / VisualScale(사용자 배율) / FootPivot / GolemRig(Animator)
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
                var rig = Child(Child(visual, "FootPivot"), "GolemRig");
                var correction = BattlePresentationSetup.LoadOrCreate().WorldSpriteScale(PixelsPerUnit);
                model.localScale = new Vector3(correction, correction, 1f);
                // 파츠의 정렬 순서가 다른 전투원이나 투사체와 섞이지 않게 묶습니다.
                GetOrAdd<SortingGroup>(rig.gameObject);

                foreach (var part in parts)
                {
                    var parent = part.OnTorso ? Child(rig, "Torso") : rig;
                    var node = Child(parent, part.Name);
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
                // SpumCombatantVisual은 Animator·배율 Transform·여섯 클립만 참조하므로 골렘에도 사용합니다.
                Assign(GetOrAdd<SpumCombatantVisual>(root), data =>
                {
                    data.FindProperty("animator").objectReferenceValue = animator;
                    data.FindProperty("scaleRoot").objectReferenceValue = visual;
                    foreach (var pair in clips)
                        data.FindProperty(char.ToLowerInvariant(pair.Key[0]) + pair.Key.Substring(1))
                            .objectReferenceValue = pair.Value;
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
                    throw new InvalidOperationException("Save the BattleTest scene before adding the golem preview.");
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
