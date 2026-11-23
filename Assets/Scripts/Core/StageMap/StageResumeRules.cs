using System;

namespace ThrowingWorld.StageMap
{
    public enum StageResumeAction { Map, EnterContent, Defeat, FollowUp, Result, Abandoned, MissingVitals }

    public static class StageResumeRules
    {
        public static void Validate(StageSaveData data)
        {
            if (data.hasBattleVitals && (float.IsNaN(data.playerHp) || float.IsInfinity(data.playerHp) ||
                float.IsNaN(data.playerMaxHp) || float.IsInfinity(data.playerMaxHp) ||
                data.playerMaxHp <= 0 || data.playerHp < 0 || data.playerHp > data.playerMaxHp))
                throw new ArgumentException("Invalid saved battle HP.");
            if (data.followUpComplete && data.outcome != "victory")
                throw new ArgumentException("Follow-up requires a confirmed victory.");
            if (data.resultPending && (!data.followUpComplete || data.hasPending || data.completed.Count == 0))
                throw new ArgumentException("Invalid result confirmation phase.");
        }

        public static StageResumeAction Decide(StageSaveData data, bool battle)
        {
            Validate(data);
            if (data.abandoned) return StageResumeAction.Abandoned;
            if (data.resultPending) return StageResumeAction.Result;
            if (data.outcome == "defeat") return StageResumeAction.Defeat;
            if (data.outcome == "victory") return StageResumeAction.FollowUp;
            if (!data.hasPending) return StageResumeAction.Map;
            if (battle && data.contentActive)
            {
                if (!data.hasBattleVitals) return StageResumeAction.MissingVitals;
                if ((double)data.playerHp / data.playerMaxHp <= 0.01) return StageResumeAction.Defeat;
            }
            return StageResumeAction.EnterContent;
        }
    }
}
