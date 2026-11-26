using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    internal sealed class RunStatTestPanel : MonoBehaviour
    {
        private static readonly CharacterStat[] Stats =
            { CharacterStat.MaxHp, CharacterStat.MaxStamina, CharacterStat.StaminaRegen };

        private readonly Text[] rows = new Text[Stats.Length];
        private readonly Button[] decrease = new Button[Stats.Length];
        private readonly Button[] increase = new Button[Stats.Length];
        private GameManager manager;
        private RunContentTicket ticket;
        private Text header;
        private Text result;
        private CharacterStatLevels caps;
        private bool canChange;

        internal static RunStatTestPanel Create(Transform parent, Font font)
        {
            var frame = new GameObject("Run Stat Test", typeof(RectTransform), typeof(Image));
            frame.SetActive(false);
            frame.transform.SetParent(parent, false);
            Place((RectTransform)frame.transform, .21f, .47f, .79f, .94f);
            var background = frame.GetComponent<Image>();
            background.color = new Color32(27, 40, 55, 248);
            background.raycastTarget = false;
            var panel = frame.AddComponent<RunStatTestPanel>();
            panel.Build(font);
            return panel;
        }

        internal void Show(GameManager value, RunContentTicket entryTicket)
        {
            manager = value;
            ticket = entryTicket;
            gameObject.SetActive(true);
            Refresh(manager.CurrentRun);
        }

        private void OnEnable()
        {
            manager.RunStatsChanged += Refresh;
            manager.RunGoldChanged += Refresh;
        }
        private void OnDisable()
        {
            if (manager == null) return;
            manager.RunStatsChanged -= Refresh;
            manager.RunGoldChanged -= Refresh;
        }

        private void LateUpdate()
        {
            if (canChange != manager.CanChangeStatLevels) RefreshButtons(manager.CurrentRun);
        }

        private void Build(Font font)
        {
            var title = Label("Growth Test Title", transform, font, 29);
            title.text = "Stat growth test";
            Place(title.rectTransform, .05f, .84f, .95f, .95f);
            header = Label("Run Stat Summary", transform, font, 23);
            Place(header.rectTransform, .05f, .68f, .95f, .82f);
            for (int i = 0; i < Stats.Length; i++)
            {
                var stat = Stats[i];
                var top = .65f - .145f * i;
                rows[i] = Label($"Run Stat {stat}", transform, font, 25);
                Place(rows[i].rectTransform, .05f, top - .12f, .64f, top);
                decrease[i] = MakeButton(stat, -1, font, .67f, top);
                increase[i] = MakeButton(stat, 1, font, .81f, top);
            }

            result = Label("Run Stat Result", transform, font, 22);
            Place(result.rectTransform, .05f, .055f, .95f, .205f);
        }

        private Button MakeButton(CharacterStat stat, int delta, Font font, float left, float top)
        {
            var caption = delta > 0 ? "+1" : "-1";
            var go = new GameObject($"Run Stat {stat} {caption}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            Place((RectTransform)go.transform, left, top - .12f, left + .12f, top);
            var image = go.GetComponent<Image>();
            image.color = new Color32(68, 104, 134, 255);
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            var label = Label("Label", go.transform, font, 29);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            Place(label.rectTransform, 0, 0, 1, 1);
            button.onClick.AddListener(() =>
            {
                if (isActiveAndEnabled && manager.CanChangeStatLevels && button.interactable)
                {
                    var change = manager.ChangeStatLevel(ticket, gameObject.scene, stat, delta);
                    Refresh(manager.CurrentRun);
                    result.text = DescribeResult(change);
                }
            });
            return button;
        }

        private void Refresh(RunData run)
        {
            caps = manager.MaxRunStatLevels;
            header.text = $"{run.Character.CharacterId}    Phase: {run.Phase}    HP {run.Character.CurrentHp:0.##} / {run.Character.MaxHp:0.##}" +
                $"    Gold {run.Gold}    Slots {run.Slots.Count}";
            for (var i = 0; i < Stats.Length; i++) rows[i].text = DescribeStat(run, Stats[i], caps);
            var change = manager.LastStatLevelChange;
            result.text = change.HasValue ? DescribeResult(change.Value) :
                "Use -1 or +1 in Shop or Event. Gold is unchanged.";
            RefreshButtons(run);
        }

        private void RefreshButtons(RunData run)
        {
            canChange = manager.CanChangeStatLevels;
            for (var i = 0; i < Stats.Length; i++)
            {
                var level = run.StatLevels.GetLevel(Stats[i]);
                decrease[i].interactable = canChange && level > 1;
                increase[i].interactable = canChange && level < caps.GetLevel(Stats[i]);
            }
        }

        internal static string DescribeStat(RunData run, CharacterStat stat, CharacterStatLevels caps)
        {
            var value = stat switch
            {
                CharacterStat.MaxHp => $"{run.Character.MaxHp:0.##}",
                CharacterStat.MaxStamina => $"{run.Character.MaxStamina:0.##}",
                _ => $"{run.Character.StaminaRegenPerSec:0.##}/s"
            };
            return $"{StatName(stat)}  Lv. {run.StatLevels.GetLevel(stat)} / {caps.GetLevel(stat)}    {value}";
        }

        private static string StatName(CharacterStat stat) => stat switch
        {
            CharacterStat.MaxHp => "Max HP",
            CharacterStat.MaxStamina => "Max stamina",
            CharacterStat.StaminaRegen => "Stamina regen",
            _ => stat.ToString()
        };

        internal static string DescribeResult(StatLevelChangeResult change) => change.Status switch
        {
            StatLevelChangeStatus.Applied => $"Applied  {StatName(change.Stat)}  Lv. {change.PreviousLevel} → {change.NewLevel}",
            StatLevelChangeStatus.SaveFailed => $"Save failed. Retry to save the pending change. {change.Error?.Message}",
            StatLevelChangeStatus.LookupFailed => $"Stat lookup failed. {change.Error?.Message}",
            StatLevelChangeStatus.AtMinimum => $"{StatName(change.Stat)} is at its minimum level.",
            StatLevelChangeStatus.AtMaximum => $"{StatName(change.Stat)} is at its maximum level.",
            StatLevelChangeStatus.ZeroDelta => "No level change requested.",
            StatLevelChangeStatus.NoActiveRun => "An active run is required.",
            StatLevelChangeStatus.InvalidPhase => "Growth is available in Shop and Event.",
            StatLevelChangeStatus.SavePending => "A save is waiting for retry.",
            StatLevelChangeStatus.RunBusy => "The run is busy.",
            StatLevelChangeStatus.InvalidContent => "The content screen has changed.",
            _ => "Unknown character stat."
        };

        private static Text Label(string name, Transform parent, Font font, int size)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = size;
            label.color = new Color32(236, 240, 246, 255);
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            return label;
        }

        private static void Place(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
