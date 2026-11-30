using System;

namespace ThrowingWorld.Core
{
    public readonly struct GoldChange
    {
        public int Before { get; }
        public int RequestedDelta { get; }
        public int ActualDelta => After - Before;
        public int After { get; }

        internal GoldChange(int before, int requestedDelta, int after)
        {
            Before = before;
            RequestedDelta = requestedDelta;
            After = after;
        }
    }

    public static class GoldRules
    {
        public static GoldChange Calculate(int balance, int delta, int maxGold)
        {
            if (maxGold < 0) throw new ArgumentOutOfRangeException(nameof(maxGold));
            if (balance < 0 || balance > maxGold) throw new ArgumentOutOfRangeException(nameof(balance));
            var after = (int)Math.Clamp((long)balance + delta, 0L, maxGold);
            return new GoldChange(balance, delta, after);
        }
    }

    public enum RunGoldChangeStatus
    {
        Applied, NoActiveRun, RunBusy, SavePending, InvalidPhase, InvalidContent, SaveFailed,
        RewardUnavailable, RewardAlreadyTaken
    }

    public readonly struct RunGoldChangeResult
    {
        public RunGoldChangeStatus Status { get; }
        public GoldChange? Change { get; }
        public Exception Error { get; }

        public RunGoldChangeResult(RunGoldChangeStatus status, GoldChange? change = null, Exception error = null)
        {
            Status = status;
            Change = change;
            Error = error;
        }
    }

    public sealed class RunGoldLimitException : NotSupportedException
    {
        public RunGoldLimitException(int balance, int maxGold)
            : base($"저장 골드 {balance}이(가) 현재 상한 {maxGold}을(를) 초과합니다.") { }
    }
}
