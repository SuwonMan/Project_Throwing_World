using System;
using System.Text;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class RunTestView : MonoBehaviour
    {
        [SerializeField] private CombatantCatalog catalog;
        [SerializeField] private GoldCatalog goldCatalog;
        [SerializeField] private BattleCharacterData hero;
        [SerializeField] private CharacterSkillLoadout loadout;
        [SerializeField] private Button startRun;
        [SerializeField] private Button enterBattle;
        [SerializeField] private Text status;
        [SerializeField] private Button fullStart;
        [SerializeField] private Button resumeRun;
        [SerializeField] private Button abandonRun;
        [SerializeField] private RunPrototypePanel prototypePanel;
        [SerializeField, Range(3, 5)] private int subSlots = ThrowingWorld.Core.RunSkillData.DefaultSubSlots;
        [SerializeField] private RunMode mode = RunMode.Test;
        [SerializeField] private bool forceLandThemeForTesting = true;
        private Func<StageSaveData> prepareMap;
        private Func<StageSaveData, StageStartSelection> restoreMap;
        private GameManager manager;
        private Text fullStartLabel;
        private Button layerReset;
        private Button floorSelect;
        private int startFloor = LayerUnlockRules.FirstFloor;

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
            startRun.gameObject.SetActive(mode == RunMode.Test);
            enterBattle.gameObject.SetActive(mode == RunMode.Test);
            if (mode == RunMode.Test)
            {
                startRun.onClick.AddListener(StartRun);
                enterBattle.onClick.AddListener(EnterBattle);
            }
            if (fullStart != null)
            {
                fullStartLabel = fullStart.GetComponentInChildren<Text>();
                fullStart.onClick.AddListener(StartFullRun);
                resumeRun.onClick.AddListener(() => { manager.ResumeFullRun(); Refresh(); });
                abandonRun.onClick.AddListener(manager.AskToAbandon);
                manager.LobbyChanged += Refresh;
                manager.ConfigureRun(catalog, goldCatalog, prepareMap, restoreMap, prototypePanel, mode, forceLandThemeForTesting);
                if (manager.HasRunTestTools)
                {
                    layerReset = CreateLayerResetButton();
                    floorSelect = CreateFloorSelectButton();
                }
            }
            Refresh();
        }

        // 테스트 도구: Abandon Run 버튼을 복제해 오른쪽에 붙입니다. 씬은 수정하지 않습니다.
        private Button CreateLayerResetButton()
        {
            var button = Instantiate(abandonRun, abandonRun.transform.parent);
            button.name = "Layer Reset";
            // Inspector에 저장된 연결까지 물려받지 않도록 클릭 이벤트 자체를 새로 만듭니다.
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(manager.AskToResetLayerUnlocks);
            button.GetComponentInChildren<Text>().text = "Layer Reset";
            var source = (RectTransform)abandonRun.transform;
            var rect = (RectTransform)button.transform;
            float width = source.anchorMax.x - source.anchorMin.x;
            float gap = 0.02f;
            rect.anchorMin = new Vector2(source.anchorMax.x + gap, source.anchorMin.y);
            rect.anchorMax = new Vector2(Mathf.Min(0.98f, source.anchorMax.x + gap + width), source.anchorMax.y);
            return button;
        }

        // 테스트 도구: 시작 계층을 1→2→3으로 순환 선택합니다. Layer Reset 오른쪽에 붙이고, 공간이 모자라면 아래 줄에 둡니다.
        private Button CreateFloorSelectButton()
        {
            var anchor = (RectTransform)(layerReset != null ? layerReset.transform : abandonRun.transform);
            var button = Instantiate(abandonRun, abandonRun.transform.parent);
            button.name = "Start Floor";
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(CycleStartFloor);
            var rect = (RectTransform)button.transform;
            float width = anchor.anchorMax.x - anchor.anchorMin.x;
            float height = anchor.anchorMax.y - anchor.anchorMin.y;
            float gap = 0.02f;
            if (anchor.anchorMax.x + gap + width <= 0.98f)
            {
                rect.anchorMin = new Vector2(anchor.anchorMax.x + gap, anchor.anchorMin.y);
                rect.anchorMax = new Vector2(anchor.anchorMax.x + gap + width, anchor.anchorMax.y);
            }
            else
            {
                rect.anchorMin = new Vector2(anchor.anchorMin.x, anchor.anchorMin.y - gap - height);
                rect.anchorMax = new Vector2(anchor.anchorMax.x, anchor.anchorMin.y - gap);
            }
            return button;
        }

        private void CycleStartFloor()
        {
            startFloor = startFloor % RunStageRules.FloorCount + 1;
            Refresh();
        }

        private void OnDestroy()
        {
            if (manager != null) manager.LobbyChanged -= Refresh;
        }

        private void StartRun()
        {
            manager.StartRun(catalog, goldCatalog, hero, loadout);
            Refresh();
        }

        private void EnterBattle()
        {
            manager.EnterBattle();
            Refresh();
        }

        private void StartFullRun()
        {
            if (manager.CanRetryRunLoad) manager.RetryRunLoad();
            else manager.StartFullRun(hero, loadout, subSlots, null, startFloor);
            Refresh();
        }

        private void Refresh()
        {
            startRun.interactable = manager.CanStart && goldCatalog != null;
            enterBattle.interactable = manager.CanEnter;
            if (fullStart != null)
            {
                fullStart.interactable = manager.CanStartFullRun || manager.CanRetryRunLoad;
                fullStartLabel.text = manager.CanRetryRunLoad ? "다시 읽기" : "Run Start";
                resumeRun.interactable = manager.CanResume;
                abandonRun.interactable = manager.CanAbandon;
                if (layerReset != null) layerReset.interactable = manager.CanResetLayerUnlocks;
                if (floorSelect != null)
                {
                    floorSelect.interactable = manager.CanStartFullRun;
                    floorSelect.GetComponentInChildren<Text>().text = $"Start Floor: {startFloor}F";
                }
            }
            var text = new StringBuilder();
            if (!string.IsNullOrEmpty(manager.RunLoadMessage)) text.AppendLine(manager.RunLoadMessage);
            var run = manager.CurrentRun;
            if (run == null)
            {
                text.Append("Run Start에서 전체 런을 시작하세요.");
                if (mode == RunMode.Test) text.Append("\nBattle Test Start는 독립 전투 반복 검증입니다.");
                status.text = text.ToString();
                return;
            }
            var heroStats = run.Character;
            var caps = catalog.GetMaxCharacterStatLevels();
            text.AppendLine($"{heroStats.CharacterId}    Phase: {(run.RunId == null ? "Battle Test" : run.Phase.ToString())}");
            text.AppendLine($"HP  {heroStats.CurrentHp} / {heroStats.MaxHp}");
            text.AppendLine(RunStatTestPanel.DescribeStat(run, CharacterStat.MaxHp, caps));
            text.AppendLine(RunStatTestPanel.DescribeStat(run, CharacterStat.MaxStamina, caps));
            text.AppendLine(RunStatTestPanel.DescribeStat(run, CharacterStat.StaminaRegen, caps));
            text.AppendLine($"Gold  {run.Gold}     Slots  {run.Slots.Count}");
            text.AppendLine($"Last battle  {(run.LastVictory.HasValue ? (run.LastVictory.Value ? "Victory" : "Defeat") : "None")}");
            if (manager.LastStatLevelChange is { } change)
                text.AppendLine(RunStatTestPanel.DescribeResult(change));
            text.AppendLine();
            for (int i = 0; i < run.Slots.Count; i++)
            {
                var skill = run.Slots[i];
                text.AppendLine($"Slot {i + 1}    {skill.SkillId}    #{skill.InstanceId}    Enhance +{skill.EnhancementLevel}    Combo {skill.CombinationId ?? "None"}");
            }
            status.text = text.ToString();
        }
    }
}
