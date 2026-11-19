using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class SkillSlot
    {
        public readonly string Id;
        public readonly Skill Skill;
        public readonly Lane Lane;
        public readonly int CooldownTicks;
        public long ReadyAt;
        public SkillSlot(string id, Skill skill, BattleData data)
        {
            Id = id;
            Skill = (Skill)skill.Clone();
            Lane = data.lanes.Find(x => x.id == skill.lane);
            CooldownTicks = Mathf.CeilToInt(skill.max_cooldown_sec * data.config[0].simulation_fps);
            ReadyAt = CooldownTicks;
        }
    }
}
