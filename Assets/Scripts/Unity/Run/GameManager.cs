using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed partial class GameManager : MonoBehaviour
    {
        public const string Lobby = "RunTest";
        public const string Arena = "Battle";
        public const string MapScene = "StageSystem_Test";
        public const string ShopScene = "RunShop";
        public const string EventScene = "RunEvent";
        public const string Intermission = "RunIntermission";
        public const string Main = "RunMain";

        public static GameManager Instance { get; private set; }
        public RunMode Mode { get; private set; }
        // CBT에는 육지 지역 데이터만 있으므로 모드와 관계없이 육지 테마로 고정합니다. 바다·하늘 데이터가 준비되면 false로 바꿉니다.
        public const bool CbtLandOnly = true;
        public bool ForceLandThemeForTesting { get; private set; }
        public bool HasRunTestTools
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return Mode == RunMode.Test;
#else
                return false;
#endif
            }
        }
        public RunData CurrentRun => legacyRun ?? progress?.Current;
        public bool CanEnter => !Busy && legacyBattle == null && legacyRun?.IsActive == true;
        public bool CanStart => !Busy && legacyBattle == null;
        public bool CanResume => !Busy && !lobbyLoadFailed && available != null && available.phase != RunPhase.Main;
        public bool CanAbandon => CanResume && available.outcome == RunOutcome.None;
        public bool CanStartFullRun => CanStart && !lobbyLoadFailed &&
            (available == null || available.phase == RunPhase.Main) && prepareStage != null;
        public bool CanRetryRunLoad => CanStart && lobbyLoadFailed;
        // 결과가 남은 런은 이어갈 수 있어도 진행 중으로 보지 않습니다.
        public bool HasRunInProgress => available != null && available.phase != RunPhase.Main &&
            available.outcome == RunOutcome.None;
        public string RunInProgressId => HasRunInProgress ? available.runId : null;
        public bool CanStartNewGame => CanStart && !lobbyLoadFailed && prepareStage != null;

        public const string RunFailureMessage = "런 진행을 완료하지 못했습니다.\n다시 시도해 주세요.";
        public const string DeleteFailureMessage = "저장을 삭제하지 못했습니다.\n다시 시도해 주세요.";
        // 메인 화면이 구독하는 동안의 실패는 메인 화면 팝업이 표시하고, 그 외에는 RunPrototypePanel이 표시합니다.
        public event Action<string> MainScreenFailed;
        public bool CanChangeStatLevels => !Busy &&
            progress?.Current is { IsActive: true, Phase: RunPhase.Shop or RunPhase.Event } run &&
            IsCurrentContent(run.Content);
        public CharacterStatLevels MaxRunStatLevels => runCatalog.GetMaxCharacterStatLevels();
        public StatLevelChangeResult? LastStatLevelChange { get; private set; }
        public string RunLoadMessage { get; private set; }

        public event Action<RunContentTicket> ShopEntryRequested;
        public event Action<RunContentTicket> EventEntryRequested;
        public event Action<RunData> RunStatsChanged;
        public event Action<RunData> RunGoldChanged;
        internal event Action<CharacterStat?> ShopPurchaseCommitted;
        public event Action LobbyChanged;

        private RunData legacyRun;
        private BattleManager legacyBattle;
        private SkillCatalog legacySkillCatalog;
        private RunProgress progress;
        private CombatantCatalog runCatalog;
        private MonsterPoolCatalog monsterPoolCatalog;
        private GoldCatalog goldCatalog;
        private RewardCatalog rewardCatalog;
        private ShopCatalog shopCatalog;
        private readonly System.Random rewardRandom = new();
        private readonly System.Random shopRandom = new();
        private Func<string, CharacterStatLevels, CharacterData> loadRunCharacter;
        private RunSaveStore store;
        private RunCheckpoint available;
        private Func<StageSaveData> prepareStage;
        private Func<StageSaveData, StageStartSelection> restoreStage;
        private RunPrototypePanel panelPrefab;
        private RunPrototypePanel overlay;
        private RunRewardPopup rewardPopup;
        private Action retryWork;
        private string requestedScene;
        private Scene runScene;
        private object battleAttempt;
        private RunContentTicket? contentAttempt;
        private Func<bool> pendingContentEntry;
        private RunScenes scenes = RunScenes.Build;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private GameObject battleTestControls;
