using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class MonsterPoolCatalog : ScriptableObject
    {
        public const string ResourcePath = "MonsterPoolCatalog";

        [Serializable]
        public sealed class Pool
        {
            [SerializeField] private string id;
            [SerializeField] private string areaId;
            [SerializeField] private MonsterBattleType battleType;
            [SerializeField] private MonsterPoolEntry[] items;

            public string Id => id;
            public string AreaId => areaId;
            public MonsterBattleType BattleType => battleType;
            public IReadOnlyList<MonsterPoolEntry> Items => Array.AsReadOnly(items);

            public Pool(string id, string areaId, MonsterBattleType battleType, IEnumerable<MonsterPoolEntry> items)
            {
                this.id = id;
                this.areaId = areaId;
                this.battleType = battleType;
                this.items = new List<MonsterPoolEntry>(items).ToArray();
            }
        }

        [SerializeField] private Pool[] pools = Array.Empty<Pool>();

        public static MonsterPoolCatalog Load() => Resources.Load<MonsterPoolCatalog>(ResourcePath);

        public (string Id, IReadOnlyList<MonsterPoolEntry> Items) Find(string areaId, MonsterBattleType battleType)
        {
            var pool = Array.Find(pools, item => item.AreaId == areaId && item.BattleType == battleType);
            return pool == null ? default : (pool.Id, pool.Items);
        }

#if UNITY_EDITOR
        public void SetImportedData(IEnumerable<Pool> imported) => pools = new List<Pool>(imported).ToArray();
#endif
    }
}
