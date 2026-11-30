using System;

namespace ThrowingWorld.Core
{
    public enum CharacterStat { MaxHp, MaxStamina, StaminaRegen }

    public enum StatLevelChangeStatus
    {
        NoActiveRun,
        Applied,
        ZeroDelta,
        AtMinimum,
        AtMaximum,
        InvalidPhase,
        SavePending,
        RunBusy,
        InvalidStat,
        LookupFailed,
        SaveFailed,
        InvalidContent
    }

    public readonly struct StatLevelChangeResult
    {
        public CharacterStat Stat { get; }
        public int RequestedDelta { get; }
        public int? PreviousLevel { get; }
        public int? NewLevel { get; }
        public int AppliedDelta => NewLevel - PreviousLevel ?? 0;
        public StatLevelChangeStatus Status { get; }
        public Exception Error { get; }

        public StatLevelChangeResult(CharacterStat stat, int requestedDelta, StatLevelChangeStatus status,
            int? previousLevel = null, int? newLevel = null, Exception error = null)
        {
            Stat = stat;
            RequestedDelta = requestedDelta;
            Status = status;
            PreviousLevel = previousLevel;
            NewLevel = newLevel ?? previousLevel;
            Error = error;
        }
    }
}
