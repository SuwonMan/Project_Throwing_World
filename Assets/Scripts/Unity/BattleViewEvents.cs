using System;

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
        public event Action<string> Died;
        public event Action BattleEnded;

        public void PublishAttack(string unitId, BattleAttack attack) => Attacked?.Invoke(unitId, attack);
        public void PublishHit(string unitId) => Hit?.Invoke(unitId);
        public void PublishDeath(string unitId) => Died?.Invoke(unitId);
        public void EndBattle() => BattleEnded?.Invoke();
    }
}
