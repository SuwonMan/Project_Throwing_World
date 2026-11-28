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
                Assert.That(session.Monster.State.MaxHp, Is.EqualTo(50f));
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

        private static void AssertScaledGeometry(CombatantView view, Camera camera, float scale)
        {
            var body = view.GetComponent<PixemSaveCharacter>().Body;
            var foot = body.transform.position;
            Assert.That(foot, Is.EqualTo(view.transform.parent.position));
            var nextPixel = body.transform.TransformPoint(new Vector3(1f, 1f, 0f) / body.sprite.pixelsPerUnit);
            var projected = camera.WorldToScreenPoint(nextPixel) - camera.WorldToScreenPoint(foot);
            Assert.That(projected.x, Is.EqualTo(4f * scale).Within(0.002f));
            Assert.That(projected.y, Is.EqualTo(4f * scale).Within(0.002f));

            AssertFixedHitbox(view);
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
        public IEnumerator AllNineMonsterIdsSpawnWithTheirOwnPatternAndPlayBattleMotions()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            Assert.That(catalog.Monsters.Count, Is.EqualTo(9));
            foreach (var id in catalog.Monsters.Select(monster => monster.Id))
            {
                session.DisposePartial();
                yield return null;
                session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, id, 1);
                var definition = catalog.Monsters.Single(item => item.Id == id);
                var expected = catalog.LoadMonster(id, 1);
                var monster = session.Monster;
                var pixem = monster.GetComponent<PixemSaveCharacter>();
                Assert.That(monster.UnitId, Is.EqualTo(id));
                Assert.That(monster.name, Is.EqualTo(definition.PrefabId + "(Clone)"));
                Assert.That(pixem.CharacterData, Is.SameAs(definition.AppearanceData));
                Assert.That((monster.State.CurrentHp, monster.State.CurrentStamina, monster.State.StaminaRegenPerSec),
                    Is.EqualTo((expected.MaxHp, expected.MaxStamina, expected.StaminaRegenPerSec)), id);
                Assert.That(session.MonsterPattern.Id, Is.EqualTo(expected.PatternId));
                Assert.That(session.MonsterSkills.Count, Is.EqualTo(session.MonsterPattern.Slots.Count));
                AssertFixedHitbox(monster);

                var renderer = pixem.Body;
                var sheet = renderer.sprite.texture;
                var animator = pixem.CharacterAnimator;
                AssertMotion(animator, "Idle");
                session.Events.PublishAttack(id, BattleAttack.Shoot);
                AssertMotion(animator, "AttackLow");
                AssertSpriteSheet(renderer, sheet);
                animator.Play("Base Layer.Idle");
                animator.Update(0f);
                session.Events.PublishAttack(id, BattleAttack.Slash);
                AssertMotion(animator, "AttackMiddle");
                AssertSpriteSheet(renderer, sheet);
                animator.Play("Base Layer.Idle");
                animator.Update(0f);
                session.Events.PublishAttack(id, BattleAttack.Magic);
                AssertMotion(animator, "AttackHigh");
                AssertSpriteSheet(renderer, sheet);
                session.Events.PublishHit(id);
                AssertMotion(animator, "Hit");
                AssertSpriteSheet(renderer, sheet);
                session.Events.PublishDeath(id);
                AssertMotion(animator, "Death");
                AssertSpriteSheet(renderer, sheet);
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
            var animator = view.GetComponent<Animator>();
            var body = view.GetComponent<PixemSaveCharacter>().Body;
            var initialFlip = body.flipX;
            var foot = body.transform.position;
            var pivot = body.sprite.pivot;
            foreach (var motion in new[] { "Idle", "AttackLow", "AttackMiddle", "AttackHigh", "Hit", "Death" })
            {
                foreach (var flip in new[] { false, true })
                {
                    body.flipX = flip;
                    for (var frame = 0; frame < 12; frame++)
                    {
                        animator.Play("Base Layer." + motion, 0, frame / 12f);
                        animator.Update(0f);
                        Assert.That(body.sprite.pivot.x, Is.EqualTo(pivot.x).Within(0.01f));
                        Assert.That(body.sprite.pivot.y, Is.EqualTo(pivot.y).Within(0.01f));
                        Assert.That(body.transform.position, Is.EqualTo(foot));
                        Assert.That(body.transform.lossyScale.x * 108f / body.sprite.pixelsPerUnit, Is.EqualTo(4f * scale).Within(0.001f));
                        Assert.That(body.transform.lossyScale.y * 108f / body.sprite.pixelsPerUnit, Is.EqualTo(4f * scale).Within(0.001f));
                        AssertFixedHitbox(view);
                        yield return null;
                    }
                }
            }
            body.flipX = initialFlip;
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
            Assert.That(enemy.name, Is.EqualTo("Goblin_1(Clone)"));
            var enemySlot = enemy.transform.parent;
            var camera = Camera.main;
            var heroSheet = LoadSheet("Hero_1/Character_2_Sheet");
            var enemySheet = LoadSheet("Goblin_1/Goblin_1_Sheet");
            AssertView(hero, camera, "HeroSlot", 278f, true, heroSheet);
            AssertView(enemy, camera, "EnemySlot", 1630f, false, enemySheet);

            var events = initializer.Events;
            var heroAnimator = hero.GetComponent<Animator>();
            var enemyAnimator = enemy.GetComponent<Animator>();
            var heroBody = hero.GetComponent<PixemSaveCharacter>().Body;
            var enemyBody = enemy.GetComponent<PixemSaveCharacter>().Body;
            var heroIdleFrame = heroBody.sprite;
            var enemyIdleFrame = enemyBody.sprite;
            yield return Until(() => heroBody.sprite != heroIdleFrame && enemyBody.sprite != enemyIdleFrame);
            AssertSpriteSheet(heroBody, heroSheet);
            AssertSpriteSheet(enemyBody, enemySheet);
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
            AssertSpriteSheet(enemyBody, enemySheet);
            events.PublishAttack(enemy.UnitId, BattleAttack.Shoot);
            events.PublishDeath(enemy.UnitId);
            AssertMotion(enemyAnimator, "Death");
            events.PublishHit(enemy.UnitId);
            events.PublishAttack(enemy.UnitId, BattleAttack.Slash);
            AssertMotion(enemyAnimator, "Death");

            yield return Until(() => State(enemyAnimator).normalizedTime >= 1f);
            var deathPose = enemy.GetComponent<PixemSaveCharacter>().Body.sprite;
            yield return new WaitForSeconds(0.15f);
            AssertMotion(enemyAnimator, "Death");
            AssertSpriteSheet(enemyBody, enemySheet);
            Assert.That(enemy.GetComponent<PixemSaveCharacter>().Body.sprite, Is.SameAs(deathPose));

            events.EndBattle();
            Assert.That(initializer.Character, Is.Null);
            Assert.That(initializer.Monster, Is.Null);
            Assert.That(hero.gameObject.activeSelf || enemy.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(hero == null && enemy == null, Is.True);

            initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_kinggob_default", 1);
            Assert.That(initializer.Character.State.CurrentHp, Is.EqualTo(23));
            Assert.That(initializer.Monster.UnitId, Is.EqualTo("mon_kinggob_default"));
            Assert.That(initializer.Monster.name, Is.EqualTo("Goblin_1(Clone)"));
            Assert.That(initializer.Monster.transform.parent, Is.SameAs(enemySlot));
            var goblinSheet = LoadSheet("Goblin_1/Goblin_1_Sheet");
            var goblinBody = initializer.Monster.GetComponent<PixemSaveCharacter>().Body;
            AssertView(initializer.Monster, camera, "EnemySlot", 1630f, false, goblinSheet);

            events.PublishHit(initializer.Monster.UnitId);
            AssertMotion(initializer.Monster.GetComponent<Animator>(), "Hit");
            AssertSpriteSheet(goblinBody, goblinSheet);
            events.PublishDeath(initializer.Monster.UnitId);
            AssertMotion(initializer.Monster.GetComponent<Animator>(), "Death");
            AssertSpriteSheet(goblinBody, goblinSheet);
            events.EndBattle();
        }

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

        private static void AssertView(CombatantView view, Camera camera, string slot, float x, bool flip, Texture2D expected)
        {
            Assert.That(view.transform.parent.name, Is.EqualTo(slot));
            Assert.That(view.transform.localPosition, Is.EqualTo(Vector3.zero));
            var pixem = view.GetComponent<PixemSaveCharacter>();
            Assert.That(pixem.CharacterData, Is.SameAs(view.Data));
            AssertSpriteSheet(pixem.Body, expected);
            Assert.That(pixem.Body.flipX, Is.EqualTo(flip));
            var pixelRect = camera.pixelRect;
            var point = camera.WorldToScreenPoint(pixem.Body.transform.position);
            // Unity can round the center of a fractional render viewport to the nearest screen pixel.
            Assert.That(point.x, Is.EqualTo(pixelRect.xMin + x / 1920f * pixelRect.width).Within(0.51f));
            Assert.That(point.y, Is.EqualTo(pixelRect.yMax - 760f / 1080f * pixelRect.height).Within(0.51f));
            var ground = GameObject.Find("BattleGround").GetComponent<SpriteRenderer>();
            Assert.That(ground.bounds.max.y, Is.EqualTo(pixem.Body.transform.position.y).Within(0.0001f));
            AssertMotion(pixem.CharacterAnimator, "Idle");
            Assert.That(State(pixem.CharacterAnimator).loop, Is.True);
        }

        private static IEnumerator Until(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + 3f;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(condition(), Is.True, "The expected Animator state did not arrive.");
        }

        private static AnimatorStateInfo State(Animator animator) => animator.GetCurrentAnimatorStateInfo(0);
        private static bool IsMotion(Animator animator, string motion) => State(animator).IsName("Base Layer." + motion);
        private static void AssertMotion(Animator animator, string motion)
        {
            Assert.That(IsMotion(animator, motion), Is.True, motion);
            var clips = animator.GetCurrentAnimatorClipInfo(0);
            Assert.That(clips, Has.Length.EqualTo(1), motion);
            Assert.That(clips[0].clip.name, Is.EqualTo(motion));
            var body = animator.GetComponent<PixemSaveCharacter>().Body;
            Assert.That(body.sprite.name, Does.StartWith(motion + "_"));
        }
    }
}
