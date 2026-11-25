using System;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    public sealed class GameManager : MonoBehaviour
    {
        public const string Lobby = "RunTest";
        public const string Arena = "Battle";
        public const string MapScene = "StageSystem_Test";
        public const string ShopScene = "RunShop";
        public const string EventScene = "RunEvent";
        public const string ShopTestScene = "RunShopTest";
        public const string EventTestScene = "RunEventTest";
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
        public bool CanChangeStatLevels => !Busy && progress?.Current?.IsActive == true &&
            progress.Current.Phase is RunPhase.Shop or RunPhase.Event;
        public CharacterStatLevels MaxRunStatLevels => runCatalog.GetMaxCharacterStatLevels();
        public StatLevelChangeResult? LastStatLevelChange { get; private set; }
        public string RunLoadMessage { get; private set; }

        public event Action<RunContentTicket> ShopEntryRequested;
        public event Action<RunContentTicket> EventEntryRequested;
        public event Action<RunData> RunStatsChanged;
        public event Action LobbyChanged;

        private RunData legacyRun;
        private BattleManager legacyBattle;
        private SkillCatalog legacySkillCatalog;
        private RunProgress progress;
        private CombatantCatalog runCatalog;
        private Func<string, CharacterStatLevels, CharacterData> loadRunCharacter;
        private RunSaveStore store;
        private RunCheckpoint available;
        private Func<StageSaveData> prepareStage;
        private Func<StageSaveData, StageStartSelection> restoreStage;
        private RunPrototypePanel panelPrefab;
        private RunPrototypePanel overlay;
        private Action retryWork;
        private string requestedScene;
        private Scene runScene;
        private object battleAttempt;
        private RunContentTicket? contentAttempt;
        private bool useTestContentScenes;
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
            contentAttempt = null;
            if (Instance == this) Instance = null;
        }

        public void ConfigureRun(CombatantCatalog catalog, Func<StageSaveData> prepare,
            Func<StageSaveData, StageStartSelection> restore, RunPrototypePanel prototypePanel,
            bool useTestContentScenes = false)
        {
            runCatalog = catalog;
            loadRunCharacter = (id, levels) => catalog.LoadCharacter(id, levels);
            prepareStage = prepare;
            restoreStage = restore;
            panelPrefab = prototypePanel;
            this.useTestContentScenes = useTestContentScenes;
            store = new RunSaveStore(restoreStage, loadRunCharacter);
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
            }
            catch (UnsupportedRunSaveVersionException error)
            {
                available = null;
                lobbyLoadFailed = false;
                RunLoadMessage = $"지원하지 않는 런 저장 버전({error.Version})입니다. 새 런을 시작하세요.";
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

        private RunProgress NewProgress() => new(store.Save, restoreStage, upper => UnityEngine.Random.Range(0, upper),
            runCatalog.GetMaxCharacterStatLevels, loadRunCharacter);

        public void StartFullRun(BattleCharacterData hero, CharacterSkillLoadout loadout)
        {
            if (!CanStartFullRun) return;
            var (theme, regions) = RunStageRules.ChooseTheme(upper => UnityEngine.Random.Range(0, upper));
            void StartPrepared()
            {
                var id = runCatalog.FindCharacter(hero).Id;
                var levels = runCatalog.GetInitialCharacterStatLevels(id);
                var skills = Array.ConvertAll(loadout.ResolveSkills(), skill => skill.Id);
                var started = NewProgress();
                try
                {
                    if (!started.Start(id, levels, skills, prepareStage, theme, regions)) return;
                }
                finally
                {
                    if (started.Current != null || started.NeedsSave)
                    {
                        legacyRun = null;
                        progress = started;
                        LastStatLevelChange = null;
                    }
                }
                available = progress.Saved;
                RouteCurrent();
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
            if (progress?.Current?.RunId != checkpoint.runId) LastStatLevelChange = null;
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

        public void CompleteShop(RunContentTicket ticket) => CompleteContent(RunPhase.Shop, ticket);
        public void CompleteEvent(RunContentTicket ticket) => CompleteContent(RunPhase.Event, ticket);

        private void CompleteContent(RunPhase phase, RunContentTicket ticket)
        {
            if (contentAttempt.HasValue && contentAttempt.Value.Equals(ticket)) Complete(phase, ticket);
        }

        private void Complete(RunPhase phase, RunContentTicket ticket) => Change(() => progress.Complete(phase, ticket));

        public StatLevelChangeResult ChangeStatLevel(CharacterStat stat, int delta)
        {
            if (progress == null)
                return new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.NoActiveRun);
            if (Busy && !progress.NeedsSave)
                return new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.RunBusy,
                    progress.Current?.StatLevels.GetLevel(stat));

            var result = progress.ChangeStatLevel(stat, delta);
            if (result.Status != StatLevelChangeStatus.SavePending || LastStatLevelChange?.Status != StatLevelChangeStatus.SaveFailed)
                LastStatLevelChange = result;
            if (result.Status == StatLevelChangeStatus.Applied)
            {
                available = progress.Saved;
                RunStatsChanged?.Invoke(progress.Current);
            }
            else if (result.Status == StatLevelChangeStatus.SaveFailed)
                ShowFailure(result.Error);
            return result;
        }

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
                    var previous = progress.Current;
                    if (!progress.Retry()) return;
                    retryWork = null;
                    available = progress.Saved;
                    if (previous != null && !previous.StatLevels.Equals(progress.Current.StatLevels))
                    {
                        if (LastStatLevelChange is { Status: StatLevelChangeStatus.SaveFailed } failed)
                            LastStatLevelChange = new StatLevelChangeResult(failed.Stat, failed.RequestedDelta,
                                StatLevelChangeStatus.Applied, failed.PreviousLevel, progress.Current.StatLevels.GetLevel(failed.Stat));
                        RunStatsChanged?.Invoke(progress.Current);
                    }
                    else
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
                RunPhase.Shop => useTestContentScenes ? ShopTestScene : ShopScene,
                RunPhase.Event => useTestContentScenes ? EventTestScene : EventScene,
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
            contentAttempt = null;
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
                    initializer.InitializeRunTest(legacyRun, legacySkillCatalog, HandleLegacyResult);
                    legacyBattle = initializer.Manager;
                }
                else if (legacyRun == null && progress?.Current != null &&
                    scene.name is Arena or ShopScene or EventScene or ShopTestScene or EventTestScene or Intermission)
                    ShowRunScreen(scene);
            }
            catch (Exception error)
            {
                requestedScene = scene.name;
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
                    FindBattle(scene).InitializeRun(progress.BattleStart(), (result, retry) =>
                        attempt == battleAttempt && HandleBattleResult(result, retry));
                    break;
                case RunPhase.Reward:
                    Panel().ShowNext(() => Complete(RunPhase.Reward, ticket));
                    break;
                case RunPhase.Shop:
                    ShowContentScreen(scene, ticket, ShopEntryRequested, CompleteShop);
                    break;
                case RunPhase.Event:
                    ShowContentScreen(scene, ticket, EventEntryRequested, CompleteEvent);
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

        private void ShowContentScreen(Scene scene, RunContentTicket ticket, Action<RunContentTicket> enter,
            Action<RunContentTicket> complete)
        {
            contentAttempt = ticket;
            if (scene.name is ShopTestScene or EventTestScene)
            {
                var panel = ScenePanel(scene);
                if (enter == null)
                {
                    panel.ShowNext(() => complete(ticket));
                    panel.ShowStatTest(this);
                }
                else
                    panel.gameObject.SetActive(false);
            }
            enter?.Invoke(ticket);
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
            var id = catalog.FindCharacter(hero).Id;
            var levels = catalog.GetInitialCharacterStatLevels(id);
            var stats = catalog.LoadCharacter(id, levels);
            legacyRun = new RunData(stats, levels, Array.ConvertAll(loadout.ResolveSkills(), skill => skill.Id));
            progress = null;
            LastStatLevelChange = null;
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
