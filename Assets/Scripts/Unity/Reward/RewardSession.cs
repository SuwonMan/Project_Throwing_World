using System;
using System.IO;
using System.Text;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 한 런의 보상을 저장하고 복원하는 담당자입니다. 같은 런에서는 같은 RewardSession을 사용합니다.
    public sealed class RewardSession
    {
        private readonly string path;
        private readonly Func<RewardRun, bool> saveCheckpoint;

        // 통합 런에서는 별도의 보상 파일 대신 현재 노드의 체크포인트에 씁니다.
        internal RewardSession(RewardCatalog catalog, RewardRun snapshot, Func<RewardRun, bool> saveCheckpoint, int maxGold)
        {
            this.catalog = catalog;
            this.saveCheckpoint = saveCheckpoint;
            this.maxGold = maxGold;
            saved = snapshot;
        }
        private readonly RewardCatalog catalog;
        private readonly int maxGold;
        private readonly System.Random random = new System.Random();
        private RewardRun saved;
        private RewardRun retry;

        // 화면에서 읽을 복사본입니다. 화면이 목록을 수정해도 마지막으로 저장된 값에 영향을 주지 않습니다.
        public RewardRun Snapshot => Copy(saved);
        // 디스크에 아직 쓰지 못한 결과가 남아 있는지 화면에 알려 줍니다.
        public bool NeedsSave => retry != null;

        // 이 객체를 만들 때 실행됩니다. 같은 세션 ID의 파일이 있으면 이어 하고, 처음이면 newRun()으로 시작 상태를 만듭니다.
        public RewardSession(Guid sessionId, RewardCatalog catalog, GoldCatalog goldCatalog, Func<RewardRun> newRun, Func<RewardRun, bool> configureSkills = null)
        {
            this.catalog = catalog;
            maxGold = goldCatalog.MaxGold;
            path = Path.Combine(Application.persistentDataPath, "rewards-" + sessionId.ToString("N") + ".json");
            if (File.Exists(path))
            {
                saved = Read(File.ReadAllText(path));
                if (saved.session != sessionId.ToString("N")) throw new InvalidDataException("Wrong reward session.");
                if (saved.gold < 0) throw new InvalidDataException("Invalid reward gold balance.");
                if (saved.gold > maxGold) throw new RunGoldLimitException(saved.gold, maxGold);
                bool migrated = saved.MigrateRetiredSkills();
                // 이전 버전에서 미수령으로 저장한 이벤트 비용도 한 번만 정산합니다.
                migrated |= (saved.mainSlots == 0 || saved.pending == null) &&
                    (configureSkills?.Invoke(saved) ?? false);
                if (saved.pending != null && string.IsNullOrEmpty(saved.pending.sequenceType))
                {
                    var pending = saved.pending;
                    pending.sequenceType = catalog.LegacySequence(pending.floor, pending.nodeType, pending.goldRule);
                    migrated = true;
                }
                if (SettleEventCost(saved) || migrated) Persist(saved);
            }
            else
            {
                var initial = newRun();
                configureSkills?.Invoke(initial);
                if (initial.capacity < 1 || initial.weapons.Count > initial.capacity || initial.gold < 0 || initial.gold > maxGold)
                    throw new ArgumentException("Invalid starting inventory.");
                initial.session = sessionId.ToString("N");
                Persist(Copy(initial));
            }
        }

        // 저장 파일의 JSON 텍스트를 게임에서 쓸 RewardRun 객체로 복원합니다.
        private static RewardRun Read(string json)
        {
            var run = JsonUtility.FromJson<RewardRun>(json);
            // Unity가 비어 있는 보상을 객체로 복원한 경우, 노드 ID를 확인해 진행 중인 보상이 없다는 뜻의 null로 되돌립니다.
            if (run.pending != null && string.IsNullOrEmpty(run.pending.node)) run.pending = null;
            return run;
        }

        // 저장 형식으로 바꿨다가 다시 읽어 무기 목록까지 독립된 복사본을 만듭니다.
        private static RewardRun Copy(RewardRun run) => Read(JsonUtility.ToJson(run));

        // 이벤트 선택지를 그릴 때 호출합니다. 노드에 들어올 당시의 골드로 최대 지출을 감당할 수 있는지 확인합니다.
        public bool CanChooseEvent(int floor, string goldId, int entryGold) =>
            catalog.Find(floor, "event", goldId).CanAfford(entryGold);

        // 추첨하지 않고 정해진 보상으로 시작합니다(튜토리얼).
        internal void BeginFixed(NodeReward reward)
        {
            var next = Editable();
            next.pending = reward.Copy();
            Persist(next);
        }

        // 보상 창을 열기 전에 호출합니다. 추첨 결과를 먼저 저장해야 게임을 다시 켜도 같은 선택지가 보입니다.
        public void Begin(string node, int floor, int nodeType, float hp, string eventGoldId = null, bool goldOnly = false)
        {
            Begin(node, floor, catalog.LegacySequence(floor, nodeType, eventGoldId), hp, eventGoldId, goldOnly);
        }

        public void Begin(string node, int floor, string sequenceType, float hp, string eventGoldId = null, bool goldOnly = false, int? savedGold = null, bool goldTaken = false)
        {
            var next = Editable();
            next.pending = NodeRewardRules.Roll(next, node, catalog.Find(floor, sequenceType, eventGoldId),
                hp, goldOnly ? Array.Empty<WeaponRule>() : catalog.weapons, catalog.entries, random, savedGold);
            next.pending.goldTaken |= goldTaken;
            SettleEventCost(next);
            Persist(next);
        }

        // 비용과 수령 표시를 같은 저장에 반영하므로 재시작하거나 넘겨도 재차감되지 않습니다.
        private static bool SettleEventCost(RewardRun run)
        {
            var reward = run.pending;
            if (reward == null || reward.sequenceType != "event" || reward.gold >= 0 || reward.goldTaken) return false;
            run.gold = checked(run.gold + reward.gold);
            reward.goldTaken = true;
            return true;
        }

        // 선택한 무기와 교체할 칸을 저장해 다음 묶음부터 이어 갈 수 있게 합니다.
        public void Select(string skill, int replaceSlot = -1)
        {
            var next = Editable();
            NodeRewardRules.Select(next, skill, replaceSlot);
            Persist(next);
        }

        // 골드 카드를 누르면 즉시 잔액에 반영하고 수령 여부를 함께 저장해 중복 지급을 막습니다.
        public void TakeGold()
        {
            var next = Editable();
            if (NodeRewardRules.TakeGold(next, maxGold)) Persist(next);
        }

        // 확인 창에서 스킵하면 아직 고르지 않은 묶음만 버립니다. 이미 선택한 장비와 필수 지출은 반영합니다.
        public void SkipRemaining()
        {
            var next = Editable();
            NodeRewardRules.SkipRemaining(next, maxGold);
            Persist(next);
        }

        // 마지막 수령 버튼이 호출합니다. 보상 지급 결과와 노드 완료 기록을 한 파일에 함께 저장합니다.
        public void Claim()
        {
            var next = Editable();
            NodeRewardRules.Complete(next, maxGold);
            Persist(next);
        }

        // 저장에 실패했을 때 같은 결과를 다시 씁니다. 여기서 무기나 골드를 새로 뽑으면 보상이 바뀔 수 있습니다.
        public void RetrySave()
        {
            if (retry != null) Persist(retry);
        }

        // 마지막 저장 상태를 복사해 다음 변경을 준비합니다. 이전 저장이 실패했으면 그 결과부터 다시 저장해야 합니다.
        private RewardRun Editable()
        {
            if (retry != null) throw new InvalidOperationException("Retry the previous save first.");
            return Copy(saved);
        }

        // 새 상태를 임시 파일에 끝까지 쓴 다음 세션 파일로 교체합니다. 쓰기에 성공한 뒤에 메모리의 저장 상태(saved)도 갱신합니다.
        private void Persist(RewardRun next)
        {
            if (saveCheckpoint != null)
            {
                retry = next;
                if (saveCheckpoint(next)) saved = next;
                retry = null;
                return;
            }
            retry = next;
            string temp = path + ".tmp";
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(next));
            using (var stream = File.Create(temp))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            saved = next;
            retry = null;
        }
    }
}
