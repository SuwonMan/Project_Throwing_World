using System;
using System.Text;
using ThrowingWorld.StageMap;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class RunTestView : MonoBehaviour
    {
        [SerializeField] private CombatantCatalog catalog;
        [SerializeField] private BattleCharacterData hero;
        [SerializeField] private CharacterSkillLoadout loadout;
        [SerializeField] private Button startRun;
        [SerializeField] private Button enterBattle;
        [SerializeField] private Text status;
        [SerializeField] private Button fullStart;
        [SerializeField] private Button resumeRun;
        [SerializeField] private Button abandonRun;
        [SerializeField] private RunPrototypePanel prototypePanel;
        [SerializeField] private RewardCatalog rewardCatalog;
        [SerializeField, Range(3, 5)] private int subSlots = ThrowingWorld.Core.RunSkillData.DefaultSubSlots;
        private Func<StageSaveData> prepareMap;
        private Func<StageSaveData, StageStartSelection> restoreMap;
        private GameManager manager;
        private Text fullStartLabel;

        public void ConfigureMap(Func<StageSaveData> prepare, Func<StageSaveData, StageStartSelection> restore)
        {
            prepareMap = prepare;
            restoreMap = restore;
        }

        private void Start()
        {
            manager = GameManager.Instance;
            if (manager == null) manager = new GameObject("GameManager").AddComponent<GameManager>();
            startRun.onClick.AddListener(StartRun);
            enterBattle.onClick.AddListener(EnterBattle);
            if (fullStart != null)
            {
                fullStartLabel = fullStart.GetComponentInChildren<Text>();
                fullStart.onClick.AddListener(StartFullRun);
                resumeRun.onClick.AddListener(() => { manager.ResumeFullRun(); Refresh(); });
                abandonRun.onClick.AddListener(manager.AskToAbandon);
                manager.LobbyChanged += Refresh;
                manager.ConfigureRun(prepareMap, restoreMap, prototypePanel, rewardCatalog);
            }
            Refresh();
        }

        private void OnDestroy()
        {
            if (manager != null) manager.LobbyChanged -= Refresh;
        }

        private void StartRun()
        {
            manager.StartRun(catalog, hero, loadout);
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
            else manager.StartFullRun(catalog, loadout, subSlots);
            Refresh();
        }

        private void Refresh()
        {
            startRun.interactable = manager.CanStart;
            enterBattle.interactable = manager.CanEnter;
            if (fullStart != null)
            {
                fullStart.interactable = manager.CanStartFullRun || manager.CanRetryRunLoad;
                fullStartLabel.text = manager.CanRetryRunLoad ? "다시 읽기" : "Run Start";
                resumeRun.interactable = manager.CanResume;
                abandonRun.interactable = manager.CanAbandon;
            }
            var text = new StringBuilder();
            if (!string.IsNullOrEmpty(manager.RunLoadMessage)) text.AppendLine(manager.RunLoadMessage);
            var run = manager.CurrentRun;
            if (run == null || run.RunId != null)
            {
                text.Append("Run Start에서 전체 런을 시작하세요.\nBattle Test Start는 독립 전투 반복 검증입니다.");
                status.text = text.ToString();
                return;
            }
            var heroStats = run.Character;
            text.AppendLine($"{heroStats.CharacterId}    Lv. {run.Level}");
            text.AppendLine($"HP  {heroStats.CurrentHp} / {heroStats.MaxHp}     Max stamina  {heroStats.MaxStamina}     Regen  {heroStats.StaminaRegenPerSec}/s");
            text.AppendLine($"Gold  {run.Gold}     Slots  {run.Slots.Count}");
            text.AppendLine($"Last battle  {(run.LastVictory.HasValue ? (run.LastVictory.Value ? "Victory" : "Defeat") : "None")}");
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
