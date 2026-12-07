using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ThrowingWorld.Tests
{
    public sealed class BattleViewTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator StandaloneSceneUsesConfiguredMixedInitialStatLevels()
        {
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            var catalog = UnityEngine.Object.Instantiate(source);
            var data = new UnityEditor.SerializedObject(catalog);
            var hero = data.FindProperty("charactors").GetArrayElementAtIndex(0);
            Assert.That(hero.FindPropertyRelative("id").stringValue, Is.EqualTo("pc_hero"));
            hero.FindPropertyRelative("initialMaxHpLevel").intValue = 2;
            hero.FindPropertyRelative("initialMaxStaminaLevel").intValue = 3;
            hero.FindPropertyRelative("initialStaminaRegenLevel").intValue = 4;
            data.ApplyModifiedPropertiesWithoutUndo();

            BattleSessionInitializer session = null;
            void AssignCatalog(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "Battle") return;
                session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
                session.SetCatalog(catalog);
            }

            SceneManager.sceneLoaded += AssignCatalog;
            try
            {
                yield return SceneManager.LoadSceneAsync("Battle");
                yield return null;
                var player = session.Character.State;
                Assert.That((player.MaxHp, player.CurrentHp, player.MaxStamina, player.CurrentStamina, player.StaminaRegenPerSec),
                    Is.EqualTo((75f, 75f, 70f, 70f, 16f)));
                Assert.That(session.Monster.State.MaxHp, Is.EqualTo(80f));
            }
            finally
            {
                SceneManager.sceneLoaded -= AssignCatalog;
                UnityEngine.Object.Destroy(catalog);
            }
        }
