using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Tests
{
    public sealed class SandwormAssetTests
    {
        private const string PrefabPath = "Assets/Art/Monsters/Sandworm/Sandworm_Preview.prefab";
        private static readonly string[] States = { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" };
        private static readonly string[] Attacks = { "AttackHigh", "AttackMiddle", "AttackLow" };
        // 아래 마디부터 위 마디 순서입니다.
        private static readonly string[] Segments = { "Base", "Middle", "Neck", "Head" };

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
        public void SegmentsAreDrawnFromTheBaseUpWithRocksBehindTheBody()
        {
            var order = Prefab().GetComponentsInChildren<SpriteRenderer>(true).Where(node => node.name != "Shadow")
                .OrderBy(renderer => renderer.sortingOrder).Select(renderer => renderer.name);
            Assert.That(order, Is.EqualTo(new[] { "Base", "Rocks", "Middle", "Neck", "Head" }));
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
        public void RocksAreNeverAnimated()
        {
            var visual = Prefab().GetComponent<CombatantVisual>();
            foreach (var state in States)
                Assert.That(AnimationUtility.GetCurveBindings(visual.ClipFor(state)).Select(binding => binding.path),
                    Has.None.Contains("Rocks"), state);
        }

        [Test]
        public void AttacksStartAtRestAndMoveWithoutJumps()
        {
            WithInstance((instance, visual) =>
            {
                var head = Part(instance, "Head");
                var foot = visual.Animator.transform.parent;
                var peaks = new List<float>();
                foreach (var state in Attacks)
                {
                    var clip = visual.ClipFor(state);
                    var previous = Vector3.zero;
                    var middlePeak = 0f;
                    for (var frame = 0; frame <= Mathf.RoundToInt(clip.length * 60f); frame++)
                    {
                        clip.SampleAnimation(visual.Animator.gameObject, frame / 60f);
                        if (frame == 0)
                            foreach (var name in Segments)
                                Assert.That(Angle(Part(instance, name)), Is.EqualTo(0f).Within(0.01f), state + " " + name);
                        // 머리 관절이 한 프레임에 원본 5픽셀보다 많이 움직이면 끊겨 보입니다.
                        var position = foot.InverseTransformPoint(head.position) * 32f;
                        if (frame > 0) Assert.That(Vector3.Distance(position, previous), Is.LessThan(5f), $"{state} {frame}");
                        previous = position;
                        middlePeak = Mathf.Max(middlePeak, Angle(Part(instance, "Middle")));
                    }
                    peaks.Add(middlePeak);
                }
                // 낮은 라인일수록 몸을 더 많이 숙입니다.
                Assert.That(peaks[0], Is.LessThan(peaks[1]));
                Assert.That(peaks[1], Is.LessThan(peaks[2]));
            });
        }

        [Test]
        public void DeathOnlyRotatesUpperSegmentsAndLeavesThemLyingForward()
        {
            WithInstance((instance, visual) =>
            {
                var clip = visual.ClipFor("Death");
                var upper = Segments.Skip(1).Select(name => Part(instance, name)).ToArray();
                clip.SampleAnimation(visual.Animator.gameObject, 0f);
                var joints = upper.Select(part => part.localPosition).ToArray();
                for (var time = 0f; time <= clip.length; time += 1f / 60f)
                {
                    clip.SampleAnimation(visual.Animator.gameObject, time);
                    for (var i = 0; i < upper.Length; i++)
                        Assert.That(Vector3.Distance(upper[i].localPosition, joints[i]), Is.LessThan(0.0001f),
                            $"{upper[i].name} left its joint at {time:F3}s");
                }
                clip.SampleAnimation(visual.Animator.gameObject, clip.length);
                Assert.That(Angle(Part(instance, "Base")), Is.GreaterThan(8f));
                Assert.That(Angle(Part(instance, "Middle")), Is.GreaterThan(25f));
                Assert.That(Angle(Part(instance, "Neck")), Is.GreaterThan(20f));
            });
        }

        [Test]
        public void NeighbouringSegmentsOverlapInEveryFrame()
        {
            WithInstance((instance, visual) =>
            {
                var renderers = Segments.Select(name => Part(instance, name).GetComponent<SpriteRenderer>()).ToArray();
                var pixels = renderers.Select(OpaquePixels).ToArray();
                // 피벗에 따라 픽셀 격자의 원점이 달라, 칸 번호는 파츠마다 첫 불투명 픽셀을 기준으로 셉니다.
                Vector2Int Cell(int part, Vector3 point) => new(
                    Mathf.RoundToInt((point.x - pixels[part][0].x) * 32f),
                    Mathf.RoundToInt((point.y - pixels[part][0].y) * 32f));
                var solid = pixels.Select((points, part) =>
                    new HashSet<Vector2Int>(points.Select(point => Cell(part, point)))).ToArray();
                foreach (var state in States)
                {
                    var clip = visual.ClipFor(state);
                    for (var time = 0f; time <= clip.length; time += 1f / 60f)
                    {
                        clip.SampleAnimation(visual.Animator.gameObject, time);
                        for (var child = 1; child < renderers.Length; child++)
                        {
                            var parent = child - 1;
                            var shared = pixels[child].Count(point => solid[parent].Contains(Cell(parent,
                                renderers[parent].transform.InverseTransformPoint(
                                    renderers[child].transform.TransformPoint(point)))));
                            Assert.That(shared, Is.GreaterThan(60), $"{state} {time:F3}s {Segments[child]}");
                        }
                    }
                }
            });
        }

        [Test]
        public void EveryClipStaysAboveTheGroundAndInsideTheScreen()
        {
            WithInstance((instance, visual) =>
            {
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
            });
        }

        [Test]
        public void OnlyTheSandwormOptsIntoBlending()
        {
            var visual = Prefab().GetComponent<CombatantVisual>();
            Assert.That(visual.AttackBlendSeconds, Is.EqualTo(0.08f).Within(0.0001f));
            Assert.That(visual.DeathBlendSeconds, Is.EqualTo(0.1f).Within(0.0001f));
            var golem = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Monsters/SiegeGolem/SiegeGolem_Preview.prefab").GetComponent<CombatantVisual>();
            Assert.That(golem.AttackBlendSeconds, Is.Zero);
            Assert.That(golem.DeathBlendSeconds, Is.Zero);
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

        private static void WithInstance(System.Action<GameObject, CombatantVisual> check)
        {
            var instance = Object.Instantiate(Prefab(), Vector3.zero, Quaternion.identity);
            try { check(instance, instance.GetComponent<CombatantVisual>()); }
            finally { Object.DestroyImmediate(instance); }
        }

        private static float Angle(Transform part) => Mathf.DeltaAngle(0f, part.localEulerAngles.z);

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
