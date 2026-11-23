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

        [TestCase(1, BattleAttack.Magic, "AttackMagic")]
        [TestCase(2, BattleAttack.Slash, "AttackSlash")]
        [TestCase(3, BattleAttack.Shoot, "AttackShoot")]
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
                Restart(lane, cooldown: 3f, projectileId: "PR_SWEETPOTATO");
                var hero = session.Character;
                var monster = session.Monster;
                // Deliberately move the hitbox within its view to distinguish bounds from slot or sprite coordinates.
                var heroBox = hero.GetComponent<BoxCollider2D>();
                heroBox.offset += new Vector2(0.2f, 0.3f);
                var monsterBox = monster.GetComponent<BoxCollider2D>();
                monsterBox.offset += new Vector2(-0.1f, 0.3f);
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
                Assert.That(shot.ProjectileId, Is.EqualTo("PR_SWEETPOTATO"));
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
                Assert.That(monster.State.CurrentHp, Is.EqualTo(health));
                Assert.That(Vector2.Distance(contact, monsterBox.ClosestPoint(contact)), Is.LessThan(0.001f));
                yield return null;
                Assert.That(hits, Is.EqualTo(hitsBefore + 1));
            }

            var lineCenter = (commonStart.Value + commonEnd.Value) / 2f;
            Assert.That(middlePoints[0].y, Is.GreaterThan(middlePoints[1].y));
            Assert.That(middlePoints[1].y, Is.GreaterThan(lineCenter.y));
            Assert.That(middlePoints[2].y, Is.EqualTo(lineCenter.y).Within(0.001f));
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
            var expectedAngle = Mathf.Atan2(12f + shot.EndPoint.y - shot.StartPoint.y,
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
            Assert.That(root.position.y, Is.EqualTo((shot.StartPoint.y + shot.EndPoint.y) / 2f + 3f).Within(0.001f));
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
            Restart(3);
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
            var hp = hero.State.CurrentHp;
            var hitCount = 0;
            var motionCount = 0;
            var launches = 0;
            BattleProjectile shot = null;
            session.Events.Attacked += (id, attack) =>
            {
                Assert.That(id, Is.EqualTo(enemy.UnitId));
                shot = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Single();
                Assert.That(shot.SkillId, Is.EqualTo("SK_CARROT"));
                Assert.That(enemy.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Base Layer.AttackShoot"));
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
            Assert.That(hero.State.CurrentHp, Is.EqualTo(hp));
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
        public IEnumerator OpposingCarrotsCrossTheSameLaneWithFullDurability()
        {
            Restart(3, projectileId: "PR_CARROT");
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
                Assert.That(p.CurrentDurability, Is.EqualTo(p.InitialDurability));
                if (p == enemyShot) enemyHit = true;
                if (p == heroShot) heroHit = true;
            };
            Time.timeScale = 1f;
            for (int i = 0; i < 24 && !(enemyHit && heroHit); i++) yield return null;
            Assert.That(enemyHit && heroHit);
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
            session.Initialize("pc_hero", 1, 50f, "mon_gob_001", 1);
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
            Assert.That(attackPower, Is.EqualTo(19));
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
