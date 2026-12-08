using System;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // ScriptableObject는 설정값을 프로젝트 파일로 보관하는 Unity 자료형입니다. 여기에는 에디터에서 변환한 보상 표가 들어갑니다.
    public sealed class RewardCatalog : ScriptableObject
    {
        public Sprite rewardBanner, rewardCard, coin, exitButton;
        // 오른쪽 위 X에 쓰는 정사각형 버튼. Tools > Throwing World > Setup Exit Icon이 연결합니다.
        public Sprite closeButton;
        public SkillResourceCatalog skillArt;
        // 장비 장착 화면 스프라이트. Tools > Throwing World > Setup Equipment UI가 연결합니다.
        public EquipmentUIArt equipmentArt;
        public CharacterSkillLoadout startingLoadout;
        public ProjectileCatalog projectiles;
        public GoldRule[] gold;
        public WeaponRule[] weapons;
        public WeaponCandidate[] entries;

        public const string ResourceName = "RewardCatalog";

        public static RewardCatalog Load() => Resources.Load<RewardCatalog>(ResourceName);

        public GoldRule FindBattleGold(int floor, StageContent node) => Find(floor, node switch
        {
            StageContent.Battle => 1,
            StageContent.Boss => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(node))
        });

        // 신규 런의 장비는 추첨하지 않습니다. 데이터 도입 전 프로젝트는 기존 시작 장비로 실행합니다.
        public string[] NewRunWeapons()
        {
            var ids = RunSkillData.StartingWeapons;
            var skills = startingLoadout.Catalog;
            if (!ids.Any(id => skills.TryGetSkill(id, out _)))
                return Array.ConvertAll(startingLoadout.ResolveSkills(), definition => definition.Id);
            foreach (var id in ids)
            {
                if (!skills.TryGetSkill(id, out var skill) || !projectiles.TryGetProjectile(skill.ProjectileId, out _))
                    throw new InvalidOperationException($"시작 무기 {id}의 스킬 또는 투사체 데이터를 확인하세요.");
            }
            return ids.ToArray();
        }

        // 일반 후보가 소진되면 대체 스킬도 실제로 지급되므로 두 목록을 함께 확인합니다.
        public static void ValidateDropSkills(CharacterSkillLoadout loadout, ProjectileCatalog shots,
            WeaponCandidate[] candidates, WeaponRule[] rules)
        {
            if (loadout == null || loadout.Catalog == null || shots == null)
                throw new InvalidOperationException("RewardCatalog에 시작 장비, 스킬 표, 투사체 표를 연결하세요.");
            foreach (var id in candidates.Select(c => c.skill).Concat(rules.Select(r => r.fallback)).Distinct())
            {
                if (!loadout.Catalog.TryGetSkill(id, out var skill))
                    throw new InvalidOperationException($"보상 후보 {id}: 공통 스킬 표에 없습니다.");
                if (!shots.TryGetProjectile(skill.ProjectileId, out _))
                    throw new InvalidOperationException($"보상 후보 {id}: 투사체 {skill.ProjectileId}가 공통 표에 없습니다.");
            }
        }

        // 이벤트에는 같은 층에 획득과 지출이 모두 있어 선택지의 ID까지 일치해야 합니다.
        public GoldRule Find(int floor, string sequenceType, string ruleId = null)
        {
            if (sequenceType == "event" && string.IsNullOrEmpty(ruleId))
                throw new ArgumentException("Event gold requires a reward rule ID.", nameof(ruleId));
            return gold.SingleOrDefault(r => r.floor == floor && r.sequenceType == sequenceType &&
                (ruleId == null || r.id == ruleId))
                ?? throw new InvalidOperationException($"Missing gold rule: {floor}, {sequenceType}, {ruleId}");
        }

        internal string LegacySequence(int floor, int nodeType, string ruleId)
        {
            if (nodeType == 1) return "battle_normal";
            if (nodeType == 3) return "battle_boss";
            var rule = gold.SingleOrDefault(r => r.floor == floor && r.id == ruleId);
            if (nodeType == 2 && rule?.WeaponNodeType == 2) return rule.sequenceType;
            throw new InvalidOperationException($"Invalid legacy gold rule: {floor}, {nodeType}, {ruleId}");
        }

        public GoldRule Find(int floor, int nodeType, string eventGoldId = null) =>
            Find(floor, LegacySequence(floor, nodeType, eventGoldId), eventGoldId);
    }
}
