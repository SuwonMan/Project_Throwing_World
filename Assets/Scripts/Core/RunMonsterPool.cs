using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public enum MonsterBattleType { NORMAL, ELITE, BOSS }

    [Serializable]
    public struct MonsterPoolEntry : IEquatable<MonsterPoolEntry>
    {
        // Public fields are required for Unity's checkpoint and catalog serialization.
        public string monId;
        public int monLevel;
        public string MonsterId => monId;
        public int MonsterLevel => monLevel;

        public MonsterPoolEntry(string monsterId, int monsterLevel)
        {
            monId = monsterId;
            monLevel = monsterLevel;
        }

        public bool Equals(MonsterPoolEntry other) => monId == other.monId && monLevel == other.monLevel;
        public override bool Equals(object obj) => obj is MonsterPoolEntry other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(monId, monLevel);
    }

    [Serializable]
    public sealed class RunSavedMonsterPool
    {
        public string stageId;
        public string areaId;
        public MonsterBattleType battleType;
        public string poolId;
        public List<MonsterPoolEntry> original;
        public List<MonsterPoolEntry> remaining;

        internal RunSavedMonsterPool CopyForDraw() => new()
        {
            stageId = stageId,
            areaId = areaId,
            battleType = battleType,
            poolId = poolId,
            original = new List<MonsterPoolEntry>(original),
            remaining = new List<MonsterPoolEntry>(remaining.Count == 0 ? original : remaining)
        };

        internal RunSavedMonsterPool CopyForRestore()
        {
            var copy = (RunSavedMonsterPool)MemberwiseClone();
            copy.original = new List<MonsterPoolEntry>(original);
            copy.remaining = new List<MonsterPoolEntry>(remaining);
            return copy;
        }
    }
}
