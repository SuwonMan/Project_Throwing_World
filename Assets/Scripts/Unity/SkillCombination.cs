using System;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 보상 화면과 전투가 같은 카탈로그와 공식을 사용합니다.
    public static class SkillCombination
    {
        public static SkillDefinition Resolve(RunSkillData loadout, int main, SkillCatalog skills,
            ProjectileCatalog projectiles, int previewSlot = -1, string replacement = null)
        {
            string IdAt(int slot) => slot == previewSlot ? replacement : loadout.At(slot);
            SkillDefinition Find(string id) =>
                skills.TryGetSkill(id, out var skill) ? skill : throw new InvalidOperationException($"Unknown skill: {id}");
            float Arrival(SkillDefinition skill) =>
                projectiles.TryGetProjectile(skill.ProjectileId, out var projectile)
                    ? projectile.ProjectileArrivalTime
                    : throw new InvalidOperationException($"Unknown projectile: {skill.ProjectileId}");

            var primary = Find(IdAt(main));
            int attack = primary.AttackPower;
            int durability = primary.InitialDurability;
            float cooldown = primary.MaxCooldownSec;
            float stamina = primary.StaminaCost;
            float arrival = Arrival(primary);
            int count = 1;
            // 기본 무기로 교체하면 그 메인의 서브 수치는 적용하지 않습니다.
            int activeSubs = RunSkillData.IsStartingWeapon(primary.Id) ? 0 : Math.Min(RunSkillData.MaxSubSlots, loadout.SubSlotsFor(primary.Id));
            for (int sub = 0; sub < activeSubs; sub++)
            {
                var id = IdAt(RunSkillData.SubIndex(main, sub));
                if (string.IsNullOrEmpty(id)) continue;
                var skill = Find(id);
                attack = checked(attack + RunSkillData.ReflectSub(skill.AttackPower));
                durability = checked(durability + RunSkillData.ReflectSub(skill.InitialDurability));
                cooldown += skill.MaxCooldownSec;
                stamina += skill.StaminaCost;
                arrival += Arrival(skill);
                count++;
            }
            return new SkillDefinition(primary.Id, primary.DisplayName, attack, durability, primary.LaneId,
                cooldown / count, stamina / count, primary.ProjectileId, primary.Rarity) { ArrivalTimeOverride = arrival / count };
        }

        internal static string Describe(SkillDefinition skill) =>
            $"{skill.DisplayName}   공격력 {skill.AttackPower} · 내구도 {skill.InitialDurability}\n" +
            $"쿨타임 {SkillTiers.Label(SkillTiers.Cooldown(skill.MaxCooldownSec))} · 코스트 {skill.StaminaCost:0.##} · " +
            $"도착 {SkillTiers.Label(SkillTiers.Arrival(skill.ArrivalTimeOverride ?? 0f))}";
    }
}
