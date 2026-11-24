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
    [Serializable] public sealed class StageSaveData
    {
        public int version = 1;
        public string stageId;
        // Normalized vertical map position at the last content entry. Zero is the map's initial bottom position.
        public float mapScrollPosition;
        // The current test generator does not select a theme or layer yet. Do not invent them.
        public string themeId;
        public int layer;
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
