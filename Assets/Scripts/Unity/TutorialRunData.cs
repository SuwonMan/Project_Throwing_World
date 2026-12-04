using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class TutorialRunConfig
    {
        public string characterId;
        public int initialGold;
        public string[] mainSkillIds;
        public int subSlotCount;
    }

    [Serializable]
    public sealed class TutorialRunNode
    {
        public string nodeId;
        // battle, event, shop
        public string nodeType;
        // 전투는 battle_id, 이벤트는 저장 이벤트 ID(Main-00x)입니다.
        public string refId;
    }

    // 전투별 덮어쓰기입니다. 0(정수)과 -1(실수), 빈 문자열은 원본 값을 쓴다는 뜻입니다.
    [Serializable]
    public sealed class TutorialRunBattle
    {
        public string battleId;
        public string monsterId;
        public int monsterLevel;
        public int monsterMaxHp;
        public int characterMaxStamina;
        public float characterStaminaRecoveryPerSec = -1f;
        public float slot1CooldownSec = -1f;
        public string extraMonsterSkillId;
        public string rewardSkillId;
        public int rewardGold;
    }

    [Serializable]
    public sealed class TutorialRunShopItem
    {
        public string skillId;
        public int price;
    }

    [Serializable]
    public sealed class TutorialRunStatPrices
    {
        public int maxHp;
        public int maxStamina;
        public int staminaRecovery;
    }

    [Serializable]
    public sealed class TutorialRunStep
    {
        public string sectionId;
        public string stepId;
        public int stepOrder;
        public string speaker;
        public string portraitId;
        public string text;
        public string textStyle;
        public string timeMode;
        public string targetId;
        public string cursor;
        public string completion;
        public string entryAction;
        public string entryArg;
        public float entryDelaySec;
        public string origin;
        // 대사창의 고정 위치(top, bottom)입니다. 비면 강조 대상을 피해 자동으로 정합니다.
        public string textPosition;
    }

    [Serializable]
    public sealed class TutorialRunContent
    {
        public TutorialRunConfig config;
        public TutorialRunNode[] nodes;
        public TutorialRunBattle[] battles;
        public TutorialRunShopItem[] shopItems;
        public TutorialRunStatPrices statPrices;
        public TutorialRunStep[] steps;

        public TutorialRunBattle FindBattle(string battleId) =>
            Array.Find(battles, battle => battle.battleId == battleId) ??
            throw new InvalidOperationException($"Unknown tutorial battle: {battleId}.");
    }

    public sealed class TutorialRunData : ScriptableObject
    {
        [SerializeField] private TutorialRunContent content;

        public TutorialRunContent Content => content;

        public static TutorialRunData Load() => Resources.Load<TutorialRunData>("TutorialRunData");

        public IReadOnlyList<TutorialStep> CreateSteps()
        {
            var result = new List<TutorialStep>(content.steps.Length);
            foreach (var r in content.steps)
                result.Add(new TutorialStep(r.stepId, r.stepOrder, r.speaker, r.portraitId, r.text,
                    TutorialStepParser.ParseTime(r.timeMode), r.targetId,
                    TutorialStepParser.ParseCompletion(r.completion),
                    TutorialStepParser.ParseAction(r.entryAction), r.entryDelaySec,
                    r.sectionId, r.textStyle, r.cursor == "finger", r.entryArg, r.textPosition));
            return result;
        }

#if UNITY_EDITOR
        public void SetImportedData(TutorialRunContent value) => content = value;
#endif
    }
}
