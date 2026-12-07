using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Tests
{
    public sealed class LavaGolemAssetTests
    {
        private const string PrefabPath = "Assets/Art/Monsters/LavaGolem/Golem_Lava.prefab";
        private static readonly string[] States = { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" };

        private static GameObject Prefab() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [Test]
        public void PrefabIsAValidBattleView()
        {
            var prefab = Prefab();
            Assert.That(prefab, Is.Not.Null, PrefabPath);
            Assert.That(prefab.GetComponent<CombatantView>().FindPrefabIssue(), Is.Null);
            foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow"))
            {
                Assert.That(renderer.sprite, Is.Not.Null, renderer.name);
                Assert.That(renderer.sprite.texture.filterMode, Is.EqualTo(FilterMode.Point), renderer.name);
                Assert.That(renderer.sharedMaterial.shader.name, Does.StartWith("Universal Render Pipeline/"));
            }
        }

        [Test]
        public void PartsAreDrawnBackToFront()
        {
            var order = Prefab().GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow")
                .OrderBy(renderer => renderer.sortingOrder).Select(renderer => renderer.name);
            Assert.That(order, Is.EqualTo(new[] { "LegRight", "LegLeft", "Body", "Head", "ArmLeft", "ArmRight" }));
        }

        [Test]
        public void OnlyIdleLoops()
        {
            var visual = Prefab().GetComponent<CombatantVisual>();
            foreach (var state in States)
                Assert.That(AnimationUtility.GetAnimationClipSettings(visual.ClipFor(state)).loopTime,
                    Is.EqualTo(state == "Idle"), state);
        }

        [Test]
        public void EachLaneStartsExtendedAndHigherLanesRaiseTheFistHigher()
        {
            var instance = Object.Instantiate(Prefab());
            try
            {
                var visual = instance.GetComponent<CombatantVisual>();
                var arm = Part(instance, "ArmLeft");
                float AngleAtStart(string state)
                {
                    visual.ClipFor(state).SampleAnimation(visual.Animator.gameObject, 0f);
                    return Mathf.DeltaAngle(0f, arm.localEulerAngles.z);
                }
                var high = AngleAtStart("AttackHigh");
                var middle = AngleAtStart("AttackMiddle");
                var low = AngleAtStart("AttackLow");
                // 몬스터 투사체는 모션 시작과 동시에 나가므로 첫 프레임부터 팔이 앞(음의 각도)으로 나와 있어야 합니다.
                Assert.That(low, Is.LessThan(-10f));
                Assert.That(middle, Is.LessThan(low));
                Assert.That(high, Is.LessThan(middle));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void EveryClipStaysAboveTheRestPoseGroundAndInsideTheScreen()
        {
            var instance = Object.Instantiate(Prefab(), Vector3.zero, Quaternion.identity);
            try
            {
                var visual = instance.GetComponent<CombatantVisual>();
                var foot = visual.Animator.transform.parent;
                var renderers = instance.GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow").ToArray();
                var pixels = renderers.ToDictionary(renderer => renderer, OpaquePixels);
                float Lowest(SpriteRenderer renderer) => pixels[renderer].Min(point =>
                    foot.InverseTransformPoint(renderer.transform.TransformPoint(point)).y) * 32f;

                visual.ClipFor("Idle").SampleAnimation(visual.Animator.gameObject, 0f);
                var restLowest = renderers.ToDictionary(renderer => renderer, Lowest);
                // 몬스터 발 위치는 x=1630이고 원본 1픽셀이 3.8화면 픽셀(0.95배)이라 오른쪽 여유는 원본 76픽셀입니다.
                var rightLimit = (1920f - 1630f) / (4f * new SerializedObject(instance.GetComponent<CombatantView>()).FindProperty("visualScale").floatValue);
                foreach (var state in States)
                {
                    var clip = visual.ClipFor(state);
                    for (var time = 0f; time <= clip.length; time += 1f / 60f)
                    {
                        clip.SampleAnimation(visual.Animator.gameObject, time);
                        foreach (var renderer in renderers)
                        {
                            // 정지 자세의 가장 낮은 픽셀보다 반 픽셀(원본) 넘게 내려가면 바닥을 뚫은 것으로 봅니다.
                            Assert.That(Lowest(renderer), Is.GreaterThan(restLowest[renderer] - 0.6f),
                                $"{state} {time:F3}s {renderer.name}");
                            var rightmost = pixels[renderer].Max(point =>
                                foot.InverseTransformPoint(renderer.transform.TransformPoint(point)).x);
                            Assert.That(rightmost * 32f, Is.LessThan(rightLimit), $"{state} {time:F3}s {renderer.name}");
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        private static Transform Part(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).Single(item => item.name == name);

        private static Vector3[] OpaquePixels(SpriteRenderer renderer)
        {
            var sprite = renderer.sprite;
            var texture = new Texture2D(2, 2);
            try
            {
                texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite.texture)));
                var result = new List<Vector3>();
                for (var y = 0; y < texture.height; y++)
                    for (var x = 0; x < texture.width; x++)
                        if (texture.GetPixel(x, y).a > 0.5f)
                            result.Add((new Vector2(x + 0.5f, y + 0.5f) - sprite.pivot) / sprite.pixelsPerUnit);
                return result.ToArray();
            }
            finally { Object.DestroyImmediate(texture); }
        }
    }
}