#endif

        [UnityTest]
        public IEnumerator CombatantHitboxesStayAtSlotsAcrossAnimationAndFacing()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
            yield return AssertHitboxAcrossMotions(session.Character);
            yield return AssertHitboxAcrossMotions(session.Monster);
            session.Events.EndBattle();
            yield return null;
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1);
            yield return AssertHitboxAcrossMotions(session.Monster);
            session.Events.EndBattle();
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator InspectorScalesAreIndependentAndReactivationUsesBaseGeometry()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
            var camera = Camera.main;
            var hero = session.Character;
            var enemy = session.Monster;
            var target = new RenderTexture(1920, 1080, 0);
            var previousViewport = camera.rect;
            camera.targetTexture = target;
            camera.rect = new Rect(0f, 0f, 1f, 1f);
            try
            {
                Assert.That((camera.pixelWidth, camera.pixelHeight), Is.EqualTo((1920, 1080)));
                SetVisualScale(hero, 1f);
                yield return null;
                AssertScaledGeometry(hero, camera, 1f);
                AssertScaledGeometry(enemy, camera, 2f);

                enemy.gameObject.SetActive(false);
                SetVisualScale(enemy, 1.5f);
                enemy.gameObject.SetActive(true);
                AssertScaledGeometry(enemy, camera, 1.5f);
                AssertScaledGeometry(hero, camera, 1f);

                enemy.gameObject.SetActive(false);
                enemy.gameObject.SetActive(true);
                AssertScaledGeometry(enemy, camera, 1.5f);

                SetVisualScale(hero, 0f);
                SetVisualScale(enemy, -1f);
                yield return null;
                AssertScaledGeometry(hero, camera, 2f);
                AssertScaledGeometry(enemy, camera, 2f);
            }
            finally
            {
                camera.targetTexture = null;
                camera.rect = previousViewport;
                UnityEngine.Object.Destroy(target);
                session.Events.EndBattle();
            }
        }

        private static void SetVisualScale(CombatantView view, float scale)
        {
            using var settings = new UnityEditor.SerializedObject(view);
            settings.FindProperty("visualScale").floatValue = scale;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        // 1920×1080에서 원본 1픽셀은 두 외형 모두 4 × visualScale 화면 픽셀이고, 발 기준점은 슬롯에 있습니다.
        private static void AssertScaledGeometry(CombatantView view, Camera camera, float scale)
        {
            var (texel, sourceUnit) = Texel(view);
            var foot = texel.position;
            var projected = camera.WorldToScreenPoint(foot + new Vector3(sourceUnit.x, sourceUnit.y, 0f)) -
                camera.WorldToScreenPoint(foot);
            Assert.That(Mathf.Abs(projected.x), Is.EqualTo(4f * scale).Within(0.002f));
            Assert.That(Mathf.Abs(projected.y), Is.EqualTo(4f * scale).Within(0.002f));
            if (view.TryGetComponent<PixemSaveCharacter>(out _))
                Assert.That(foot, Is.EqualTo(view.transform.parent.position));
            else
                Assert.That(view.GetComponent<CombatantVisual>().ScaleRoot.position, Is.EqualTo(view.transform.parent.position));

            AssertFixedHitbox(view);
        }

        // 원본 1픽셀의 월드 크기를 구합니다. SPUM은 캐릭터 Root의 크기를 사용합니다.
        private static (Transform transform, Vector2 pixel) Texel(CombatantView view)
        {
            if (view.TryGetComponent<PixemSaveCharacter>(out var pixem))
            {
                var body = pixem.Body;
                return (body.transform, (Vector2)body.transform.lossyScale / body.sprite.pixelsPerUnit);
            }

            var animator = view.GetComponent<CombatantVisual>().Animator;
            var root = animator.GetComponentsInChildren<Transform>(true).Single(part => part.name == "Root");
            var part = root.GetComponentsInChildren<SpriteRenderer>(true)
                .Single(renderer => renderer.name == "Body" && renderer.sprite != null);
            var scaleRoot = view.GetComponent<CombatantVisual>().ScaleRoot;
            var fixedScale = scaleRoot.lossyScale * 0.8f;
            return (scaleRoot, new Vector2(fixedScale.x, fixedScale.y) / part.sprite.pixelsPerUnit);
        }

        [UnityTest]
        public IEnumerator HitboxesIgnoreVisualScalePositionFacingAndAnimationAcrossReentry()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();

            for (var entry = 0; entry < 2; entry++)
            {
                if (entry > 0)
                {
                    session.Events.EndBattle();
                    yield return null;
                    session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1);
                }

                var views = new[] { session.Character, session.Monster };
                foreach (var view in views) AssertFixedHitbox(view);
                foreach (var scale in new[] { 1f, 1.5f, 2f })
                {
                    foreach (var view in views)
                    {
                        SetVisualScale(view, scale);
                        view.transform.Find("Model").localPosition = new Vector3(0.4f * scale, -0.3f, 0f);
                    }
                    yield return null;
                    foreach (var view in views) yield return AssertHitboxAcrossMotions(view, scale);
                }
            }
            session.Events.EndBattle();
        }

        [UnityTest]
        public IEnumerator AllCatalogMonstersSpawnWithTheirOwnPatternAndPlayBattleMotions()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            Assert.That(catalog.Monsters.Count, Is.EqualTo(23));
            foreach (var id in catalog.Monsters.Select(monster => monster.Id))
            {
                session.DisposePartial();
                yield return null;
                // 3계층 일반 몬스터는 Lv.2만 등록되어 있어 등록된 레벨로 불러옵니다.
                int level = catalog.MonsterLevels.First(row => row.Id == id).Level;
                session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, id, level);
                var definition = catalog.Monsters.Single(item => item.Id == id);
                var expected = catalog.LoadMonster(id, level);
                var monster = session.Monster;
                Assert.That(monster.UnitId, Is.EqualTo(id));
                Assert.That(monster.name, Is.EqualTo(definition.PrefabId + "(Clone)"));
                Assert.That(monster.GetComponent<PixemSaveCharacter>(), Is.Null, id);
                Assert.That((monster.State.CurrentHp, monster.State.CurrentStamina, monster.State.StaminaRegenPerSec),
                    Is.EqualTo((expected.MaxHp, expected.MaxStamina, expected.StaminaRegenPerSec)), id);
                Assert.That(session.MonsterPattern.Id, Is.EqualTo(expected.PatternId));
                Assert.That(session.MonsterSkills.Count, Is.EqualTo(session.MonsterPattern.Slots.Count));
                AssertFixedHitbox(monster);

                var animator = AnimatorOf(monster);
                AssertMotion(animator, "Idle");
                session.Events.PublishAttack(id, BattleAttack.Shoot);
                AssertMotion(animator, "AttackLow");
                session.Events.PublishAttack(id, BattleAttack.Slash);
                AssertMotion(animator, "AttackMiddle");
                session.Events.PublishAttack(id, BattleAttack.Magic);
                AssertMotion(animator, "AttackHigh");
                session.Events.PublishHit(id);
                AssertMotion(animator, "Hit");
                session.Events.PublishDeath(id);
                AssertMotion(animator, "Death");
                AssertFixedHitbox(monster);
            }
            session.DisposePartial();
        }
