#if UNITY_EDITOR
using System.Collections;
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
    public sealed class TutorialBattleTests
    {
        private const string BattleScenePath = "Assets/Scenes/Battle.unity";
        private const string MonsterSkillId = "SK_RUSTYSWORD";

        private BattleSessionInitializer session;
        private UIManager ui;

        [UnityTest]
        public IEnumerator TutorialSessionAppliesOverridesAndStartsCooldownReady()
        {
            yield return LoadBattle();
            try
            {
                StartTutorial();
                Assert.That(session.Character.State.MaxStamina, Is.EqualTo(10f));
                Assert.That(session.Character.State.StaminaRegenPerSec, Is.EqualTo(5f));
                Assert.That(session.Monster.State.MaxHp, Is.EqualTo(20f));
                Assert.That(session.Monster.State.CurrentHp, Is.EqualTo(20f));
                Assert.That(ui.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(2));
                Assert.That(session.CharacterSkills.TryUseSkill(3, Time.frameCount), Is.EqualTo(SkillUseResult.InvalidSlot));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.Zero);
                Assert.That(session.CharacterSkills.GetRemainingCooldown(2), Is.Zero);
            }
            finally
            {
                session.Events.EndBattle();
            }
        }

        [UnityTest]
        public IEnumerator MonsterNeverActsOnItsOwnWhileAiIsOff()
        {
            yield return LoadBattle();
            try
            {
                StartTutorial();
                var stamina = session.Monster.State.CurrentStamina;
                yield return new WaitForSecondsRealtime(3f);
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Is.Empty);
                Assert.That(session.Monster.State.CurrentStamina, Is.EqualTo(stamina));
            }
            finally
            {
                session.Events.EndBattle();
            }
        }

        [UnityTest]
        public IEnumerator TryFireMonsterSkillLaunchesTheRustySwordOnceAndHitsTheHero()
        {
            yield return LoadBattle();
            var heroHits = 0;
            void OnHit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill,
                int power, Vector2 point)
            {
                if (target == session.Character && owner == session.Monster) heroHits++;
            }

            session.Events.ProjectileHit += OnHit;
            try
            {
                StartTutorial();
                Assert.That(session.MonsterSkills.Values.Any(entry => entry.Skill.Id == MonsterSkillId), Is.True);
                Assert.That(session.Manager.TryFireMonsterSkill("SK_NONE"), Is.False);
                Assert.That(session.Manager.TryFireMonsterSkill(MonsterSkillId), Is.True);
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
                // 시작 쿨타임이 0이어도 발사 직후에는 같은 칸이 다시 나가지 않습니다.
                Assert.That(session.Manager.TryFireMonsterSkill(MonsterSkillId), Is.False);

                var deadline = Time.realtimeSinceStartup + 2f;
                while (heroHits == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(heroHits, Is.EqualTo(1));
                Assert.That(session.Character.State.CurrentHp, Is.EqualTo(40f));
            }
            finally
            {
                session.Events.ProjectileHit -= OnHit;
                session.Events.EndBattle();
            }
            Assert.That(session.Manager, Is.Null);
        }

        [UnityTest]
        public IEnumerator ThreeDisplaySlotsShowTwoButtonsAndOneEmptyFrame()
        {
            yield return LoadBattle();
            var group = ui.GetComponentInChildren<CharacterSkillUI>(true).transform;
            try
            {
                StartTutorial();
                Assert.That(group.childCount, Is.EqualTo(3));
                Assert.That(group.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(2));
                var empty = group.GetChild(2);
                Assert.That(empty.name, Is.EqualTo("EmptySlot"));
                Assert.That(empty.GetComponent<BattleSkillButton>(), Is.Null);
                Assert.That(empty.GetComponent<Button>(), Is.Null);
                Assert.That(empty.GetComponent<Image>().raycastTarget, Is.False);

                // 빈 칸도 버튼과 같은 크기·간격으로 이어집니다.
                var first = (RectTransform)group.GetChild(0);
                var second = (RectTransform)group.GetChild(1);
                var third = (RectTransform)empty;
                Assert.That(third.rect.size, Is.EqualTo(first.rect.size));
                Assert.That(third.anchoredPosition.x - second.anchoredPosition.x,
                    Is.EqualTo(second.anchoredPosition.x - first.anchoredPosition.x).Within(0.01f));
                Assert.That(third.anchoredPosition.y, Is.EqualTo(first.anchoredPosition.y));
                Assert.That(((RectTransform)group).rect.width,
                    Is.EqualTo(third.anchoredPosition.x - first.anchoredPosition.x + first.rect.width).Within(0.01f));
            }
            finally
            {
                session.Events.EndBattle();
            }
            yield return null;
            Assert.That(group.childCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SkillRequestedReportsSlotAndResult()
        {
            yield return LoadBattle();
            var calls = 0;
            var slot = 0;
            var result = SkillUseResult.BattleInactive;
            void OnRequested(int id, SkillUseResult value)
            {
                calls++;
                slot = id;
                result = value;
            }

            ui.SkillRequested += OnRequested;
            try
            {
                StartTutorial();
                Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(slot, Is.EqualTo(1));
                Assert.That(result, Is.EqualTo(SkillUseResult.Success));
            }
            finally
            {
                ui.SkillRequested -= OnRequested;
                session.Events.EndBattle();
            }
        }

        [UnityTest]
        public IEnumerator NormalInitializeKeepsAiOnFullCooldownAndThreeButtons()
        {
            yield return LoadBattle();
            var group = ui.GetComponentInChildren<CharacterSkillUI>(true).transform;
            var loadout = (CharacterSkillLoadout)new SerializedObject(session)
                .FindProperty("characterSkillLoadout").objectReferenceValue;
            try
            {
                session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), null, "mon_gob_default", 1);
                var count = loadout.SlotCount;
                Assert.That(group.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(count));
                Assert.That(group.childCount, Is.EqualTo(count));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0f));
            }
            finally
            {
                session.Events.EndBattle();
            }
        }

        [UnityTest]
        public IEnumerator InvalidTutorialOptionsThrowBeforeCreatingViews()
        {
            yield return LoadBattle();
            var group = ui.GetComponentInChildren<CharacterSkillUI>(true).transform;

            Assert.Throws<System.ArgumentNullException>(() => session.InitializeTutorial(null, null));
            var noHp = Options();
            noHp.MonsterMaxHp = 0f;
            Assert.Throws<System.ArgumentException>(() => session.InitializeTutorial(noHp, null));
            var fewSlots = Options();
            fewSlots.DisplaySlotCount = 1;
            Assert.Throws<System.ArgumentException>(() => session.InitializeTutorial(fewSlots, null));
            var noShots = Options();
            noShots.Projectiles = null;
            Assert.Throws<System.ArgumentNullException>(() => session.InitializeTutorial(noShots, null));

            Assert.That(session.Manager, Is.Null);
            Assert.That(group.childCount, Is.Zero);
        }

        private IEnumerator LoadBattle()
        {
            // Battle.unity는 빌드 씬 목록에서 꺼져 있으므로 에디터 전용 경로로 엽니다.
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(BattleScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            ui = Object.FindFirstObjectByType<UIManager>();
            Assert.That(session, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            // 씬 미리보기 전투를 끝내고, 지연 파괴되는 미리보기 버튼이 사라질 때까지 한 프레임 기다립니다.
            session.Events.EndBattle();
            yield return null;
        }

        private void StartTutorial()
        {
            session.InitializeTutorial(Options(), null);
            Canvas.ForceUpdateCanvases();
        }

        private static TutorialBattleOptions Options()
        {
            var rewards = Resources.Load<RewardCatalog>("RewardCatalog");
            Assert.That(rewards, Is.Not.Null);
            var skills = rewards.startingLoadout.Catalog;
            Assert.That(skills.TryGetSkill("SK_RUSTYDAGGER", out var dagger), Is.True);
            Assert.That(skills.TryGetSkill("SK_FRYINGPAN", out var pan), Is.True);
            var shortDagger = new SkillDefinition(dagger.Id, dagger.DisplayName, 10, 10, 3, 4f, 10f, dagger.ProjectileId);
            return new TutorialBattleOptions
            {
                Hero = new CharacterData("pc_hero", 50, 50, 10, 5),
                MonsterId = "mon_gob_default",
                MonsterLevel = 1,
                MonsterMaxHp = 20f,
                Loadout = new[] { shortDagger, pan },
                DisplaySlotCount = 3,
                Projectiles = rewards.projectiles
            };
        }
    }
}
#endif
