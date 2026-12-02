using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Tests
{
    public sealed class SiegeGolemAssetTests
    {
        private const string PrefabPath = "Assets/Art/Monsters/SiegeGolem/SiegeGolem_Preview.prefab";
        private static readonly string[] States = { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" };

        private static GameObject Prefab() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [Test]
        public void PreviewPrefabIsAValidBattleView()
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
        public void RamArmIsDrawnInFrontOfHeadAndTorso()
        {
            var order = Prefab().GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow")
                .OrderBy(renderer => renderer.sortingOrder).Select(renderer => renderer.name);
            Assert.That(order, Is.EqualTo(new[] { "LegFar", "ArmFar", "LegNear", "Torso", "Head", "ArmRam" }));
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
        public void EachLaneStartsExtendedAndHigherLanesSwingFurther()
        {
            var instance = Object.Instantiate(Prefab());
            try
            {
                var visual = instance.GetComponent<CombatantVisual>();
                var arm = Part(instance, "ArmRam");
                float AngleAtStart(string state)
                {
                    visual.ClipFor(state).SampleAnimation(visual.Animator.gameObject, 0f);
                    return Mathf.DeltaAngle(0f, arm.localEulerAngles.z);
                }
                var high = AngleAtStart("AttackHigh");
                var middle = AngleAtStart("AttackMiddle");
                var low = AngleAtStart("AttackLow");
                // 몬스터 투사체는 모션 시작과 동시에 나가므로 첫 프레임부터 팔이 앞(음의 각도)으로 나와 있어야 합니다.
                Assert.That(low, Is.LessThan(-20f));
                Assert.That(middle, Is.LessThan(low));
                Assert.That(high, Is.LessThan(middle));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void EveryClipStaysAboveTheGroundAndInsideTheScreen()
        {
            var instance = Object.Instantiate(Prefab(), Vector3.zero, Quaternion.identity);
            try
            {
                var visual = instance.GetComponent<CombatantVisual>();
                var foot = visual.Animator.transform.parent;
                var renderers = instance.GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow");
                var pixels = renderers.ToDictionary(renderer => renderer, OpaquePixels);
                foreach (var state in States)
                {
                    var clip = visual.ClipFor(state);
                    for (var time = 0f; time <= clip.length; time += 1f / 60f)
                    {
                        clip.SampleAnimation(visual.Animator.gameObject, time);
                        foreach (var renderer in renderers)
                        {
                            var lowest = pixels[renderer].Min(point =>
                                foot.InverseTransformPoint(renderer.transform.TransformPoint(point)).y);
                            // 픽셀 중심 기준입니다. 반 픽셀(원본)보다 더 내려가면 바닥을 뚫은 것으로 봅니다.
                            Assert.That(lowest * 32f, Is.GreaterThan(-0.2f), $"{state} {time:F3}s {renderer.name}");
                            // 몬스터 발 위치는 x=1630이고 원본 1픽셀이 6화면 픽셀이라 오른쪽 여유는 원본 48픽셀입니다.
                            var rightmost = pixels[renderer].Max(point =>
                                foot.InverseTransformPoint(renderer.transform.TransformPoint(point)).x);
                            Assert.That(rightmost * 32f, Is.LessThan(48f), $"{state} {time:F3}s {renderer.name}");
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void PreviewBorrowsAMonsterThatUsesAllThreeLanes()
        {
            var source = Prefab().GetComponent<BattlePreviewMonsterSource>();
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            var monster = catalog.LoadMonster(source.MonsterId, 1);
            var skills = catalog.MonsterPatterns.ResolveSkills(catalog.MonsterPatterns.Find(monster));
            Assert.That(skills.Values.Select(entry => entry.Skill.LaneId).Distinct(), Is.EquivalentTo(new[] { 1, 2, 3 }));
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
