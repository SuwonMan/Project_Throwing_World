using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    /// <summary>
    /// 튜토리얼의 고정 지도입니다. 시작점 하나에서 갈림길 없이 이어지며 보스 노드가 없습니다.
    /// 일반 런의 지도 생성·검증 규칙은 사용하지 않습니다.
    /// </summary>
    public static class TutorialStageMap
    {
        public static StageSaveData Create(string stageId, IReadOnlyList<StageContent> nodes, string eventId)
        {
            if (string.IsNullOrEmpty(stageId)) throw new ArgumentException("Stage id is required.", nameof(stageId));
            if (nodes == null || nodes.Count == 0) throw new ArgumentException("Nodes are required.", nameof(nodes));
            var structure = StageMapStructure.Linear(nodes.Count);
            var data = new StageSaveData { stageId = stageId };
            data.routes.Add(new StageSavedRoute { columns = (int[])structure.Routes[0].Clone() });
            for (int i = 0; i < nodes.Count; i++)
            {
                int row = i + 1, col = structure.LeftStart;
                data.content.Add(new StageSavedContent { row = row, col = col, type = nodes[i] });
                if (nodes[i] == StageContent.Event)
                    data.events.Add(new StageSavedEvent { row = row, col = col, eventId = eventId });
            }
            return data;
        }

        public static StageMapStructure Structure(StageSaveData data)
        {
            if (data?.content == null) throw new ArgumentException("Tutorial map content is missing.", nameof(data));
            return StageMapStructure.Linear(data.content.Count);
        }

        public static StageStartSelection Restore(StageSaveData data) =>
            StageStartSelection.Restore(Structure(data).Next, data);
    }
}
