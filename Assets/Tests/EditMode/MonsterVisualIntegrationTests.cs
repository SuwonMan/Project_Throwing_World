using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ThrowingWorld.Tests
{
    // SPUM 몬스터와 파츠 조립 몬스터(골렘, 샌드웜)가 같은 전투 시스템에서 같은 규칙으로 동작하는지 확인합니다.
    public sealed class MonsterVisualIntegrationTests
    {
        private const string GoblinPath = "Assets/Prefabs/SpumBattle/SPUM_Goblin_Default.prefab";
        private static readonly string[] PartRigPaths =
        {
            "Assets/Art/Monsters/SiegeGolem/Golem_Valley.prefab",
            "Assets/Art/Monsters/LavaGolem/Golem_Lava.prefab",
            "Assets/Art/Monsters/Sandworm/Sandworm_Default.prefab"
        };

        private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        [TestCaseSource(nameof(PartRigPaths))]
        public void HitboxIsOneFixedBoxOnTheRootLikeTheSpumMonsters(string path)
        {
            // 스프라이트의 크기·위치·그림자는 판정과 분리됩니다. 판정은 모든 몬스터가 같은 루트의 1×2 상자입니다.
            foreach (var prefab in new[] { Load(path), Load(GoblinPath) })
            {
                var boxes = prefab.GetComponentsInChildren<Collider2D>(true);
                Assert.That(boxes, Has.Length.EqualTo(1), prefab.name);
                var box = (BoxCollider2D)boxes[0];
                Assert.That(box.gameObject, Is.SameAs(prefab), prefab.name);
                Assert.That(box.isTrigger, Is.True, prefab.name);
                Assert.That(box.size, Is.EqualTo(new Vector2(1f, 2f)), prefab.name);
                Assert.That(box.offset, Is.EqualTo(new Vector2(0f, 1f)), prefab.name);
            }
        }

        [TestCaseSource(nameof(PartRigPaths))]
        public void SortingMatchesTheSpumMonsters(string path)
        {
            var expected = Load(GoblinPath).GetComponentInChildren<SortingGroup>(true).sortingOrder;
            var groups = Load(path).GetComponentsInChildren<SortingGroup>(true);
            Assert.That(groups, Has.Length.EqualTo(1));
            Assert.That(groups[0].sortingOrder, Is.EqualTo(expected));
        }

        [TestCaseSource(nameof(PartRigPaths))]
        public void ShadowIsTheSpumShadowBehindEveryPartAndNeverAnimated(string path)
        {
            var prefab = Load(path);
            var shadow = prefab.GetComponentsInChildren<SpriteRenderer>(true).Single(item => item.name == "Shadow");
            var spumShadow = Load(GoblinPath).GetComponentsInChildren<SpriteRenderer>(true)
                .Single(item => item.name == "Shadow");
            Assert.That(shadow.sprite, Is.SameAs(spumShadow.sprite));
            Assert.That(shadow.color, Is.EqualTo(spumShadow.color));
            Assert.That(shadow.sortingOrder, Is.EqualTo(spumShadow.sortingOrder));

            var parts = prefab.GetComponentsInChildren<SpriteRenderer>(true).Where(item => item != shadow).ToArray();
            Assert.That(parts.Min(item => item.sortingOrder), Is.GreaterThan(shadow.sortingOrder));
            Assert.That(shadow.sharedMaterial, Is.SameAs(parts[0].sharedMaterial));

            var visual = prefab.GetComponent<CombatantVisual>();
            foreach (var state in new[] { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" })
                Assert.That(AnimationUtility.GetCurveBindings(visual.ClipFor(state)).Select(binding => binding.path),
                    Has.None.Contains("Shadow"), state);
        }

        [TestCaseSource(nameof(PartRigPaths))]
        public void ShadowSitsOnTheGroundUnderTheMonster(string path)
        {
            var instance = Object.Instantiate(Load(path), Vector3.zero, Quaternion.identity);
            try
            {
                var foot = instance.GetComponent<CombatantVisual>().Animator.transform.parent;
                var shadow = instance.GetComponentsInChildren<SpriteRenderer>(true).Single(item => item.name == "Shadow");
                var parts = instance.GetComponentsInChildren<SpriteRenderer>(true).Where(item => item != shadow).ToArray();
                Bounds Local(SpriteRenderer renderer)
                {
                    var bounds = renderer.bounds;
                    var min = foot.InverseTransformPoint(bounds.min) * 32f;
                    var max = foot.InverseTransformPoint(bounds.max) * 32f;
                    return new Bounds((min + max) / 2f, max - min);
                }
                var body = parts.Select(Local).Aggregate((a, b) => { a.Encapsulate(b); return a; });
                var ellipse = Local(shadow);
                // 그림자 중심은 발 높이 근처이고, 가로로는 몸 안에 들어갑니다.
                Assert.That(ellipse.center.y, Is.InRange(-1f, 1f));
                Assert.That(ellipse.min.x, Is.GreaterThan(body.min.x - 4f));
                Assert.That(ellipse.max.x, Is.LessThan(body.max.x + 4f));
                Assert.That(ellipse.size.x, Is.GreaterThan(body.size.x * 0.5f));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void EveryAnimatedMonsterPrefabUsesTheSameVisualComponent()
        {
            var paths = PartRigPaths.Concat(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/SpumBattle" })
                .Select(AssetDatabase.GUIDToAssetPath));
            foreach (var path in paths)
            {
                var prefab = Load(path);
                Assert.That(prefab.GetComponent<CombatantVisual>(), Is.Not.Null, path);
                Assert.That(prefab.GetComponent<CombatantView>().FindPrefabIssue(), Is.Null, path);
            }
        }

        [Test]
        public void LocatorFindsPrefabsByNameInEverySearchFolder()
        {
            Assert.That(MonsterPrefabLocator.Find("SPUM_Goblin_Default"), Is.EqualTo(GoblinPath));
            Assert.That(MonsterPrefabLocator.Find("Golem_Valley"), Is.EqualTo(PartRigPaths[0]));
            Assert.That(MonsterPrefabLocator.Find("Golem_Lava"), Is.EqualTo(PartRigPaths[1]));
            Assert.That(MonsterPrefabLocator.Find("Sandworm_Default"), Is.EqualTo(PartRigPaths[2]));
            Assert.That(MonsterPrefabLocator.Find("DoesNotExist"), Is.Null);
        }

        [Test]
        public void LocatorUsesTheFolderStructureOnlyAsASearchRoot()
        {
            IEnumerable<string> Fake(string folder) => folder switch
            {
                "Assets/Prefabs/SpumBattle" => new[] { "Assets/Prefabs/SpumBattle/A.prefab", "Assets/Prefabs/SpumBattle/Sub/B.prefab" },
                "Assets/Art/Monsters" => new[] { "Assets/Art/Monsters/Worm/C.prefab", "Assets/Art/Monsters/Worm/AA.prefab" },
                _ => new string[0]
            };
            Assert.That(MonsterPrefabLocator.Find("A", Fake), Is.EqualTo("Assets/Prefabs/SpumBattle/A.prefab"));
            Assert.That(MonsterPrefabLocator.Find("B", Fake), Is.EqualTo("Assets/Prefabs/SpumBattle/Sub/B.prefab"));
            Assert.That(MonsterPrefabLocator.Find("C", Fake), Is.EqualTo("Assets/Art/Monsters/Worm/C.prefab"));
            // 이름이 끝만 같은 다른 프리팹(AA)은 A로 취급하지 않습니다.
            Assert.That(MonsterPrefabLocator.Find("Missing", Fake), Is.Null);
        }

        [Test]
        public void LocatorRejectsAmbiguousNamesAndPathLikeIds()
        {
            IEnumerable<string> Duplicate(string folder) => folder == "Assets/Prefabs/SpumBattle"
                ? new[] { "Assets/Prefabs/SpumBattle/Same.prefab" }
                : new[] { "Assets/Art/Monsters/Worm/Same.prefab" };
            Assert.Throws<System.InvalidOperationException>(() => MonsterPrefabLocator.Find("Same", Duplicate));
            foreach (var id in new[] { "", " ", "../Same", "Worm/Same", "Worm\\Same", "C:Same" })
                Assert.That(MonsterPrefabLocator.Find(id, Duplicate), Is.Null, id);
        }

        [Test]
        public void LegacyViewSearchSkipsSubfolders()
        {
            var paths = BattleViewSetup.LegacyViewPrefabPaths();
            Assert.That(paths, Does.Contain("Assets/Prefabs/Hero_1.prefab"));
            Assert.That(paths.Where(path => Path.GetDirectoryName(path).Replace('\\', '/') != "Assets/Prefabs"), Is.Empty);
        }
    }
}