#endif

        private static void AssertFixedHitbox(CombatantView view)
        {
            var slot = view.transform.parent;
            Assert.That(slot.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(view.transform.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(view.GetComponentsInChildren<Collider2D>(true), Has.Length.EqualTo(1));
            var hitbox = view.GetComponent<BoxCollider2D>();
            Assert.That(hitbox.enabled && hitbox.isTrigger, Is.True);
            Assert.That(hitbox.size, Is.EqualTo(new Vector2(1f, 2f)));
            Assert.That(hitbox.offset, Is.EqualTo(new Vector2(0f, 1f)));
            Physics2D.SyncTransforms();
            var bounds = hitbox.bounds;
            Assert.That(bounds.size.x, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(bounds.size.y, Is.EqualTo(2f).Within(0.0001f));
            Assert.That(bounds.center.x, Is.EqualTo(slot.position.x).Within(0.0001f));
            Assert.That(bounds.min.y, Is.EqualTo(slot.position.y).Within(0.0001f));
        }

        private static IEnumerator AssertHitboxAcrossMotions(CombatantView view, float scale = 2f)
        {
            AssertFixedHitbox(view);
            var animator = AnimatorOf(view);
            view.TryGetComponent<PixemSaveCharacter>(out var pixem);
            var body = pixem != null ? pixem.Body : null;
            var visual = pixem != null ? null : view.GetComponent<CombatantVisual>().ScaleRoot;
            var initialFlip = body != null && body.flipX;
            var initialScale = visual != null ? visual.localScale : Vector3.one;
            var foot = Texel(view).transform.position;
            var pivot = body != null ? body.sprite.pivot : Vector2.zero;
            foreach (var motion in new[] { "Idle", "AttackLow", "AttackMiddle", "AttackHigh", "Hit", "Death" })
            {
                foreach (var flip in new[] { false, true })
                {
                    if (body != null) body.flipX = flip;
                    else visual.localScale = new Vector3(Mathf.Abs(initialScale.x) * (flip ? -1f : 1f), initialScale.y, initialScale.z);
                    for (var frame = 0; frame < 12; frame++)
                    {
                        animator.Play("Base Layer." + motion, 0, frame / 12f);
                        animator.Update(0f);
                        if (body != null)
                        {
                            Assert.That(body.sprite.pivot.x, Is.EqualTo(pivot.x).Within(0.01f));
                            Assert.That(body.sprite.pivot.y, Is.EqualTo(pivot.y).Within(0.01f));
                        }
                        var (texel, pixel) = Texel(view);
                        Assert.That(texel.position, Is.EqualTo(foot));
                        Assert.That(Mathf.Abs(pixel.x) * 108f, Is.EqualTo(4f * scale).Within(0.001f));
                        Assert.That(Mathf.Abs(pixel.y) * 108f, Is.EqualTo(4f * scale).Within(0.001f));
                        AssertFixedHitbox(view);
                        yield return null;
                    }
                }
            }
            if (body != null) body.flipX = initialFlip;
            else visual.localScale = initialScale;
        }

        [UnityTest]
        public IEnumerator BattleSceneSpawnsAndRoutesMotionsByUnitId()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var initializer = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
            Assert.That(initializer, Is.Not.Null);
            var hero = initializer.Character;
            var enemy = initializer.Monster;
            Assert.That(hero.UnitId, Is.EqualTo("pc_hero"));
            Assert.That(hero.name, Is.EqualTo("Hero_1(Clone)"));
            Assert.That(enemy.UnitId, Is.EqualTo("mon_gob_default"));
            Assert.That(enemy.name, Is.EqualTo("SPUM_Goblin_Default(Clone)"));
            var enemySlot = enemy.transform.parent;
            var camera = Camera.main;
            var heroSheet = LoadSheet("Hero_1/Character_2_Sheet");
            var heroBody = hero.GetComponent<PixemSaveCharacter>().Body;
            AssertView(hero, camera, "HeroSlot", true, heroBody.transform);
            AssertSpriteSheet(heroBody, heroSheet);
            Assert.That(heroBody.flipX, Is.True);
            AssertView(enemy, camera, "EnemySlot", false, enemy.GetComponent<CombatantVisual>().ScaleRoot);
            // SPUM 원본은 왼쪽(플레이어 쪽)을 보므로 몬스터는 반전하지 않습니다.
            Assert.That(enemy.GetComponent<CombatantVisual>().ScaleRoot.localScale.x, Is.GreaterThan(0f));

            var events = initializer.Events;
            var heroAnimator = AnimatorOf(hero);
            var enemyAnimator = AnimatorOf(enemy);
            var heroIdleFrame = heroBody.sprite;
            yield return Until(() => heroBody.sprite != heroIdleFrame);
            AssertSpriteSheet(heroBody, heroSheet);
            AssertMotion(heroAnimator, "Idle");
            AssertMotion(enemyAnimator, "Idle");
            events.PublishAttack(hero.UnitId, BattleAttack.Shoot);
            AssertMotion(heroAnimator, "AttackLow");
            AssertSpriteSheet(heroBody, heroSheet);
            AssertMotion(enemyAnimator, "Idle");

            events.PublishAttack(hero.UnitId, BattleAttack.Shoot);
            yield return Until(() => State(heroAnimator).normalizedTime >= 0.5f);
            yield return Until(() => IsMotion(heroAnimator, "AttackLow") && State(heroAnimator).normalizedTime < 0.5f);
            yield return Until(() => IsMotion(heroAnimator, "Idle"));

            events.PublishAttack(hero.UnitId, BattleAttack.Slash);
            AssertMotion(heroAnimator, "AttackMiddle");
            AssertSpriteSheet(heroBody, heroSheet);
            events.PublishHit(hero.UnitId);
            AssertMotion(heroAnimator, "Hit");
            AssertSpriteSheet(heroBody, heroSheet);
            yield return Until(() => IsMotion(heroAnimator, "Idle"));
            yield return null;
            AssertMotion(heroAnimator, "Idle");

            events.PublishAttack(enemy.UnitId, BattleAttack.Magic);
            AssertMotion(enemyAnimator, "AttackHigh");
            events.PublishAttack(enemy.UnitId, BattleAttack.Shoot);
            events.PublishDeath(enemy.UnitId);
            AssertMotion(enemyAnimator, "Death");
            events.PublishHit(enemy.UnitId);
            events.PublishAttack(enemy.UnitId, BattleAttack.Slash);
            AssertMotion(enemyAnimator, "Death");

            yield return Until(() => State(enemyAnimator).normalizedTime >= 1f);
            var deathPose = Pose(enemy);
            yield return new WaitForSeconds(0.15f);
            AssertMotion(enemyAnimator, "Death");
            Assert.That(Pose(enemy), Is.EqualTo(deathPose));

            events.EndBattle();
            Assert.That(initializer.Character, Is.Null);
            Assert.That(initializer.Monster, Is.Null);
            Assert.That(hero.gameObject.activeSelf || enemy.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(hero == null && enemy == null, Is.True);

            initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_kinggob_default", 1);
            Assert.That(initializer.Character.State.CurrentHp, Is.EqualTo(23));
            Assert.That(initializer.Monster.UnitId, Is.EqualTo("mon_kinggob_default"));
            Assert.That(initializer.Monster.name, Is.EqualTo("SPUM_Goblin_King(Clone)"));
            Assert.That(initializer.Monster.transform.parent, Is.SameAs(enemySlot));
            AssertView(initializer.Monster, camera, "EnemySlot", false,
                initializer.Monster.GetComponent<CombatantVisual>().ScaleRoot);

            events.PublishHit(initializer.Monster.UnitId);
            AssertMotion(AnimatorOf(initializer.Monster), "Hit");
            events.PublishDeath(initializer.Monster.UnitId);
            AssertMotion(AnimatorOf(initializer.Monster), "Death");
            events.EndBattle();
        }

        private static Animator AnimatorOf(CombatantView view) => view.GetComponentInChildren<Animator>();

        private static string Pose(CombatantView view) => string.Join("\n", view.GetComponentsInChildren<Transform>(true)
            .Select(part => $"{part.name} {part.localPosition:F4} {part.localEulerAngles:F2} {part.localScale:F4}"));

        private static Texture2D LoadSheet(string path)
        {
            var sheet = Resources.Load<Texture2D>("Charactors/" + path);
            Assert.That(sheet, Is.Not.Null, $"Missing battle sprite sheet: Charactors/{path}");
            return sheet;
        }

        private static void AssertSpriteSheet(SpriteRenderer body, Texture2D expected)
        {
            Assert.That(body.sprite, Is.Not.Null, $"No sprite on {body.transform.root.name}");
            Assert.That(body.sprite.texture, Is.SameAs(expected),
                $"Expected {expected.name} on {body.transform.root.name}, but rendered {body.sprite.texture.name}.");
        }

        private static void AssertView(CombatantView view, Camera camera, string slot, bool hero, Transform footPivot)
        {
            Assert.That(view.transform.parent.name, Is.EqualTo(slot));
            Assert.That(view.transform.localPosition, Is.EqualTo(Vector3.zero));
            // 화면 좌표는 전투 표현 설정을 기준으로 확인합니다.
            var presentation = UnityEditor.AssetDatabase.LoadAssetAtPath<BattlePresentation>(
                "Assets/Data/Generated/BattlePresentation.asset");
            var expected = hero ? presentation.HeroFootPosition : presentation.MonsterFootPosition;
            var pixelRect = camera.pixelRect;
            var point = camera.WorldToScreenPoint(footPivot.position);
            // Unity can round the center of a fractional render viewport to the nearest screen pixel.
            Assert.That(point.x, Is.EqualTo(pixelRect.xMin + expected.x / 1920f * pixelRect.width).Within(0.51f));
            Assert.That(point.y, Is.EqualTo(pixelRect.yMax - expected.y / 1080f * pixelRect.height).Within(0.51f));
            var ground = GameObject.Find("BattleGround").GetComponent<SpriteRenderer>();
            Assert.That(ground.bounds.max.y, Is.EqualTo(footPivot.position.y).Within(0.0001f));
            AssertMotion(AnimatorOf(view), "Idle");
            Assert.That(State(AnimatorOf(view)).loop, Is.True);
        }

        private static IEnumerator Until(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + 3f;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(condition(), Is.True, "The expected Animator state did not arrive.");
        }

        private static AnimatorStateInfo State(Animator animator) => animator.GetCurrentAnimatorStateInfo(0);
        // 겹쳐 넘어가는 몬스터(샌드웜)는 전환 중이므로 다음 상태가 요청한 모션입니다.
        private static bool IsBlendingInto(Animator animator, string motion) => animator.IsInTransition(0) &&
            animator.GetNextAnimatorStateInfo(0).IsName("Base Layer." + motion);
        private static bool IsMotion(Animator animator, string motion) =>
            IsBlendingInto(animator, motion) || State(animator).IsName("Base Layer." + motion);
        private static void AssertMotion(Animator animator, string motion)
        {
            animator.Update(0f); // 시간은 진행하지 않고 요청한 상태를 바로 평가합니다.
            Assert.That(IsMotion(animator, motion), Is.True, motion);
            var clips = IsBlendingInto(animator, motion) ? animator.GetNextAnimatorClipInfo(0) : animator.GetCurrentAnimatorClipInfo(0);
            Assert.That(clips, Has.Length.EqualTo(1), motion);
            var view = animator.GetComponentInParent<CombatantView>();
            if (view.TryGetComponent<CombatantVisual>(out var spum))
            {
                Assert.That(clips[0].clip, Is.SameAs(spum.ClipFor(motion)));
                return;
            }
            Assert.That(clips[0].clip.name, Is.EqualTo(motion));
            var body = view.GetComponent<PixemSaveCharacter>().Body;
            Assert.That(body.sprite.name, Does.StartWith(motion + "_"));
        }
    }
}
