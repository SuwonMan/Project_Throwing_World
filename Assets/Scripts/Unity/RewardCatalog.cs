using System;
using System.Linq;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // ScriptableObject는 설정값을 프로젝트 파일로 보관하는 Unity 자료형입니다. 여기에는 에디터에서 변환한 보상 표가 들어갑니다.
    public sealed class RewardCatalog : ScriptableObject
    {
        public Sprite rewardBanner, rewardCard, coin, exitButton;
        public SkillResourceCatalog skillArt;
        public CharacterSkillLoadout startingLoadout;
        public ProjectileCatalog projectiles;
        public GoldRule[] gold;
        public WeaponRule[] weapons;
        public WeaponCandidate[] entries;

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
