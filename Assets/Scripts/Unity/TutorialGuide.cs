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
        {
            "map_1", "battle_1", "reward_1", "equip_1", "map_2", "event_1", "map_3", "shop_weapon", "equip_2", "shop_stat",
            "map_4", "battle_2"
        };

        private const float TargetTimeoutSec = 10f;
        // 적 투사체가 중앙에 오거나 지시한 무기가 명중하기를 기다리는 최대 게임 시간입니다. 넘으면 안내를 끝냅니다.
        private const float ShotTimeoutSec = 6f;
        private const string StaminaTargetId = "player_stamina";
        private const string ProjectileTargetId = "enemy_projectile";
        private const float MinProjectileMarker = 140f;
        private const int LaneSamples = 40;
        private const int FirstBattleNode = 1;
        private const int FinalBattleNode = 4;
        // 지시한 상단 무기가 있는 칸입니다(player_hit:3).
        private const int CounterSlot = 3;

        // 대상이 준비될 때까지 입력만 막는 보이지 않는 단계입니다.
        private static readonly TutorialStep Blocker = new("input_blocker", 0, "", "", "", TutorialTimeMode.Keep, "",
            new[] { new TutorialRequirement(TutorialSignalKind.Tap, "") }, TutorialEntryAction.None, 0f);

        private GameManager manager;
        private TutorialRunData data;
        private TutorialRunner runner;
        private TutorialOverlay overlay;
        private UIManager ui;
        private Combatant hero;
        private BattleSessionInitializer battle;
        // 날아오는 적 투사체와, 그 화면 위치를 따라다니는 강조용 영역입니다.
        private BattleProjectile enemyShot;
        private SpriteRenderer enemyShotView;
        private Camera battleCamera;
        private RectTransform shotMarker;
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
            // run 단계의 지연은 시간을 재개한 뒤의 게임 시간이고(적 발사 0.5초), 그 밖의 지연 동안에는
            // 화면을 멈추지 않아 직전 연출(예: 사망 동작)이 이어집니다.
            var resumeFirst = step.Time == TutorialTimeMode.Run;
            if (step.ActionDelaySec > 0f && !resumeFirst) yield return new WaitForSecondsRealtime(step.ActionDelaySec);
            // 지도·이벤트처럼 시간이 의미 없는 화면의 pause는 입력 안내 상태일 뿐이므로 시간을 멈추지 않습니다.
            if (UsesTime(step.SectionId)) ApplyTime(step.Time);
            else RestoreTime();
            if (step.ActionDelaySec > 0f && resumeFirst) yield return new WaitForSeconds(step.ActionDelaySec);

            if (step.Action == TutorialEntryAction.MonsterAi)
            {
                // 자유 전투: 마스크를 치우고 몬스터 AI를 켭니다. 승리 신호만 기다립니다.
                overlay.Hide();
                SetMonsterAi(true);
                ShownStepId = step.Id;
                stepRoutine = null;
                yield break;
            }
            if (step.Action == TutorialEntryAction.FireEnemy && !FireEnemy(step.ActionArg))
            {
                stepRoutine = null;
                Fail($"monster skill '{step.ActionArg}' for step '{step.Id}' could not fire.");
                yield break;
            }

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

            ShowStep(step, target);
            if (Finished) yield break;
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
                if (requirement.Kind == TutorialSignalKind.EnemyShotMidway)
                {
                    for (var flown = 0f; enemyShot != null && flown < ShotTimeoutSec; flown += Time.deltaTime)
                    {
                        if (enemyShot.ElapsedTime >= enemyShot.ArrivalTime * 0.5f)
                        {
                            stepRoutine = null;
                            Notify(TutorialSignalKind.EnemyShotMidway, "");
                            yield break;
                        }
                        yield return null;
                    }
                    stepRoutine = null;
                    Fail("the enemy projectile never reached the middle of the screen.");
                    yield break;
                }
                if (requirement.Kind == TutorialSignalKind.PlayerHit)
                {
                    yield return new WaitForSeconds(ShotTimeoutSec);
                    stepRoutine = null;
                    Fail("the counter attack never hit the monster.");
                    yield break;
                }
            }
            stepRoutine = null;
            CheckStamina();
        }

        private void ShowStep(TutorialStep step, RectTransform target)
        {
            overlay.Show(step, target);
            if (step.Action != TutorialEntryAction.ShowImage) return;
            var paths = EnemyLanePaths();
            if (paths != null) overlay.ShowLanes(paths);
            else Fail($"the lane preview for step '{step.Id}' could not be drawn.");
        }

        // ---- 전투 2 ----

        // 몬스터가 던지는 실제 궤적(상단·중단·하단)을 화면 좌표로 구합니다. 설명 중인 통나무가 그 위에 놓입니다.
        private Vector2[][] EnemyLanePaths()
        {
            var session = battle != null ? battle.Manager : null;
            var view = Camera.main;
            if (session == null || view == null) return null;
            var paths = new Vector2[3][];
            for (var i = 0; i < paths.Length; i++)
            {
                if (!session.TryGetLanePath(true, i + 1, out var start, out var end, out var height)) return null;
                paths[i] = new Vector2[LaneSamples + 1];
                for (var j = 0; j <= LaneSamples; j++)
                    paths[i][j] = view.WorldToScreenPoint(BattleProjectile.PathPoint(start, end, height, (float)j / LaneSamples));
            }
            return paths;
        }

        private bool FireEnemy(string skillId)
        {
            var manager = battle != null ? battle.Manager : null;
            if (manager == null || !manager.TryFireMonsterSkill(skillId)) return false;
            enemyShot = manager.LatestMonsterShot;
            if (enemyShot == null) return false;
            enemyShotView = enemyShot.GetComponentInChildren<SpriteRenderer>();
            battleCamera = Camera.main;
            if (shotMarker == null) shotMarker = CreateShotMarker();
            TrackShot();
            TutorialTargets.Register(ProjectileTargetId, shotMarker);
            return true;
        }

        // 투사체는 월드 오브젝트이므로, 화면 좌표를 그대로 쓰는(배율 없는) 캔버스에 같은 위치의 빈 영역을 둡니다.
        private RectTransform CreateShotMarker()
        {
            var canvas = new GameObject("Tutorial Shot Marker", typeof(RectTransform), typeof(Canvas));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var rect = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            return rect;
        }

        private void TrackShot()
        {
            if (shotMarker == null) return;
            // 투사체가 사라지면 강조 영역도 숨겨 대사창이 빈자리를 피하지 않게 합니다.
            var flying = enemyShot != null && enemyShotView != null && battleCamera != null && enemyShotView.enabled &&
                         enemyShot.CurrentDurability > 0;
            if (shotMarker.gameObject.activeSelf != flying) shotMarker.gameObject.SetActive(flying);
            if (!flying) return;
            var bounds = enemyShotView.bounds;
            Vector2 min = battleCamera.WorldToScreenPoint(bounds.min);
            Vector2 max = battleCamera.WorldToScreenPoint(bounds.max);
            var minimum = MinProjectileMarker * Screen.height / 1080f;
            shotMarker.position = (min + max) * 0.5f;
            shotMarker.sizeDelta = Vector2.Max(max - min, new Vector2(minimum, minimum));
        }

        private void SetMonsterAi(bool enabled)
        {
            if (battle != null && battle.Manager != null) battle.Manager.SetMonsterAiEnabled(enabled);
        }

        private void OnProjectileHit(BattleProjectile shot, CombatantView owner, CombatantView target, SkillDefinition skill,
            int power, Vector2 point)
        {
            if (battle == null || battle.Manager == null || owner != battle.Manager.Character) return;
            if (skill.Id == manager.ShopLoadout.At(CounterSlot - 1)) Notify(TutorialSignalKind.PlayerHit, Number(CounterSlot));
        }

        // 해상도 변경 등으로 화면이 다시 그려지면 새 대상을 다시 강조합니다. 끝내 없으면 마스크에 갇히지 않게 안내를 끝냅니다.
        private void Update()
        {
            if (Finished) return;
            TrackShot();
            if (shownStep == null || string.IsNullOrEmpty(shownStep.TargetId)) return;
            if (shownTarget != null && shownTarget.gameObject.activeInHierarchy)
            {
                lostSec = 0f;
                return;
            }
            if (TutorialTargets.TryGet(shownStep.TargetId, out var again) && again.gameObject.activeInHierarchy)
            {
                shownTarget = again;
                ShowStep(shownStep, again);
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
            if (section.StartsWith("battle_", StringComparison.Ordinal)) return battle != null && battle.Manager != null;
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

        private void OnBattleStarted(BattleSessionInitializer started, int node)
        {
            if (Finished || (node != FirstBattleNode && node != FinalBattleNode)) return;
            try
            {
                UnbindBattle();
                battle = started;
                // 안내하는 동안 고블린은 스스로 공격하지 않습니다.
                SetMonsterAi(false);
                ui = battle.BattleUI;
                hero = battle.Character.State;
                ui.CharacterResources.SetTargetId(StaminaTargetId);
                ui.SkillRequested += OnSkillRequested;
                hero.StaminaChanged += OnStaminaChanged;
                battle.Events.ProjectileHit += OnProjectileHit;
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
            if (!Finished && runner.Current != null && runner.Current.SectionId is "map_1" or "map_4" or "battle_1" or "battle_2")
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
            // 안내를 끝낸 전투는 일반 전투처럼 이어져야 합니다. 첫 전투도 공격하지 않는 채로 남기지 않습니다.
            SetMonsterAi(true);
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
            if (battle != null) battle.Events.ProjectileHit -= OnProjectileHit;
            ui = null;
            hero = null;
            battle = null;
            enemyShot = null;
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
