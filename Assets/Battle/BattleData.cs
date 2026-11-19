using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    [Serializable] public class Config { public int simulation_fps; public float projectile_collision_radius, hit_radius, half_distance; }
    [Serializable] public class Fighter { public string id, loadout, pattern; public float max_hp, current_hp, max_stamina, stamina_regen_per_sec; }
    [Serializable] public class Candidate { public string monster_id; }
    [Serializable] public class Lane { public string id, arrow; public float arc_height; }
    [Serializable] public class Skill { public Skill Clone() => (Skill)MemberwiseClone(); public string id, lane, icon; public float attack_power, durability, stamina_cost, max_cooldown_sec, flight_duration_sec; public int use_duration_frames; }
    [Serializable] public class Slot { public string loadout, slot_id, skill_id; }
    [Serializable] public class Pattern { public string id; public int min_frames, max_frames; public float enter, exit; }
    [Serializable] public class Weight { public string pattern, previous_slot, next_slot; public float weight; }
    [Serializable] public class Combination { public string loadout, skill_id; }
    [Serializable] public class Keyword { public string id; }
    [Serializable] public class SkillKeyword { public string skill_id, keyword_id; }

    public class BattleData : ScriptableObject
    {
        public List<Config> config = new();
        public List<Fighter> fighters = new();
        public List<Candidate> pool = new();
        public List<Lane> lanes = new();
        public List<Skill> skills = new();
        public List<Slot> slots = new();
        public List<Pattern> patterns = new();
        public List<Weight> weights = new();
        public List<Combination> combinations = new();
        public List<Keyword> keywords = new();
        public List<SkillKeyword> skill_keywords = new();

        static void Require(bool valid, string id)
        {
            if (!valid) throw new FormatException("Invalid battle data: " + id);
        }

        static void Unique(IEnumerable<string> keys)
        {
            var seen = new HashSet<string>();
            foreach (var id in keys) Require(!string.IsNullOrWhiteSpace(id) && seen.Add(id), id);
        }

        public void Validate()
        {
            Require(config.Count == 1, "config");
            var c = config[0];
            Require(c.simulation_fps > 0 && c.half_distance > 0 && c.hit_radius > 0 && c.projectile_collision_radius > 0, "config");
            Unique(fighters.Select(x => x.id));
            Unique(pool.Select(x => x.monster_id));
            Unique(lanes.Select(x => x.id));
            Unique(skills.Select(x => x.id));
            Unique(patterns.Select(x => x.id));
            Unique(slots.Select(x => x.loadout + "/" + x.slot_id));
            Unique(slots.Select(x => x.loadout + "/" + x.skill_id));
            Unique(weights.Select(x => x.pattern + "/" + x.previous_slot + "/" + x.next_slot));
            Require(pool.Count > 0 && fighters.Count(x => string.IsNullOrEmpty(x.pattern)) == 1, "pool/player");
            foreach (var entry in pool) Require(fighters.Any(x => x.id == entry.monster_id && !string.IsNullOrEmpty(x.pattern)), entry.monster_id);
            foreach (var lane in lanes) Require(lane.arc_height >= 0 && !string.IsNullOrEmpty(lane.arrow), lane.id);
            foreach (var s in skills) Require(lanes.Any(x => x.id == s.lane) && s.attack_power >= 0 && s.durability > 0 && s.stamina_cost >= 0 && s.max_cooldown_sec >= 0 && s.flight_duration_sec > 0 && s.use_duration_frames >= 0, s.id);
            foreach (var s in slots) Require(fighters.Any(x => x.loadout == s.loadout) && skills.Any(x => x.id == s.skill_id) && !string.IsNullOrWhiteSpace(s.slot_id), s.slot_id);
            foreach (var f in fighters)
            {
                bool player = string.IsNullOrEmpty(f.pattern);
                Require(f.max_hp > 0 && f.current_hp <= f.max_hp && f.max_stamina > 0 && f.stamina_regen_per_sec >= 0, f.id);
                var ids = slots.Where(x => x.loadout == f.loadout).Select(x => x.slot_id).ToList();
                Require(ids.Count >= (player ? 3 : 1) && ids.Count <= 5, f.loadout);
                if (player) continue;
                var p = patterns.Find(x => x.id == f.pattern);
                Require(p != null && p.min_frames >= 1 && p.max_frames >= p.min_frames && p.max_frames < int.MaxValue && p.enter >= 0 && p.enter < p.exit && p.exit <= 1, f.pattern);
                Require(f.stamina_regen_per_sec > 0 || slots.Where(x => x.loadout == f.loadout).All(x => skills.Find(s => s.id == x.skill_id).stamina_cost == 0), f.id + " recovery");
                foreach (var prev in ids.Prepend(""))
                {
                    var row = weights.Where(x => x.pattern == p.id && x.previous_slot == prev).ToList();
                    Require(row.Count == ids.Count && row.All(x => ids.Contains(x.next_slot) && x.weight >= 0) && row.Sum(x => x.weight) > 0, p.id + "/" + prev);
                }
                Require(weights.Count(x => x.pattern == p.id) == ids.Count * (ids.Count + 1), p.id);
            }
            foreach (var w in weights) Require(patterns.Any(x => x.id == w.pattern), w.pattern);
            Unique(keywords.Select(x => x.id));
            Unique(combinations.Select(x => x.loadout + "/" + x.skill_id));
            Unique(skill_keywords.Select(x => x.skill_id + "/" + x.keyword_id));
            foreach (var link in combinations) Require(slots.Any(x => x.loadout == link.loadout) && skills.Any(x => x.id == link.skill_id), link.skill_id);
            foreach (var link in skill_keywords) Require(skills.Any(x => x.id == link.skill_id) && keywords.Any(x => x.id == link.keyword_id), link.keyword_id);
        }
    }
}