#endif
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

        public void ConfigureRun(CombatantCatalog catalog, GoldCatalog gold, Func<StageSaveData> prepare,
            Func<StageSaveData, StageStartSelection> restore, RunPrototypePanel prototypePanel,
            RunMode mode = RunMode.Build, bool forceLandThemeForTesting = false)
        {
            if (Mode != mode) ClearRunReferences();
            Mode = mode;
            ForceLandThemeForTesting = mode == RunMode.Test && forceLandThemeForTesting;
            scenes = mode == RunMode.Test ? RunScenes.Test : RunScenes.Build;
            runCatalog = catalog;
            goldCatalog = gold;
            loadRunCharacter = catalog.LoadRunCharacter;
            prepareStage = prepare;
            restoreStage = restore;
            panelPrefab = prototypePanel;
            ReadAvailable();
        }

        private void ClearRunReferences()
        {
            if (legacyBattle != null) legacyBattle.Result -= HandleLegacyResult;
            legacyBattle = null;
            legacyRun = null;
            progress = null;
            tutorial = null;
            available = null;
            LastStatLevelChange = null;
            contentAttempt = null;
            battleAttempt = null;
            pendingContentEntry = null;
            retryWork = null;
        }

        public void RetryRunLoad()
        {
            if (CanRetryRunLoad) ReadAvailable();
        }

        private void ReadAvailable()
        {
            rewardCatalog = RewardCatalog.Load();
            shopCatalog = ShopCatalog.Load();
            if (goldCatalog == null || rewardCatalog == null || shopCatalog == null)
            {
                available = null;
                lobbyLoadFailed = true;
                RunLoadMessage = goldCatalog == null ? GoldCatalog.MissingDataMessage : rewardCatalog == null ?
                    "전투 보상 데이터가 없습니다. 보상 CSV를 임포트하세요." :
                    "상점 데이터가 없습니다. 상점 CSV를 임포트하세요.";
                LobbyChanged?.Invoke();
                return;
            }
            try
            {
                monsterPoolCatalog = MonsterPoolCatalog.Load();
                if (monsterPoolCatalog == null)
                    throw new InvalidOperationException("몬스터 풀 CSV를 임포트하세요.");
                runCatalog.ValidateEncounterMonster(RunStageRules.DefaultMonsterId, RunStageRules.DefaultMonsterLevel);
            }
            catch (Exception error) when (error is InvalidOperationException or KeyNotFoundException or ArgumentException)
            {
                available = null;
                lobbyLoadFailed = true;
                RunLoadMessage = "몬스터 데이터 오류. " + error.Message;
                LobbyChanged?.Invoke();
                return;
            }
            bool quarantined = false;
            try
            {
                store = new RunSaveStore(restoreStage, loadRunCharacter, goldCatalog.MaxGold,
                    runCatalog.ValidateEncounterMonster, Mode);
                available = store.LoadLatest(out quarantined);
                lobbyLoadFailed = false;
                RunLoadMessage = null;
            }
            catch (IncompatibleRunMonsterException error)
            {
                available = null;
                lobbyLoadFailed = false;
                RunLoadMessage = $"현재 몬스터 목록과 호환되지 않는 런 저장입니다 ({error.MonsterId}, 레벨 {error.MonsterLevel}). 새 런을 시작하세요.";
            }
            catch (UnsupportedRunSaveVersionException error)
            {
                available = null;
                lobbyLoadFailed = false;
                RunLoadMessage = $"지원하지 않는 런 저장 버전({error.Version})입니다. 새 런을 시작하세요.";
            }
            catch (RunGoldLimitException error)
            {
                available = null;
                lobbyLoadFailed = true;
                RunLoadMessage = error.Message;
            }
            catch (Exception error)
            {
                available = null;
                lobbyLoadFailed = true;
                RunLoadMessage = "런 저장을 읽지 못했습니다. 다시 읽기 버튼을 눌러 재시도하세요.";
                Debug.LogWarning("런 저장 읽기 오류: " + error.Message, this);
            }
            // 격리 뒤에 다른 후보에서 실패해도 격리 사실은 이번 읽기에서 함께 알립니다.
            if (quarantined)
                RunLoadMessage = "손상된 런 저장 파일을 격리했습니다." +
                    (RunLoadMessage == null ? "" : "\n" + RunLoadMessage);
            LobbyChanged?.Invoke();
        }

        private RunProgress NewProgress() => new(store.Save, restoreStage, upper => UnityEngine.Random.Range(0, upper),
            monsterPoolCatalog.Find, runCatalog.ValidateEncounterMonster, runCatalog.GetMaxCharacterStatLevels,
            loadRunCharacter, goldCatalog.MaxGold, RollBattleGold, shopCatalog.CreateRules(goldCatalog, shopRandom),
            message => Debug.LogWarning(message, this));

        private (string RuleId, int Amount) RollBattleGold(int floor, StageContent node)
        {
            var rule = rewardCatalog.FindBattleGold(floor, node);
            return (rule.id, rule.RollAmount(rewardRandom.Next));
        }

        public void StartFullRun(BattleCharacterData hero, CharacterSkillLoadout loadout,
            int subSlots = RunSkillData.DefaultSubSlots, IEnumerable<string> unlockedSkills = null, int startFloor = 1)
        {
            if (CanStartFullRun) BeginFullRun(hero, loadout, subSlots, unlockedSkills, startFloor);
        }

        /// <summary>
        /// 진행 중인 런이 있으면 초기화를 확인받은 런 ID가 현재 런과 같아야 저장을 지우고 시작합니다.
        /// 종료 결과가 남은 런 위에서는 이전 저장을 남긴 채 시작합니다.
        /// </summary>
        public bool StartNewGame(BattleCharacterData hero, CharacterSkillLoadout loadout,
            int subSlots = RunSkillData.DefaultSubSlots, string confirmedResetRunId = null)
        {
            if (!CanStartNewGame) return false;
            if (!HasRunInProgress)
            {
                BeginFullRun(hero, loadout, subSlots, null);
                return true;
            }
            if (confirmedResetRunId != available.runId) return false;
            void ResetAndStart()
            {
                try { store.Delete(confirmedResetRunId); }
                catch (Exception error)
                {
                    retryWork = ResetAndStart;
                    ShowFailure(error, mainMessage: DeleteFailureMessage);
                    return;
                }
                // 삭제한 런이 메모리의 체크포인트에서 다시 저장되지 않게 합니다.
                ClearRunReferences();
                // 여기부터의 재시도는 새 런 시작만 다시 처리하고 삭제는 반복하지 않습니다.
                BeginFullRun(hero, loadout, subSlots, null);
            }
            ResetAndStart();
            return true;
        }

        private void BeginFullRun(BattleCharacterData hero, CharacterSkillLoadout loadout, int subSlots,
            IEnumerable<string> unlockedSkills, int startFloor = 1)
        {
            // 시작 계층 선택은 테스트 런 로비(에디터·개발 빌드)에서만 적용합니다.
            startFloor = HasRunTestTools ? Math.Clamp(startFloor, LayerUnlockRules.FirstFloor, RunStageRules.FloorCount) : 1;
            var (theme, regions) = RunStageRules.ChooseTheme(upper => UnityEngine.Random.Range(0, upper), CbtLandOnly || ForceLandThemeForTesting);
            void StartPrepared()
            {
                var id = runCatalog.FindCharacter(hero).Id;
                int initialGold = runCatalog.GetInitialCharacterGold(id);
                var levels = runCatalog.GetInitialCharacterStatLevels(id);
                RewardCatalog.ValidateDropSkills(rewardCatalog.startingLoadout, rewardCatalog.projectiles, rewardCatalog.entries, rewardCatalog.weapons);
                var skills = rewardCatalog.NewRunWeapons();
                // 계층 해금: 이번 런은 이 모드에서 해금된 가장 깊은 계층까지만 들어갑니다.
                int floorLimit = store.LoadUnlockedFloor();
                // 테스트로 깊은 계층에서 시작하면 해금 상태와 무관하게 최종 계층까지 진행할 수 있게 합니다.
                if (startFloor > floorLimit) floorLimit = RunStageRules.FloorCount;
                var started = NewProgress();
                try
                {
                    if (!started.Start(id, levels, initialGold, skills, prepareStage, theme, regions, subSlots,
                        unlockedSkills, floorLimit, startFloor)) return;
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

        /// <summary>
        /// 테스트 런 로비의 Layer Reset 버튼을 쓸 수 있는지입니다. 에디터·개발 빌드의 테스트 모드에서, 로비 씬에 있고
        /// 씬 전환·저장 대기·재시도 대기·독립 전투 테스트가 없을 때만 참입니다(CanStart).
        /// </summary>
        public bool CanResetLayerUnlocks => HasRunTestTools && CanStart && store != null &&
            SceneManager.GetActiveScene().name == scenes.Lobby;

        /// <summary>
        /// 테스트 도구: 확인 후 테스트 런의 계층 해금을 1계층으로 되돌립니다. 테스트 런 저장도 보관 폴더로 옮겨
        /// 이어할 수 없게 됩니다(빌드 런은 건드리지 않습니다). 실패하면 기존 재시도 화면을 띄웁니다.
        /// </summary>
        public void AskToResetLayerUnlocks()
        {
            if (!CanResetLayerUnlocks) return;
            Panel().Show("계층 해금을 1계층으로 초기화합니다.\n테스트 런 저장은 보관 폴더로 옮겨져 이어할 수 없습니다.", "초기화", () =>
            {
                HideOverlay();
                // 확인 창이 떠 있는 동안 상태가 바뀌었을 수 있으므로 다시 검사하고, 이 시점의 테스트 저장소로 고정합니다.
                if (!CanResetLayerUnlocks) return;
                var testStore = store;
                void ResetLayers()
                {
                    string archived = testStore.ArchiveRunsAndLayerUnlocks();
                    if (archived != null) Debug.Log("테스트 런 저장과 계층 해금을 보관했습니다: " + archived, this);
                    ClearRunReferences();
                    ReadAvailable();
                }
                Execute(ResetLayers, ResetLayers);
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

        internal bool IsRunMap(Scene scene) =>
            scene == runScene && scene.name == scenes.Map && progress?.Current?.Phase == RunPhase.Map;

        public bool TryGetRunMap(Scene scene, out StageSaveData snapshot)
        {
            snapshot = IsRunMap(scene) ? GetStageSnapshot() : null;
            return snapshot != null;
        }

        internal bool IsRunArena(Scene scene) =>
            scene == runScene && scene.name == (legacyRun != null ? Arena : scenes.Battle);

        public void EnterNode(string stageId, int row, int col, float mapScrollPosition = 0f)
        {
            if (Busy || progress == null) return;
            bool SaveEntry() => progress.Enter(stageId, row, col, mapScrollPosition);
            void Enter()
            {
                var type = progress.GetEnterableNodeType(stageId, row, col);
                if (type is StageContent.Shop or StageContent.Event)
                {
                    // The controller subscribes during scene activation. Keep the map checkpoint until then.
                    pendingContentEntry = SaveEntry;
                    Load(type == StageContent.Shop ? scenes.Shop : scenes.Event);
                }
                else
                    Change(SaveEntry);
            }
            Execute(Enter, Enter);
        }

        public void CompleteShop(RunContentTicket ticket) => CompleteContent(RunPhase.Shop, ticket);
        public void CompleteEvent(RunContentTicket ticket) => CompleteContent(RunPhase.Event, ticket);

        // 이벤트 결과의 골드·현재 체력·무기와 노드 완료를 한 번에 저장합니다. 오래된 티켓이나 중복 호출은 무시합니다.
        public void CompleteEvent(RunContentTicket ticket, int goldDelta, float hpDelta = 0, string weapon = null, int weaponSlot = -1,
            CharacterStat? statLevelUp = null)
        {
            if (IsCurrentContent(ticket))
                Change(() => progress.CompleteEvent(ticket, goldDelta, hpDelta, weapon, weaponSlot, statLevelUp));
        }

        // 이벤트 무기 추첨과 장착 화면에 쓰는 현재 장비·획득 기록입니다(저장된 상태 기준).
        internal RewardRun EventRewardSnapshot => progress.Saved.RewardSnapshot();

        // 저장된 이벤트 결과입니다. 결과 전이면 null입니다.
        internal (string ResultId, int Gold, string Weapon)? SavedEventResult =>
            progress?.Saved is { phase: RunPhase.Event } saved && !string.IsNullOrEmpty(saved.eventResultId)
                ? (saved.eventResultId, saved.eventResultGold, saved.eventResultWeapon)
                : null;

        // 결과가 정해지면 바로 저장해, 결과 확인 전에 종료해도 재개 시 같은 결과창을 보여 줍니다.
        // 저장에 실패하면 공통 재시도 화면을 띄우고, 재시도가 성공하면 이벤트 화면을 다시 열어 저장된 결과를 보여 줍니다.
        public bool RecordEventResult(RunContentTicket ticket, string resultId, int goldDelta, string weapon)
        {
            if (Busy || progress == null || !IsCurrentContent(ticket)) return false;
            bool saved = false;
            Execute(() =>
            {
                saved = progress.RecordEventResult(ticket, resultId, goldDelta, weapon);
                if (saved) available = progress.Saved;
            }, Retry);
            return saved;
        }

        // 결과가 전투인 이벤트를 같은 노드의 일반 전투로 잇습니다. 이후 승리·보상·패배는 일반 전투와 같습니다.
        public void StartEventBattle(RunContentTicket ticket)
        {
            if (IsCurrentContent(ticket)) Change(() => progress.StartEventBattle(ticket));
        }

        internal RewardCatalog ShopPresentation => rewardCatalog;
        internal RunSkillData ShopLoadout => progress.Saved.RewardSnapshot();
        internal bool ShopPurchasePending => progress?.HasPendingShopPurchase == true;
        public ShopStock GetShopStock(RunContentTicket ticket) => progress?.GetShopStock(ticket);
        internal bool CanUseShop(RunContentTicket ticket, Scene scene) =>
            !Busy && scene == runScene && IsCurrentContent(ticket) && CurrentRun?.Phase == RunPhase.Shop;

        internal int MaxTestGold => goldCatalog.MaxGold;

        public bool TrySetTestShopGold(RunContentTicket ticket, Scene scene, int amount)
        {
            if (!HasRunTestTools || !CanUseShop(ticket, scene) || amount < 0 || amount > MaxTestGold)
                return false;
            return ChangeGold(ticket, scene, amount - CurrentRun.Gold).Status == RunGoldChangeStatus.Applied;
        }

        public bool BuyShopStat(RunContentTicket ticket, Scene scene, CharacterStat stat, int price)
        {
            if (!CanUseShop(ticket, scene)) return false;
            var previous = progress.Current;
            var result = progress.BuyShopStat(ticket, stat, price);
            if (result.Status == StatLevelChangeStatus.SaveFailed)
                ShowFailure(result.Error);
            else if (result.Status == StatLevelChangeStatus.Applied)
                PublishShopPurchase(previous);
            return result.Status == StatLevelChangeStatus.Applied;
        }

        public bool BuyShopWeapon(RunContentTicket ticket, Scene scene, string skillId, int price, int slot)
        {
            if (!CanUseShop(ticket, scene) || !rewardCatalog.startingLoadout.Catalog.TryGetSkill(skillId, out _)) return false;
            bool applied = false;
            Execute(() =>
            {
                var previous = progress.Current;
                applied = progress.BuyShopWeapon(ticket, skillId, price, slot);
                if (applied) PublishShopPurchase(previous);
            }, Retry);
            return applied;
        }

        private void PublishShopPurchase(RunData previous)
        {
            available = progress.Saved;
            var run = progress.Current;
            var changedStat = previous.StatLevels.Equals(run.StatLevels) ? (CharacterStat?)null :
                progress.GetShopStock(run.Content).purchasedStat;
            if (changedStat.HasValue) RunStatsChanged?.Invoke(run);
            RunGoldChanged?.Invoke(run);
            ShopPurchaseCommitted?.Invoke(changedStat);
        }

        private void CompleteContent(RunPhase phase, RunContentTicket ticket)
        {
            if (IsCurrentContent(ticket)) Complete(phase, ticket);
        }

        private bool IsCurrentContent(RunContentTicket ticket) =>
            contentAttempt.HasValue && contentAttempt.Value.Equals(ticket) &&
            runScene.isLoaded && runScene == SceneManager.GetActiveScene();

        private void Complete(RunPhase phase, RunContentTicket ticket) => Change(() => progress.Complete(phase, ticket));

        public RunGoldChangeResult ChangeGold(RunContentTicket ticket, Scene sourceScene, int delta) =>
            CommitGold(ticket, sourceScene, () => progress.ChangeGold(ticket, delta));

        public RunGoldChangeResult TakeBattleGold(RunContentTicket ticket, Scene sourceScene) =>
            CommitGold(ticket, sourceScene, () => progress.TakeBattleGold(ticket));

        private RunGoldChangeResult CommitGold(RunContentTicket ticket, Scene sourceScene,
            Func<RunGoldChangeResult> change)
        {
            if (progress?.Current?.IsActive != true)
                return new RunGoldChangeResult(RunGoldChangeStatus.NoActiveRun);
            if (progress.NeedsSave)
                return new RunGoldChangeResult(RunGoldChangeStatus.SavePending);
            if (Busy)
                return new RunGoldChangeResult(RunGoldChangeStatus.RunBusy);
            if (progress.Current.Phase is not (RunPhase.Reward or RunPhase.Shop or RunPhase.Event))
                return new RunGoldChangeResult(RunGoldChangeStatus.InvalidPhase);
            if (sourceScene != runScene || !IsCurrentContent(ticket))
                return new RunGoldChangeResult(RunGoldChangeStatus.InvalidContent);

            var result = change();
            if (result.Status == RunGoldChangeStatus.Applied)
            {
                available = progress.Saved;
                if (progress.Current.Phase == RunPhase.Reward) ShowReward(ticket);
                RunGoldChanged?.Invoke(progress.Current);
            }
            else if (result.Status == RunGoldChangeStatus.SaveFailed)
                ShowFailure(result.Error);
            return result;
        }

        public StatLevelChangeResult ChangeStatLevel(RunContentTicket ticket, Scene sourceScene, CharacterStat stat, int delta)
        {
            if (progress == null)
                return new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.NoActiveRun);
            if (Busy && !progress.NeedsSave)
                return new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.RunBusy,
                    progress.Current?.StatLevels.GetLevel(stat));
            if ((progress.Current?.Phase is RunPhase.Shop or RunPhase.Event) &&
                (sourceScene != runScene || !IsCurrentContent(ticket)))
                return new StatLevelChangeResult(stat, delta, StatLevelChangeStatus.InvalidContent,
                    progress.Current.StatLevels.GetLevel(stat));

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if ((saved || progress.NeedsSave) && battleTestControls != null) battleTestControls.SetActive(false);
#endif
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
                ShowFailure(error, canReturnToMain ? ReturnToMain : null);
            }
        }

        private void ShowFailure(Exception error, Action goBack = null, string backLabel = "메인으로",
            string mainMessage = RunFailureMessage)
        {
            Debug.LogWarning("런 진행 오류: " + error.Message, this);
            if (MainScreenFailed != null)
            {
                MainScreenFailed(mainMessage);
                return;
            }
            if (progress?.NeedsSave == true) goBack = null;
            if (panelPrefab == null)
            {
                goBack?.Invoke();
                return;
            }
            Panel().Show("런 진행을 완료하지 못했습니다.\n" + error.Message, "다시 시도", Retry,
                goBack != null ? backLabel : null, goBack);
        }

        private void ShowSceneFailure(string scene, Exception error)
        {
            ScreenWipe.Reveal(); // 와이프로 덮인 채 실패하면 오류 창이 보이도록 걷습니다.
            if (scene != scenes.Shop && scene != scenes.Event)
                ShowFailure(error);
            else if (pendingContentEntry == null)
                ShowFailure(error, ReturnToMain);
            else
                ShowFailure(error, ReturnToMap, "지도로");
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
                    bool goldChange = progress.HasPendingGoldChange;
                    bool shopPurchase = progress.HasPendingShopPurchase;
                    if (!progress.Retry()) return;
                    retryWork = null;
                    pendingContentEntry = null;
                    available = progress.Saved;
                    if (shopPurchase)
                        PublishShopPurchase(previous);
                    else if (goldChange)
                    {
                        if (progress.Current.Phase == RunPhase.Reward) ShowReward(progress.Current.Content);
                        RunGoldChanged?.Invoke(progress.Current);
                    }
                    // 능력치만 바뀐 저장(상점·테스트 성장)은 같은 화면을 갱신합니다.
                    // 이벤트 완료처럼 단계까지 바뀐 저장은 아래 RouteCurrent로 다음 화면에 보냅니다.
                    else if (previous != null && previous.Phase == progress.Current.Phase &&
                        !previous.StatLevels.Equals(progress.Current.StatLevels))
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
            Load(scenes.Main);
        }

        private void ReturnToMap()
        {
            pendingContentEntry = null;
            Load(scenes.Map);
        }

        private void RouteCurrent()
        {
            if (TryFinishTutorialRun()) return;
            if (progress.NeedsShopPreparation)
            {
                if (!progress.PrepareRestoredShop()) return;
                available = progress.Saved;
            }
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
                RunPhase.Map => scenes.Map,
                RunPhase.Battle or RunPhase.Reward => scenes.Battle,
                RunPhase.Shop => scenes.Shop,
                RunPhase.Event => scenes.Event,
                RunPhase.Main => scenes.Main,
                _ => scenes.Intermission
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
            string from = SceneManager.GetActiveScene().name;
            requestedScene = scene;
            runScene = default;
            battleAttempt = null;
            contentAttempt = null;
            transitioning = true;
            // 지도 ↔ 전투·상점·이벤트, 타이틀 ↔ 튜토리얼은 좌→우 와이프, 버튼이 요청한 전환은 원형 페이드로
            // 화면을 덮은 뒤 씬을 바꿉니다(ScreenWipe). 덮는 동안에도 Busy입니다.
            ScreenWipe.Run(ScreenWipe.Uses(scenes, from, scene), () =>
            {
                if (this != null) StartLoad(scene);
            });
        }

        private void StartLoad(string scene)
        {
            if (!transitioning || requestedScene != scene) return;
            try
            {
                var operation = RunScenes.LoadAsync(scene);
                if (operation == null) throw new InvalidOperationException("Could not load " + scene);
                operation.completed += _ =>
                {
                    if (!transitioning || requestedScene != scene) return;
                    transitioning = false;
                    ShowSceneFailure(scene, new InvalidOperationException("Could not activate " + scene));
                };
            }
            catch (Exception error)
            {
                transitioning = false;
                ShowSceneFailure(scene, error);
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
                    (scene.name == scenes.Battle || scene.name == scenes.Shop || scene.name == scenes.Event ||
                        scene.name == scenes.Intermission))
                    ShowRunScreen(scene);
            }
            catch (Exception error)
            {
                requestedScene = scene.name;
                contentAttempt = null;
                ShowSceneFailure(scene.name, error);
            }
        }

        private void ShowRunScreen(Scene scene)
        {
            if (scene.name == scenes.Shop || scene.name == scenes.Event)
            {
                bool shop = scene.name == scenes.Shop;
                ShowContentScreen(scene, shop ? ShopEntryRequested : EventEntryRequested, shop ? CompleteShop : CompleteEvent);
                return;
            }
            var run = CurrentRun;
            var ticket = run.Content;
            switch (run.Phase)
            {
                case RunPhase.Battle:
                    var attempt = battleAttempt = new object();
                    var initializer = FindBattle(scene);
                    Func<BattleResult, Action, bool> accept = (result, retry) =>
                        attempt == battleAttempt && HandleBattleResult(result, retry);
                    if (tutorial != null)
                        initializer.InitializeTutorialRun(progress.BattleStart(), rewardCatalog, TutorialBattle(progress.Saved), accept);
                    else
                        initializer.InitializeRun(progress.BattleStart(), rewardCatalog, accept);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    // BuildRun에서 시작하는 튜토리얼에는 두지 않고, 개발용 실행에서 요청한 경우에만 둡니다.
                    if (HasRunTestTools || (Mode == RunMode.Tutorial && TutorialTestControls))
                        battleTestControls = RunBattleTestControls.Show(scene, initializer.BattleUI.BattleArea, () =>
                        {
                            if (!Busy && attempt == battleAttempt && IsRunArena(scene) &&
                                CurrentRun?.Phase == RunPhase.Battle)
                                initializer.Manager?.DefeatMonsterForTest();
                        });
#endif
                    if (tutorial != null) TutorialBattleStarted?.Invoke(initializer, progress.Saved.Stage.pending.row);
                    break;
                case RunPhase.Reward:
                    contentAttempt = ticket;
                    if (run.GoldReward.HasValue) ShowReward(ticket);
                    else Execute(() =>
                    {
                        if (!progress.PrepareBattleGoldReward(ticket)) return;
                        available = progress.Saved;
                        ShowReward(ticket);
                    }, () => ShowRunScreen(scene));
                    break;
                case RunPhase.NextFloor:
                    string stageId = run.StageId;
                    ScenePanel(scene).Show($"다음 계층 진입 시 체력이 모두 회복됩니다.\n{run.Floor + 1}계층으로 이동하시겠습니까?", "진입",
                        () =>
                        {
                            // 진입 버튼 중심으로 원형 페이드를 닫고 다음 계층 지도에서 엽니다(B-1). 메인으로는 연출이 없습니다.
                            ScreenWipe.RequestCircleAtSelected();
                            Change(() => progress.ConfirmNextFloor(stageId));
                        }, "메인으로", ReturnToMain);
                    break;
                case RunPhase.Ended:
                    string runId = run.RunId;
                    string message = run.Outcome switch
                    {
                        RunOutcome.Success when run.UnlockedFloor > 0 => LayerUnlockMessage(run.UnlockedFloor),
                        RunOutcome.Success => "런 성공",
                        RunOutcome.Defeat => "런 패배",
                        _ => "런 포기"
                    };
                    ScenePanel(scene).Show(message, "메인으로", () => Change(() => progress.Acknowledge(runId)));
                    break;
            }
        }

        // 해금으로 끝난 성공 런의 안내입니다. 최종 계층은 따로 강조합니다.
        internal static string LayerUnlockMessage(int floor) => floor >= RunStageRules.FloorCount
            ? $"최종 계층이 해금되었습니다!\n지금부터 {floor}계층에 진입할 수 있게 되었습니다."
            : $"{floor}계층이 해금되었습니다!\n지금부터 {floor}계층에 진입할 수 있게 되었습니다.";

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
                if (saved)
                {
                    bool receivedGold = owner.Saved.gold != lastCheckpoint.gold ||
                        (owner.Saved.rewardGoldTaken && !lastCheckpoint.rewardGoldTaken);
                    available = lastCheckpoint = owner.Saved;
                    if (receivedGold) RunGoldChanged?.Invoke(owner.Current);
                }
                return saved;
            }, goldCatalog.MaxGold);
            if (snapshot.pending == null && tutorial != null)
                session.BeginFixed(TutorialReward(ticket, lastCheckpoint));
            else if (snapshot.pending == null)
            {
                string sequence = ticket.NodeType == StageContent.Boss ? "battle_boss" : "battle_normal";
                session.Begin(ticket.NodeId, owner.Saved.Floor, sequence, snapshot.hp, savedGold: lastCheckpoint.rewardGold, goldTaken: lastCheckpoint.rewardGoldTaken);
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
            if (tutorial != null) TutorialRewardOpened?.Invoke(rewardPopup);
        }

        private void ShowContentScreen(Scene scene, Action<RunContentTicket> enter, Action<RunContentTicket> complete)
        {
            bool fallbackEvent = scene.name == scenes.Event && enter == null && panelPrefab != null;
            if (!fallbackEvent && enter == null)
                throw new InvalidOperationException($"{scene.name}에 런 콘텐츠 컨트롤러가 없습니다.");
            if (pendingContentEntry != null)
            {
                bool saved = pendingContentEntry();
                pendingContentEntry = null;
                if (!saved)
                {
                    RouteCurrent();
                    return;
                }
                available = progress.Saved;
            }

            var ticket = progress.Current.Content;
            contentAttempt = ticket;
            if (fallbackEvent)
            {
                var panel = Instantiate(panelPrefab);
                GameFont.Apply(panel.gameObject);
                SceneManager.MoveGameObjectToScene(panel.gameObject, scene);
                panel.ShowNext(() => complete(ticket));
                if (HasRunTestTools) panel.ShowStatTest(this, ticket);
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
                GameFont.Apply(overlay.gameObject);
                overlay.name = "Run Overlay";
            }
            return overlay;
        }

        private void HideOverlay() => overlay.gameObject.SetActive(false);

        internal void OpenConfiguredLobby()
        {
            if (!Busy) Load(scenes.Lobby);
        }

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
        public void StartRun(CombatantCatalog catalog, GoldCatalog gold, BattleCharacterData hero, CharacterSkillLoadout loadout)
        {
            if (!CanStart) return;
            void StartPrepared()
            {
                if (gold == null) throw new InvalidOperationException(GoldCatalog.MissingDataMessage);
                var id = catalog.FindCharacter(hero).Id;
                int initialGold = catalog.GetInitialCharacterGold(id);
                GoldRules.Calculate(initialGold, 0, gold.MaxGold);
                var levels = catalog.GetInitialCharacterStatLevels(id);
                var stats = catalog.LoadCharacter(id, levels);
                rewardCatalog ??= RewardCatalog.Load();
                var skills = rewardCatalog != null ? rewardCatalog.NewRunWeapons() :
                    Array.ConvertAll(loadout.ResolveSkills(), skill => skill.Id);
                legacyRun = new RunData(stats, levels, skills, initialGold);
                progress = null;
                LastStatLevelChange = null;
                legacySkillCatalog = rewardCatalog != null ? rewardCatalog.startingLoadout.Catalog : loadout.Catalog;
            }
            Execute(StartPrepared, StartPrepared);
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
            Load(scenes.Lobby);
        }
    }
}
