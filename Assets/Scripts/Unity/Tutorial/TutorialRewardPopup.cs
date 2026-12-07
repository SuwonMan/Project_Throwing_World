using System;
using System.Collections.Generic;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 튜토리얼 전투 뒤 무기 하나를 장착해 보는 보상 화면입니다. 넘기기 없이 장착과 수령까지 진행합니다.
    public sealed class TutorialRewardPopup : RewardSelectionView
    {
        protected override bool AllowSkip => false;

        protected override void DrawHeading(RewardRun run, RewardCatalog catalog)
        {
            DrawBanner(catalog, "튜토리얼 보상\n무기를 장착해 보세요", 44);
        }

        // 디스크에 쓰지 않는 세션입니다. 저장 콜백은 항상 성공하고, 골드는 지급하지 않습니다.
        public static RewardSession CreateSession(RewardCatalog catalog, string rewardSkillId, string mainSkillId1,
            string mainSkillId2)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (string.IsNullOrEmpty(rewardSkillId)) throw new ArgumentException("Reward skill is required.", nameof(rewardSkillId));
            if (string.IsNullOrEmpty(mainSkillId1)) throw new ArgumentException("Main skill is required.", nameof(mainSkillId1));
            if (string.IsNullOrEmpty(mainSkillId2)) throw new ArgumentException("Main skill is required.", nameof(mainSkillId2));
            var run = new RewardRun
            {
                mainSlots = 3,
                subSlots = RunSkillData.DefaultSubSlots,
                capacity = 3,
                weapons = new List<string> { mainSkillId1, mainSkillId2 },
                gold = 0,
                hp = 1,
                pending = new NodeReward
                {
                    node = "tutorial",
                    sequenceType = "battle_normal",
                    floor = 1,
                    goldTaken = true,
                    gold = 0,
                    groups = new List<RewardGroup>
                    {
                        new RewardGroup { rule = "tutorial", choices = new List<string> { rewardSkillId } }
                    }
                }
            };
            return new RewardSession(catalog, run, _ => true, 0);
        }
    }
}
