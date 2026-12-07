#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ThrowingWorld.Tests
{
    public sealed class BattleProjectileTests
    {
        private const string ProjectileId = "TEST_PROJECTILE";
        private readonly List<Object> temporaryObjects = new();
        private BattleSessionInitializer session;
        private UIManager ui;
        private float previousCaptureDelta;
        private float previousTimeScale;
        private int hits;
        private Vector2 contact;
        private Vector2 stoppedCenter;
        private float hitElapsed;

        [UnitySetUp]
        public IEnumerator OpenBattle()
        {
            previousCaptureDelta = Time.captureDeltaTime;
            previousTimeScale = Time.timeScale;
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            ui = Object.FindFirstObjectByType<UIManager>();
            Time.captureDeltaTime = 0.25f;
            Time.timeScale = 0f;
            hits = 0;
            session.Events.ProjectileHit += RecordHit;
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (session != null)
            {
                session.Events.ProjectileHit -= RecordHit;
                session.Events.EndBattle();
            }
            foreach (var item in temporaryObjects) Object.Destroy(item);
            temporaryObjects.Clear();
            Time.captureDeltaTime = previousCaptureDelta;
            Time.timeScale = previousTimeScale;
            yield return null;
        }

        [Test]
        public void MissingFeedbackPrefabRejectsBattleStart()
        {
            session.Events.EndBattle();
            SetReference(session, "feedbackPrefab", null);
            var error = Assert.Throws<System.InvalidOperationException>(
                () => session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, "mon_gob_default", 1));
            Assert.That(error.Message, Does.Contain("feedbackPrefab"));
            Assert.That(session.Character, Is.Null);
            Assert.That(session.Monster, Is.Null);
        }

        [UnityTest]
        public IEnumerator RestartDuringStaminaNotificationCancelsPreparedShot()
        {
            Restart(2, projectileId: "PR_CARROT");
            var original = session.Character;
            var attacks = 0;
            session.Events.Attacked += (_, _) => attacks++;
            original.State.StaminaChanged += _ => Restart(2, projectileId: "PR_CARROT");

            Assert.That(session.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.BattleInactive));
            Assert.That(session.Character, Is.Not.SameAs(original));
            Assert.That(attacks, Is.Zero);
            yield return null;
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
        }

        [Test]
        public void EndListenerCanReplaceBattleBeforeOldManagerHandlesEnd()
        {
            session.DisposePartial();
            session.Events.BattleEnded += ReplaceBattle;
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, "mon_gob_default", 1);
            var previous = session.Manager;
            session.Events.EndBattle();
            Assert.That(previous.Character, Is.Null);
            Assert.That(session.Manager, Is.Not.Null.And.Not.SameAs(previous));
            Assert.That(session.Character.State.CurrentHp, Is.EqualTo(33f));

            void ReplaceBattle()
            {
                session.Events.BattleEnded -= ReplaceBattle;
                session.DisposePartial();
                session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 33f, "mon_gob_default", 1);
            }
        }

        // 몬스터 투사체와 부딪히면 플레이어 투사체가 사라지므로, 플레이어 쪽만 보는 테스트는 몬스터 공격을 막습니다.
        private void SilenceMonster() => SetDecisions(new MonsterSkillPattern(
            new float[session.MonsterSkills.Count], new float[session.MonsterSkills.Count, session.MonsterSkills.Count],
            0f, 0f, () => double.MaxValue, () => 0d));

        private void SetDecisions(MonsterSkillPattern decisions) =>
            typeof(BattleManager).GetField("decisions",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(session.Manager, decisions);

        private void ForceMonsterRoll(System.Random random)
        {
            SetDecisions(session.MonsterPattern.CreateDecisions(random));
        }

        private sealed class FirstSlotRoll : System.Random
        {
            public override double NextDouble() => 0;
        }

        private sealed class SecondSlotRoll : System.Random
        {
            public override double NextDouble() => 0.8;
        }

        [UnityTest]
        public IEnumerator RepeatedSkillButtonsUseSlotsOneAndThreeIndependentlyInTheSameFrame()
        {
            foreach (var onlyOneUseAffordable in new[] { false, true })
            {
                Restart(3, cooldown: 3f, projectileId: "PR_CARROT");
                var owner = session.Character.State;
                if (onlyOneUseAffordable) owner.TrySpendStamina(owner.CurrentStamina - 7f);
                var stamina = owner.CurrentStamina;
                int spends = 0, attacks = 0;
                owner.StaminaChanged += _ => spends++;
                void OnAttack(string id, BattleAttack _) { if (id == owner.Id) attacks++; }
                session.Events.Attacked += OnAttack;
                var buttons = ui.GetComponentsInChildren<Button>();
                Assert.That(buttons[0].IsInteractable() && buttons[2].IsInteractable(), Is.True);

                buttons[0].onClick.Invoke();
                Assert.That(session.CharacterSkills.IsInputReady(3), Is.True);
                buttons[2].onClick.Invoke();

                var count = onlyOneUseAffordable ? 1 : 2;
                Assert.That(owner.CurrentStamina, Is.EqualTo(stamina - count * 7f));
                Assert.That(spends, Is.EqualTo(count));
                Assert.That(attacks, Is.EqualTo(count));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(3f));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(2), Is.Zero);
                Assert.That(session.CharacterSkills.GetRemainingCooldown(3), Is.EqualTo(onlyOneUseAffordable ? 0f : 3f));
                Assert.That(buttons[2].IsInteractable(), Is.EqualTo(onlyOneUseAffordable));
                var shots = ActiveProjectiles();
                Assert.That(shots, Has.Length.EqualTo(count));
                if (count == 2) Assert.That(shots[0].Skill, Is.SameAs(shots[1].Skill));
                session.Events.Attacked -= OnAttack;
                yield return null;
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None),
                    Has.Length.EqualTo(count));
            }
        }

        [UnityTest]
        public IEnumerator RepeatedMonsterSlotsRetryPreparationAndCommitOnlyTheAISelectedSlot()
        {
            RestartWithRepeatedMonsterSkill();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance;
            var manager = session.Manager;
            var skills = (SkillManager)typeof(BattleManager).GetField("monsterCooldowns", flags).GetValue(manager);
            var ai = (MonsterSkillPattern)typeof(BattleManager).GetField("decisions", flags).GetValue(manager);
            var tick = typeof(BattleManager).GetMethod("TickFixed", flags);
            Assert.That(skills, Is.Not.SameAs(session.CharacterSkills));
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(skills.GetRemainingCooldown(2), Is.EqualTo(3f));
            skills.TickCooldowns(3f, 1);
            var owner = session.Monster.State;
            var stamina = owner.CurrentStamina;
            int attacks = 0, spends = 0;
            session.Events.Attacked += (_, _) => attacks++;
            owner.StaminaChanged += _ => spends++;
            var hitbox = session.Monster.GetComponent<BoxCollider2D>();
            hitbox.enabled = false;
            for (int i = 0; i < 4; i++) tick.Invoke(manager, null);
            Assert.That(ai.LastSuccess, Is.EqualTo(-1));
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(skills.GetRemainingCooldown(2), Is.Zero);
            Assert.That(owner.CurrentStamina, Is.EqualTo(stamina));
            Assert.That(attacks, Is.Zero);
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Is.Empty);

            hitbox.enabled = true;
            for (int i = 0; i < 2; i++) tick.Invoke(manager, null);
            Assert.That(ai.LastSuccess, Is.EqualTo(1));
            Assert.That(skills.GetRemainingCooldown(1), Is.Zero);
            Assert.That(skills.GetRemainingCooldown(2), Is.EqualTo(3f));
            for (int i = 0; i < 2; i++) tick.Invoke(manager, null);
            Assert.That(ai.LastSuccess, Is.Zero);
            Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(3f));
            Assert.That(skills.GetRemainingCooldown(2), Is.LessThan(3f).And.GreaterThan(0f));
            Assert.That(owner.CurrentStamina, Is.EqualTo(stamina - 14f));
            Assert.That(attacks, Is.EqualTo(2));
            Assert.That(spends, Is.EqualTo(2));
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
                .Count(p => p.Owner == session.Monster && p.SkillId == "AI_SHARED"), Is.EqualTo(2));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MonsterStaminaNotificationCannotFireIntoAReplacementSession()
        {
            var original = session.Monster;
            var ai = (MonsterSkillPattern)typeof(BattleManager).GetField("decisions",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(session.Manager);
            var attacks = 0;
            session.Events.Attacked += (_, _) => attacks++;
            original.State.StaminaChanged += _ => Restart(2, projectileId: "PR_CARROT");
            Time.timeScale = 1f;
            for (int frame = 0; frame < 20 && session.Monster == original; frame++) yield return null;
            Time.timeScale = 0f;
            Assert.That(session.Monster, Is.Not.SameAs(original));
            Assert.That(ai.LastSuccess, Is.EqualTo(-1));
            Assert.That(attacks, Is.Zero);
            yield return null;
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
        }

        [UnityTest]
        public IEnumerator GoblinRustySwordPublishesSlashForMiddleLane()
        {
            session.Events.EndBattle();
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, "mon_gob_default", 1);
            Assert.That(session.MonsterPattern.Id, Is.EqualTo("pat_gob_a"));
            ForceMonsterRoll(new SecondSlotRoll());
            var attacks = new List<BattleAttack>();
            session.Events.Attacked += (id, attack) =>
            {
                if (id == session.Monster.UnitId) attacks.Add(attack);
            };
            session.SetPaused(false);
            Time.timeScale = 1f;
            for (var frame = 0; frame < 20 && attacks.Count == 0; frame++) yield return null;
            Assert.That(attacks, Is.EqualTo(new[] { BattleAttack.Slash }));
            var shot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Single();
            Assert.That(shot.SkillId, Is.EqualTo("SK_RUSTYSWORD"));
            Assert.That(shot.LaneId, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator EveryCurrentMonsterLaunchesAndHitsWithItsFirstPatternSkill()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            foreach (var id in catalog.Monsters.Select(monster => monster.Id))
            {
                Time.timeScale = 0f;
                session.DisposePartial();
                yield return null;
                int level = catalog.MonsterLevels.First(row => row.Id == id).Level;
                session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, id, level);
                ForceMonsterRoll(new FirstSlotRoll());
                var monster = session.Monster;
                var expected = session.MonsterSkills[session.MonsterPattern.Slots[0].SlotId];
                int impacts = 0;
                void CheckHit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill, int power, Vector2 point)
                {
                    Assert.That(owner, Is.SameAs(monster), id);
                    Assert.That(target, Is.SameAs(session.Character), id);
                    Assert.That(skill.Id, Is.EqualTo(expected.Skill.Id), id);
                    Assert.That(shot.LaneId, Is.EqualTo(expected.Skill.LaneId), id);
                    impacts++;
                }

                session.Events.ProjectileHit += CheckHit;
                try
                {
                    Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Is.Empty, id);
                    Time.timeScale = 1f;
                    for (int frame = 0; frame < 24 && impacts == 0; frame++) yield return null;
                    Assert.That(impacts, Is.EqualTo(1), id);
                    Assert.That(session.Character.State.CurrentHp, Is.EqualTo(50 - expected.Skill.AttackPower), id);
                }
                finally { session.Events.ProjectileHit -= CheckHit; }
            }
        }

        [TestCase(1, BattleAttack.Magic, "AttackHigh")]
        [TestCase(2, BattleAttack.Slash, "AttackMiddle")]
        [TestCase(3, BattleAttack.Shoot, "AttackLow")]
        public void SkillInFirstSlotPlaysItsLaneAttackOnce(int lane, BattleAttack expected, string motion)
        {
            Restart(lane, cooldown: 3f, projectileId: "PR_CARROT");
            var hero = session.Character;
            var animator = hero.GetComponent<Animator>();
            var attacks = new List<BattleAttack>();
            session.Events.Attacked += (id, attack) =>
            {
                if (id == hero.UnitId) attacks.Add(attack);
            };
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
            Assert.That(session.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.Success));
            Assert.That(GetShot().LaneId, Is.EqualTo(lane));
            Assert.That(attacks, Is.EqualTo(new[] { expected }));
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + motion), Is.True);

            Assert.That(session.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.Cooldown));
            Assert.That(attacks, Has.Count.EqualTo(1));
            hero.State.TrySpendStamina(hero.State.CurrentStamina);
            Assert.That(session.TryUseCharacterSkill(2), Is.EqualTo(SkillUseResult.InsufficientStamina));
            Assert.That(attacks, Has.Count.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator EachLaneEquippedInSlotOneUsesTheSceneButtonAndHitsTheSameMonsterOnce()
        {
            var middlePoints = new Vector2[3];
            Vector2? commonStart = null;
            Vector2? commonEnd = null;
            for (var lane = 1; lane <= 3; lane++)
            {
                Time.timeScale = 0f;
                // 투사체 CSV 조정에 영향받지 않도록 도달 시간과 크기를 테스트에서 정합니다.
                Restart(lane, cooldown: 3f);
                SetProjectileCatalog(2f, rotationSpeed: 0f);
                SetProjectileResource(2.5f);
                var hero = session.Character;
                var monster = session.Monster;
                using (var settings = new SerializedObject(hero))
                {
                    settings.FindProperty("visualScale").floatValue = 1f;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                yield return null;
                // Deliberately move the hitbox within its view to distinguish bounds from slot or sprite coordinates.
                var heroBox = hero.GetComponent<BoxCollider2D>();
                heroBox.offset += new Vector2(0.2f, 0.3f);
                var monsterBox = monster.GetComponent<BoxCollider2D>();
                monsterBox.offset += new Vector2(-0.1f, 0.3f);
                Assert.That(heroBox.size, Is.EqualTo(new Vector2(1f, 2f)));
                Assert.That(monsterBox.size, Is.EqualTo(new Vector2(1f, 2f)));
                monster.State.TrySpendStamina(monster.State.CurrentStamina);
                var health = monster.State.CurrentHp;
                var staminaBefore = hero.State.CurrentStamina;
                var hitsBefore = hits;
                var notifications = 0;
                void OnStaminaChanged(Combatant _)
                {
                    notifications++;
                    Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(3f));
                    Assert.That(ActiveProjectiles(), Is.Empty);
                    Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.RequestInProgress));
                }

                hero.State.StaminaChanged += OnStaminaChanged;
                FirstButton().onClick.Invoke();
                hero.State.StaminaChanged -= OnStaminaChanged;
                var shot = GetShot();
                Assert.That(notifications, Is.EqualTo(1));
                Assert.That(hero.State.CurrentStamina, Is.EqualTo(staminaBefore - 7f));
                Assert.That(shot.Session, Is.SameAs(session));
                Assert.That(shot.Owner, Is.SameAs(hero));
                Assert.That(shot.Target, Is.SameAs(monster));
                Assert.That(shot.SkillId, Is.EqualTo("TEST_SKILL"));
                Assert.That(shot.ProjectileId, Is.EqualTo(ProjectileId));
                Assert.That(shot.LaneId, Is.EqualTo(lane));
                Assert.That(shot.AttackPower, Is.EqualTo(19));
                Assert.That(shot.InitialDurability, Is.EqualTo(4));
                Assert.That(shot.CurrentDurability, Is.EqualTo(4));
                Assert.That(shot.ArrivalTime, Is.EqualTo(2f));
                Assert.That(shot.ElapsedTime, Is.Zero);
                Assert.That(shot.StartPoint, Is.EqualTo(new Vector2(heroBox.bounds.max.x, heroBox.bounds.center.y)));
                Assert.That(shot.EndPoint, Is.EqualTo(new Vector2(monsterBox.bounds.max.x, monsterBox.bounds.center.y)));
                Assert.That(shot.StartPoint, Is.EqualTo(commonStart ?? shot.StartPoint));
                Assert.That(shot.EndPoint, Is.EqualTo(commonEnd ?? shot.EndPoint));
                commonStart = shot.StartPoint;
                commonEnd = shot.EndPoint;
                Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Cooldown));
                Assert.That(ActiveProjectiles(), Has.Length.EqualTo(1));

                Time.timeScale = 1f;
                yield return WaitForElapsed(shot, 1f);
                middlePoints[lane - 1] = shot.transform.position;
                Assert.That(middlePoints[lane - 1].x, Is.EqualTo((shot.StartPoint.x + shot.EndPoint.x) / 2f).Within(0.001f));
                yield return WaitForRemoval(shot);
                Assert.That(hits, Is.EqualTo(hitsBefore + 1));
                Assert.That(hitElapsed, Is.LessThan(2f));
                Assert.That(monster.State.CurrentHp, Is.EqualTo(health - 19));
                Assert.That(Vector2.Distance(contact, monsterBox.ClosestPoint(contact)), Is.LessThan(0.001f));
                yield return null;
                Assert.That(hits, Is.EqualTo(hitsBefore + 1));
            }

            var lineCenter = (commonStart.Value + commonEnd.Value) / 2f;
            Assert.That(middlePoints[0].y, Is.GreaterThan(middlePoints[1].y));
            Assert.That(middlePoints[1].y, Is.GreaterThan(lineCenter.y));
            Assert.That(middlePoints[2].y, Is.EqualTo(lineCenter.y).Within(0.001f));
        }

        [TestCase(760)]
        [TestCase(808)]
        public void RestartAlignsHitboxesAndBothSidesOfEveryLaneToTheConfiguredGround(int groundY)
        {
            var presentation = NewAsset<BattlePresentation>();
            using (var settings = new SerializedObject(presentation))
            {
                settings.FindProperty("groundY").intValue = groundY;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            SetReference(ui, "presentation", presentation);

            var heroSlot = session.Character.transform.parent;
            var monsterSlot = session.Monster.transform.parent;
            heroSlot.position += new Vector3(0.25f, 1f);
            monsterSlot.position += new Vector3(-0.25f, -0.5f);
            float heroX = heroSlot.position.x;
            float monsterX = monsterSlot.position.x;
            Restart(3);

            var heroBox = session.Character.GetComponent<BoxCollider2D>();
            var monsterBox = session.Monster.GetComponent<BoxCollider2D>();
            using var heroSettings = new SerializedObject(session.Character);
            using var monsterSettings = new SerializedObject(session.Monster);
            heroSettings.FindProperty("visualScale").floatValue = 1f;
            monsterSettings.FindProperty("visualScale").floatValue = 1.5f;
            heroSettings.ApplyModifiedPropertiesWithoutUndo();
            monsterSettings.ApplyModifiedPropertiesWithoutUndo();

            var camera = Camera.main;
            float groundViewportY = 1f - groundY / 1080f;

            for (int lane = 1; lane <= 3; lane++)
            {
                var heroShot = Launch(false, 4, 2f, lane);
                var monsterShot = Launch(true, 4, 2f, lane);
                var heroBounds = heroBox.bounds;
                var monsterBounds = monsterBox.bounds;
                Assert.That((Vector2)heroBounds.size, Is.EqualTo(new Vector2(1f, 2f)));
                Assert.That((Vector2)monsterBounds.size, Is.EqualTo(new Vector2(1f, 2f)));
                Assert.That(heroBounds.min.y, Is.EqualTo(heroSlot.position.y).Within(0.0001f));
                Assert.That(monsterBounds.min.y, Is.EqualTo(monsterSlot.position.y).Within(0.0001f));
                Assert.That(camera.WorldToViewportPoint(heroBounds.min).y, Is.EqualTo(groundViewportY).Within(0.0001f));
                Assert.That(camera.WorldToViewportPoint(monsterBounds.min).y, Is.EqualTo(groundViewportY).Within(0.0001f));
                Assert.That(heroBounds.center.x, Is.EqualTo(heroX).Within(0.0001f));
                Assert.That(monsterBounds.center.x, Is.EqualTo(monsterX).Within(0.0001f));

                var heroPoint = new Vector2(heroBounds.max.x, heroBounds.center.y);
                var monsterPoint = new Vector2(monsterBounds.max.x, monsterBounds.center.y);
                Assert.That(heroShot.StartPoint, Is.EqualTo(heroPoint));
                Assert.That(heroShot.EndPoint, Is.EqualTo(monsterPoint));
                Assert.That(monsterShot.StartPoint, Is.EqualTo(monsterPoint));
                Assert.That(monsterShot.EndPoint, Is.EqualTo(heroPoint));
            }
        }

        [UnityTest]
        public IEnumerator BothSidesHitTheFixedHitboxesAtEveryVisualScaleAfterReentry()
        {
            foreach (var scale in new[] { 1f, 1.5f, 2f })
            {
                Time.timeScale = 0f;
                Restart(3);
                var views = new[] { session.Character, session.Monster };
                foreach (var view in views)
                {
                    using var settings = new SerializedObject(view);
                    settings.FindProperty("visualScale").floatValue = scale;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                yield return null;

                var impacted = new List<CombatantView>();
                void CheckContact(BattleProjectile shot, CombatantView owner, CombatantView target,
                    SkillDefinition skill, int power, Vector2 point)
                {
                    var slot = (Vector2)target.transform.parent.position;
                    var bounds = target.GetComponent<BoxCollider2D>().bounds;
                    Assert.That((Vector2)bounds.size, Is.EqualTo(new Vector2(1f, 2f)));
                    Assert.That(Vector2.Distance(bounds.center, slot + Vector2.up), Is.LessThan(0.0001f));
                    Assert.That(Vector2.Distance(target.GetComponent<BoxCollider2D>().ClosestPoint(point), point),
                        Is.LessThan(0.001f));
                    impacted.Add(target);
                }

                session.Events.ProjectileHit += CheckContact;
                try
                {
                    // Different lanes cross without clashing.
                    Launch(false, 1, 0.5f, 1);
                    Launch(true, 1, 0.5f, 3);
                    Time.timeScale = 1f;
                    for (var frame = 0; frame < 12 && impacted.Count < 2; frame++) yield return null;
                    Assert.That(impacted, Is.EquivalentTo(views), $"visual scale {scale}");
                }
                finally { session.Events.ProjectileHit -= CheckContact; }
            }
        }

        [UnityTest]
        public IEnumerator InvalidLaunchDataMissingHitboxesAndInsufficientStaminaDoNotCommit()
        {
            Restart(4, projectileId: "PR_CARROT");
            AssertRejected(SkillUseResult.ProjectileUnavailable);

            Restart(1, projectileId: "MISSING_PROJECTILE");
            AssertRejected(SkillUseResult.ProjectileUnavailable);

            Restart(1);
            foreach (var arrival in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                SetProjectileCatalog(arrival, rotationSpeed: 0f);
                AssertRejected(SkillUseResult.ProjectileUnavailable);
            }

            SetProjectileCatalog(2f, rotationSpeed: 0f);
            AssertRejected(SkillUseResult.ProjectileUnavailable); // No matching resource entry.
            SetProjectileResource(1f);
            foreach (var fighter in new[] { session.Character, session.Monster })
            {
                var hitbox = fighter.GetComponent<BoxCollider2D>();
                hitbox.enabled = false;
                AssertRejected(SkillUseResult.ProjectileUnavailable);
                hitbox.enabled = true;
            }

            var hero = session.Character.State;
            Assert.That(hero.TrySpendStamina(hero.CurrentStamina - 6f), Is.True);
            AssertRejected(SkillUseResult.InsufficientStamina);
            yield return null;
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
        }

        [UnityTest]
        public IEnumerator FlightAndClockwiseRotationPauseTogetherAndReachTheEndWithoutContact()
        {
            Restart(1);
            SetProjectileCatalog(2f, rotationSpeed: 1f);
            var fallback = SetProjectileResource(1.5f);
            FirstButton().onClick.Invoke();
            var shot = GetShot();
            var root = shot.transform;
            var view = root.Find("ProjectileView").GetComponent<SpriteRenderer>();
            var initialAngle = view.transform.eulerAngles.z;
            // 상단 레인 높이는 씬에서 조정하는 값이므로 현재 설정을 읽어 기대 궤적을 계산합니다.
            using var sessionSettings = new SerializedObject(session);
            var laneHeight = sessionSettings.FindProperty("upperLaneHeight").floatValue;
            var expectedAngle = Mathf.Atan2(4f * laneHeight + shot.EndPoint.y - shot.StartPoint.y,
                shot.EndPoint.x - shot.StartPoint.x) * Mathf.Rad2Deg;
            Assert.That(Mathf.DeltaAngle(initialAngle, expectedAngle), Is.EqualTo(0f).Within(0.001f));
            Assert.That(view.sprite, Is.SameAs(fallback));
            var pixelSize = view.sprite.rect.size;
            Assert.That(Mathf.Max(pixelSize.x, pixelSize.y) * view.transform.lossyScale.x / view.sprite.pixelsPerUnit,
                Is.EqualTo(1.5f).Within(0.001f));
            Assert.That(view.transform.localScale.x, Is.EqualTo(view.transform.localScale.y));
            Assert.That(root.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(root.GetComponent<CircleCollider2D>().radius, Is.EqualTo(0.5f));
            session.Monster.GetComponent<BoxCollider2D>().enabled = false;

            Time.timeScale = 1f;
            yield return WaitForElapsed(shot, 0.25f);
            var savedPosition = root.position;
            var savedAngle = view.transform.eulerAngles.z;
            Assert.That(Mathf.DeltaAngle(initialAngle, savedAngle), Is.EqualTo(-90f).Within(0.001f));
            session.SetPaused(true);
            yield return null;
            yield return null;
            Assert.That(shot.ElapsedTime, Is.EqualTo(0.25f));
            Assert.That(root.position, Is.EqualTo(savedPosition));
            Assert.That(view.transform.eulerAngles.z, Is.EqualTo(savedAngle));

            session.SetPaused(false);
            yield return WaitForElapsed(shot, 1f);
            Assert.That(root.position.x, Is.EqualTo((shot.StartPoint.x + shot.EndPoint.x) / 2f).Within(0.001f));
            Assert.That(root.position.y, Is.EqualTo((shot.StartPoint.y + shot.EndPoint.y) / 2f + laneHeight).Within(0.001f));
            yield return WaitForElapsed(shot, 2f);
            Assert.That((Vector2)root.position, Is.EqualTo(shot.EndPoint));
            Assert.That(root.gameObject.activeSelf, Is.False);
            Assert.That(hits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FastSweepFollowsTheCurveIgnoresOtherCollidersAndIsUnaffectedBySpriteSize()
        {
            Restart(1);
            SetProjectileCatalog(0.001f, rotationSpeed: 0f);
            var decoy = new GameObject("Unrelated hitbox");
            temporaryObjects.Add(decoy);
            decoy.transform.position = session.Character.transform.position + new Vector3(1f, 1f, 0f);
            decoy.AddComponent<BoxCollider2D>().isTrigger = true;

            var contacts = new Vector2[2];
            for (var i = 0; i < contacts.Length; i++)
            {
                Time.timeScale = 0f;
                SetProjectileResource(i == 0 ? 0.5f : 3f);
                FirstButton().onClick.Invoke();
                var shot = GetShot();
                var middle = (shot.StartPoint + shot.EndPoint) / 2f;
                // Move the live target to the apex after launch. A single cast along AB would miss it.
                session.Monster.transform.position = middle + Vector2.up * 2f;
                Assert.That(shot.EndPoint.x, Is.GreaterThan(middle.x + 5f));
                Time.timeScale = 1f;
                yield return WaitForRemoval(shot);
                contacts[i] = contact;
                Assert.That(hits, Is.EqualTo(i + 1));
                Assert.That(stoppedCenter.y, Is.GreaterThan(middle.y + 2.5f));
                Assert.That(hitElapsed, Is.InRange(0.0003f, 0.0006f));
                session.Monster.transform.localPosition = Vector3.zero;
            }
            Assert.That(Vector2.Distance(contacts[0], contacts[1]), Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator RestartDiscardsInFlightProjectilesAndZeroRotationKeepsTheTangent()
        {
            Restart(2);
            SilenceMonster();
            SetProjectileCatalog(2f, rotationSpeed: 0f);
            SetProjectileResource(1f);
            FirstButton().onClick.Invoke();
            var shot = GetShot();
            var view = shot.transform.Find("ProjectileView");
            var angle = view.transform.eulerAngles.z;
            Time.timeScale = 1f;
            yield return WaitForElapsed(shot, 1.5f);
            Assert.That(Mathf.DeltaAngle(view.transform.eulerAngles.z, angle), Is.EqualTo(0f).Within(0.001f));
            var oldMonster = session.Monster;
            Restart(2);
            SilenceMonster();
            Assert.That(session.Monster, Is.Not.SameAs(oldMonster));
            Assert.That(shot.gameObject.activeSelf, Is.False);
            Assert.That(ActiveProjectiles(), Is.Empty);
            for (var frame = 0; frame < 9; frame++) yield return null;
            Assert.That(shot == null, Is.True);
            Assert.That(hits, Is.Zero);
            FirstButton().onClick.Invoke();
            yield return WaitForRemoval(GetShot());
            Assert.That(hits, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GoblinShootsAndHitsCharacterOnceAfterResume()
        {
            Restart(3);
            var hero = session.Character;
            var enemy = session.Monster;
            ForceMonsterRoll(new FirstSlotRoll());
            var hp = hero.State.CurrentHp;
            var hitCount = 0;
            var motionCount = 0;
            var launches = 0;
            BattleProjectile shot = null;
            session.Events.Attacked += (id, attack) =>
            {
                Assert.That(id, Is.EqualTo(enemy.UnitId));
                shot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Single();
                Assert.That(shot.SkillId, Is.EqualTo("SK_RUSTYDAGGER"));
                Assert.That(enemy.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.AttackLow"));
                launches++;
            };
            session.Events.ProjectileHit += (p, owner, target, skill, power, point) =>
            {
                Assert.That(p, Is.SameAs(shot));
                Assert.That(owner, Is.SameAs(enemy));
                Assert.That(target, Is.SameAs(hero));
                Assert.That(Vector2.Distance(hero.GetComponent<BoxCollider2D>().ClosestPoint(point), point), Is.LessThan(0.001f));
                hitCount++;
            };
            session.Events.Hit += id =>
            {
                Assert.That(id, Is.EqualTo(hero.UnitId));
                Assert.That(hero.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Hit"));
                motionCount++;
            };
            session.SetPaused(true);
            Time.timeScale = 1f;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(launches, Is.Zero);
            session.SetPaused(false);
            for (int i = 0; i < 16 && launches == 0; i++) yield return null;
            Assert.That(launches, Is.EqualTo(1));
            enemy.GetComponent<BoxCollider2D>().enabled = false;
            session.SetPaused(true);
            var elapsed = shot.ElapsedTime;
            yield return null;
            Assert.That(shot.ElapsedTime, Is.EqualTo(elapsed));
            session.SetPaused(false);
            for (int i = 0; i < 12; i++) yield return null;
            Assert.That(shot == null);
            Assert.That(hitCount, Is.EqualTo(1));
            Assert.That(motionCount, Is.EqualTo(1));
            Assert.That(hero.State.CurrentHp, Is.EqualTo(hp - 10));
        }

        [UnityTest]
        public IEnumerator MissAndRestartDiscardGoblinShotsWithoutHit()
        {
            Restart(3);
            int impacts = 0;
            int reactions = 0;
            session.Events.ProjectileHit += (p, owner, target, skill, power, point) => impacts++;
            session.Events.Hit += id => reactions++;
            Time.timeScale = 1f;
            for (int pass = 0; pass < 2; pass++)
            {
                BattleProjectile shot = null;
                for (int i = 0; i < 16 && shot == null; i++)
                {
                    yield return null;
                    shot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).FirstOrDefault();
                }
                Assert.That(shot, Is.Not.Null);
                Assert.That(shot.Owner, Is.SameAs(session.Monster));
                if (pass == 0)
                    session.Character.transform.position += Vector3.up * 10;
                else
                    Restart(3);
                session.Monster.GetComponent<BoxCollider2D>().enabled = false;
                for (int i = 0; i < 12; i++) yield return null;
                Assert.That(shot == null);
                Assert.That(impacts, Is.Zero);
                Assert.That(reactions, Is.Zero);
                if (pass == 0) Restart(3);
            }
        }

        [UnityTest]
        public IEnumerator OpposingProjectilesClashAndSurvivorHitsWithFullAttack()
        {
            Restart(3, projectileId: "PR_RUSTYDAGGER");
            ForceMonsterRoll(new FirstSlotRoll());
            BattleProjectile enemyShot = null;
            BattleProjectile heroShot = null;
            bool enemyHit = false;
            bool heroHit = false;
            session.Events.Attacked += (id, attack) =>
            {
                if (!ReferenceEquals(enemyShot, null)) return;
                enemyShot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Single();
                Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
                heroShot = GetShot();
                Assert.That(heroShot.LaneId, Is.EqualTo(enemyShot.LaneId));
            };
            session.Events.ProjectileHit += (p, owner, target, skill, power, point) =>
            {
                if (p == enemyShot) Assert.That(p.CurrentDurability, Is.EqualTo(6));
                if (p == enemyShot) enemyHit = true;
                if (p == heroShot) heroHit = true;
            };
            Time.timeScale = 1f;
            for (int i = 0; i < 24 && !enemyHit; i++) yield return null;
            Assert.That(enemyHit && !heroHit);
        }

        // Use the normal preparation and activation paths with controlled opposing launch data.
        private BattleProjectile Launch(bool enemy, int durability, float arrival, int lane = 3)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var prepare = typeof(BattleManager).GetMethods(flags).Single(m =>
                m.Name == "TryPrepareProjectile" && m.GetParameters().Length == 6);
            var skill = new SkillDefinition("TEST_SKILL", "Test", 20, durability, lane, 0f, 0f, ProjectileId);
            var resource = AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>(
                "Assets/Data/Generated/ProjectileResourceCatalog.asset");
            var args = new object[] { enemy, skill, new ProjectileDefinition(ProjectileId, arrival, 0),
                resource.DefaultProjectileSprite, enemy ? 3f : 0.5f, null };
            Assert.That(prepare.Invoke(session.Manager, args), Is.EqualTo(true));
            var shot = (BattleProjectile)args[5];
            typeof(BattleProjectile).GetMethod("Activate", flags).Invoke(shot, null);
            return shot;
        }

        [UnityTest]
        public IEnumerator ClashUpdatesHalfBarAndPausesOnlyTheRemainingFade()
        {
            Restart(3);
            var a = Launch(false, 30, 0.45f);
            var b = Launch(true, 15, 0.45f);
            Time.timeScale = 1;
            for (int i = 0; i < 4 && b.CurrentDurability != 0; i++) yield return null;
            Assert.That(a.CurrentDurability, Is.EqualTo(15));
            Assert.That(a.GetComponentsInChildren<Image>().Single(image => image.name != "DurabilityTrack")
                .rectTransform.localScale.x, Is.EqualTo(0.5f));
            Assert.That(b.GetComponent<CircleCollider2D>().enabled, Is.False);
            Assert.That(b.GetComponentInChildren<Image>(), Is.Null);
            Time.captureDeltaTime = 0.05f;
            yield return null;
            var visual = b.GetComponentInChildren<SpriteRenderer>();
            var alpha = visual.color.a;
            Assert.That(alpha, Is.InRange(0.01f, 0.99f));
            session.SetPaused(true);
            yield return null;
            yield return null;
            Assert.That(visual.color.a, Is.EqualTo(alpha));
            session.SetPaused(false);
            for (int i = 0; i < 14 && b != null; i++) yield return null;
            Assert.That(b == null);
        }

        [UnityTest]
        public IEnumerator OneStepClashesUseTheSurvivingDurabilityInLaunchOrder()
        {
            Restart(3);
            var a = Launch(false, 30, 0.01f);
            var b = Launch(true, 15, 0.01f);
            var c = Launch(true, 20, 0.01f);
            session.Character.GetComponent<BoxCollider2D>().enabled = false;
            Time.timeScale = 1;
            for (int i = 0; i < 3 && a.CurrentDurability != 0; i++) yield return null;
            Assert.That(a.CurrentDurability, Is.Zero);
            Assert.That(b.CurrentDurability, Is.Zero);
            Assert.That(c.CurrentDurability, Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator EqualDurabilityDisablesBothAndRestartClearsBothFades()
        {
            Restart(3);
            var a = Launch(false, 15, 0.01f);
            var b = Launch(true, 15, 0.01f);
            Time.timeScale = 1;
            for (int i = 0; i < 3 && a.CurrentDurability != 0; i++) yield return null;
            foreach (var shot in new[] { a, b })
            {
                Assert.That(shot.CurrentDurability, Is.Zero);
                Assert.That(shot.GetComponent<CircleCollider2D>().enabled, Is.False);
                Assert.That(shot.GetComponentInChildren<SpriteRenderer>().enabled);
                Assert.That(shot.GetComponentInChildren<Image>(), Is.Null);
            }
            Restart(3);
            yield return null;
            Assert.That(a == null && b == null);
            Assert.That(hits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LethalHitInterruptsAttackAndDiscardsTheNextImpact()
        {
            Restart(3);
            var hero = session.Character;
            hero.State.SetCurrentHp(3f);
            session.Events.PublishAttack(hero.UnitId, BattleAttack.Shoot);
            var deaths = 0;
            session.Events.Died += _ => deaths++;
            Launch(true, 1, 0.01f);
            Launch(true, 1, 0.01f);
            Time.timeScale = 1;
            for (int i = 0; i < 4 && deaths == 0; i++) yield return null;
            Assert.That(hero.State.CurrentHp, Is.Zero);
            Assert.That(hero.GetComponentsInChildren<Text>().Single().text, Is.EqualTo("20"));
            Assert.That(hero.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death"));
            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(session.TryUseCharacterSkill(1), Is.EqualTo(SkillUseResult.OwnerDead));
            Restart(3);
            Assert.That(session.Character.GetComponentsInChildren<BattleFeedback>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator BodyContactTimeDecidesWhetherEqualShotsCancel()
        {
            foreach (bool earlier in new[] { false, true })
            {
                Restart(3);
                var monster = session.Monster;
                var hp = monster.State.CurrentHp;
                var a = Launch(false, 15, 0.01f);
                Launch(true, 15, 0.01f);
                var middle = (a.StartPoint + a.EndPoint) * 0.5f;
                var box = monster.GetComponent<BoxCollider2D>();
                monster.transform.position += Vector3.right * (middle.x - box.bounds.min.x - (earlier ? 0.1f : 0f));
                Time.timeScale = 1;
                yield return null;
                yield return null;
                Assert.That(monster.State.CurrentHp, Is.EqualTo(earlier ? hp - 20 : hp));
            }
        }

        [UnityTest]
        public IEnumerator DifferentLanesCrossAndBothApplyDamage()
        {
            Restart(3);
            var monster = session.Monster;
            float hp = monster.State.CurrentHp;
            Launch(false, 1, 0.01f, 1);
            Launch(true, 1, 0.01f);
            Time.timeScale = 1;
            yield return null;
            yield return null;
            Assert.That(session.Character.State.CurrentHp, Is.EqualTo(30));
            Assert.That(monster.State.CurrentHp, Is.EqualTo(hp - 20));
            Assert.That(session.Character.GetComponentsInChildren<Text>().Single().text, Is.EqualTo("20"));
        }

        [UnityTest]
        public IEnumerator OneDurabilityAfterClashHitsForTheRemainingShare()
        {
            Restart(3);
            Launch(true, 11, 0.01f);
            Launch(false, 10, 0.01f);
            Time.timeScale = 1;
            yield return null;
            yield return null;
            // 내구도 11 중 1만 남았으므로 공격력 20의 1/11만 들어갑니다.
            Assert.That(session.Character.State.CurrentHp, Is.EqualTo(50f - 20f / 11f).Within(0.001f));
            Assert.That(session.Character.GetComponentsInChildren<Text>().Single().text, Is.EqualTo("2"));
            Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
                .Any(p => p.Owner == session.Monster), Is.False);
        }

        private void RestartWithRepeatedMonsterSkill()
        {
            session.DisposePartial();
            var catalog = Object.Instantiate(AssetDatabase.LoadAssetAtPath<CombatantCatalog>(
                "Assets/Data/Generated/CombatantCatalog.asset"));
            temporaryObjects.Add(catalog);
            var skills = NewAsset<SkillCatalog>();
            skills.SetImportedData(new[] { new SkillDefinition("AI_SHARED", "Test", 1, 4, 3, 3f, 7f, "PR_CARROT") });
            var pattern = new MonsterPattern("pat_gob_a", 1f / 30f, 1f / 30f, 0f, 0.4f,
                new[] { new MonsterPatternSlot("slot_20", "AI_SHARED", 0f), new MonsterPatternSlot("slot_03", "AI_SHARED", 1f) },
                new[]
                {
                    new MonsterPatternTransition("slot_20", "slot_20", 0f),
                    new MonsterPatternTransition("slot_20", "slot_03", 1f),
                    new MonsterPatternTransition("slot_03", "slot_20", 1f),
                    new MonsterPatternTransition("slot_03", "slot_03", 0f)
                });
            var patterns = NewAsset<MonsterPatternCatalog>();
            patterns.SetImportedData(new[] { pattern }, skills,
                AssetDatabase.LoadAssetAtPath<ProjectileCatalog>("Assets/Data/Generated/ProjectileCatalog.asset"),
                AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>("Assets/Data/Generated/ProjectileResourceCatalog.asset"));
            catalog.SetMonsterPatterns(patterns, catalog.Monsters.ToDictionary(m => m.Id, m => m.PatternId));
            session.SetCatalog(catalog);
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, "mon_gob_default", 1);
        }

        private void Restart(int lane, float cooldown = 0f, string projectileId = ProjectileId)
        {
            session.Events.EndBattle();
            var catalog = NewAsset<SkillCatalog>();
            catalog.SetImportedData(new[] { new SkillDefinition("TEST_SKILL", "Test", 19, 4, lane, cooldown, 7f, projectileId) });
            var loadout = NewAsset<CharacterSkillLoadout>();
            SetReference(loadout, "catalog", catalog);
            var loadoutData = new SerializedObject(loadout);
            var ids = loadoutData.FindProperty("skillIds");
            for (var i = 0; i < 3; i++) ids.GetArrayElementAtIndex(i).stringValue = "TEST_SKILL";
            loadoutData.ApplyModifiedPropertiesWithoutUndo();
            session.SetSkillLoadout(loadout);
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 50f, "mon_gob_default", 1);
            session.CharacterSkills.TickCooldowns(cooldown, Time.frameCount + 1);
            session.SetPaused(false);
        }

        private void SetProjectileCatalog(float arrivalTime, float rotationSpeed)
        {
            var catalog = NewAsset<ProjectileCatalog>();
            catalog.SetImportedData(new[] { new ProjectileDefinition(ProjectileId, arrivalTime, rotationSpeed) });
            SetReference(session, "projectileCatalog", catalog);
        }

        private Sprite SetProjectileResource(float size)
        {
            var saved = AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>("Assets/Data/Generated/ProjectileResourceCatalog.asset");
            Assert.That(saved.DefaultProjectileSprite, Is.Not.Null);
            var resource = NewAsset<ProjectileResourceCatalog>();
            resource.SetImportedData(new[] { new ProjectileResourceEntry(ProjectileId, "TEST_SPRITE", size, null, null, null, null) },
                saved.DefaultProjectileSprite);
            SetReference(session, "projectileResourceCatalog", resource);
            return saved.DefaultProjectileSprite;
        }

        private T NewAsset<T>() where T : ScriptableObject
        {
            var item = ScriptableObject.CreateInstance<T>();
            temporaryObjects.Add(item);
            return item;
        }

        private static void SetReference(Object target, string field, Object value)
        {
            var data = new SerializedObject(target);
            data.FindProperty(field).objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private void AssertRejected(SkillUseResult reason)
        {
            var stamina = session.Character.State.CurrentStamina;
            var cooldown = session.CharacterSkills.GetRemainingCooldown(1);
            Assert.That(ui.RequestSkillUse(1), Is.EqualTo(reason));
            Assert.That(session.Character.State.CurrentStamina, Is.EqualTo(stamina));
            Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(cooldown));
            Assert.That(ActiveProjectiles(), Is.Empty);
        }

        private void RecordHit(BattleProjectile shot, CombatantView owner, CombatantView target,
            SkillDefinition skill, int attackPower, Vector2 point)
        {
            if (owner != session.Character) return;
            Assert.That(shot.HasHit, Is.True);
            Assert.That(shot.gameObject.activeInHierarchy, Is.False);
            Assert.That(owner, Is.SameAs(session.Character));
            Assert.That(target, Is.SameAs(session.Monster));
            Assert.That(skill, Is.SameAs(shot.Skill));
            // 이벤트는 남은 내구도 비율로 줄어든 피해를 반올림해 알립니다.
            Assert.That(attackPower, Is.EqualTo((int)System.Math.Round(
                skill.AttackPower * (double)shot.CurrentDurability / shot.InitialDurability, System.MidpointRounding.AwayFromZero)));
            contact = point;
            stoppedCenter = shot.transform.position;
            hitElapsed = shot.ElapsedTime;
            hits++;
        }

        private Button FirstButton() => ui.GetComponentInChildren<Button>();

        private BattleProjectile[] ActiveProjectiles() =>
            Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Where(p => p.Owner == session.Character).ToArray();

        private BattleProjectile GetShot()
        {
            var shots = ActiveProjectiles();
            Assert.That(shots, Has.Length.EqualTo(1));
            return shots[0];
        }

        private static IEnumerator WaitForElapsed(BattleProjectile shot, float seconds)
        {
            for (var frame = 0; frame < 12 && shot != null && shot.ElapsedTime < seconds; frame++) yield return null;
            Assert.That(shot, Is.Not.Null);
            Assert.That(shot.ElapsedTime, Is.EqualTo(seconds).Within(0.001f));
        }

        private IEnumerator WaitForRemoval(BattleProjectile shot)
        {
            for (var frame = 0; frame < 12 && shot != null && shot.gameObject.activeSelf; frame++) yield return null;
            Assert.That(ActiveProjectiles(), Is.Empty);
        }
    }
}
#endif
