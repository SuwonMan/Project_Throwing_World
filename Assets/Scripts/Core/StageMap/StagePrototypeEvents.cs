using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    /// <summary>Prototype-only pool: equal independent draws, duplicates allowed within a layer.</summary>
    public static class StagePrototypeEvents
    {
        public static string Name(string id)
        {
            switch (id)
            {
                case "Main-001": return "수상한 행상인";
                case "Main-002": return "수상한 도박꾼";
                case "Main-003": return "정체불명의 유물";
                default: throw new ArgumentException("Unknown prototype event ID.");
            }
        }

        // 이벤트 배정(events)이 생기기 전(main)에 만든 저장에는 배정이 없습니다.
        // 그런 노드는 노드 위치로 항상 같은 이벤트를 고릅니다. 저장을 바꾸지 않아도 재개할 때마다 같은 이벤트가 나옵니다.
        public static string FallbackFor(string stageId, int row, int col)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in $"{stageId}:{row},{col}") hash = (hash ^ c) * 16777619;
                return "Main-00" + (hash % 3 + 1);
            }
        }

        public static void Assign(StageSaveData data, Func<int, int, int> random)
        {
            if (data.events != null && data.events.Count > 0) throw new InvalidOperationException("Assigned event situations must not be rerolled.");
            var nodes = data.content.FindAll(n => n.type == StageContent.Event);
            nodes.Sort((a, b) => a.row != b.row ? a.row.CompareTo(b.row) : a.col.CompareTo(b.col));
            data.events = new List<StageSavedEvent>();
            foreach (var node in nodes)
            {
                int roll = random(0, 3);
                if (roll < 0 || roll >= 3) throw new ArgumentOutOfRangeException(nameof(random));
                data.events.Add(new StageSavedEvent { row = node.row, col = node.col, eventId = "Main-00" + (roll + 1) });
            }
            Validate(data);
        }

        public static void Validate(StageSaveData data)
        {
            if (!StageRunProgress.HasRun(data)) return;
            if (data.events == null) throw new ArgumentException("Missing saved event assignments.");
            var expected = new HashSet<(int, int)>();
            foreach (var node in data.content) if (node.type == StageContent.Event) expected.Add((node.row, node.col));
            foreach (var entry in data.events)
            {
                if (entry == null || !expected.Remove((entry.row, entry.col))) throw new ArgumentException("Duplicate or foreign event node.");
                Name(entry.eventId);
            }
            if (expected.Count != 0) throw new ArgumentException("Event node has no saved situation.");
        }
    }
}
