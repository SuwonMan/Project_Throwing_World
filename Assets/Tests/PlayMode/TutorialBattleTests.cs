#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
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
                Assert.That(session.Character.State.MaxStamina, Is.EqualTo(20f));
                Assert.That(session.Character.State.StaminaRegenPerSec, Is.EqualTo(4f));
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

        [SetUp]
        public void ClearTargets() => TutorialTargets.Clear();

        [Test]
        public void MaskBlocksOutsideTheHoleAndPassesInside()
        {
            var area = new Rect(0f, 0f, 100f, 100f);
            var hole = new Rect(20f, 20f, 30f, 30f);
            Assert.That(TutorialMaskGraphic.IsBlocked(area, hole, new Vector2(5f, 5f)), Is.True);
            Assert.That(TutorialMaskGraphic.IsBlocked(area, hole, new Vector2(30f, 30f)), Is.False);
            Assert.That(TutorialMaskGraphic.IsBlocked(area, null, new Vector2(30f, 30f)), Is.True);
            Assert.That(TutorialMaskGraphic.IsBlocked(area, hole, new Vector2(20f, 20f)), Is.False);
            Assert.That(TutorialMaskGraphic.IsBlocked(area, hole, new Vector2(19.9f, 20f)), Is.True);
        }

        [UnityTest]
        public IEnumerator TargetRegistryPrefersLatestAndIgnoresDestroyed()
        {
            var first = new GameObject("First", typeof(RectTransform));
            var second = new GameObject("Second", typeof(RectTransform));
            try
            {
                TutorialTargets.Register("target", (RectTransform)first.transform);
                TutorialTargets.Register("target", (RectTransform)second.transform);
                Assert.That(TutorialTargets.TryGet("target", out var found), Is.True);
                Assert.That(found, Is.SameAs(second.transform));

                // 이미 밀려난 등록을 해제해도 마지막 등록은 남습니다.
                TutorialTargets.Unregister("target", (RectTransform)first.transform);
                Assert.That(TutorialTargets.TryGet("target", out found), Is.True);
                Assert.That(found, Is.SameAs(second.transform));

                Object.Destroy(second);
                yield return null;
                Assert.That(TutorialTargets.TryGet("target", out found), Is.False);
                Assert.That(found, Is.Null);
            }
            finally
            {
                Object.Destroy(first);
                if (second != null) Object.Destroy(second);
            }
        }

        [UnityTest]
        public IEnumerator BattleBindingRegistersSkillSlotsAndPlayerStamina()
        {
            yield return LoadBattle();
            var heroPanel = (CombatantResourceUI)new SerializedObject(ui)
                .FindProperty("characterResources").objectReferenceValue;
            var staminaFill = (Image)new SerializedObject(heroPanel).FindProperty("staminaFill").objectReferenceValue;
            heroPanel.SetTargetId("player_stamina");
            try
            {
                StartTutorial();
                Assert.That(TutorialTargets.TryGet("skill_slot_1", out var slot1), Is.True);
                Assert.That(slot1.GetComponent<BattleSkillButton>(), Is.Not.Null);
                Assert.That(TutorialTargets.TryGet("skill_slot_2", out var slot2), Is.True);
                Assert.That(slot2, Is.Not.SameAs(slot1));
                Assert.That(TutorialTargets.TryGet("skill_slot_3", out _), Is.False);
                Assert.That(TutorialTargets.TryGet("player_stamina", out var stamina), Is.True);
                Assert.That(stamina, Is.SameAs(staminaFill.transform.parent));
            }
            finally
            {
                session.Events.EndBattle();
            }
            // 전투가 끝나 바인딩이 풀리면 등록도 사라집니다.
            Assert.That(TutorialTargets.TryGet("skill_slot_1", out _), Is.False);
            Assert.That(TutorialTargets.TryGet("player_stamina", out _), Is.False);
        }

        [UnityTest]
        public IEnumerator OverlayDimsOnlyWhenThereIsTextOrTargetAndHidesTheBoxWithoutText()
        {
            var overlay = new GameObject("TutorialOverlay").AddComponent<TutorialOverlay>();
            try
            {
                overlay.Show(Step("", TutorialTimeMode.Run, TutorialSignalKind.SkillUsed), null);
                yield return null;
                Assert.That(overlay.Mask.color.a, Is.Zero);
                Assert.That(overlay.Mask.BlocksInput, Is.True);
                Assert.That(overlay.DialogueVisible, Is.False);

                overlay.Show(Step("멈춰서 들어 봐.", TutorialTimeMode.Pause, TutorialSignalKind.Tap), null);
                yield return null;
                Assert.That(overlay.Mask.color.a, Is.EqualTo(0.65f).Within(0.001f));
                Assert.That(overlay.Mask.BlocksInput, Is.True);
                Assert.That(overlay.DialogueVisible, Is.True);
            }
            finally
            {
                Object.Destroy(overlay.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator TypingFinishesOnFirstTapAndAdvancesOnSecondTapWhileTimeScaleIsZero()
        {
            var overlay = new GameObject("TutorialOverlay").AddComponent<TutorialOverlay>();
            var text = string.Concat(Enumerable.Repeat("천천히 한 글자씩 나타나는 아주 긴 튜토리얼 문장입니다. ", 20));
            var advanced = 0;
            overlay.TapAdvanced += () => advanced++;
            Time.timeScale = 0f;
            try
            {
                overlay.Show(Step(text, TutorialTimeMode.Pause, TutorialSignalKind.Tap), null);
                yield return null;
                // 배치 모드의 프레임은 아주 짧을 수 있으므로 첫 글자가 나올 때까지 실제 시간으로 기다립니다.
                var deadline = Time.realtimeSinceStartup + 1f;
                while (overlay.DisplayedText.Length == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(overlay.DisplayedText.Length, Is.GreaterThan(0));
                Assert.That(overlay.DisplayedText.Length, Is.LessThan(text.Length));
                Assert.That(text.StartsWith(overlay.DisplayedText), Is.True);

                overlay.SimulateTapForTest();
                Assert.That(overlay.DisplayedText, Is.EqualTo(text));
                Assert.That(advanced, Is.Zero);

                overlay.SimulateTapForTest();
                Assert.That(advanced, Is.EqualTo(1));
            }
            finally
            {
                Time.timeScale = 1f;
                Object.Destroy(overlay.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator NavigationEventsAreDisabledWhileShownAndRestoredOnHide()
        {
            GameObject createdSystem = null;
            if (EventSystem.current == null)
                createdSystem = new GameObject("EventSystem", typeof(EventSystem));
            var system = EventSystem.current;
            var original = system.sendNavigationEvents;
            system.sendNavigationEvents = true;
            var overlay = new GameObject("TutorialOverlay").AddComponent<TutorialOverlay>();
            try
            {
                overlay.Show(Step("길 안내", TutorialTimeMode.Pause, TutorialSignalKind.Tap), null);
                yield return null;
                Assert.That(system.sendNavigationEvents, Is.False);
                overlay.Hide();
                Assert.That(system.sendNavigationEvents, Is.True);

                // 파괴될 때도 복원합니다.
                overlay.Show(Step("길 안내", TutorialTimeMode.Pause, TutorialSignalKind.Tap), null);
                Assert.That(system.sendNavigationEvents, Is.False);
                Object.Destroy(overlay.gameObject);
                yield return null;
                Assert.That(system.sendNavigationEvents, Is.True);
            }
            finally
            {
                if (overlay != null) Object.Destroy(overlay.gameObject);
                system.sendNavigationEvents = original;
                if (createdSystem != null) Object.Destroy(createdSystem);
            }
        }

        [UnityTest]
        public IEnumerator OverlayCutsAHoleOverTheTargetAndMovesTheBoxAwayFromIt()
        {
            var host = new GameObject("TargetCanvas", typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var target = new GameObject("Target", typeof(RectTransform)).GetComponent<RectTransform>();
            target.SetParent(host.transform, false);
            target.anchorMin = target.anchorMax = target.pivot = Vector2.zero;
            target.anchoredPosition = new Vector2(20f, 10f);
            target.sizeDelta = new Vector2(60f, 30f);
            var overlay = new GameObject("TutorialOverlay").AddComponent<TutorialOverlay>();
            try
            {
                Assume.That(Screen.height, Is.GreaterThan(100));
                // 조작 단계(스킬 사용)는 구멍 안의 터치를 아래 UI로 통과시킵니다.
                overlay.Show(Step("여기를 봐.", TutorialTimeMode.Run, TutorialSignalKind.SkillUsed), target);
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(overlay.Mask.color.a, Is.EqualTo(0.65f).Within(0.001f));
                Assert.That(overlay.Mask.Hole.HasValue, Is.True);

                // 대상 중심은 구멍 안이라 통과하고, 화면 위쪽 중앙은 막힙니다.
                var center = new Vector2(50f, 25f);
                Assert.That(overlay.Mask.IsRaycastLocationValid(center, null), Is.False);
                Assert.That(overlay.Mask.IsRaycastLocationValid(new Vector2(Screen.width * 0.5f, Screen.height * 0.75f), null),
                    Is.True);

                // 대상이 아래쪽 절반이므로 대사창은 위쪽에 붙습니다.
                var box = (RectTransform)overlay.transform.Find("Root/SafeArea/Dialogue");
                Assert.That(box.anchorMin.y, Is.EqualTo(1f));
                overlay.Mask.BlocksInput = false;
                Assert.That(overlay.Mask.IsRaycastLocationValid(new Vector2(Screen.width * 0.5f, Screen.height * 0.75f), null),
                    Is.False);
            }
            finally
            {
                Object.Destroy(overlay.gameObject);
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator TapStepWithTargetBlocksTheHoleAndAdvancesOnATapThere()
        {
            GameObject createdSystem = null;
            if (EventSystem.current == null)
                createdSystem = new GameObject("EventSystem", typeof(EventSystem));
            var system = EventSystem.current;
            var host = new GameObject("TargetCanvas", typeof(Canvas), typeof(GraphicRaycaster));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var target = new GameObject("Target", typeof(RectTransform), typeof(Image), typeof(Button))
                .GetComponent<RectTransform>();
            target.SetParent(host.transform, false);
            target.anchorMin = target.anchorMax = target.pivot = Vector2.zero;
            target.anchoredPosition = new Vector2(20f, 10f);
            target.sizeDelta = new Vector2(60f, 30f);
            var belowClicks = 0;
            target.GetComponent<Button>().onClick.AddListener(() => belowClicks++);
            var overlay = new GameObject("TutorialOverlay").AddComponent<TutorialOverlay>();
            var advanced = 0;
            overlay.TapAdvanced += () => advanced++;
            try
            {
                Assume.That(Screen.height, Is.GreaterThan(100));
                // 대사 없는 터치 단계라 타이핑 없이 첫 터치에 넘어갑니다.
                overlay.Show(Step("", TutorialTimeMode.Pause, TutorialSignalKind.Tap), target);
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(overlay.Mask.Hole.HasValue, Is.True, "The hole is still drawn on a tap step.");

                var center = new Vector2(50f, 25f);
                Assert.That(overlay.Mask.IsRaycastLocationValid(center, null), Is.True);

                // 실제 레이캐스트로 대상 중심을 누르면 맨 위는 마스크이고, 그 클릭이 TapAdvanced가 됩니다.
                var pointer = new PointerEventData(system) { position = center, button = PointerEventData.InputButton.Left };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                system.RaycastAll(pointer, hits);
                Assert.That(hits, Is.Not.Empty);
                Assert.That(hits[0].gameObject, Is.SameAs(overlay.Mask.gameObject));
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(advanced, Is.EqualTo(1));
                Assert.That(belowClicks, Is.Zero);
            }
            finally
            {
                Object.Destroy(overlay.gameObject);
                Object.Destroy(host);
                if (createdSystem != null) Object.Destroy(createdSystem);
            }
        }

        private const string RewardSkillId = "SK_OLDCLUB";
        private GameObject rewardRoot;
        private GameObject rewardSystem;

        [TearDown]
        public void DestroyRewardCanvas()
        {
            if (rewardRoot != null) Object.Destroy(rewardRoot);
            if (rewardSystem != null) Object.Destroy(rewardSystem);
            rewardRoot = rewardSystem = null;
            // 튜토리얼 테스트가 중간에 실패해도 다음 테스트에 정지·입력 차단이 남지 않게 합니다.
            if (controller != null) Object.Destroy(controller.gameObject);
            controller = null;
            Time.timeScale = 1f;
            if (navigationSystem != null) navigationSystem.sendNavigationEvents = originalNavigation;
            navigationSystem = null;
            if (session != null && session.Manager != null) session.Events.EndBattle();
            TutorialTargets.Clear();
        }

        [UnityTest]
        public IEnumerator PopupShowsOneCardNoGoldCardAndNoSkipButton()
        {
            var popup = OpenReward<TutorialRewardPopup>(out _);
            yield return null;
            Assert.That(TutorialTargets.TryGet("reward_card_1", out var card), Is.True);
            Assert.That(TutorialTargets.TryGet("reward_card_2", out _), Is.False);
            Assert.That(card.GetComponent<Button>().interactable, Is.True);
            var label = card.GetComponentsInChildren<Text>().Select(t => t.text).FirstOrDefault(t => !string.IsNullOrEmpty(t));
            Assert.That(label, Is.Not.Null.And.Not.Empty);
            // 보상 후보 목록에 없는 지급 무기도 스킬 카탈로그의 한글 표시 이름으로 나옵니다.
            Assert.That(Rewards().startingLoadout.Catalog.TryGetSkill(RewardSkillId, out var rewardSkill), Is.True);
            Assert.That(rewardSkill.DisplayName, Is.Not.EqualTo(RewardSkillId).And.Not.Empty);
            Assert.That(card.GetComponentsInChildren<Text>().Select(t => t.text), Has.Some.EqualTo(rewardSkill.DisplayName));
            Assert.That(card.GetComponentsInChildren<Text>().Select(t => t.text), Has.None.EqualTo(RewardSkillId));
            var texts = popup.GetComponentsInChildren<Text>().Select(t => t.text).ToList();
            Assert.That(texts, Has.None.Contains("넘기기"));
            Assert.That(texts, Has.None.Contains("골드"));
            Assert.That(texts, Has.Some.Contains("튜토리얼 보상"));
        }

        [UnityTest]
        public IEnumerator FullFlowRaisesInteractionsInOrderAndEquipsSlotThree()
        {
            var popup = OpenReward<TutorialRewardPopup>(out var session);
            var log = new System.Collections.Generic.List<(RewardInteraction kind, int arg)>();
            var foundAtSignal = new System.Collections.Generic.List<bool>();
            popup.Interacted += (kind, arg) =>
            {
                log.Add((kind, arg));
                // 신호를 받는 즉시 다음 화면의 대상을 찾을 수 있어야 합니다.
                foundAtSignal.Add(kind switch
                {
                    RewardInteraction.CardChosen => TutorialTargets.TryGet("equip_main_3", out _),
                    RewardInteraction.SlotChosen => TutorialTargets.TryGet("equip_confirm", out var c) &&
                        c.GetComponent<Button>().interactable,
                    RewardInteraction.EquipConfirmed => TutorialTargets.TryGet("reward_claim", out _),
                    _ => !popup.gameObject.activeSelf
                });
            };
            yield return null;

            Click("reward_card_1");
            yield return null;
            Click("equip_main_3");
            yield return null;
            Click("equip_confirm");
            yield return null;
            Click("reward_claim");
            yield return null;

            Assert.That(log, Is.EqualTo(new[]
            {
                (RewardInteraction.CardChosen, 1),
                (RewardInteraction.SlotChosen, 3),
                (RewardInteraction.EquipConfirmed, 3),
                (RewardInteraction.Claimed, 0)
            }));
            Assert.That(foundAtSignal, Is.All.True);
            var run = session.Snapshot;
            Assert.That(run.weapons, Has.Count.EqualTo(3));
            Assert.That(run.weapons[2], Is.EqualTo(RewardSkillId));
            Assert.That(run.pending, Is.Null);
            Assert.That(popup.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator TargetsAreRegisteredAfterEachRedraw()
        {
            var popup = OpenReward<TutorialRewardPopup>(out _);
            yield return null;
            Assert.That(TutorialTargets.TryGet("reward_card_1", out var card), Is.True);
            Assert.That(TutorialTargets.TryGet("equip_main_3", out _), Is.False);

            Click("reward_card_1");
            yield return null;
            Assert.That(card == null, Is.True, "The previous screen is destroyed.");
            Assert.That(TutorialTargets.TryGet("reward_card_1", out _), Is.False);
            Assert.That(TutorialTargets.TryGet("equip_main_3", out var main3), Is.True);
            Assert.That(main3.GetComponent<Button>().interactable, Is.True);
            Assert.That(Rewards().startingLoadout.Catalog.TryGetSkill(RewardSkillId, out var rewardSkill), Is.True);
            Assert.That(popup.GetComponentsInChildren<Text>().Select(t => t.text), Has.Some.EqualTo($"{rewardSkill.DisplayName} 장착 위치 선택"));
            Assert.That(TutorialTargets.TryGet("equip_confirm", out var confirm), Is.True);
            Assert.That(confirm.GetComponent<Button>().interactable, Is.False);

            // 칸을 고르면 다시 그려진 새 확인 버튼이 등록됩니다.
            Click("equip_main_3");
            yield return null;
            Assert.That(confirm == null, Is.True);
            Assert.That(TutorialTargets.TryGet("equip_confirm", out var newConfirm), Is.True);
            Assert.That(newConfirm.GetComponent<Button>().interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator OtherPopupsKeepSkipButtonAndRaiseNoRequiredSideEffects()
        {
            var popup = OpenReward<RunRewardPopup>(out _);
            yield return null;
            Assert.That(popup.GetComponentsInChildren<Text>().Select(t => t.text), Has.Some.Contains("넘기기"));

            // 구독자가 없어도 카드 선택과 장착 화면 전환은 그대로 동작합니다.
            Click("reward_card_1");
            yield return null;
            Assert.That(popup.gameObject.activeSelf, Is.True);
            Assert.That(popup.GetComponentsInChildren<Text>().Select(t => t.text), Has.Some.Contains("장착하기"));
        }

        [Test]
        public void SessionDoesNotWriteAnyFile()
        {
            int Count() => System.IO.Directory.Exists(Application.persistentDataPath)
                ? System.IO.Directory.GetFiles(Application.persistentDataPath, "rewards-*.json").Length : 0;
            var before = Count();
            var session = TutorialRewardPopup.CreateSession(Rewards(), RewardSkillId, "SK_RUSTYDAGGER", "SK_FRYINGPAN");
            session.Select(RewardSkillId, 2);
            session.Claim();
            Assert.That(session.Snapshot.pending, Is.Null);
            Assert.That(Count(), Is.EqualTo(before));
        }

        // ---- Task 7: 컨트롤러와 전체 흐름 ----

        private TutorialBattleController controller;
        private EventSystem navigationSystem;
        private bool originalNavigation;

        [UnityTest]
        public IEnumerator FullTutorialRunsFromFirstPauseToClaimWithSpecTimings()
        {
            yield return LoadBattle();
            var c = BeginTutorial();
            var completed = 0;
            string failure = null;
            c.Completed += () => completed++;
            c.Failed += reason => failure = reason;
            var overlay = c.Overlay;
            Assert.That(overlay, Is.Not.Null);
            var hero = session.Character;
            var monster = session.Monster;
            var heroState = hero.State;
            var monsterState = monster.State;

            // 시간은 첫 재개(슬롯 1 사용)를 0초로 하는 실제 시간입니다.
            var t0 = -1f;
            float Now() => Time.realtimeSinceStartup - t0;
            float enemyFire = float.NaN, daggerHit = float.NaN, enemyHit = float.NaN, staminaReady = float.NaN,
                step4 = float.NaN;
            float step4Scale = -1f, step4HeroHp = -1f, step4Stamina = -1f, step4Cooldown = -1f, step4MonsterHp = -1f;
            var step4Shots = -1;

            void OnAttacked(string unitId, BattleAttack attack)
            {
                if (t0 >= 0f && unitId == monster.UnitId && float.IsNaN(enemyFire)) enemyFire = Now();
            }

            void OnHit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill, int power,
                Vector2 point)
            {
                if (t0 < 0f) return;
                if (owner == hero && target == monster && skill.Id == "SK_RUSTYDAGGER" && float.IsNaN(daggerHit))
                    daggerHit = Now();
                if (target == hero && float.IsNaN(enemyHit)) enemyHit = Now();
            }

            void OnStamina(Combatant state)
            {
                if (t0 >= 0f && float.IsNaN(staminaReady) && state.CurrentStamina >= 15f) staminaReady = Now();
            }

            void OnStep(TutorialStep step)
            {
                if (step.Id != "explain_cooldown") return;
                step4 = Now();
                // 컨트롤러의 스태미나 구독이 먼저 불려 같은 호출 안에서 4단계에 들어가므로, 그 순간을 도달 시점으로 기록합니다.
                if (float.IsNaN(staminaReady) && heroState.CurrentStamina >= 15f) staminaReady = step4;
                step4Scale = Time.timeScale;
                step4HeroHp = heroState.CurrentHp;
                step4Stamina = heroState.CurrentStamina;
                step4Cooldown = session.CharacterSkills.GetRemainingCooldown(1);
                step4MonsterHp = monsterState.CurrentHp;
                step4Shots = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None).Length;
            }

            session.Events.Attacked += OnAttacked;
            session.Events.ProjectileHit += OnHit;
            heroState.StaminaChanged += OnStamina;
            c.Runner.StepEntered += OnStep;
            try
            {
                // ① 첫 정지: 스태미나 설명
                yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
                Assert.That(c.Runner.Current.Id, Is.EqualTo("explain_stamina"));
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(monsterState.MaxHp, Is.EqualTo(20f));
                yield return TapUntil(c, "press_slot_1");
                Assert.That(Time.timeScale, Is.Zero);

                // ② 슬롯 1 사용 → 같은 프레임에 재개
                t0 = Time.realtimeSinceStartup;
                Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(c.Runner.Current.Id, Is.EqualTo("enemy_turn"));
                Assert.That(heroState.CurrentStamina, Is.EqualTo(5f));

                // ③ 고블린 반격과 두 번째 정지
                yield return WaitFor(() => !float.IsNaN(enemyFire), "enemy fire", 0.6f);
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
                    .Any(shot => shot.Owner == monster), Is.True);
                yield return WaitFor(() => c.Runner.Current?.Id == "explain_cooldown", "explain_cooldown", 3f);
                Debug.Log($"Tutorial timeline (real s since first resume): slot1=0.000 enemyFire={enemyFire:F3} " +
                    $"daggerHit={daggerHit:F3} enemyHit={enemyHit:F3} staminaReady={staminaReady:F3} step4={step4:F3} | " +
                    $"at step4: heroHp={step4HeroHp} stamina={step4Stamina:F2} slot1Cooldown={step4Cooldown:F3} " +
                    $"monsterHp={step4MonsterHp} projectilesLeft={step4Shots}");
                Assert.That(step4Scale, Is.Zero);
                Assert.That(step4HeroHp, Is.EqualTo(40f));
                Assert.That(step4Stamina, Is.GreaterThanOrEqualTo(15f));
                // 20에서 15를 쓰고 초당 4씩 회복하므로 슬롯 2 비용(15)은 약 2.5초에 찹니다.
                Assert.That(step4, Is.InRange(2.4f, 2.8f));
                Assert.That(step4Cooldown, Is.GreaterThan(0f));
                Assert.That(step4MonsterHp, Is.EqualTo(10f));
                Assert.That(step4, Is.GreaterThanOrEqualTo(enemyHit));
                Assert.That(step4, Is.GreaterThanOrEqualTo(staminaReady));

                // ④ 슬롯 2 사용 → 마무리
                yield return WaitFor(() => c.ShownStepId == "explain_cooldown", "explain_cooldown shown");
                yield return TapUntil(c, "press_slot_2");
                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.Success));
                Assert.That(c.Runner.Current.Id, Is.EqualTo("finish_battle"));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                yield return WaitFor(() => monsterState.CurrentHp <= 0f, "goblin defeated");
                Assert.That(monsterState.CurrentHp, Is.Zero);

                // ⑤ 사망 연출 대기 뒤 보상 화면
                yield return WaitFor(() => c.Runner.Current?.Id == "pick_weapon", "pick_weapon");
                var wonAt = Time.realtimeSinceStartup;
                yield return WaitFor(() => TutorialTargets.TryGet("reward_card_1", out _), "reward card", 3f);
                var rewardDelay = Time.realtimeSinceStartup - wonAt;
                Debug.Log($"Tutorial reward card appeared {rewardDelay:F3}s after battle_won.");
                Assert.That(rewardDelay, Is.InRange(1.2f, 3f));
                yield return WaitFor(() => c.ShownStepId == "pick_weapon", "pick_weapon shown");

                Click("reward_card_1");
                Assert.That(c.Runner.Current.Id, Is.EqualTo("pick_slot"));
                yield return WaitFor(() => c.ShownStepId == "pick_slot", "pick_slot shown");
                Click("equip_main_3");
                Assert.That(c.Runner.Current.Id, Is.EqualTo("confirm_equip"));
                yield return WaitFor(() => c.ShownStepId == "confirm_equip", "confirm_equip shown");
                Click("equip_confirm");
                Assert.That(c.Runner.Current.Id, Is.EqualTo("claim"));
                yield return WaitFor(() => c.ShownStepId == "claim", "claim shown");
                var reward = c.RewardSession;
                Click("reward_claim");

                Assert.That(failure, Is.Null);
                Assert.That(completed, Is.EqualTo(1));
                Assert.That(c.Runner.IsCompleted, Is.True);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(reward.Snapshot.weapons[2], Is.EqualTo(RewardSkillId));
                Assert.That(overlay.IsShown, Is.False);
                yield return null;
                Assert.That(overlay == null, Is.True, "The overlay is destroyed after completion.");
                Assert.That(c == null, Is.True, "The controller is destroyed after completion.");
                Assert.That(Object.FindObjectsByType<TutorialRewardPopup>(FindObjectsSortMode.None), Is.Empty);
                Assert.That(navigationSystem == null || navigationSystem.sendNavigationEvents == originalNavigation, Is.True);
            }
            finally
            {
                session.Events.Attacked -= OnAttacked;
                session.Events.ProjectileHit -= OnHit;
                heroState.StaminaChanged -= OnStamina;
            }
        }

        [UnityTest]
        public IEnumerator OnlyTheHighlightedTargetReceivesInput()
        {
            yield return LoadBattle();
            var c = BeginTutorial();
            yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
            yield return TapUntil(c, "press_slot_1");
            yield return WaitFor(() => c.ShownStepId == "press_slot_1", "press_slot_1 shown");
            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.That(TutorialTargets.TryGet("skill_slot_1", out var slot1), Is.True);
            Assert.That(TutorialTargets.TryGet("skill_slot_2", out var slot2), Is.True);
            var slot1Center = ScreenCenter(slot1);
            var slot2Center = ScreenCenter(slot2);

            var top = TopHit(slot1Center);
            Assert.That(top, Is.Not.Null);
            Assert.That(top.GetComponentInParent<BattleSkillButton>(), Is.SameAs(slot1.GetComponent<BattleSkillButton>()));
            Assert.That(TopHit(slot2Center).GetComponent<TutorialMaskGraphic>(), Is.Not.Null);
            Assert.That(TopHit(new Vector2(Screen.width * 0.5f, Screen.height * 0.6f)).GetComponent<TutorialMaskGraphic>(),
                Is.Not.Null);

            // 3단계(재개, 마스크 없음)에서도 입력은 막힙니다.
            Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
            Assert.That(c.Runner.Current.Id, Is.EqualTo("enemy_turn"));
            Assert.That(TopHit(slot1Center).GetComponent<TutorialMaskGraphic>(), Is.Not.Null);
            yield return null;
            Assert.That(TopHit(slot1Center).GetComponent<TutorialMaskGraphic>(), Is.Not.Null);
            Assert.That(TopHit(slot2Center).GetComponent<TutorialMaskGraphic>(), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator MissingTargetAbortsAndRestoresTimeAndInput()
        {
            yield return LoadBattle();
            var source = TutorialData.Load();
            var data = ScriptableObject.CreateInstance<TutorialData>();
            // 보상 화면은 열리지만 강조 대상(reward_card_9)은 등록되지 않는 단계입니다.
            data.SetImportedData(source.Battle, new[]
            {
                new TutorialStepRecord("pick_weapon", 1, "guide", "", "보상을 고르자.", "pause", "reward_card_9",
                    "reward_card_chosen", "show_reward", "", 0f)
            });
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Tutorial battle failed.*reward_card_9"));
            var c = BeginTutorial(data, enableNavigation: true);
            string failure = null;
            var failures = 0;
            c.Failed += reason => { failure = reason; failures++; };
            var overlay = c.Overlay;
            try
            {
                yield return WaitFor(() => c.Runner.Current?.Id == "pick_weapon", "pick_weapon");
                var enteredAt = Time.realtimeSinceStartup;
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(Object.FindObjectsByType<TutorialRewardPopup>(FindObjectsSortMode.None), Is.Not.Empty);
                Assert.That(navigationSystem.sendNavigationEvents, Is.False, "The overlay blocks navigation while waiting.");
                yield return WaitFor(() => failure != null, "failure");
                var waited = Time.realtimeSinceStartup - enteredAt;
                Assert.That(waited, Is.GreaterThanOrEqualTo(0.9f));
                Assert.That(failure, Does.Contain("reward_card_9"));
                Assert.That(failures, Is.EqualTo(1));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(navigationSystem.sendNavigationEvents, Is.True);
                Assert.That(overlay == null || !overlay.IsShown, Is.True);
                yield return null;
                Assert.That(overlay == null, Is.True);
                Assert.That(Object.FindObjectsByType<TutorialRewardPopup>(FindObjectsSortMode.None), Is.Empty);
                Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
            }
            finally
            {
                Object.Destroy(data);
            }
        }

        [UnityTest]
        public IEnumerator InvalidConfigFailsBeforeAnyPauseOrMask()
        {
            yield return LoadBattle();
            var source = TutorialData.Load().Battle;
            var noHp = new TutorialBattleConfig(source.CharacterId, source.MonsterId, source.MonsterLevel,
                source.CharacterMaxHp, source.CharacterMaxStamina, source.CharacterStaminaRecoveryPerSec, 0,
                source.Slot1SkillId, source.Slot1CooldownSec, source.Slot2SkillId, source.SlotCount, source.MonsterSkillId,
                source.RewardSkillId);
            var badSkill = new TutorialBattleConfig(source.CharacterId, source.MonsterId, source.MonsterLevel,
                source.CharacterMaxHp, source.CharacterMaxStamina, source.CharacterStaminaRecoveryPerSec,
                source.MonsterMaxHp, source.Slot1SkillId, source.Slot1CooldownSec, "SK_NONE", source.SlotCount,
                source.MonsterSkillId, source.RewardSkillId);
            var badMonsterSkill = new TutorialBattleConfig(source.CharacterId, source.MonsterId, source.MonsterLevel,
                source.CharacterMaxHp, source.CharacterMaxStamina, source.CharacterStaminaRecoveryPerSec,
                source.MonsterMaxHp, source.Slot1SkillId, source.Slot1CooldownSec, source.Slot2SkillId, source.SlotCount,
                "SK_NONE", source.RewardSkillId);
            foreach (var config in new[] { noHp, badSkill, badMonsterSkill })
            {
                var data = ScriptableObject.CreateInstance<TutorialData>();
                data.SetImportedData(config, new[]
                {
                    new TutorialStepRecord("explain_stamina", 1, "guide", "", "설명", "pause", "player_stamina", "tap",
                        "", "", 0f)
                });
                try
                {
                    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Tutorial battle failed"));
                    var c = BeginTutorial(data, enableNavigation: true);
                    string failure = null;
                    c.Failed += reason => failure = reason;
                    Assert.That(Time.timeScale, Is.EqualTo(1f));
                    Assert.That(c.Overlay, Is.Null);
                    Assert.That(session.Manager, Is.Null);
                    yield return WaitFor(() => failure != null, "failure");
                    Assert.That(Time.timeScale, Is.EqualTo(1f));
                    Assert.That(session.Manager, Is.Null, "No battle session is created.");
                    Assert.That(navigationSystem.sendNavigationEvents, Is.True);
                    Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
                    yield return null;
                    Assert.That(c == null, Is.True);
                }
                finally
                {
                    Object.Destroy(data);
                }
            }
        }

        [UnityTest]
        public IEnumerator DestroyingTheControllerMidPauseRestoresTimeScale()
        {
            yield return LoadBattle();
            var c = BeginTutorial(enableNavigation: true);
            yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
            yield return TapUntil(c, "press_slot_1");
            yield return WaitFor(() => c.ShownStepId == "press_slot_1", "press_slot_1 shown");
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(navigationSystem.sendNavigationEvents, Is.False);
            Object.Destroy(c.gameObject);
            yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(navigationSystem.sendNavigationEvents, Is.True);
            Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
            // 컨트롤러가 등록한 스태미나 강조 대상도 원래 상태(씬 값: 빈 ID)로 돌아갑니다.
            Assert.That(TutorialTargets.TryGet("player_stamina", out _), Is.False);
            Assert.That(HeroPanel().TargetId, Is.Null.Or.Empty);
        }

        [UnityTest]
        public IEnumerator BareBeginRegistersTheStaminaTargetItself()
        {
            yield return LoadBattle();
            Assert.That(HeroPanel().TargetId, Is.Null.Or.Empty, "The Battle scene asset leaves the target ID empty.");
            var c = BeginTutorial();
            Assert.That(TutorialTargets.TryGet("player_stamina", out var stamina), Is.True);
            Assert.That(stamina, Is.SameAs(((Image)new SerializedObject(HeroPanel()).FindProperty("staminaFill")
                .objectReferenceValue).transform.parent));
            yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
        }

        [UnityTest]
        public IEnumerator StartingOnARunningBattleFailsAndLeavesItIntact()
        {
            yield return LoadBattle();
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), null, "mon_gob_default", 1);
            var existing = session.Manager;
            var existingHero = session.Character;
            Assert.That(existing, Is.Not.Null);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Tutorial battle failed.*already running"));
            var c = BeginTutorial(enableNavigation: true);
            string failure = null;
            c.Failed += reason => failure = reason;
            Assert.That(c.Overlay, Is.Null);
            yield return WaitFor(() => failure != null, "failure");
            Assert.That(session.Manager, Is.SameAs(existing), "The existing battle is not disposed.");
            Assert.That(session.Character, Is.SameAs(existingHero));
            Assert.That(existingHero != null, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(navigationSystem.sendNavigationEvents, Is.True);
            Assert.That(HeroPanel().TargetId, Is.Null.Or.Empty);
            Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
        }

        [UnityTest]
        public IEnumerator FailedEnemyShotAbortsTheTutorial()
        {
            yield return LoadBattle();
            var c = BeginTutorial(enableNavigation: true);
            string failure = null;
            c.Failed += reason => failure = reason;
            yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
            yield return TapUntil(c, "press_slot_1");
            yield return WaitFor(() => c.ShownStepId == "press_slot_1", "press_slot_1 shown");
            Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
            Assert.That(c.Runner.Current.Id, Is.EqualTo("enemy_turn"));
            // 3단계의 지시 발사(0.3초 뒤) 전에 고블린 HP를 0으로 만들어 TryFireMonsterSkill이 false가 되게 합니다
            // (사망 이벤트 없이 HP만 바꾸므로 전투 결과는 나지 않습니다).
            session.Monster.State.SetCurrentHp(0f);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Tutorial battle failed.*could not fire"));
            yield return WaitFor(() => failure != null, "failure", 3f);
            Assert.That(failure, Does.Contain("could not fire"));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(navigationSystem.sendNavigationEvents, Is.True);
            yield return null;
            Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
        }

        [UnityTest]
        public IEnumerator DialogueAvoidsTheTargetAndEverySkillButton()
        {
            yield return LoadBattle();
            var c = BeginTutorial();
            var box = (RectTransform)c.Overlay.transform.Find("Root/SafeArea/Dialogue");
            Assert.That(box, Is.Not.Null);

            IEnumerator Check(string stepId, string targetId)
            {
                yield return WaitFor(() => c.ShownStepId == stepId, stepId + " shown");
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(c.Overlay.DialogueVisible, Is.True, stepId);
                var dialogue = ScreenRect(box);
                Assert.That(TutorialTargets.TryGet(targetId, out var target), Is.True, targetId);
                Assert.That(dialogue.Overlaps(ScreenRect(target)), Is.False, $"{stepId}: dialogue covers {targetId}");
                for (var n = 1; n <= 5; n++)
                {
                    if (!TutorialTargets.TryGet("skill_slot_" + n, out var slot)) continue;
                    Assert.That(dialogue.Overlaps(ScreenRect(slot)), Is.False, $"{stepId}: dialogue covers skill_slot_{n}");
                }
                Debug.Log($"Tutorial dialogue {stepId}: box={dialogue} screen={Screen.width}x{Screen.height}");
            }

            yield return Check("explain_stamina", "player_stamina");
            yield return TapUntil(c, "press_slot_1");
            yield return Check("press_slot_1", "skill_slot_1");
            Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
            yield return Check("explain_cooldown", "player_stamina");
            yield return TapUntil(c, "press_slot_2");
            yield return Check("press_slot_2", "skill_slot_2");
        }

        private CombatantResourceUI HeroPanel() =>
            (CombatantResourceUI)new SerializedObject(ui).FindProperty("characterResources").objectReferenceValue;

        private static Rect ScreenRect(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = min;
            for (var i = 1; i < 4; i++)
            {
                var point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return new Rect(min, max - min);
        }

        [UnityTest]
        public IEnumerator NormalBattleAfterTutorialIsUnchanged()
        {
            yield return LoadBattle();
            var c = BeginTutorial();
            var completed = false;
            c.Completed += () => completed = true;
            yield return DriveToCompletion(c);
            Assert.That(completed, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            session.Events.EndBattle();
            yield return null;
            var group = ui.GetComponentInChildren<CharacterSkillUI>(true).transform;
            var loadout = (CharacterSkillLoadout)new SerializedObject(session)
                .FindProperty("characterSkillLoadout").objectReferenceValue;
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), null, "mon_gob_default", 1);
            Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0f));
            Assert.That(group.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(loadout.SlotCount));
            Assert.That(session.Monster.State.MaxHp, Is.Not.EqualTo(20f));
            Assert.That(Object.FindObjectsByType<TutorialOverlay>(FindObjectsSortMode.None), Is.Empty);
        }

        private TutorialBattleController BeginTutorial(TutorialData data = null, bool enableNavigation = false)
        {
            // 스태미나 강조 대상은 컨트롤러가 직접 등록하므로 여기서는 아무것도 준비하지 않습니다(맨 Begin).
            navigationSystem = EventSystem.current;
            Assert.That(navigationSystem, Is.Not.Null, "Battle scene provides an EventSystem.");
            originalNavigation = navigationSystem.sendNavigationEvents;
            if (enableNavigation) navigationSystem.sendNavigationEvents = true;
            controller = TutorialBattleController.Begin(session, data != null ? data : TutorialData.Load(), Rewards());
            Assert.That(controller, Is.Not.Null);
            return controller;
        }

        private IEnumerator DriveToCompletion(TutorialBattleController c)
        {
            yield return WaitFor(() => c.ShownStepId == "explain_stamina", "explain_stamina shown");
            yield return TapUntil(c, "press_slot_1");
            Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
            yield return WaitFor(() => c.ShownStepId == "explain_cooldown", "explain_cooldown shown");
            yield return TapUntil(c, "press_slot_2");
            Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.Success));
            yield return WaitFor(() => c.ShownStepId == "pick_weapon", "pick_weapon shown");
            Click("reward_card_1");
            Click("equip_main_3");
            Click("equip_confirm");
            Click("reward_claim");
        }

        private static IEnumerator TapUntil(TutorialBattleController c, string nextStepId)
        {
            for (var i = 0; i < 3 && c.Runner.Current?.Id != nextStepId; i++)
            {
                c.Overlay.SimulateTapForTest();
                yield return null;
            }
            Assert.That(c.Runner.Current?.Id, Is.EqualTo(nextStepId));
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, string what, float timeoutSec = 10f)
        {
            var deadline = Time.realtimeSinceStartup + timeoutSec;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail($"Timed out after {timeoutSec}s waiting for {what}.");
                yield return null;
            }
        }

        private static Vector2 ScreenCenter(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return RectTransformUtility.WorldToScreenPoint(camera, (corners[0] + corners[2]) * 0.5f);
        }

        private static GameObject TopHit(Vector2 screenPoint)
        {
            var system = EventSystem.current;
            var pointer = new PointerEventData(system) { position = screenPoint };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            system.RaycastAll(pointer, hits);
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        private static RewardCatalog Rewards()
        {
            var rewards = Resources.Load<RewardCatalog>("RewardCatalog");
            Assert.That(rewards, Is.Not.Null);
            return rewards;
        }

        private T OpenReward<T>(out RewardSession session) where T : RewardSelectionView
        {
            if (EventSystem.current == null)
                rewardSystem = new GameObject("EventSystem", typeof(EventSystem));
            rewardRoot = new GameObject("RewardCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            rewardRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = rewardRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var layer = new GameObject("Popup", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)layer.transform;
            rect.SetParent(rewardRoot.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var popup = layer.AddComponent<T>();
            var catalog = Rewards();
            session = TutorialRewardPopup.CreateSession(catalog, RewardSkillId, "SK_RUSTYDAGGER", "SK_FRYINGPAN");
            popup.Open(session, catalog, () => { });
            return popup;
        }

        private static void Click(string targetId)
        {
            Assert.That(TutorialTargets.TryGet(targetId, out var target), Is.True, targetId);
            var button = target.GetComponent<Button>();
            Assert.That(button.interactable, Is.True, targetId);
            button.onClick.Invoke();
        }

        private static TutorialStep Step(string text, TutorialTimeMode time, TutorialSignalKind completion)
        {
            return new TutorialStep("test_step", 1, "guide", "missing_portrait", text, time, "",
                new[] { new TutorialRequirement(completion, "") }, TutorialEntryAction.None, 0f);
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
            var shortDagger = new SkillDefinition(dagger.Id, dagger.DisplayName, 10, 10, 3, 4f, 15f, dagger.ProjectileId);
            return new TutorialBattleOptions
            {
                Hero = new CharacterData("pc_hero", 50, 50, 20, 4),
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
