using System;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>프로토타입 빌드의 메인 화면입니다. 런 규칙과 저장은 GameManager가 처리합니다.</summary>
    public sealed class BuildMainView : MonoBehaviour
    {
        public const float SelectedScale = 1.15f;
        public const string ResetMessage = "진행 상황이 초기화됩니다.\n계속하시겠습니까?";
        public const string QuitMessage = "정말로 종료하겠습니까?";

        [SerializeField] private CombatantCatalog catalog;
        [SerializeField] private GoldCatalog goldCatalog;
        [SerializeField] private BattleCharacterData hero;
        [SerializeField] private CharacterSkillLoadout loadout;
        [SerializeField] private RunPrototypePanel prototypePanel;
        [SerializeField, Range(3, 5)] private int subSlots = ThrowingWorld.Core.RunSkillData.DefaultSubSlots;
        [SerializeField] private PointerOnlyButton newGameButton;
        [SerializeField] private PointerOnlyButton resumeButton;
        [SerializeField] private PointerOnlyButton settingsButton;
        [SerializeField] private PointerOnlyButton quitButton;
        [SerializeField] private MainMenuPopup popupPrefab;

        private Func<StageSaveData> prepareMap;
        private Func<StageSaveData, StageStartSelection> restoreMap;
        private GameManager manager;
        private MainMenuPopup popup;
        // 설정 창은 지도·전투 일시정지와 같은 MapSettingsView를 팝업 틀에 띄웁니다. 처음 열 때 만듭니다.
        private StageMapPopupHost settingsPopup;
        private GameObject settingsRoot;
        private Button selected;
        private bool quitRequested;

        // 에디터에서는 Application.Quit이 동작하지 않으므로 테스트에서 호출을 대체합니다.
        public Action QuitHandler { get; set; } = Application.Quit;

        private bool SettingsOpen => settingsPopup != null && settingsPopup.IsOpen;
        private bool PopupOpen => (popup != null && popup.IsOpen) || SettingsOpen;

        public void ConfigureMap(Func<StageSaveData> prepare, Func<StageSaveData, StageStartSelection> restore)
        {
            prepareMap = prepare;
            restoreMap = restore;
        }

        private void Start()
        {
            manager = GameManager.Instance;
            if (manager == null) manager = new GameObject("GameManager").AddComponent<GameManager>();
            if (goldCatalog == null) goldCatalog = GoldCatalog.Load();
            newGameButton.onClick.AddListener(() => Press(newGameButton, NewGame));
            resumeButton.onClick.AddListener(() => Press(resumeButton, Resume));
            // 설정 버튼이 없는 이전 씬에서도 동작하도록 비어 있으면 건너뜁니다.
            if (settingsButton != null) settingsButton.onClick.AddListener(() => Press(settingsButton, OpenSettings));
            quitButton.onClick.AddListener(() => Press(quitButton, AskToQuit));
            manager.LobbyChanged += ShowSaveState;
            manager.MainScreenFailed += ShowFailure;
            manager.ConfigureRun(catalog, goldCatalog, prepareMap, restoreMap, prototypePanel, RunMode.Build);
            // 지도에서 연 튜토리얼에서 돌아온 경우에는 그 런을 이어하기로 다시 엽니다(와이프로 덮인 채 지도로 갑니다).
            if (TutorialReturn.TryResume(manager)) return;
            // 튜토리얼을 마치고 돌아온 경우에는 이어서 실제 런을 시작합니다. 계층 진입이므로 화면 중앙에서 원형으로 엽니다.
            ScreenWipe.RequestCircleAtCenter();
            manager.StartNewGameAfterTutorial(hero, loadout, subSlots);
        }

        private void OnDestroy()
        {
            if (manager == null) return;
            manager.LobbyChanged -= ShowSaveState;
            manager.MainScreenFailed -= ShowFailure;
            if (settingsRoot != null) Destroy(settingsRoot);
        }

        private void Update()
        {
            // Input System은 Android 뒤로가기를 Escape 키로 전달합니다.
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) HandleBack();
        }

        public void HandleBack()
        {
            if (manager == null) return;
            if (SettingsOpen)
            {
                settingsPopup.Close();
                return;
            }
            if (PopupOpen)
            {
                popup.Cancel();
                return;
            }
            if (manager.CanStart) AskToQuit();
        }

        // 첫 입력은 선택만 하고, 선택된 버튼을 다시 누르면 실행합니다.
        private void Press(Button button, Action execute)
        {
            if (PopupOpen || !manager.CanStart) return;
            if (selected != button)
            {
                Select(button);
                return;
            }
            Select(null);
            execute();
        }

        private void Select(Button button)
        {
            if (selected != null) selected.transform.localScale = Vector3.one;
            selected = button;
            if (selected != null) selected.transform.localScale = new Vector3(SelectedScale, SelectedScale, 1f);
        }

        private void NewGame()
        {
            if (!manager.CanStartNewGame) return;
            string runId = manager.RunInProgressId;
            if (runId == null) BeginNewGame(null);
            else Popup().ShowConfirm(ResetMessage, () => BeginNewGame(runId));
        }

        // 완료 기록이 없으면 튜토리얼부터 시작합니다. 기존 런 저장은 튜토리얼을 마친 뒤에 지웁니다.
        private void BeginNewGame(string confirmedResetRunId)
        {
            // 새 게임 버튼 중심으로 원형 페이드를 닫습니다(튜토리얼로 가면 와이프가 우선합니다).
            ScreenWipe.RequestCircle((RectTransform)newGameButton.transform);
            UiSfx.PlayTitle(); // 런에 들어가는 순간의 효과음입니다. 이 프레임의 버튼 Click은 내지 않습니다.
            var tutorial = manager.NeedsTutorial && manager.CanStartTutorialRun ? TutorialRunData.Load() : null;
            if (tutorial != null) TutorialDirector.Launch(tutorial, startNewGameAfter: true, confirmedResetRunId: confirmedResetRunId);
            else manager.StartNewGame(hero, loadout, subSlots, confirmedResetRunId);
        }

        public bool CanReplayTutorial => manager != null && !PopupOpen && manager.CanStartTutorialRun &&
            TutorialDirector.Current == null;

        /// <summary>튜토리얼 다시하기입니다. 설정 창의 튜토리얼 버튼이 호출합니다.</summary>
        public void ReplayTutorial()
        {
            if (!CanReplayTutorial) return;
            var tutorial = TutorialRunData.Load();
            if (tutorial == null)
            {
                Debug.LogWarning("TutorialRunData is missing.", this);
                return;
            }
            Select(null);
            TutorialDirector.LaunchReplay(tutorial);
        }

        private void Resume()
        {
            if (manager.CanResume)
            {
                // 이어하기 버튼 중심으로 원형 페이드를 닫습니다. 도착 씬과 관계없이 원형입니다.
                ScreenWipe.RequestCircle((RectTransform)resumeButton.transform);
                UiSfx.PlayTitle();
                manager.ResumeFullRun();
            }
            else RefreshButtons();
        }

        private void OpenSettings()
        {
            if (settingsPopup == null)
                settingsPopup = PausePopupUI.CreatePopupHost(gameObject.scene, "Main Settings Popup", out settingsRoot);
            settingsPopup.Open(slot => MapSettingsView.Show(slot, settingsPopup.Close, onTutorial: OnTutorialPressed));
        }

        // 설정 창의 "튜토리얼" 버튼입니다(2026-12-07 연결). 설정 창을 닫고 다시하기를 시작하며, 끝나면 메인 화면으로 돌아옵니다.
        private void OnTutorialPressed()
        {
            if (settingsPopup != null) settingsPopup.Close();
            ReplayTutorial();
        }

        private void AskToQuit()
        {
            Select(null);
            Popup().ShowConfirm(QuitMessage, Quit);
        }

        private void Quit()
        {
            if (quitRequested) return;
            quitRequested = true;
            Debug.Log("게임 종료를 요청했습니다.", this);
            QuitHandler();
        }

        private void RefreshButtons()
        {
            resumeButton.interactable = manager.CanResume;
            resumeButton.targetGraphic.color = resumeButton.interactable ? Color.white : new Color(1f, 1f, 1f, 0.45f);
        }

        // 저장을 읽을 때마다 그 읽기의 결과만 표시합니다.
        private void ShowSaveState()
        {
            Select(null);
            RefreshButtons();
            if (manager.CanRetryRunLoad)
                Popup().ShowNotice(manager.RunLoadMessage, "다시 읽기", manager.RetryRunLoad);
            else if (!string.IsNullOrEmpty(manager.RunLoadMessage))
                Popup().ShowNotice(manager.RunLoadMessage, "확인", null);
            else if (PopupOpen)
                popup.Close();
        }

        private void ShowFailure(string message)
        {
            Select(null);
            RefreshButtons();
            Popup().ShowNotice(message, "다시 시도", manager.Retry);
        }

        private MainMenuPopup Popup()
        {
            if (popup == null)
            {
                popup = Instantiate(popupPrefab, transform);
                GameFont.Apply(popup.gameObject);
                popup.Close();
            }
            return popup;
        }
    }
}
