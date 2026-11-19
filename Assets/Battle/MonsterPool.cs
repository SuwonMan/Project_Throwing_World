using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public static class MonsterPool
    {
        public static Fighter SelectMonster(BattleData data, System.Random random)
        {
            var id = data.pool[random.Next(data.pool.Count)].monster_id;
            return data.fighters.Single(f => f.id == id);
        }
    }
}
