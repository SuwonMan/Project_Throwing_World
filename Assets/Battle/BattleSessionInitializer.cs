using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public static class BattleSessionInitializer
    {
        public static BattleManager Initialize(BattleData data, float? savedHp = null, int? seed = null)
        {
            data.Validate();
            var random = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            var hero = data.fighters.Single(x => string.IsNullOrEmpty(x.pattern));
            float hp = savedHp ?? hero.current_hp;
            if (float.IsNaN(hp) || float.IsInfinity(hp) || hp > hero.max_hp) throw new FormatException(hero.id + " saved HP");
            var root = new GameObject("Battle Session");
            root.SetActive(false);
            try
            {
                var battle = root.AddComponent<BattleManager>();
                var config = data.config[0];
                var player = Spawn(root.transform, data, hero, hp, -config.half_distance);
                var monster = MonsterPool.SelectMonster(data, random);
                var enemy = Spawn(root.transform, data, monster, monster.max_hp, config.half_distance);
                var ai = enemy.gameObject.AddComponent<MonsterAIManager>();
                battle.Bind(config, player, enemy, ai);
                ai.Initialize(battle, data, random);
                root.SetActive(true);
                return battle;
            }
            catch
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(root);
                else UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
        }

        static Combatant Spawn(Transform parent, BattleData data, Fighter fighter, float hp, float x)
        {
            var go = new GameObject(fighter.id);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, 0, 0);
            var combatant = go.AddComponent<Combatant>();
            combatant.Initialize(data, fighter, hp);
            return combatant;
        }
    }
}
