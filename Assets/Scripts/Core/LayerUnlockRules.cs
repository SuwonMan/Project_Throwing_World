using System;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    /// <summary>
    /// 계층 해금 규칙입니다. 런은 항상 1계층에서 시작하고, 해금된 계층까지만 들어갑니다.
    /// N계층 보스를 처치하면 N+1계층이 해금됩니다. 해금된 가장 깊은 계층의 보스를 처치하면
    /// 다음 계층을 해금하고 런을 성공으로 마칩니다(최종 계층 보스는 기존대로 런 성공).
    /// </summary>
    public static class LayerUnlockRules
    {
        public const int FirstFloor = 1;

        /// <summary>런 저장의 진입 제한입니다. 0은 이 기능 이전의 저장이며 제한 없이 이어갑니다.</summary>
        public static int EffectiveLimit(int floorLimit) => floorLimit == 0 ? RunStageRules.FloorCount : floorLimit;

        public static bool IsValidLimit(int floorLimit) =>
            floorLimit == 0 || floorLimit >= FirstFloor && floorLimit <= RunStageRules.FloorCount;

        /// <summary>저장된 해금 값을 1~최종 계층 사이로 맞춥니다.</summary>
        public static int Clamp(int unlockedFloor) => Math.Clamp(unlockedFloor, FirstFloor, RunStageRules.FloorCount);

        /// <summary>이 런에서 보스를 처치한 계층으로 해금되는 가장 깊은 계층입니다. 보스를 처치해야만 해금됩니다.</summary>
        public static int UnlockedBy(RunCheckpoint run)
        {
            int unlocked = FirstFloor;
            if (run?.stages == null) return unlocked;
            for (int i = 0; i < run.stages.Count; i++)
                if (run.stages[i] != null && StageRunProgress.BossCompleted(run.stages[i]))
                    unlocked = Math.Max(unlocked, Math.Min(i + 2, RunStageRules.FloorCount));
            return unlocked;
        }
    }

    /// <summary>모드별로 런과 따로 저장하는 계층 해금 상태입니다. 새 게임(런 초기화)으로 지우지 않습니다.</summary>
    [Serializable]
    public sealed class LayerUnlockData
    {
        public const int CurrentVersion = 1;
        public int version = CurrentVersion;
        public int unlockedFloor = LayerUnlockRules.FirstFloor;
    }
}
