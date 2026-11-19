using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class Combatant : MonoBehaviour
    {
        public Fighter Data { get; private set; }
        public SkillManager Skills { get; private set; }
        public SkillSlot[] Slots => Skills.Slots;
        public float Hp, Stamina;
        double _regenCredit;
        internal void Initialize(BattleData data, Fighter fighter, float hp)
        {
            Data = fighter;
            Hp = hp;
            Stamina = fighter.max_stamina;
            Skills = gameObject.AddComponent<SkillManager>();
            Skills.Initialize(this, data);
        }
        public event Action Died;

        public void ApplyDamage(float damage)
        {
            if (Hp <= 0) return;
            Hp = Mathf.Max(0, Hp - damage);
            if (Hp == 0) Died?.Invoke();
        }

        public bool TrySpendStamina(float cost)
        {
            if (Stamina < cost) return false;
            Stamina -= cost;
            return true;
        }

        public void Recover(double dt)
        {
            if (Stamina >= Data.max_stamina) { _regenCredit = 0; return; }
            _regenCredit += dt * Data.stamina_regen_per_sec;
            var gain = Math.Floor(_regenCredit + 1e-10);
            Stamina = Mathf.Min(Data.max_stamina, Stamina + (float)gain);
            _regenCredit = Stamina >= Data.max_stamina ? 0 : Math.Max(0, _regenCredit - gain);
        }
    }
}
