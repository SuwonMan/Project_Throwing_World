using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    [Serializable] public sealed class StageSavedCoordinate
    {
        public int row;
        public int col;
        public StageSavedCoordinate(int row, int col) { this.row = row; this.col = col; }
    }
    [Serializable] public sealed class StageSavedRoute { public int[] columns; }
    [Serializable] public sealed class StageSavedContent
    {
        public int row;
        public int col;
        public StageContent type;
    }
    [Serializable] public sealed class StageSavedEvent
    {
        public int row, col;
        public string eventId;
    }
    [Serializable] public sealed class StageSaveData
    {
        public int version = 1;
        public string stageId;
        // Normalized vertical map position at the last content entry.
        public float mapScrollPosition;
        // Legacy snapshots have no runId; they remain single-map saves.
        public string themeId;
        public int layer;
        public string runId;
        public string profileId;
        public List<StageSavedEvent> events = new List<StageSavedEvent>();
        public string themeName;
        public string[] regionIds;
        public string[] regionNames;
        public int completedLayers;
        public bool nextLayerConfirmed;
        public string runOutcome;
        public List<StageSavedRoute> nextRoutes = new List<StageSavedRoute>();
        public List<StageSavedRoute> routes = new List<StageSavedRoute>();
        public List<StageSavedContent> content = new List<StageSavedContent>();
        public List<StageSavedCoordinate> completed = new List<StageSavedCoordinate>();
        public StageSavedCoordinate pending;
        public bool hasPending;
        public bool contentActive;
        public string outcome;
        public bool hasBattleVitals;
        public float playerHp;
        public float playerMaxHp;
        public bool followUpComplete;
        public bool resultPending;
        public bool abandoned;

        public StageSaveData CopyForProgress()
        {
            var copy = (StageSaveData)MemberwiseClone();
            copy.completed = new List<StageSavedCoordinate>(completed);
            return copy;
        }
    }
}
