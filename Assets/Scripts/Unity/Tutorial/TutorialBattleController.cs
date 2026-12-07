using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 튜토리얼 전투를 시작하고 전투·오버레이·보상 화면의 신호를 TutorialRunner로 전달합니다.
    /// 튜토리얼 동안 Time.timeScale을 바꾸는 주체는 이 컴포넌트 하나이며, 종료·실패·비활성화·파괴 때 원래 값으로 되돌립니다.
    /// 대기와 시간 제한은 모두 비스케일 시간입니다(고블린 발사 지연 포함: 3단계는 timeScale 1이라 결과는 같습니다).
    /// </summary>
    public sealed class TutorialBattleController : MonoBehaviour
    {
        private const float TargetTimeoutSec = 1f;
        private const int RewardSortingOrder = 140;
        private const string StaminaTargetId = "player_stamina";

        // 단계 대상이 준비되기 전까지 화면 전체 입력만 막는 보이지 않는 단계입니다(대사·강조·터치 진행 없음).
        private static readonly TutorialStep InputBlocker = new("input_blocker", 0, "", "", "", TutorialTimeMode.Keep, "",
            new[] { new TutorialRequirement(TutorialSignalKind.BattleWon, "") }, TutorialEntryAction.None, 0f);

        private BattleSessionInitializer session;
        private RewardCatalog rewards;
        private TutorialBattleConfig config;
        private UIManager ui;
        private Combatant hero;
        private string heroId;
        private float slot2StaminaCost;
        private Action<BattleManager, bool, float> resultHandler;
        private CombatantResourceUI heroPanel;
        private string previousStaminaTargetId;
        private bool staminaTargetSet;
        private bool createdSession;

        private TutorialOverlay overlay;
        private GameObject rewardRoot;
        private TutorialRewardPopup rewardPopup;
        private GameObject createdEventSystem;
        private Coroutine stepRoutine;

        private bool paused;
        private float savedTimeScale = 1f;
        private bool subscribed;
        private bool finished;
        private string startFailure;

        public TutorialRunner Runner { get; private set; }
        public TutorialOverlay Overlay => overlay;
        /// <summary>보상 화면을 연 뒤의 디스크에 쓰지 않는 세션입니다. 그 전에는 null입니다.</summary>
        public RewardSession RewardSession { get; private set; }
        /// <summary>오버레이가 마지막으로 표시한 단계 ID입니다. 대상을 찾는 동안에는 이전 값을 유지합니다.</summary>
        public string ShownStepId { get; private set; }

        public event Action Completed;
        public event Action<string> Failed;

        /// <summary>
        /// 새 GameObject에 컨트롤러를 붙이고 시작합니다. 검증과 전투 세션 생성은 즉시(BattleSessionInitializer.Start 전) 하고,
        /// 첫 단계와 실패 알림은 한 프레임 뒤에 시작해 호출자가 이벤트를 구독할 수 있게 합니다.
        /// </summary>
        public static TutorialBattleController Begin(BattleSessionInitializer session, TutorialData data, RewardCatalog rewards)
        {
            var controller = new GameObject("TutorialBattleController").AddComponent<TutorialBattleController>();
            controller.Initialize(session, data, rewards);
            controller.StartCoroutine(controller.StartAfterOneFrame());
            return controller;
        }

        private void Initialize(BattleSessionInitializer battle, TutorialData data, RewardCatalog catalog)
        {
            session = battle;
            rewards = catalog;
            try
            {
                var problem = Validate(data, out var options, out var steps);
                if (problem != null)
                {
                    startFailure = problem;
                    return;
                }

                // 영웅 스태미나 영역을 직접 강조 대상으로 등록합니다(호출자가 따로 등록할 필요 없음). 종료 때 원래 ID로 되돌립니다.
                previousStaminaTargetId = heroPanel.TargetId;
                staminaTargetSet = true;
                heroPanel.SetTargetId(StaminaTargetId);

                resultHandler = OnBattleResult;
                session.InitializeTutorial(options, resultHandler);
                createdSession = true;
                ui = session.BattleUI;
                hero = session.Character.State;
                heroId = hero.Id;
                Runner = new TutorialRunner(steps);

                if (EventSystem.current == null)
                    createdEventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                var overlayObject = new GameObject("TutorialOverlay");
                overlayObject.transform.SetParent(transform, false);
                overlay = overlayObject.AddComponent<TutorialOverlay>();
                Subscribe();
            }
            catch (Exception e)
            {
                // 정지·마스크 전에 실패했습니다. 만들어진 전투 세션만 정리하고, 나머지 정리와 Failed 알림은 다음 프레임의 Finish가 합니다.
                Debug.LogException(e);
                startFailure = "Tutorial battle could not start: " + e.Message;
                // 이 호출이 만든 세션만 정리합니다. 이미 있던 전투는 건드리지 않습니다.
                if (createdSession && session.Manager != null) session.DisposePartial();
            }
        }

        private IEnumerator StartAfterOneFrame()
        {
            yield return null;
            if (finished) yield break;
            if (startFailure != null)
            {
                Finish(false, startFailure);
                yield break;
            }

            try { Runner.Start(); }
            catch (Exception e) { Fail(e); }
        }

        private string Validate(TutorialData data, out TutorialBattleOptions options, out IReadOnlyList<TutorialStep> steps)
        {
            options = null;
            steps = null;
            if (session == null) return "Tutorial battle requires a BattleSessionInitializer.";
            if (session.Manager != null)
                return "A battle is already running on this BattleSessionInitializer. Begin the tutorial before " +
                    "BattleSessionInitializer.Start (e.g. from sceneLoaded) or end the existing battle first.";
            heroPanel = session.BattleUI != null ? session.BattleUI.CharacterResources : null;
            if (heroPanel == null) return "Battle scene has no UIManager with a hero CombatantResourceUI.";
            if (data == null) return "Tutorial battle requires TutorialData.";
            if (rewards == null) return "Tutorial battle requires a RewardCatalog.";
            config = data.Battle;
            if (config == null) return "TutorialData has no battle config.";
            var skills = rewards.startingLoadout != null ? rewards.startingLoadout.Catalog : null;
            if (skills == null || rewards.projectiles == null)
                return "RewardCatalog needs a starting loadout skill catalog and a projectile catalog.";
            if (!(config.MonsterMaxHp > 0)) return $"monster_max_hp must be positive: {config.MonsterMaxHp}.";
            if (!(config.CharacterMaxHp > 0)) return $"character_max_hp must be positive: {config.CharacterMaxHp}.";
            if (!(config.CharacterMaxStamina > 0))
                return $"character_max_stamina must be positive: {config.CharacterMaxStamina}.";
            if (!(config.CharacterStaminaRecoveryPerSec >= 0f && float.IsFinite(config.CharacterStaminaRecoveryPerSec)))
                return $"character_stamina_recovery_per_sec is invalid: {config.CharacterStaminaRecoveryPerSec}.";
            if (!(config.Slot1CooldownSec >= 0f && float.IsFinite(config.Slot1CooldownSec)))
                return $"slot_1_cooldown_sec is invalid: {config.Slot1CooldownSec}.";
            if (config.SlotCount < 2) return $"slot_count must be at least 2: {config.SlotCount}.";

            if (!TryFindSkill(skills, config.Slot1SkillId, "slot_1_skill_id", out var slot1, out var problem) ||
                !TryFindSkill(skills, config.Slot2SkillId, "slot_2_skill_id", out var slot2, out problem) ||
                !TryFindSkill(skills, config.RewardSkillId, "reward_skill_id", out _, out problem))
                return problem;

            var catalog = session.Catalog;
            if (catalog == null) return "Battle scene has no CombatantCatalog.";
            try
            {
                catalog.FindCharacter(config.CharacterId);
                var monster = catalog.LoadMonster(config.MonsterId, config.MonsterLevel);
                if (catalog.MonsterPatterns == null) return "CombatantCatalog has no MonsterPatternCatalog.";
                var hasMonsterSkill = false;
                foreach (var entry in catalog.MonsterPatterns.ResolveSkills(catalog.MonsterPatterns.Find(monster)).Values)
                    if (entry.Skill.Id == config.MonsterSkillId) hasMonsterSkill = true;
                if (!hasMonsterSkill)
                    return $"monster_skill_id '{config.MonsterSkillId}' is not in the pattern of '{config.MonsterId}'.";
                steps = data.CreateSteps();
            }
            catch (Exception e)
            {
                return e.Message;
            }
            if (steps.Count == 0) return "TutorialData has no steps.";

            slot2StaminaCost = slot2.StaminaCost;
            // 슬롯 1은 쿨타임만 바꾼 복제 정의입니다. 원본 카탈로그 값은 바꾸지 않습니다.
            var shortSlot1 = new SkillDefinition(slot1.Id, slot1.DisplayName, slot1.AttackPower, slot1.InitialDurability,
                slot1.LaneId, config.Slot1CooldownSec, slot1.StaminaCost, slot1.ProjectileId)
            {
                ArrivalTimeOverride = slot1.ArrivalTimeOverride
            };
            options = new TutorialBattleOptions
            {
                Hero = new CharacterData(config.CharacterId, config.CharacterMaxHp, config.CharacterMaxHp,
                    config.CharacterMaxStamina, config.CharacterStaminaRecoveryPerSec),
                MonsterId = config.MonsterId,
                MonsterLevel = config.MonsterLevel,
                MonsterMaxHp = config.MonsterMaxHp,
                Loadout = new[] { shortSlot1, slot2 },
                DisplaySlotCount = config.SlotCount,
                Projectiles = rewards.projectiles
            };
            return null;
        }

        private bool TryFindSkill(SkillCatalog skills, string id, string column, out SkillDefinition skill, out string problem)
        {
            problem = null;
            if (!skills.TryGetSkill(id, out skill))
            {
                problem = $"{column} '{id}' is not in the skill catalog.";
                return false;
            }
            if (!rewards.projectiles.TryGetProjectile(skill.ProjectileId, out _))
            {
                problem = $"{column} '{id}' has no projectile '{skill.ProjectileId}'.";
                return false;
            }
            return true;
        }

        private void Subscribe()
        {
            subscribed = true;
            Runner.StepEntered += OnStepEntered;
            Runner.Completed += OnRunnerCompleted;
            overlay.TapAdvanced += OnTap;
            if (ui != null) ui.SkillRequested += OnSkillRequested;
            session.Events.ProjectileHit += OnProjectileHit;
            hero.StaminaChanged += OnStaminaChanged;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;
            Runner.StepEntered -= OnStepEntered;
            Runner.Completed -= OnRunnerCompleted;
            if (overlay != null) overlay.TapAdvanced -= OnTap;
            if (ui != null) ui.SkillRequested -= OnSkillRequested;
            if (session != null)
            {
                session.Events.ProjectileHit -= OnProjectileHit;
                if (session.Manager != null) session.Manager.Result -= resultHandler;
            }
            if (hero != null) hero.StaminaChanged -= OnStaminaChanged;
            if (rewardPopup != null) rewardPopup.Interacted -= OnRewardInteracted;
        }

        // ---- 단계 진입 ----

        private void OnStepEntered(TutorialStep step)
        {
            try
            {
                StopStepRoutine();
                ApplyTime(step.Time);
                // 대상이 준비될 때까지 이전 구멍이 남지 않도록 화면 전체 입력을 먼저 막습니다.
                overlay.Show(InputBlocker, null);
                stepRoutine = StartCoroutine(EnterStep(step));
                if (RequiresStaminaReady(step)) CheckStamina();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private IEnumerator EnterStep(TutorialStep step)
        {
            if (step.ActionDelaySec > 0f) yield return new WaitForSecondsRealtime(step.ActionDelaySec);
            if (!RunEntryAction(step)) yield break;

            RectTransform target = null;
            if (!string.IsNullOrEmpty(step.TargetId))
            {
                var waited = 0f;
                while (!TutorialTargets.TryGet(step.TargetId, out target))
                {
                    if (waited >= TargetTimeoutSec)
                    {
                        stepRoutine = null;
                        Finish(false, $"Tutorial target '{step.TargetId}' for step '{step.Id}' was not found.");
                        yield break;
                    }
                    yield return null;
                    waited += Time.unscaledDeltaTime;
                }
            }

            stepRoutine = null;
            try
            {
                overlay.Show(step, target);
                ShownStepId = step.Id;
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private bool RunEntryAction(TutorialStep step)
        {
            try
            {
                switch (step.Action)
                {
                    case TutorialEntryAction.FireEnemy:
                        var manager = session.Manager;
                        if (manager == null || !manager.TryFireMonsterSkill(config.MonsterSkillId))
                        {
                            // 지시한 고블린 발사가 실패하면 피격 조건을 영원히 기다리게 되므로 안내를 종료합니다.
                            stepRoutine = null;
                            Finish(false, $"Tutorial step '{step.Id}': monster skill '{config.MonsterSkillId}' could not fire.");
                            return false;
                        }
                        break;
                    case TutorialEntryAction.ShowReward:
                        ShowReward();
                        break;
                }
                return true;
            }
            catch (Exception e)
            {
                stepRoutine = null;
                Fail(e);
                return false;
            }
        }

        private void ShowReward()
        {
            if (rewardRoot != null) return;
            RewardSession = TutorialRewardPopup.CreateSession(rewards, config.RewardSkillId, config.Slot1SkillId,
                config.Slot2SkillId);

            rewardRoot = new GameObject("Tutorial Reward", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            rewardRoot.transform.SetParent(transform, false);
            var canvas = rewardRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = RewardSortingOrder;
            var scaler = rewardRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // 일반 보상 화면(GameManager.ShowReward)과 같은 배치 기준입니다.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var backdrop = new GameObject("Reward overlay", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)backdrop.transform;
            rect.SetParent(rewardRoot.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
            rewardPopup = backdrop.AddComponent<TutorialRewardPopup>();
            rewardPopup.Interacted += OnRewardInteracted;
            rewardPopup.Open(RewardSession, rewards, null);
        }

        private void ApplyTime(TutorialTimeMode mode)
        {
            switch (mode)
            {
                case TutorialTimeMode.Pause:
                    if (!paused)
                    {
                        savedTimeScale = Time.timeScale;
                        paused = true;
                    }
                    Time.timeScale = 0f;
                    break;
                case TutorialTimeMode.Run:
                    Time.timeScale = paused ? savedTimeScale : 1f;
                    paused = false;
                    break;
            }
        }

        private void RestoreTime()
        {
            if (!paused) return;
            Time.timeScale = savedTimeScale;
            paused = false;
        }

        // ---- 신호 ----

        private void OnTap() => Notify(TutorialSignalKind.Tap, "");

        private void OnSkillRequested(int slotId, SkillUseResult result)
        {
            // 실패하면 단계를 유지합니다(스펙 9장).
            if (result == SkillUseResult.Success) Notify(TutorialSignalKind.SkillUsed, SlotArg(slotId));
        }

        private void OnProjectileHit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill,
            int power, Vector2 point)
        {
            if (target != null && target.UnitId == heroId) Notify(TutorialSignalKind.EnemyHit, "");
        }

        private void OnStaminaChanged(Combatant state) => CheckStamina();

        private void CheckStamina()
        {
            if (finished || hero == null || Runner?.Current == null || !RequiresStaminaReady(Runner.Current)) return;
            // 다음 안내 스킬(슬롯 2)을 쓸 수 있을 만큼이면 충분합니다(배포 데이터에서는 15).
            if (hero.CurrentStamina >= slot2StaminaCost) Notify(TutorialSignalKind.StaminaReady, "");
        }

        private void OnBattleResult(BattleManager manager, bool victory, float hp)
        {
            if (victory) Notify(TutorialSignalKind.BattleWon, "");
        }

        private void OnRewardInteracted(RewardInteraction kind, int arg)
        {
            switch (kind)
            {
                case RewardInteraction.CardChosen: Notify(TutorialSignalKind.RewardCardChosen, ""); break;
                case RewardInteraction.SlotChosen: Notify(TutorialSignalKind.EquipSlotChosen, SlotArg(arg)); break;
                case RewardInteraction.EquipConfirmed: Notify(TutorialSignalKind.EquipConfirmed, ""); break;
                case RewardInteraction.Claimed: Notify(TutorialSignalKind.RewardClaimed, ""); break;
            }
        }

        // 신호 원본(스킬 UI, 투사체, 보상 화면)의 남은 처리가 끊기지 않도록 예외를 밖으로 던지지 않습니다.
        private void Notify(TutorialSignalKind kind, string arg)
        {
            if (finished || Runner == null) return;
            try
            {
                Runner.Notify(new TutorialSignal(kind, arg));
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private static bool RequiresStaminaReady(TutorialStep step)
        {
            var completion = step.Completion;
            for (var i = 0; i < completion.Count; i++)
                if (completion[i].Kind == TutorialSignalKind.StaminaReady) return true;
            return false;
        }

        private static string SlotArg(int slot) => slot.ToString(CultureInfo.InvariantCulture);

        // ---- 종료 ----

        private void OnRunnerCompleted() => Finish(true, null);

        private void Fail(Exception e)
        {
            Debug.LogException(e);
            Finish(false, e.Message);
        }

        private void Finish(bool success, string reason)
        {
            if (finished) return;
            Teardown();
            if (success) Debug.Log("Tutorial battle completed.");
            else Debug.LogError("Tutorial battle failed: " + reason);
            try
            {
                if (success) Completed?.Invoke();
                else Failed?.Invoke(reason);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            Destroy(gameObject);
        }

        /// <summary>구독·코루틴·오버레이·보상 화면을 정리하고 시간과 내비게이션 설정을 복원합니다. 여러 번 불러도 됩니다.</summary>
        private void Teardown()
        {
            if (finished) return;
            finished = true;
            StopStepRoutine();
            Unsubscribe();
            if (Runner != null && !Runner.IsCompleted) Runner.Abort();
            if (overlay != null)
            {
                overlay.Hide();
                Destroy(overlay.gameObject);
            }
            if (rewardRoot != null) Destroy(rewardRoot);
            rewardRoot = null;
            rewardPopup = null;
            if (createdEventSystem != null) Destroy(createdEventSystem);
            createdEventSystem = null;
            if (staminaTargetSet && heroPanel != null) heroPanel.SetTargetId(previousStaminaTargetId);
            staminaTargetSet = false;
            RestoreTime();
        }

        private void StopStepRoutine()
        {
            if (stepRoutine != null) StopCoroutine(stepRoutine);
            stepRoutine = null;
        }

        private void OnDisable() => Teardown();

        private void OnDestroy() => Teardown();
    }
}
