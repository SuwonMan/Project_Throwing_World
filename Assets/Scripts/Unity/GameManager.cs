using System;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class GameManager : MonoBehaviour
    {
        public const string Lobby = "RunTest";
        public const string Arena = "Battle";
        public const string MapScene = "StageSystem_Test";
        public const string ShopScene = "RunShopTest";
        public const string EventScene = "RunEventTest";
        public const string RewardScene = "RunRewardTest";
        public const string Intermission = "RunIntermission";
        public const string Main = "RunMain";

        public static GameManager Instance { get; private set; }
        public RunData CurrentRun => legacyRun ?? progress?.Current;
        public bool CanEnter => !Busy && legacyBattle == null && legacyRun?.IsActive == true;
        public bool CanStart => !Busy && legacyBattle == null;
        public bool CanResume => !Busy && !lobbyLoadFailed && available != null && available.phase != RunPhase.Main;
        public bool CanAbandon => CanResume && available.outcome == RunOutcome.None;
        public bool CanStartFullRun => CanStart && !lobbyLoadFailed &&
            (available == null || available.phase == RunPhase.Main) && prepareStage != null;
        public bool CanRetryRunLoad => CanStart && lobbyLoadFailed;
        public string RunLoadMessage { get; private set; }

        public event Action<RunContentTicket> EventEntryRequested;
        public event Action LobbyChanged;

        private RunData legacyRun;
        private BattleManager legacyBattle;
        private SkillCatalog legacySkillCatalog;
        private RunProgress progress;
        private RunSaveStore store;
        private RunCheckpoint available;
        private Func<StageSaveData> prepareStage;
        private Func<StageSaveData, StageStartSelection> restoreStage;
        private RunPrototypePanel panelPrefab;
        private RunPrototypePanel overlay;
        private RewardCatalog rewardCatalog;
        private RunRewardPopup rewardPopup;
        private Action retryWork;
        private string requestedScene;
        private Scene runScene;
        private object battleAttempt;
        private RunContentTicket? eventAttempt;
        private bool transitioning;
        private bool lobbyLoadFailed;
        private bool Busy => transitioning || requestedScene != null || retryWork != null || progress?.NeedsSave == true;

        private void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (legacyBattle != null) legacyBattle.Result -= HandleLegacyResult;
            battleAttempt = null;
            eventAttempt = null;
            if (Instance == this) Instance = null;
        }

        public void ConfigureRun(Func<StageSaveData> prepare, Func<StageSaveData, StageStartSelection> restore,
            RunPrototypePanel prototypePanel, RewardCatalog rewards)
        {
            prepareStage = prepare;
            restoreStage = restore;
            panelPrefab = prototypePanel;
            rewardCatalog = rewards;
            store = new RunSaveStore(restoreStage);
            ReadAvailable();
        }

        public void RetryRunLoad()
        {
            if (CanRetryRunLoad) ReadAvailable();
        }

        private void ReadAvailable()
        {
            try
            {
                available = store.LoadLatest(out bool quarantined);
                lobbyLoadFailed = false;
                RunLoadMessage = quarantined ? "손상된 런 저장 파일을 격리했습니다." : null;
                if (available != null && available.outcome == RunOutcome.None && available.RewardSnapshot().RequiresNewRun())
                {
                    available = null;
                    RunLoadMessage = RewardRun.RestartMessage;
                }
            }
            catch (Exception error)
            {
                available = null;
                lobbyLoadFailed = true;
                RunLoadMessage = "런 저장을 읽지 못했습니다. 다시 읽기 버튼을 눌러 재시도하세요.";
                Debug.LogWarning("런 저장 읽기 오류: " + error.Message, this);
            }
            LobbyChanged?.Invoke();
        }

        private RunProgress NewProgress() => new(store.Save, restoreStage, upper => UnityEngine.Random.Range(0, upper));

        public void StartFullRun(CombatantCatalog catalog, CharacterSkillLoadout loadout, int subSlots = RunSkillData.DefaultSubSlots)
        {
            if (!CanStartFullRun) return;
            var (theme, regions) = RunStageRules.ChooseTheme(upper => UnityEngine.Random.Range(0, upper));
            void StartPrepared()
            {
                var character = catalog.LoadCharacter(catalog.FindCharacter("pc_hero"), 1, null);
                RewardCatalog.ValidateDropSkills(rewardCatalog.startingLoadout, rewardCatalog.projectiles, rewardCatalog.entries, rewardCatalog.weapons);
                var skills = rewardCatalog.NewRunWeapons();
                var stage = prepareStage();
                legacyRun = null;
                progress = NewProgress();
                Change(() => progress.Start(character, 1, skills, stage, theme, regions, subSlots));
            }
            Execute(StartPrepared, StartPrepared);
        }

        public void ResumeFullRun()
        {
            if (!CanResume) return;
            var checkpoint = available;
            Execute(() =>
            {
                Restore(checkpoint);
                RouteCurrent();
            }, ResumeFullRun);
        }

        public void AskToAbandon()
        {
            if (!CanAbandon) return;
            var checkpoint = available;
            Panel().Show("런을 포기하시겠습니까?", "포기", () =>
            {
                Execute(() =>
                {
                    Restore(checkpoint);
                    Change(() => progress.Abandon(checkpoint.runId));
                }, AskToAbandon);
            }, "취소", HideOverlay);
        }

        private void Restore(RunCheckpoint checkpoint)
        {
            var restored = NewProgress();
            restored.Restore(checkpoint);
            legacyRun = null;
            progress = restored;
        }

        public StageSaveData GetStageSnapshot() =>
            JsonUtility.FromJson<StageSaveData>(JsonUtility.ToJson(progress.Saved.Stage));

        public bool TryGetRunMap(Scene scene, out StageSaveData snapshot)
        {
            snapshot = scene == runScene && scene.name == MapScene && progress?.Saved?.phase == RunPhase.Map
                ? GetStageSnapshot() : null;
            return snapshot != null;
        }

        internal bool IsRunArena(Scene scene) => scene == runScene && scene.name == Arena;

        public void EnterNode(string stageId, int row, int col, float mapScrollPosition = 0f) =>
            Change(() => progress.Enter(stageId, row, col, mapScrollPosition));

        public void CompleteEvent(RunContentTicket ticket)
        {
            if (eventAttempt.HasValue && eventAttempt.Value.Equals(ticket)) Complete(RunPhase.Event, ticket);
        }

        private void Complete(RunPhase phase, RunContentTicket ticket) => Change(() => progress.Complete(phase, ticket));

        private bool HandleBattleResult(BattleResult result, Action retry)
        {
            if (Busy || progress == null) return false;
            bool saved = false;
            Execute(() => { saved = progress.ApplyBattleResult(result); }, retry);
            if (saved)
            {
                available = progress.Saved;
                Execute(RouteCurrent, RouteCurrent);
            }
            // A verified result with a failed write is already queued by RunProgress for Retry.
            return saved || progress.NeedsSave;
        }

        private void Change(Func<bool> operation)
        {
            if (Busy || progress == null) return;
            Execute(() =>
            {
                if (!operation()) return;
                available = progress.Saved;
                RouteCurrent();
            }, () => Change(operation));
        }

        private void Execute(Action work, Action retry, bool canReturnToMain = false)
        {
            try { work(); }
            catch (Exception error)
            {
                retryWork = retry;
                ShowFailure(error, canReturnToMain);
            }
        }

        private void ShowFailure(Exception error, bool canReturnToMain = false)
        {
            Debug.LogWarning("런 진행 오류: " + error.Message, this);
            if (panelPrefab == null) return;
            canReturnToMain &= progress?.NeedsSave != true;
            Panel().Show("런 진행을 완료하지 못했습니다.\n" + error.Message, "다시 시도", Retry,
                canReturnToMain ? "메인으로" : null, canReturnToMain ? ReturnToMain : null);
        }

        public void Retry()
        {
            if (transitioning) return;
            if (overlay != null) HideOverlay();
            if (progress?.NeedsSave == true)
            {
                Execute(() =>
                {
                    if (!progress.Retry()) return;
                    retryWork = null;
                    available = progress.Saved;
                    RouteCurrent();
                }, Retry, progress.Saved?.phase == RunPhase.PreparingFloor);
                return;
            }
            if (requestedScene != null)
            {
                Load(requestedScene);
                return;
            }
            var retry = retryWork;
            retryWork = null;
            if (retry != null) Execute(retry, retry);
        }

        private void ReturnToMain()
        {
            if (progress?.NeedsSave == true) return;
            retryWork = null;
            Load(Main);
        }

        private void RouteCurrent()
        {
            var saved = progress.Saved;
            if (saved.phase == RunPhase.Reward && saved.Floor == RunStageRules.FloorCount && saved.nodeType == StageContent.Boss)
            {
                if (!progress.FinishFinalBossReward()) return;
                available = saved = progress.Saved;
            }
            if (saved.phase == RunPhase.PreparingFloor)
            {
                Execute(() =>
                {
                    if (!progress.PrepareNextFloor(prepareStage)) return;
                    available = progress.Saved;
                    RouteCurrent();
                }, RouteCurrent, true);
                return;
            }

            string scene = saved.phase switch
            {
                RunPhase.Map => MapScene,
                RunPhase.Battle or RunPhase.Reward => Arena,
                RunPhase.Shop => ShopScene,
                RunPhase.Event => EventScene,
                RunPhase.Main => Main,
                _ => Intermission
            };

            var active = SceneManager.GetActiveScene();
            if (saved.phase == RunPhase.Reward && IsRunArena(active))
            {
                ShowRunScreen(active);
                return;
            }
            Load(scene);
        }

        private void Load(string scene)
        {
            requestedScene = scene;
            runScene = default;
            battleAttempt = null;
            eventAttempt = null;
            transitioning = true;
            try
            {
                var operation = SceneManager.LoadSceneAsync(scene);
                if (operation == null) throw new InvalidOperationException("Could not load " + scene);
                operation.completed += _ =>
                {
                    if (!transitioning || requestedScene != scene) return;
                    transitioning = false;
                    ShowFailure(new InvalidOperationException("Could not activate " + scene));
                };
            }
            catch (Exception error)
            {
                transitioning = false;
                ShowFailure(error);
            }
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || scene.name != requestedScene) return;
            transitioning = false;
            requestedScene = null;
            runScene = scene;
            try
            {
                if (scene.name == Arena && legacyRun != null)
                {
                    var initializer = FindBattle(scene);
                    initializer.InitializeRunTest(legacyRun, legacySkillCatalog, HandleLegacyResult, rewardCatalog?.projectiles);
                    legacyBattle = initializer.Manager;
                }
                else if (legacyRun == null && progress?.Current != null &&
                    (scene.name == Arena || scene.name == ShopScene || scene.name == EventScene || scene.name == Intermission))
                    ShowRunScreen(scene);
            }
            catch (Exception error)
            {
                // 보상 추첨 저장만 실패했다면 이미 열린 씬에서 같은 후보를 다시 씁니다.
                if (progress?.NeedsSave != true) requestedScene = scene.name;
                ShowFailure(error);
            }
        }

        private void ShowRunScreen(Scene scene)
        {
            var run = CurrentRun;
            var ticket = run.Content;
            switch (run.Phase)
            {
                case RunPhase.Battle:
                    var attempt = battleAttempt = new object();
                    FindBattle(scene).InitializeRun(progress.BattleStart(), rewardCatalog, (result, retry) =>
                        attempt == battleAttempt && HandleBattleResult(result, retry));
                    break;
                case RunPhase.Reward:
                    ShowReward(ticket);
                    break;
                case RunPhase.Shop:
                    ScenePanel(scene).ShowNext(() => Complete(RunPhase.Shop, ticket));
                    break;
                case RunPhase.Event:
                    eventAttempt = ticket;
                    var enterEvent = EventEntryRequested;
                    var eventPanel = ScenePanel(scene);
                    if (enterEvent == null)
                        eventPanel.ShowNext(() => CompleteEvent(ticket));
                    else
                    {
                        eventPanel.gameObject.SetActive(false);
                        enterEvent(ticket);
                    }
                    break;
                case RunPhase.NextFloor:
                    string stageId = run.StageId;
                    ScenePanel(scene).Show($"{run.Floor + 1}계층으로 이동하시겠습니까?", "진입",
                        () => Change(() => progress.ConfirmNextFloor(stageId)), "메인으로", ReturnToMain);
                    break;
                case RunPhase.Ended:
                    string runId = run.RunId;
                    string message = run.Outcome switch
                    {
                        RunOutcome.Success => "런 성공",
                        RunOutcome.Defeat => "런 패배",
                        _ => "런 포기"
                    };
                    ScenePanel(scene).Show(message, "메인으로", () => Change(() => progress.Acknowledge(runId)));
                    break;
            }
        }

        // 처음 진입하면 추첨부터 저장하고, 재개할 때는 같은 후보와 선택을 다시 표시합니다.
        private void ShowReward(RunContentTicket ticket)
        {
            var owner = progress;
            var lastCheckpoint = owner.Saved;
            RewardCatalog.ValidateDropSkills(rewardCatalog.startingLoadout, rewardCatalog.projectiles, rewardCatalog.entries, rewardCatalog.weapons);
            var snapshot = lastCheckpoint.RewardSnapshot();
            var session = new RewardSession(rewardCatalog, snapshot, next =>
            {
                if (progress != owner || owner.Saved != lastCheckpoint || owner.Saved.phase != RunPhase.Reward ||
                    !owner.Saved.Ticket.Equals(ticket) || !IsRunArena(SceneManager.GetActiveScene())) return false;
                bool saved = owner.NeedsSave ? owner.Retry() : owner.SaveReward(ticket, next);
                if (saved) available = lastCheckpoint = owner.Saved;
                return saved;
            });
            if (snapshot.pending == null)
            {
                string sequence = ticket.NodeType == StageContent.Boss ? "battle_boss" : "battle_normal";
                session.Begin(ticket.NodeId, owner.Saved.Floor, sequence, snapshot.hp);
            }
            if (rewardPopup == null)
            {
                var root = new GameObject("Run Reward", typeof(RectTransform), typeof(Canvas),
                    typeof(CanvasScaler), typeof(GraphicRaycaster));
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 140;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                var backdrop = new GameObject("Reward overlay", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)backdrop.transform;
                rect.SetParent(root.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                backdrop.GetComponent<Image>().color = new Color(0, 0, 0, .65f);
                rewardPopup = backdrop.AddComponent<RunRewardPopup>();
            }
            rewardPopup.Open(session, rewardCatalog, () =>
            {
                if (!Busy && progress == owner && owner.Saved.phase != RunPhase.Reward)
                    Execute(RouteCurrent, RouteCurrent);
            });
        }

        private static RunPrototypePanel ScenePanel(Scene scene) =>
            RunPrototypePanel.Find(scene) ?? throw new InvalidOperationException($"{scene.name} needs its run panel.");

        private RunPrototypePanel Panel()
        {
            if (overlay == null)
            {
                overlay = Instantiate(panelPrefab);
                overlay.name = "Run Overlay";
            }
            return overlay;
        }

        private void HideOverlay() => overlay.gameObject.SetActive(false);

        private static BattleSessionInitializer FindBattle(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var initializer = root.GetComponentInChildren<BattleSessionInitializer>();
                if (initializer != null) return initializer;
            }
            throw new InvalidOperationException($"{scene.name} needs a battle initializer.");
        }

        // Original RunTest verification path, independent of the integrated checkpoint.
        public void StartRun(CombatantCatalog catalog, BattleCharacterData hero, CharacterSkillLoadout loadout)
        {
            if (!CanStart) return;
            var stats = catalog.LoadCharacter(catalog.FindCharacter(hero), 1, null);
            if (rewardCatalog != null) loadout = rewardCatalog.startingLoadout;
            legacyRun = new RunData(stats, 1, rewardCatalog != null ? rewardCatalog.NewRunWeapons() :
                Array.ConvertAll(loadout.ResolveSkills(), skill => skill.Id));
            progress = null;
            legacySkillCatalog = loadout.Catalog;
        }

        public void EnterBattle()
        {
            if (CanEnter) Load(Arena);
        }

        private void HandleLegacyResult(BattleManager session, bool victory, float hp)
        {
            if (legacyBattle != session || transitioning) return;
            session.Result -= HandleLegacyResult;
            legacyBattle = null;
            legacyRun.ApplyBattleResult(victory, hp);
            Load(Lobby);
        }
    }
}
