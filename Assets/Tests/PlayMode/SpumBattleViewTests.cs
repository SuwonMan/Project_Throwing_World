#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ThrowingWorld.Tests
{
    public sealed class SpumBattleViewTests
    {
        private const string PrefabPath = "Assets/SpumBattle/SPUM_Goblin_Default.prefab";
        private const string CatalogPath = "Assets/Data/Generated/CombatantCatalog.asset";
        private const string TestScenePath = "Assets/Scenes/Tests/BattleTest.unity";
        private const string MonsterId = "mon_gob_default";
        private static readonly string[] Motions = { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" };

        private BattleSessionInitializer session;
        private CombatantCatalog sheetCatalog;
        private CombatantCatalog spumCatalog;
        private float previousCaptureDelta;
        private float previousTimeScale;

        [UnitySetUp]
        public IEnumerator OpenBattle()
        {
            previousCaptureDelta = Time.captureDeltaTime;
            previousTimeScale = Time.timeScale;
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            spumCatalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CatalogPath);

            // 운영 카탈로그는 그대로 두고, 비교용 메모리 사본의 고블린만 기존 시트 외형으로 연결합니다.
            sheetCatalog = Object.Instantiate(spumCatalog);
            var index = spumCatalog.Monsters.ToList().FindIndex(monster => monster.Id == MonsterId);
            using var data = new SerializedObject(sheetCatalog);
            data.FindProperty("monsters").GetArrayElementAtIndex(index).FindPropertyRelative("battleViewPrefab")
                .objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Goblin_1.prefab");
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (session != null) session.Events.EndBattle();
            Time.captureDeltaTime = previousCaptureDelta;
            Time.timeScale = previousTimeScale;
            Object.Destroy(sheetCatalog);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpumGoblinStartsIdleBesideTheUnchangedSheetHero()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            Assert.That(monster.name, Is.EqualTo("SPUM_Goblin_Default(Clone)"));
            Assert.That(monster.UnitId, Is.EqualTo(MonsterId));
            Assert.That(monster.GetComponent<PixemSaveCharacter>(), Is.Null);
            Assert.That(monster.GetComponentsInChildren<Animator>(true), Has.Length.EqualTo(1));
            Assert.That(monster.Data, Is.Null);
            AssertMotion(monster, "Idle");
            Assert.That(session.Character.name, Is.EqualTo("Hero_1(Clone)"));
            Assert.That(session.Character.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"));

            // 원본과 같은 방향(왼쪽, 플레이어 쪽)을 사용합니다.
            Assert.That(Visual(monster).localScale.x, Is.GreaterThan(0f));
            var before = Part(monster, "Body").position;
            yield return new WaitForSeconds(0.13f);
            Assert.That(Part(monster, "Body").position, Is.Not.EqualTo(before), "The part-based Idle clip should move parts.");
        }

        [UnityTest]
        public IEnumerator ExistingScaleFieldScalesTheWholeSpumVisualWithoutAccumulation()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            var model = monster.transform.Find("Model");
            var correction = model.localScale;
            Assert.That(correction.x, Is.EqualTo(4f * 32f * (10f / 1080f) / 0.8f).Within(0.00001f));
            AssertTexelSize(monster, 2f);

            foreach (var scale in new[] { 1f, 2f, 3f, 1f, 2f, 3f, 1f })
            {
                SetScale(monster, scale);
                yield return null;
                AssertTexelSize(monster, scale);
                monster.gameObject.SetActive(false);
                monster.gameObject.SetActive(true);
                monster.gameObject.SetActive(false);
                monster.gameObject.SetActive(true);
                yield return null;
                AssertTexelSize(monster, scale);
                Assert.That(model.localScale, Is.EqualTo(correction));
            }

            foreach (var invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                SetScale(monster, 3f);
                yield return null;
                SetScale(monster, invalid);
                yield return null;
                AssertTexelSize(monster, 2f);
            }

            session.Events.PublishAttack(MonsterId, BattleAttack.Shoot);
            SetScale(monster, 3f);
            yield return null;
            AssertMotion(monster, "AttackLow");
            AssertTexelSize(monster, 3f);

            yield return Enter(spumCatalog);
            AssertTexelSize(session.Monster, 2f);
            AssertMotion(session.Monster, "Idle");
        }

        [UnityTest]
        public IEnumerator HitboxStaysFixedAcrossSpumScaleOffsetFacingAndEveryMotion()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            var animator = Animator(monster);
            var offset = monster.transform.Find("Model");
            foreach (var scale in new[] { 1f, 2f, 3f })
            {
                SetScale(monster, scale);
                offset.localPosition = new Vector3(0.4f * scale, -0.3f, 0f);
                yield return null;
                foreach (var mirrored in new[] { false, true })
                {
                    var visual = Visual(monster);
                    var local = visual.localScale;
                    visual.localScale = new Vector3(Mathf.Abs(local.x) * (mirrored ? -1f : 1f), local.y, local.z);
                    foreach (var motion in Motions)
                        for (var frame = 0; frame <= 8; frame++)
                        {
                            animator.Play("Base Layer." + motion, 0, frame / 8f);
                            animator.Update(0f);
                            AssertFixedHitbox(monster);
                            // 클립은 표시 배율 Transform을 덮어쓰지 않습니다.
                            Assert.That(Mathf.Abs(visual.localScale.x), Is.EqualTo(scale));
                            Assert.That(visual.localScale.y, Is.EqualTo(scale));
                        }
                }
            }
        }

        [UnityTest]
        public IEnumerator FacingMirrorsEveryPartAndSurvivesScaleChanges()
        {
            yield return Enter(spumCatalog);
            var prefab = AssetDatabase.LoadAssetAtPath<CombatantView>(PrefabPath);
            var data = session.Monster.Data;
            var a = Object.Instantiate(prefab);
            var b = Object.Instantiate(prefab);
            try
            {
                a.Initialize(new Combatant("a", 10, 10, 10, 0), data, true);
                b.Initialize(new Combatant("b", 10, 10, 10, 0), data, false);
                foreach (var scale in new[] { 1f, 3f, 2f })
                {
                    SetScale(a, scale);
                    SetScale(b, scale);
                    yield return null;
                    b.gameObject.SetActive(false);
                    b.gameObject.SetActive(true);
                    Assert.That(Visual(a).localScale, Is.EqualTo(new Vector3(scale, scale, 1f)));
                    Assert.That(Visual(b).localScale, Is.EqualTo(new Vector3(-scale, scale, 1f)));
                    foreach (var view in new[] { a, b })
                    {
                        Animator(view).Play("Base Layer.AttackMiddle", 0, 0.5f);
                        Animator(view).Update(0f);
                    }
                    var left = a.GetComponentsInChildren<SpriteRenderer>(true);
                    var right = b.GetComponentsInChildren<SpriteRenderer>(true);
                    for (var i = 0; i < left.Length; i++)
                    {
                        Assert.That(right[i].transform.position.x, Is.EqualTo(-left[i].transform.position.x).Within(0.0001f), left[i].name);
                        Assert.That(right[i].transform.position.y, Is.EqualTo(left[i].transform.position.y).Within(0.0001f), left[i].name);
                        Assert.That(right[i].sortingOrder, Is.EqualTo(left[i].sortingOrder));
                    }
                }
            }
            finally
            {
                Object.Destroy(a.gameObject);
                Object.Destroy(b.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator EachLaneAttackAndImmediateRestartUseTheMappedOriginalClip()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            foreach (var (attack, state) in new[]
                     {
                         (BattleAttack.Magic, "AttackHigh"), (BattleAttack.Slash, "AttackMiddle"), (BattleAttack.Shoot, "AttackLow")
                     })
            {
                session.Events.PublishAttack(MonsterId, attack);
                AssertMotion(monster, state);
                yield return Until(() => State(monster).normalizedTime >= 0.35f);
                session.Events.PublishAttack(MonsterId, attack);
                AssertMotion(monster, state);
                Assert.That(State(monster).normalizedTime, Is.LessThan(0.01f), "A repeated monster attack must restart.");
                yield return Until(() => IsMotion(monster, "Idle"));
            }

            // 다른 공격도 대기열 없이 즉시 전환합니다.
            session.Events.PublishAttack(MonsterId, BattleAttack.Magic);
            session.Events.PublishAttack(MonsterId, BattleAttack.Slash);
            AssertMotion(monster, "AttackMiddle");
            yield return null;
            session.Events.PublishHit(MonsterId);
            AssertMotion(monster, "Hit");
            yield return null;
            session.Events.PublishAttack(MonsterId, BattleAttack.Shoot);
            AssertMotion(monster, "AttackLow");
            yield return Until(() => IsMotion(monster, "Idle"));
            yield return null;
            AssertMotion(monster, "Idle");
            // Hit 클립이 옮긴 UnitRoot는 Idle에서 원위치로 돌아옵니다.
            Assert.That(Animator(monster).transform.localPosition, Is.EqualTo(Vector3.zero));
        }

        [UnityTest]
        public IEnumerator DeathOverridesAttacksAndHoldsItsLastPose()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            session.Events.PublishAttack(MonsterId, BattleAttack.Slash);
            yield return null;
            monster.PlayDeath();
            AssertMotion(monster, "Death");
            monster.PlayHit();
            monster.PlayAttack(BattleAttack.Magic);
            session.Events.PublishAttack(MonsterId, BattleAttack.Shoot);
            AssertMotion(monster, "Death");
            yield return Until(() => State(monster).normalizedTime >= 1f);
            var pose = Pose(monster);
            yield return new WaitForSeconds(0.2f);
            AssertMotion(monster, "Death");
            Assert.That(Pose(monster), Is.EqualTo(pose));

            yield return Enter(spumCatalog);
            AssertMotion(session.Monster, "Idle");
            session.Events.PublishAttack(MonsterId, BattleAttack.Magic);
            AssertMotion(session.Monster, "AttackHigh");
        }

        [UnityTest]
        public IEnumerator SheetHeroKeepsItsAttackQueueWhileFightingTheSpumGoblin()
        {
            yield return Enter(spumCatalog);
            var hero = session.Character;
            var animator = hero.GetComponent<Animator>();
            AnimatorStateInfo Info() => animator.GetCurrentAnimatorStateInfo(0);
            session.Events.PublishAttack(hero.UnitId, BattleAttack.Shoot);
            session.Events.PublishAttack(hero.UnitId, BattleAttack.Slash);
            Assert.That(Info().IsName("Base Layer.AttackLow"), "A hero attack waits behind the current one.");
            yield return Until(() => Info().IsName("Base Layer.AttackMiddle"));
            yield return Until(() => Info().IsName("Base Layer.Idle"));
            AssertMotion(session.Monster, "Idle");
        }

        [UnityTest]
        public IEnumerator TwoSpumInstancesAndUninitializedOrInactiveViewsStayIndependent()
        {
            yield return Enter(spumCatalog);
            var prefab = AssetDatabase.LoadAssetAtPath<CombatantView>(PrefabPath);
            var first = session.Monster;
            var second = Object.Instantiate(prefab);
            try
            {
                Assert.DoesNotThrow(() => { second.PlayAttack(BattleAttack.Magic); second.PlayHit(); second.PlayDeath(); });
                second.gameObject.SetActive(false);
                Assert.DoesNotThrow(() => second.PlayAttack(BattleAttack.Magic));
                second.gameObject.SetActive(true);
                second.Initialize(new Combatant("second", 10, 10, 10, 0), first.Data, true);
                AssertMotion(second, "Idle");

                first.PlayDeath();
                AssertMotion(second, "Idle");
                SetScale(second, 3f);
                yield return null;
                AssertTexelSize(first, 2f);
                AssertTexelSize(second, 3f);
                second.PlayAttack(BattleAttack.Magic);
                AssertMotion(second, "AttackHigh");
                AssertMotion(first, "Death");
                Assert.That(Animator(first).runtimeAnimatorController, Is.SameAs(Animator(second).runtimeAnimatorController));
                Assert.That(Animator(first).runtimeAnimatorController, Is.Not.InstanceOf<AnimatorOverrideController>());
            }
            finally
            {
                Object.Destroy(second.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator ReactivationDuringAMotionDoesNotLeavePartsDisplaced()
        {
            yield return Enter(spumCatalog);
            var monster = session.Monster;
            var animator = Animator(monster);
            animator.speed = 0f;
            animator.Play("Base Layer.Idle", 0, 0f);
            animator.Update(0f);
            var idle = Pose(monster);
            foreach (var motion in new[] { "Hit", "AttackHigh", "AttackMiddle", "AttackLow" })
            {
                animator.Play("Base Layer." + motion, 0, 0.5f);
                animator.Update(0f);
                yield return null;
                monster.gameObject.SetActive(false);
                monster.gameObject.SetActive(true);
                animator.speed = 0f;
                animator.Play("Base Layer.Idle", 0, 0f);
                animator.Update(0f);
                yield return null;
                Assert.That(Pose(monster), Is.EqualTo(idle), "Idle pose after reactivating during " + motion);
            }
        }

        [UnityTest]
        public IEnumerator ProjectilePathsMatchTheSheetGoblinRegardlessOfSpumVisualTransforms()
        {
            var paths = new List<(Vector2 start, Vector2 end)>[2];
            for (var pass = 0; pass < 2; pass++)
            {
                Time.timeScale = 0f;
                yield return Enter(pass == 0 ? sheetCatalog : spumCatalog);
                if (pass == 1)
                {
                    SetScale(session.Monster, 3f);
                    session.Monster.transform.Find("Model").localPosition = new Vector3(1.2f, 0.7f, 0f);
                    yield return null;
                }
                ForceMonsterRoll(new FixedRoll(0));
                paths[pass] = new List<(Vector2, Vector2)>();
                for (var slot = 1; slot <= 5; slot++)
                {
                    session.CharacterSkills.TickCooldowns(100f, Time.frameCount + slot);
                    var before = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None);
                    if (session.TryUseCharacterSkill(slot) != SkillUseResult.Success) continue;
                    var shot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Except(before).Single();
                    paths[pass].Add((shot.StartPoint, shot.EndPoint));
                }
            }
            Assert.That(paths[0], Is.Not.Empty);
            Assert.That(paths[1], Is.EqualTo(paths[0]));
        }

        [UnityTest]
        public IEnumerator SeededBattleProducesTheSameRulesOutcomeWithEitherAppearance()
        {
            var records = new string[2];
            for (var pass = 0; pass < 2; pass++)
            {
                Time.captureDeltaTime = Time.fixedDeltaTime;
                Time.timeScale = 1f;
                var log = new List<string>();
                yield return Enter(pass == 0 ? sheetCatalog : spumCatalog);
                var hero = session.Character;
                var monster = session.Monster;
                ForceMonsterRoll(new System.Random(1234));
                var attacks = 0;
                var deaths = 0;
                void Attacked(string id, BattleAttack attack)
                {
                    attacks++;
                    log.Add($"attack {id} {attack} stamina {monster.State.CurrentStamina:F0}");
                }
                void Hit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill, int power, Vector2 point) =>
                    log.Add($"hit {skill.Id} {power} hp {target.State.CurrentHp}");
                void Died(string id)
                {
                    deaths++;
                    log.Add("died " + id);
                }
                session.Events.Attacked += Attacked;
                session.Events.ProjectileHit += Hit;
                session.Events.Died += Died;
                try
                {
                    for (var frame = 0; frame < 6000 && hero.State.CurrentHp > 0f; frame++) yield return null;
                    for (var frame = 0; frame < 100; frame++) yield return null;
                }
                finally
                {
                    session.Events.Attacked -= Attacked;
                    session.Events.ProjectileHit -= Hit;
                    session.Events.Died -= Died;
                }
                Assert.That(attacks, Is.GreaterThan(0));
                Assert.That(deaths, Is.EqualTo(1), "The defeat must be resolved exactly once.");
                if (pass == 1) AssertMotion(monster, "Idle");
                log.Add($"end hero {hero.State.CurrentHp} monster {monster.State.CurrentHp}");
                records[pass] = string.Join("\n", log);
            }
            TestContext.WriteLine(records[0]);
            Assert.That(records[1], Is.EqualTo(records[0]));
        }

        [UnityTest]
        public IEnumerator BattleTestMenuSwitchesBetweenSpumAndTheLegacySheetPreviewAndReenters()
        {
            session = null;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(TestScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            var menu = Object.FindFirstObjectByType<BattleTestMenu>();
            var fields = menu.GetComponentsInChildren<Dropdown>(true).ToDictionary(field => field.name);
            var monsters = fields["monster"];
            var deadline = Time.realtimeSinceStartup + 10f;
            while (monsters.options.All(option => option.text != "[Legacy] Goblin_1") && Time.realtimeSinceStartup < deadline)
                yield return null;
            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var spumHp = session.Monster.State.MaxHp;
            var legacy = monsters.options.FindIndex(option => option.text == "[Legacy] Goblin_1");
            Assert.That(legacy, Is.GreaterThanOrEqualTo(0));

            for (var entry = 0; entry < 2; entry++)
            {
                monsters.value = legacy;
                yield return null;
                Assert.That(session.Monster.name, Is.EqualTo("Goblin_1(Clone)"));
                Assert.That(session.Monster.UnitId, Is.EqualTo(MonsterId));
                Assert.That(session.Monster.State.MaxHp, Is.EqualTo(spumHp));
                Assert.That(session.Monster.Data, Is.Not.Null, "The legacy preview keeps its own Pixem data.");
                Assert.That(session.Monster.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"));
                AssertFixedHitbox(session.Monster);
                session.Monster.PlayDeath();
                monsters.value = 0;
                yield return null;
                Assert.That(session.Monster.name, Is.EqualTo("SPUM_Goblin_Default(Clone)"));
                AssertMotion(session.Monster, "Idle");
            }
        }

        [UnityTest]
        public IEnumerator EveryCatalogMonsterPlaysItsOwnClipsAndKeepsTheHitbox(
            [Values("mon_gob_default", "mon_kobold_default", "mon_bandit_default", "mon_gob_archer",
                "mon_kobold_archer", "mon_bandit_archer", "mon_troll_default", "mon_kinggob_default",
                "mon_devilsl_default")] string id)
        {
            session.DisposePartial();
            yield return null;
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, id, 1);
            var monster = session.Monster;
            var animator = Animator(monster);
            AssertMotion(monster, "Idle");

            // 원본 클립의 반복 설정과 무관하게 공격과 피격은 한 번 재생한 뒤 Idle로 돌아옵니다.
            foreach (var (attack, state) in new[]
                     {
                         (BattleAttack.Magic, "AttackHigh"), (BattleAttack.Slash, "AttackMiddle"), (BattleAttack.Shoot, "AttackLow")
                     })
            {
                session.Events.PublishAttack(id, attack);
                AssertMotion(monster, state);
                var idlePose = Pose(monster);
                yield return Until(() => State(monster).normalizedTime >= 0.4f);
                Assert.That(Pose(monster), Is.Not.EqualTo(idlePose), id + " " + state + " must move its parts.");
                var riderAndBody = Part(monster, "Body");
                Assert.That(riderAndBody.gameObject.activeInHierarchy, Is.True);
                yield return Until(() => IsMotion(monster, "Idle"));
            }
            session.Events.PublishHit(id);
            AssertMotion(monster, "Hit");
            yield return Until(() => IsMotion(monster, "Idle"));

            foreach (var scale in new[] { 1f, 3f, 2f })
            {
                SetScale(monster, scale);
                yield return null;
                AssertTexelSize(monster, scale);
                AssertFixedHitbox(monster);
            }

            // 모션 도중에 껐다 켜도 이전 자세가 기본값으로 남지 않습니다.
            animator.speed = 0f;
            animator.Play("Base Layer.Idle", 0, 0f);
            animator.Update(0f);
            var rest = Pose(monster);
            foreach (var motion in new[] { "Hit", "AttackHigh", "AttackMiddle", "AttackLow" })
            {
                animator.Play("Base Layer." + motion, 0, 0.5f);
                animator.Update(0f);
                yield return null;
                monster.gameObject.SetActive(false);
                monster.gameObject.SetActive(true);
                animator.speed = 0f;
                animator.Play("Base Layer.Idle", 0, 0f);
                animator.Update(0f);
                yield return null;
                Assert.That(Pose(monster), Is.EqualTo(rest), id + " after " + motion);
            }
            animator.speed = 1f;

            session.Events.PublishAttack(id, BattleAttack.Slash);
            monster.PlayDeath();
            monster.PlayHit();
            monster.PlayAttack(BattleAttack.Magic);
            AssertMotion(monster, "Death");
            yield return Until(() => State(monster).normalizedTime >= 1f);
            var deathPose = Pose(monster);
            yield return new WaitForSeconds(0.2f);
            AssertMotion(monster, "Death");
            Assert.That(Pose(monster), Is.EqualTo(deathPose));
            AssertFixedHitbox(monster);
        }

        private IEnumerator Enter(CombatantCatalog catalog)
        {
            session.DisposePartial();
            yield return null;
            session.SetCatalog(catalog);
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, MonsterId, 1);
        }

        private void ForceMonsterRoll(System.Random random) =>
            typeof(BattleManager).GetField("decisions",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(session.Manager, session.MonsterPattern.CreateDecisions(random));

        private sealed class FixedRoll : System.Random
        {
            private readonly double value;
            public FixedRoll(double value) => this.value = value;
            public override double NextDouble() => value;
        }

        private static Animator Animator(CombatantView view) => view.GetComponent<SpumCombatantVisual>().Animator;
        private static Transform Visual(CombatantView view) => view.GetComponent<SpumCombatantVisual>().ScaleRoot;
        private static AnimatorStateInfo State(CombatantView view) => Animator(view).GetCurrentAnimatorStateInfo(0);
        private static bool IsMotion(CombatantView view, string motion) => State(view).IsName("Base Layer." + motion);

        private static void AssertMotion(CombatantView view, string motion)
        {
            Assert.That(IsMotion(view, motion), Is.True, motion);
            var clips = Animator(view).GetCurrentAnimatorClipInfo(0);
            Assert.That(clips, Has.Length.EqualTo(1), motion);
            Assert.That(clips[0].clip, Is.SameAs(view.GetComponent<SpumCombatantVisual>().ClipFor(motion)));
        }

        private static Transform Part(CombatantView view, string name) =>
            view.GetComponentsInChildren<Transform>(true).First(part => part.name == name);

        private static string Pose(CombatantView view) => string.Join("\n", Animator(view)
            .GetComponentsInChildren<Transform>(true).Select(part =>
                $"{part.name} {part.localPosition:F4} {part.localEulerAngles:F2} {part.localScale:F4} {part.gameObject.activeSelf}"));

        private static void SetScale(CombatantView view, float scale)
        {
            using var settings = new SerializedObject(view);
            settings.FindProperty("visualScale").floatValue = scale;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        // 1920×1080 기준에서 SPUM 원본 1픽셀은 기존 시트와 같은 4 × visualScale 화면 픽셀입니다.
        private static void AssertTexelSize(CombatantView view, float scale)
        {
            Assert.That(Visual(view).localScale.x, Is.EqualTo(scale));
            Assert.That(Visual(view).localScale.y, Is.EqualTo(scale));
            var root = Animator(view).GetComponentsInChildren<Transform>(true).Single(part => part.name == "Root");
            var body = root.GetComponentsInChildren<SpriteRenderer>(true).Single(r => r.name == "Body" && r.sprite != null);
            var pixels = root.lossyScale.y / body.sprite.pixelsPerUnit * 108f;
            Assert.That(pixels, Is.EqualTo(4f * scale).Within(0.001f));
        }

        private static void AssertFixedHitbox(CombatantView view)
        {
            var slot = view.transform.parent;
            Assert.That(view.transform.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(view.GetComponentsInChildren<Collider2D>(true), Has.Length.EqualTo(1));
            Physics2D.SyncTransforms();
            var bounds = view.GetComponent<BoxCollider2D>().bounds;
            Assert.That(bounds.size.x, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(bounds.size.y, Is.EqualTo(2f).Within(0.0001f));
            Assert.That(bounds.center.x, Is.EqualTo(slot.position.x).Within(0.0001f));
            Assert.That(bounds.min.y, Is.EqualTo(slot.position.y).Within(0.0001f));
        }

        private static IEnumerator Until(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + 3f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, "The expected Animator state did not arrive.");
        }
    }
}
#endif
