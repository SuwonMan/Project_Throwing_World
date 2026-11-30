using System;
using System.Collections.Generic;
using System.IO;

namespace ThrowingWorld.Core
{
    // 이벤트 결과를 런에 반영합니다. 골드·현재 체력·무기와 노드 완료를 같은 파일에 한 번에 씁니다.
    // 따로 저장하면 그 사이에 종료·재개될 때 같은 효과가 두 번 반영될 수 있습니다(RunBattleIntegration.md 이벤트 담당자).
    public sealed partial class RunProgress
    {
        // goldDelta: 잔액은 GoldRules.Calculate로 0~상한 사이로 맞춥니다.
        // hpDelta: 현재 체력 변화. 결과가 0 이하가 되면 거부합니다(선택 시점에 판정). 최대 체력은 넘지 않습니다.
        // weapon: 지급할 무기와 장착 칸. null이면 무기 없음, 무기를 받지 않고 넘긴 경우도 null입니다.
        // statLevelUp: 레벨을 1 올릴 능력치. 이미 최대 레벨이면 변화 없이 진행합니다.
        public bool CompleteEvent(RunContentTicket ticket, int goldDelta, float hpDelta = 0, string weapon = null, int weaponSlot = -1,
            CharacterStat? statLevelUp = null)
        {
            if (NeedsSave || writing || Saved?.phase != RunPhase.Event || !Saved.Ticket.Equals(ticket)) return false;
            var candidate = Copy();
            candidate.gold = GoldRules.Calculate(Current.Gold, goldDelta, maxGold).After;
            if (hpDelta != 0)
            {
                float hp = candidate.hp + hpDelta;
                if (!float.IsFinite(hp) || hp <= 0) return false;
                candidate.hp = Math.Min(hp, candidate.maxHp);
            }
            if (!string.IsNullOrEmpty(weapon) && !EquipEventWeapon(candidate, weapon, weaponSlot)) return false;
            if (statLevelUp.HasValue) RaiseEventStat(candidate, statLevelUp.Value);
            return CompleteNode(candidate, ticket);
        }

        // 상점과 같은 능력치 레벨 표(statCaps, loadCharacter)를 씁니다.
        // 통합 지침: 이벤트로 최대 체력이 올라도 현재 체력은 유지합니다(상점 구매와 다름).
        private void RaiseEventStat(RunCheckpoint candidate, CharacterStat stat)
        {
            var levels = new CharacterStatLevels(candidate.maxHpLevel, candidate.maxStaminaLevel, candidate.staminaRegenLevel);
            int previous = levels.GetLevel(stat) ?? throw new ArgumentOutOfRangeException(nameof(stat));
            int cap = statCaps().GetLevel(stat) ?? throw new ArgumentOutOfRangeException(nameof(stat));
            if (previous >= cap) return;
            var requested = new CharacterStatLevels(
                stat == CharacterStat.MaxHp ? previous + 1 : levels.MaxHpLevel,
                stat == CharacterStat.MaxStamina ? previous + 1 : levels.MaxStaminaLevel,
                stat == CharacterStat.StaminaRegen ? previous + 1 : levels.StaminaRegenLevel);
            var stats = loadCharacter(Saved.characterId, requested);
            switch (stat)
            {
                case CharacterStat.MaxHp:
                    candidate.maxHpLevel = previous + 1;
                    candidate.maxHp = stats.MaxHp;
                    candidate.hp = Math.Min(candidate.hp, candidate.maxHp);
                    break;
                case CharacterStat.MaxStamina:
                    candidate.maxStaminaLevel = previous + 1;
                    candidate.maxStamina = stats.MaxStamina;
                    break;
                case CharacterStat.StaminaRegen:
                    candidate.staminaRegenLevel = previous + 1;
                    candidate.staminaRegen = stats.StaminaRegenPerSec;
                    break;
            }
        }

