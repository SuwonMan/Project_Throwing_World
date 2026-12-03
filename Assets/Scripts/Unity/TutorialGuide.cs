using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 튜토리얼 런의 구간 안내입니다. 화면의 신호를 TutorialRunner에 전달하고 단계마다 정지·강조·대사를 표시합니다.
    /// 안내가 끝나거나 실패하면 오버레이를 치우고 시간을 되돌리며, 런은 안내 없이 이어집니다.
    /// </summary>
    public sealed class TutorialGuide : MonoBehaviour
    {
        // 지금 안내하는 구간입니다. 다음 구현 단계에서 뒤 구간을 더합니다.
        private static readonly HashSet<string> GuidedSections = new(StringComparer.Ordinal)
            { "map_1", "battle_1", "reward_1", "equip_1", "map_2", "event_1", "map_3", "shop_weapon", "equip_2", "shop_stat" };

        private const float TargetTimeoutSec = 10f;
        private const string StaminaTargetId = "player_stamina";
        private const int GuidedBattleNode = 1;

        // 대상이 준비될 때까지 입력만 막는 보이지 않는 단계입니다.
        private static readonly TutorialStep Blocker = new("input_blocker", 0, "", "", "", TutorialTimeMode.Keep, "",
            new[] { new TutorialRequirement(TutorialSignalKind.Tap, "") }, TutorialEntryAction.None, 0f);

        private GameManager manager;
        private TutorialRunData data;
        private TutorialRunner runner;
        private TutorialOverlay overlay;
        private UIManager ui;
        private Combatant hero;
        private RewardSelectionView reward;
        // 씬이 바뀌면 파괴되어 Unity null이 되므로, 지금 화면이 준비됐는지 확인하는 데 씁니다.
        private StageMapPopupHost mapPopups;
        private EventManager events;
        private RunShopView shop;
        // 지금 보여 주는 단계와 강조 대상입니다. 화면이 다시 그려져 대상이 사라지는지 지켜봅니다.
        private TutorialStep shownStep;
        private RectTransform shownTarget;
        private float lostSec;
        private Coroutine stepRoutine;
        private Coroutine rewardRoutine;
        private bool paused;
        private float savedTimeScale = 1f;

        public bool Finished { get; private set; }
        /// <summary>오버레이가 지금 보여 주는 단계 ID입니다. 대상을 찾는 동안에는 빈 문자열입니다.</summary>
        public string ShownStepId { get; private set; } = "";
        public TutorialOverlay Overlay => overlay;

        internal static TutorialGuide Create(Transform parent, GameManager manager, TutorialRunData data)
        {
            var guide = new GameObject("TutorialGuide").AddComponent<TutorialGuide>();
            guide.transform.SetParent(parent, false);
            guide.Initialize(manager, data);
            return guide;
        }

        private void Initialize(GameManager owner, TutorialRunData source)
        {
            manager = owner;
            data = source;
            var overlayObject = new GameObject("TutorialOverlay");
            overlayObject.transform.SetParent(transform, false);
            overlay = overlayObject.AddComponent<TutorialOverlay>();
            overlay.TapAdvanced += OnTap;
            manager.TutorialBattleStarted += OnBattleStarted;
            manager.TutorialRewardOpened += OnRewardOpened;
            manager.TutorialMapShown += OnMapShown;
            manager.TutorialEventShown += OnEventShown;
            manager.TutorialShopShown += OnShopShown;
        }

        // 전투 시작 알림은 지도에서 노드를 눌러야 오므로, 시작 직후에 호출해도 놓치지 않습니다.
        internal void Begin()
        {
            try
            {
                runner = new TutorialRunner(data.CreateSteps().Where(step => GuidedSections.Contains(step.SectionId)).ToArray());
                runner.StepEntered += OnStepEntered;
                runner.Completed += End;
                runner.Start();
            }
            catch (Exception e)
            {
                Fail(e.ToString());
            }
        }

        private void OnStepEntered(TutorialStep step)
        {
            StopStepRoutine();
            ShownStepId = "";
            shownStep = null;
            overlay.Show(Blocker, null);
            stepRoutine = StartCoroutine(EnterStep(step));
        }

        private IEnumerator EnterStep(TutorialStep step)
        {
            // 지연 동안에는 화면을 멈추지 않아 직전 연출(예: 사망 동작)이 이어집니다.
            if (step.ActionDelaySec > 0f) yield return new WaitForSecondsRealtime(step.ActionDelaySec);
            // 지도·이벤트처럼 시간이 의미 없는 화면의 pause는 입력 안내 상태일 뿐이므로 시간을 멈추지 않습니다.
            if (UsesTime(step.SectionId)) ApplyTime(step.Time);
            else RestoreTime();

            RectTransform target = null;
            var waited = 0f;
            while (!ScreenReady(step.SectionId) || (!string.IsNullOrEmpty(step.TargetId) &&
                       (!TutorialTargets.TryGet(step.TargetId, out target) || !target.gameObject.activeInHierarchy)))
            {
                if (waited >= TargetTimeoutSec)
                {
                    stepRoutine = null;
                    Fail($"the screen or target '{step.TargetId}' for step '{step.Id}' was not ready.");
                    yield break;
                }
                yield return null;
                waited += Time.unscaledDeltaTime;
            }

            overlay.Show(step, target);
            ShownStepId = step.Id;
            shownStep = step;
            shownTarget = target;
            lostSec = 0f;

            // 단계에 들어온 시점에 이미 만족한 조건과 시간 조건을 처리합니다.
            foreach (var requirement in step.Completion)
            {
                if (requirement.Kind == TutorialSignalKind.Elapsed)
                {
                    yield return new WaitForSeconds(float.Parse(requirement.Arg, CultureInfo.InvariantCulture));
                    stepRoutine = null;
                    Notify(TutorialSignalKind.Elapsed, requirement.Arg);
                    yield break;
                }
            }
            stepRoutine = null;
            CheckStamina();
        }

        // 해상도 변경 등으로 화면이 다시 그려지면 새 대상을 다시 강조합니다. 끝내 없으면 마스크에 갇히지 않게 안내를 끝냅니다.
        private void Update()
        {
            if (Finished || shownStep == null || string.IsNullOrEmpty(shownStep.TargetId)) return;
            if (shownTarget != null && shownTarget.gameObject.activeInHierarchy)
            {
                lostSec = 0f;
                return;
            }
            if (TutorialTargets.TryGet(shownStep.TargetId, out var again) && again.gameObject.activeInHierarchy)
            {
                shownTarget = again;
                overlay.Show(shownStep, again);
                return;
            }
            lostSec += Time.unscaledDeltaTime;
            if (lostSec >= TargetTimeoutSec) Fail($"target '{shownStep.TargetId}' for step '{shownStep.Id}' disappeared.");
        }

        private static bool UsesTime(string section) =>
            section.StartsWith("battle_", StringComparison.Ordinal) ||
            section.StartsWith("reward_", StringComparison.Ordinal) || section == "equip_1";

        // 대상이 없는 대사도 자기 화면이 뜬 뒤에 보여야 합니다. 나머지 구간은 강조 대상이나 신호가 화면을 보장합니다.
        private bool ScreenReady(string section)
        {
            if (section.StartsWith("map_", StringComparison.Ordinal)) return mapPopups != null;
            if (section.StartsWith("event_", StringComparison.Ordinal)) return events != null;
            if (section.StartsWith("shop_", StringComparison.Ordinal) || section == "equip_2") return shop != null;
            return true;
        }

        private void ApplyTime(TutorialTimeMode mode)
        {
            if (mode == TutorialTimeMode.Pause)
            {
                if (!paused)
                {
                    savedTimeScale = Time.timeScale;
                    paused = true;
                }
                Time.timeScale = 0f;
            }
            else if (mode == TutorialTimeMode.Run) RestoreTime();
        }

        private void RestoreTime()
        {
            if (!paused) return;
            Time.timeScale = savedTimeScale;
            paused = false;
        }

        // ---- 신호 ----

        private void OnTap() => Notify(TutorialSignalKind.Tap, "");

        private void OnBattleStarted(BattleSessionInitializer battle, int node)
        {
            if (Finished || node != GuidedBattleNode) return;
            try
            {
                // 첫 전투의 고블린은 공격하지 않습니다.
                battle.Manager.SetMonsterAiEnabled(false);
                UnbindBattle();
                ui = battle.BattleUI;
                hero = battle.Character.State;
                ui.CharacterResources.SetTargetId(StaminaTargetId);
                ui.SkillRequested += OnSkillRequested;
                hero.StaminaChanged += OnStaminaChanged;
                Notify(TutorialSignalKind.NodeEntered, Number(node));
            }
            catch (Exception e)
            {
                Fail(e.ToString());
            }
        }

        private void OnSkillRequested(int slot, SkillUseResult result)
        {
            if (result == SkillUseResult.Success) Notify(TutorialSignalKind.SkillUsed, Number(slot));
        }

        private void OnStaminaChanged(Combatant state) => CheckStamina();

        private void CheckStamina()
        {
            if (Finished || hero == null || runner?.Current == null) return;
            foreach (var requirement in runner.Current.Completion)
            {
                if (requirement.Kind != TutorialSignalKind.StaminaReady || requirement.Arg.Length == 0) continue;
                var slot = int.Parse(requirement.Arg, CultureInfo.InvariantCulture);
                var skills = manager.ShopPresentation.startingLoadout.Catalog;
                if (skills.TryGetSkill(data.Content.config.mainSkillIds[slot - 1], out var skill) &&
                    hero.CurrentStamina >= skill.StaminaCost)
                    Notify(TutorialSignalKind.StaminaReady, requirement.Arg);
                return;
            }
        }

        private void OnRewardOpened(RewardSelectionView popup)
        {
            if (Finished) return;
            if (reward != null) reward.Interacted -= OnRewardInteracted;
            reward = popup;
            reward.Interacted += OnRewardInteracted;
            if (rewardRoutine == null) rewardRoutine = StartCoroutine(NotifyRewardNextFrame());
        }

        // 보상 화면은 전투 사망 처리 도중에 열리므로, 그 처리가 끝난 다음 프레임에 알립니다.
        private IEnumerator NotifyRewardNextFrame()
        {
            yield return null;
            rewardRoutine = null;
            Notify(TutorialSignalKind.BattleWon, "");
            Notify(TutorialSignalKind.RewardShown, "");
            // 안내 순서보다 먼저 전투가 끝났다면 맞출 수 없으므로 안내를 끝내 화면이 잠기지 않게 합니다.
            if (!Finished && runner.Current != null &&
                (runner.Current.SectionId == "map_1" || runner.Current.SectionId == "battle_1"))
                Fail($"the battle ended during step '{runner.Current.Id}'.");
        }

        private void OnRewardInteracted(RewardInteraction kind, int arg)
        {
            switch (kind)
            {
                case RewardInteraction.TakeAll: Notify(TutorialSignalKind.RewardTakeAll, ""); break;
                case RewardInteraction.SlotChosen: Notify(TutorialSignalKind.EquipSlotChosen, Number(arg)); break;
                case RewardInteraction.EquipConfirmed: Notify(TutorialSignalKind.EquipConfirmed, ""); break;
            }
        }

        private void OnMapShown(StageMapPopupHost popups)
        {
            if (Finished) return;
            UnbindMap();
            mapPopups = popups;
            popups.Opened += OnPopupOpened;
            popups.Closed += OnPopupClosed;
        }

        // 지도에서 안내하는 동안 열 수 있는 팝업은 강조한 상태창뿐입니다.
        private void OnPopupOpened() => Notify(TutorialSignalKind.StatusOpened, "");

        private void OnPopupClosed() => Notify(TutorialSignalKind.StatusClosed, "");

        private void OnEventShown(EventManager shown, int node)
        {
            if (Finished) return;
            try
            {
                UnbindEvent();
                events = shown;
                events.ResultShown += OnEventResultShown;
                events.ResultConfirmed += OnEventConfirmed;
                TutorialTargets.Register("event_choice_4", events.View.ChoiceArea(3));
                TutorialTargets.Register("event_continue", events.View.InteractionArea);
                Notify(TutorialSignalKind.NodeEntered, Number(node));
            }
            catch (Exception e)
            {
                Fail(e.ToString());
            }
        }

        private void OnEventResultShown(EventSession session) => Notify(TutorialSignalKind.EventResultShown, "");

        private void OnEventConfirmed(EventSession session) => Notify(TutorialSignalKind.EventConfirmed, "");

        private void OnShopShown(RunShopView shown, int node)
        {
            if (Finished) return;
            UnbindShop();
            shop = shown;
            shop.Signaled += Notify;
            shop.Interacted += OnShopInteracted;
            Notify(TutorialSignalKind.NodeEntered, Number(node));
        }

        // 상점의 장착 화면에서 오는 조작입니다.
        private void OnShopInteracted(RewardInteraction kind, int arg)
        {
            switch (kind)
            {
                case RewardInteraction.SubOpened: Notify(TutorialSignalKind.EquipSubOpened, Number(arg)); break;
                case RewardInteraction.SubChosen: Notify(TutorialSignalKind.EquipSubChosen, Number(arg)); break;
                case RewardInteraction.EquipConfirmed: Notify(TutorialSignalKind.EquipConfirmed, ""); break;
            }
        }

        private void UnbindShop()
        {
            if (shop != null)
            {
                shop.Signaled -= Notify;
                shop.Interacted -= OnShopInteracted;
            }
            shop = null;
        }

        private void UnbindMap()
        {
            if (mapPopups != null)
            {
                mapPopups.Opened -= OnPopupOpened;
                mapPopups.Closed -= OnPopupClosed;
            }
            mapPopups = null;
        }

        private void UnbindEvent()
        {
            if (events != null)
            {
                events.ResultShown -= OnEventResultShown;
                events.ResultConfirmed -= OnEventConfirmed;
            }
            events = null;
        }

        // 신호를 보낸 화면의 남은 처리가 끊기지 않도록 예외를 밖으로 던지지 않습니다.
        private void Notify(TutorialSignalKind kind, string arg)
        {
            if (Finished || runner == null) return;
            try { runner.Notify(new TutorialSignal(kind, arg)); }
            catch (Exception e) { Fail(e.ToString()); }
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        // ---- 종료 ----

        private void Fail(string reason)
        {
            Debug.LogError("Tutorial guide stopped: " + reason);
            End();
        }

        private void End()
        {
            if (Finished) return;
            Finished = true;
            ShownStepId = "";
            StopStepRoutine();
            if (rewardRoutine != null) StopCoroutine(rewardRoutine);
            rewardRoutine = null;
            if (runner != null)
            {
                runner.StepEntered -= OnStepEntered;
                runner.Completed -= End;
                if (!runner.IsCompleted) runner.Abort();
            }
            if (manager != null)
            {
                manager.TutorialBattleStarted -= OnBattleStarted;
                manager.TutorialRewardOpened -= OnRewardOpened;
                manager.TutorialMapShown -= OnMapShown;
                manager.TutorialEventShown -= OnEventShown;
                manager.TutorialShopShown -= OnShopShown;
            }
            UnbindBattle();
            UnbindMap();
            UnbindEvent();
            UnbindShop();
            shownStep = null;
            if (reward != null) reward.Interacted -= OnRewardInteracted;
            reward = null;
            if (overlay != null)
            {
                overlay.TapAdvanced -= OnTap;
                overlay.Hide();
            }
            RestoreTime();
        }

        private void UnbindBattle()
        {
            if (ui != null) ui.SkillRequested -= OnSkillRequested;
            if (hero != null) hero.StaminaChanged -= OnStaminaChanged;
            ui = null;
            hero = null;
        }

        private void StopStepRoutine()
        {
            if (stepRoutine != null) StopCoroutine(stepRoutine);
            stepRoutine = null;
        }

        private void OnDisable() => End();

        private void OnDestroy() => End();
    }
}
