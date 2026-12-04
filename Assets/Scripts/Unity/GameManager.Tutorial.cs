using System;
using System.Collections.Generic;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 튜토리얼 런입니다. 화면과 런 규칙은 일반 런과 같고, 저장은 메모리에만 하며 지도·보상·상점은 CSV 값으로 고정합니다.
    public sealed partial class GameManager
    {
        private const string TutorialTheme = "land";
        private const string TutorialGoldRule = "TUTORIAL";
        private TutorialRunData tutorial;
        // 새 게임에서 시작한 튜토리얼을 마치면 메인 화면에서 이어 시작할 실제 런 요청입니다.
        private bool newGameAfterTutorial;
        private string resetRunAfterTutorial;

        /// <summary>새 게임이 튜토리얼부터 시작해야 하는지입니다.</summary>
        public bool NeedsTutorial => Mode == RunMode.Build && !TutorialRecord.Completed;

        internal void RequestNewGameAfterTutorial(string confirmedResetRunId)
        {
            newGameAfterTutorial = true;
            resetRunAfterTutorial = confirmedResetRunId;
        }

        /// <summary>메인 화면이 설정을 마친 뒤 호출합니다. 요청이 없으면 아무것도 하지 않습니다.</summary>
        public bool StartNewGameAfterTutorial(BattleCharacterData hero, CharacterSkillLoadout loadout, int subSlots)
        {
            if (!newGameAfterTutorial) return false;
            newGameAfterTutorial = false;
            return StartNewGame(hero, loadout, subSlots, resetRunAfterTutorial);
        }

        /// <summary>안내의 마지막 단계가 끝났습니다. 남은 화면과 상관없이 튜토리얼 런을 버리고 메인 화면으로 갑니다.</summary>
        internal bool FinishTutorialRun()
        {
            if (tutorial == null || Busy) return false;
            LeaveTutorialRun();
            return true;
        }

        private void LeaveTutorialRun()
        {
            Load(scenes.Lobby);
            TutorialRunCompleted?.Invoke();
        }

        /// <summary>튜토리얼을 끝내고(안내 종료 대사 또는 고정 지도 완주) 로비로 돌아갈 때 알립니다.</summary>
        public event Action TutorialRunCompleted;

        // 안내 진행기가 받는 화면 알림입니다. 튜토리얼 런에서만 발생합니다. 전투는 (초기화 객체, 지도 노드 순번)입니다.
        internal event Action<BattleSessionInitializer, int> TutorialBattleStarted;
        internal event Action<RewardSelectionView> TutorialRewardOpened;
        // 지도(팝업 틀), 이벤트(화면 준비, 노드 순번), 상점(화면, 노드 순번)입니다.
        internal event Action<StageMapPopupHost> TutorialMapShown;
        internal event Action<EventManager, int> TutorialEventShown;
        internal event Action<RunShopView, int> TutorialShopShown;

        // 지도는 Assembly-CSharp에 있어 화면이 준비되면 직접 알려 줍니다. 일반 런에서는 아무것도 하지 않습니다.
        public void ReportTutorialMap(StageMapPopupHost popups)
        {
            if (tutorial != null) TutorialMapShown?.Invoke(popups);
        }

        internal void ReportTutorialShop(RunShopView shop)
        {
            if (tutorial != null) TutorialShopShown?.Invoke(shop, progress.Saved.Stage.pending.row);
        }

        internal void ReportTutorialEvent(EventManager events)
        {
            if (tutorial != null) TutorialEventShown?.Invoke(events, progress.Saved.Stage.pending.row);
        }

        // 로비(메인 화면)가 카탈로그를 설정한 뒤에 시작할 수 있습니다.
        public bool CanStartTutorialRun => CanStart && !lobbyLoadFailed && runCatalog != null && goldCatalog != null &&
            rewardCatalog != null && monsterPoolCatalog != null;

        /// <summary>마지막으로 시작한 튜토리얼이 개발용 전투 조작(몬스터 즉시 처치)을 요청했는지입니다.</summary>
        public bool TutorialTestControls { get; private set; }

        /// <param name="testControls">개발용 흐름 확인에서만 true입니다. 일반 플레이에는 즉시 처치 버튼이 없습니다.</param>
        public bool StartTutorialRun(TutorialRunData data, bool testControls = false)
        {
            if (!CanStartTutorialRun) return false;
            var content = data != null ? data.Content : null;
            if (content?.config == null) throw new ArgumentException("TutorialRunData is not imported.", nameof(data));
            TutorialTestControls = testControls;
            Execute(() => BeginTutorialRun(data), () => StartTutorialRun(data, testControls));
            return tutorial == data;
        }

        private void BeginTutorialRun(TutorialRunData data)
        {
            var content = data.Content;
            var config = content.config;
            var levels = runCatalog.GetInitialCharacterStatLevels(config.characterId);
            var monsters = new List<MonsterPoolEntry>
            {
                new(content.battles[0].monsterId, content.battles[0].monsterLevel)
            };
            var shop = new FixedShop(content.shopItems.Select(item => (item.skillId, item.price)).ToArray(),
                content.statPrices.maxHp, content.statPrices.maxStamina, content.statPrices.staminaRecovery);
            RunProgress started = null;
            // 첫 인자의 저장 함수는 아무것도 쓰지 않습니다. 실제 런 저장과 계층 해금에는 접근하지 않습니다.
            started = new RunProgress(_ => { }, TutorialStageMap.Restore, _ => 0,
                (area, type) => ($"TUTORIAL_{type}", monsters), runCatalog.ValidateEncounterMonster,
                runCatalog.GetMaxCharacterStatLevels, loadRunCharacter, goldCatalog.MaxGold,
                (_, _) => (TutorialGoldRule, TutorialBattle(started.Saved).rewardGold),
                null, message => Debug.LogWarning(message, this), shop);
            var eventNode = Array.Find(content.nodes, node => node.nodeType == "event");
            var types = content.nodes.Select(node => node.nodeType switch
            {
                "event" => StageContent.Event,
                "shop" => StageContent.Shop,
                _ => StageContent.Battle
            }).ToArray();
            if (!started.Start(config.characterId, levels, config.initialGold, config.mainSkillIds,
                    () => TutorialStageMap.Create(Guid.NewGuid().ToString("N"), types, eventNode?.refId),
                    TutorialTheme, RunStageRules.LandRegionIds.ToArray(), config.subSlotCount))
                throw new InvalidOperationException("Tutorial run could not start.");

            // 여기까지 성공한 뒤에만 화면 상태를 바꿉니다. 로비로 돌아가면 ConfigureRun이 일반 모드로 되돌립니다.
            ClearRunReferences();
            Mode = RunMode.Tutorial;
            scenes = RunScenes.Tutorial;
            ForceLandThemeForTesting = false;
            restoreStage = TutorialStageMap.Restore;
            prepareStage = null;
            store = null;
            tutorial = data;
            progress = started;
            LastStatLevelChange = null;
            available = progress.Saved;
            RouteCurrent();
        }

        private TutorialRunBattle TutorialBattle(RunCheckpoint saved)
        {
            var node = tutorial.Content.nodes[saved.Stage.pending.row - 1];
            return tutorial.Content.FindBattle(node.refId);
        }

        private NodeReward TutorialReward(RunContentTicket ticket, RunCheckpoint saved)
        {
            var battle = TutorialBattle(saved);
            var reward = new NodeReward
            {
                node = ticket.NodeId, sequenceType = "battle_normal", goldRule = TutorialGoldRule, floor = saved.Floor,
                hp = saved.hp, gold = saved.rewardGold, goldTaken = saved.rewardGoldTaken
            };
            if (!string.IsNullOrEmpty(battle.rewardSkillId))
                reward.groups.Add(new RewardGroup { rule = TutorialGoldRule, choices = new List<string> { battle.rewardSkillId } });
            return reward;
        }

        private bool TryFinishTutorialRun()
        {
            if (tutorial == null || progress.Saved.phase != RunPhase.Map ||
                progress.Saved.Stage.completed.Count < tutorial.Content.nodes.Length) return false;
            LeaveTutorialRun();
            return true;
        }
    }
}
