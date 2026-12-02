using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public enum TutorialSignalKind
    {
        Tap,
        SkillUsed,
        EnemyHit,
        StaminaReady,
        BattleWon,
        RewardCardChosen,
        EquipSlotChosen,
        EquipConfirmed,
        RewardClaimed
    }

    public enum TutorialTimeMode { Keep, Pause, Run }

    public enum TutorialEntryAction { None, FireEnemy, ShowReward }

    public readonly struct TutorialSignal
    {
        public TutorialSignalKind Kind { get; }
        public string Arg { get; }

        public TutorialSignal(TutorialSignalKind kind, string arg = "")
        {
            Kind = kind;
            Arg = arg ?? "";
        }
    }

    public readonly struct TutorialRequirement
    {
        public TutorialSignalKind Kind { get; }
        public string Arg { get; }

        public TutorialRequirement(TutorialSignalKind kind, string arg)
        {
            Kind = kind;
            Arg = arg ?? "";
        }

        public bool Matches(TutorialSignal s)
        {
            return s.Kind == Kind && (Arg.Length == 0 || s.Arg == Arg);
        }
    }

    public sealed class TutorialStep
    {
        public string Id { get; }
        public int Order { get; }
        public string Speaker { get; }
        public string PortraitId { get; }
        public string Text { get; }
        public TutorialTimeMode Time { get; }
        public string TargetId { get; }
        public IReadOnlyList<TutorialRequirement> Completion { get; }
        public TutorialEntryAction Action { get; }
        public float ActionDelaySec { get; }

        public TutorialStep(string id, int order, string speaker, string portraitId, string text,
            TutorialTimeMode time, string targetId, IReadOnlyList<TutorialRequirement> completion,
            TutorialEntryAction action, float actionDelaySec)
        {
            Id = id;
            Order = order;
            Speaker = speaker;
            PortraitId = portraitId;
            Text = text;
            Time = time;
            TargetId = targetId;
            Completion = completion ?? throw new ArgumentNullException(nameof(completion));
            Action = action;
            ActionDelaySec = actionDelaySec;
        }
    }

    public static class TutorialStepParser
    {
        private const int MinSlot = 1;
        private const int MaxSlot = 5;

        public static TutorialTimeMode ParseTime(string value)
        {
            switch (value)
            {
                case "keep": return TutorialTimeMode.Keep;
                case "pause": return TutorialTimeMode.Pause;
                case "run": return TutorialTimeMode.Run;
                default: throw new FormatException($"Invalid time mode: '{value}'");
            }
        }

        public static TutorialEntryAction ParseAction(string value)
        {
            switch (value)
            {
                case null:
                case "":
                case "none": return TutorialEntryAction.None;
                case "fire_enemy": return TutorialEntryAction.FireEnemy;
                case "show_reward": return TutorialEntryAction.ShowReward;
                default: throw new FormatException($"Invalid entry action: '{value}'");
            }
        }

        public static TutorialRequirement[] ParseCompletion(string value)
        {
            if (string.IsNullOrEmpty(value))
                throw new FormatException("Completion must not be empty");

            var tokens = value.Split('+');
            var result = new TutorialRequirement[tokens.Length];
            for (var i = 0; i < tokens.Length; i++)
                result[i] = ParseRequirement(tokens[i], value);
            return result;
        }

        private static TutorialRequirement ParseRequirement(string token, string whole)
        {
            var colon = token.IndexOf(':');
            var name = colon < 0 ? token : token.Substring(0, colon);
            var arg = colon < 0 ? null : token.Substring(colon + 1);

            switch (name)
            {
                case "tap": return NoArg(TutorialSignalKind.Tap, arg, whole);
                case "enemy_hit": return NoArg(TutorialSignalKind.EnemyHit, arg, whole);
                case "stamina_ready": return NoArg(TutorialSignalKind.StaminaReady, arg, whole);
                case "battle_won": return NoArg(TutorialSignalKind.BattleWon, arg, whole);
                case "reward_card_chosen": return NoArg(TutorialSignalKind.RewardCardChosen, arg, whole);
                case "equip_confirmed": return NoArg(TutorialSignalKind.EquipConfirmed, arg, whole);
                case "reward_claimed": return NoArg(TutorialSignalKind.RewardClaimed, arg, whole);
                case "skill_used": return Slot(TutorialSignalKind.SkillUsed, arg, whole);
                case "equip_slot_chosen": return Slot(TutorialSignalKind.EquipSlotChosen, arg, whole);
                default: throw new FormatException($"Invalid completion '{whole}'");
            }
        }

        private static TutorialRequirement NoArg(TutorialSignalKind kind, string arg, string whole)
        {
            if (arg != null) throw new FormatException($"Completion takes no argument: '{whole}'");
            return new TutorialRequirement(kind, "");
        }

        private static TutorialRequirement Slot(TutorialSignalKind kind, string arg, string whole)
        {
            if (arg == null || arg.Length != 1 || arg[0] < '0' + MinSlot || arg[0] > '0' + MaxSlot)
                throw new FormatException($"Completion needs a slot {MinSlot}-{MaxSlot}: '{whole}'");
            return new TutorialRequirement(kind, arg);
        }
    }
}
