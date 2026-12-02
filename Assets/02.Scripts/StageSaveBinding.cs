using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.StageMap;

/// <summary>Validation shared by initial creation and loading. Original route validation remains in the generator.</summary>
public static class StageSaveBinding
{
    public static StageSaveData Create(List<int[]> routes,
        IReadOnlyDictionary<(int row, int col), StageContent> content)
    {
        var result = new StageSaveData { stageId = Guid.NewGuid().ToString("N") };
        foreach (var route in routes) result.routes.Add(new StageSavedRoute { columns = (int[])route.Clone() });
        foreach (var node in content)
            result.content.Add(new StageSavedContent { row = node.Key.row, col = node.Key.col, type = node.Value });
        return result;
    }

    public static Dictionary<(int row, int col), StageContent> ValidateContentAndProgress(
        StageSaveData data, IReadOnlyDictionary<(int row, int col), HashSet<(int row, int col)>> graph)
    {
        if (data.content == null || data.version != 1 || string.IsNullOrEmpty(data.stageId))
            throw new InvalidDataException("Invalid stage snapshot.");
        var content = new Dictionary<(int, int), StageContent>();
        foreach (var node in data.content)
        {
            if (node == null) throw new InvalidDataException("Missing content node.");
            content.Add((node.row, node.col), node.type);
        }
        string error = new StageContentRules(graph).Validate(content);
        if (error != null) throw new InvalidDataException(error);
        StageStartSelection.Restore(graph, data);
        StageRunProgress.Validate(data);
        StagePrototypeEvents.Validate(data);
        return content;
    }
}
