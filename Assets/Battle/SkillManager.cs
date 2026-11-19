using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class SkillManager : MonoBehaviour
    {
        Combatant _owner;
        public SkillSlot[] Slots { get; private set; }
        public Skill[] CombinationSkills { get; private set; }
        public SkillKeyword[] Keywords { get; private set; }

        internal void Initialize(Combatant owner, BattleData data)
        {
            _owner = owner;
            var fighter = owner.Data;
            Slots = data.slots.Where(s => s.loadout == fighter.loadout).OrderBy(s => s.slot_id, StringComparer.Ordinal)
                .Select(s => new SkillSlot(s.slot_id, data.skills.Find(k => k.id == s.skill_id), data)).ToArray();
            CombinationSkills = data.combinations.Where(x => x.loadout == fighter.loadout)
                .Select(link => data.skills.Single(skill => skill.id == link.skill_id).Clone()).ToArray();
            var ids = Slots.Select(x => x.Skill.id).Concat(CombinationSkills.Select(x => x.id)).ToHashSet();
            Keywords = data.skill_keywords.Where(x => ids.Contains(x.skill_id)).ToArray();
        }

        public string TryUseSkill(BattleManager battle, int index)
        {
            if (battle.Finished || _owner.Hp <= 0) return "battle_inactive";
            if (index < 0 || index >= Slots.Length) return "invalid_slot";
            var slot = Slots[index];
            if (slot.ReadyAt > battle.Frame) return "cooldown";
            if (_owner.Stamina < slot.Skill.stamina_cost) return "insufficient_stamina";
            var projectile = battle.PrepareProjectile(_owner, slot);
            slot.ReadyAt = battle.Frame + slot.CooldownTicks;
            _owner.TrySpendStamina(slot.Skill.stamina_cost);
            projectile.gameObject.SetActive(true);
            return null;
        }
    }
}