        // 결과가 정해지면 결과 ID와 금액·무기를 바로 저장합니다. 재개 시 선택 화면 대신 같은 결과창을 보여 주기 위해서입니다.
        // 이미 같은 결과가 저장돼 있으면 다시 쓰지 않고, 다른 결과로 바꾸는 것은 거부합니다.
        public bool RecordEventResult(RunContentTicket ticket, string scriptId, int goldDelta, string weapon)
        {
            if (NeedsSave || writing || Saved?.phase != RunPhase.Event || !Saved.Ticket.Equals(ticket) ||
                string.IsNullOrWhiteSpace(scriptId)) return false;
            if (HasEventResult(Saved))
                return Saved.eventResultId == scriptId && Saved.eventResultGold == goldDelta &&
                    (Saved.eventResultWeapon ?? "") == (weapon ?? "");
            var candidate = Copy();
            candidate.eventResultId = scriptId;
            candidate.eventResultGold = goldDelta;
            candidate.eventResultWeapon = string.IsNullOrEmpty(weapon) ? null : weapon;
            return Commit(candidate);
        }

        // 결과가 전투인 이벤트는 같은 노드에서 일반 전투(NORMAL 몬스터 풀)로 이어집니다.
        // 승리하면 일반 전투 노드와 같은 보상 단계를 거쳐 노드를 완료하고, 패배하면 런이 끝납니다.
        // 노드 종류(Event)와 티켓은 그대로 두므로 재개 시에도 같은 전투로 돌아옵니다.
        public bool StartEventBattle(RunContentTicket ticket)
        {
            if (NeedsSave || writing || Saved?.phase != RunPhase.Event || !Saved.Ticket.Equals(ticket)) return false;
            var candidate = Copy();
            int poolIndex = candidate.monsterPools.FindIndex(pool => pool.battleType == MonsterBattleType.NORMAL);
            if (poolIndex < 0) throw new InvalidOperationException("Missing NORMAL monster pool.");
            candidate.monsterPools = new List<RunSavedMonsterPool>(candidate.monsterPools);
            var monster = RunStageRules.ChooseMonster(candidate.monsterPools[poolIndex], next, out var updated);
            candidate.monsterPools[poolIndex] = updated;
            candidate.monsterId = monster.MonsterId;
            candidate.monsterLevel = monster.MonsterLevel;
            candidate.entryHp = candidate.hp;
            candidate.phase = RunPhase.Battle;
            ClearEventResult(candidate);
            return Commit(candidate);
        }

        private static bool HasEventResult(RunCheckpoint data) => !string.IsNullOrEmpty(data.eventResultId);

        private static void ClearEventResult(RunCheckpoint candidate)
        {
            candidate.eventResultId = null;
            candidate.eventResultGold = 0;
            candidate.eventResultWeapon = null;
        }

        private static void ValidateEventResult(RunCheckpoint data)
        {
            if (data.phase != RunPhase.Event && (HasEventResult(data) || data.eventResultGold != 0 ||
                !string.IsNullOrEmpty(data.eventResultWeapon)))
                throw new InvalidDataException("Event result outside an event.");
            if (!HasEventResult(data) && (data.eventResultGold != 0 || !string.IsNullOrEmpty(data.eventResultWeapon)))
                throw new InvalidDataException("Event reward without a result.");
        }

        // 이벤트 무기는 보상 표(node_type 2)에서 나오므로 전투 보상과 같은 획득 출처로 기록하고, 이후 추첨에서 제외합니다.
        private bool EquipEventWeapon(RunCheckpoint candidate, string weapon, int slot)
        {
            var loadout = Saved.RewardSnapshot();
            if (!loadout.CanEquip(slot)) return false;
            CopyEquipment(candidate);
            candidate.acquiredRewards = new List<string>(loadout.acquired);
            var replaced = loadout.At(slot);
            // 교체로 빠진 보상·이전 무기도 다시 뽑히지 않게 획득 기록에 남깁니다. 시작 무기와 상점 무기는 제외합니다.
            if (!string.IsNullOrEmpty(replaced) && !RunSkillData.IsStartingWeapon(replaced) &&
                !loadout.shopEquipmentSlots.Contains(slot) && !candidate.acquiredRewards.Contains(replaced))
                candidate.acquiredRewards.Add(replaced);
            if (!candidate.acquiredRewards.Contains(weapon)) candidate.acquiredRewards.Add(weapon);
            Equip(candidate, slot, weapon, checked(LastEquipmentId(candidate) + 1), SkillAcquisition.BattleReward);
            return true;
        }
    }
}
