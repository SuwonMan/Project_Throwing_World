using System.Text;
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
        private GameManager manager;

        private void Start()
        {
            manager = GameManager.Instance;
            if (manager == null) manager = new GameObject("GameManager").AddComponent<GameManager>();
            startRun.onClick.AddListener(StartRun);
            enterBattle.onClick.AddListener(EnterBattle);
            Refresh();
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

        private void Refresh()
        {
            startRun.interactable = manager.CanStart;
            enterBattle.interactable = manager.CanEnter;
            var run = manager.CurrentRun;
            if (run == null) { status.text = "Press Run Start to create a run."; return; }
            var heroStats = run.Character;
            var text = new StringBuilder();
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
