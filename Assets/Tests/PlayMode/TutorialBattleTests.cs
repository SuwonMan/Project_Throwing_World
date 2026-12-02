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
            OpenReward<TutorialRewardPopup>(out _);
            yield return null;
            Assert.That(TutorialTargets.TryGet("reward_card_1", out var card), Is.True);
            Assert.That(TutorialTargets.TryGet("equip_main_3", out _), Is.False);

            Click("reward_card_1");
            yield return null;
            Assert.That(card == null, Is.True, "The previous screen is destroyed.");
            Assert.That(TutorialTargets.TryGet("reward_card_1", out _), Is.False);
            Assert.That(TutorialTargets.TryGet("equip_main_3", out var main3), Is.True);
            Assert.That(main3.GetComponent<Button>().interactable, Is.True);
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
