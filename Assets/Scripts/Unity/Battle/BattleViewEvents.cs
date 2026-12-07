using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public enum BattleAttack
    {
        Shoot,
        Slash,
        Magic
    }

    public sealed class BattleViewEvents
    {
        public event Action<string, BattleAttack> Attacked;
        public event Action<string> Hit;
        public event Action<BattleProjectile, CombatantView, CombatantView, SkillDefinition, int, Vector2> ProjectileHit;
        public event Action<string> Died;
        public event Action BattleEnded;

        public void PublishAttack(string unitId, BattleAttack attack) => Attacked?.Invoke(unitId, attack);
        public void PublishHit(string unitId) => Hit?.Invoke(unitId);
        internal void PublishProjectileHit(BattleProjectile projectile, Vector2 point) =>
            ProjectileHit?.Invoke(projectile, projectile.Owner, projectile.Target, projectile.Skill,
                (int)Math.Round(projectile.Damage, MidpointRounding.AwayFromZero), point);
        public void PublishDeath(string unitId) => Died?.Invoke(unitId);
        public void EndBattle() => BattleEnded?.Invoke();
    }
}
