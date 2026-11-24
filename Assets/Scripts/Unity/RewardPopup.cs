using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 보상 세션은 지급과 저장을, 이 컴포넌트는 선택 화면과 장착 미리보기를 담당합니다.
    public sealed class RewardPopup : RewardCanvasView
    {
        // 기획서의 흰 패널과 테두리 버튼을 사용합니다.
        private static readonly Color Paper = Color.white;
        private static readonly Color Card = new Color32(244, 245, 248, 255);
        private RewardSession session;
        private RewardCatalog catalog;
        private Action updated;
        private string skill;
        private int subMain = -1, compare = -1, page;
        private bool warning;

        // Enter the existing comparison screen after an event has already shown the weapon.
        // The supplied ID must be part of the saved, currently selectable reward group.
        public void OpenEquipment(RewardSession active, RewardCatalog tables, string weaponId, Action onChange)
        {
            var pending = active.Snapshot.pending;
            if (active.NeedsSave || pending == null || pending.nextGroup >= pending.groups.Count ||
                !pending.groups[pending.nextGroup].choices.Contains(weaponId))
                throw new ArgumentException("Weapon is not in the active saved reward group.");
            session = active; catalog = tables; updated = onChange;
            ResetSelection(); skill = weaponId;
            gameObject.SetActive(true); Draw();
        }

        public void Open(RewardSession active, RewardCatalog tables, Action onChange)
        {
            session = active;
            catalog = tables;
            updated = onChange;
            ResetSelection();
            gameObject.SetActive(true);
            Draw();
        }

        private void ResetSelection()
        {
            skill = null;
            subMain = compare = -1;
            warning = false;
            page = 0;
        }

        // 저장 성공 후에만 다음 화면을 그립니다. 실패하면 같은 결과로 다시 시도할 수 있습니다.
        private void Apply(Action change)
        {
            try { change(); }
            catch (System.IO.IOException e) { Debug.LogException(e); }
            catch (UnauthorizedAccessException e) { Debug.LogException(e); }
            ResetSelection();
            Draw();
        }

        private void Draw()
        {
            ClearView();
            var run = session.Snapshot;
            updated?.Invoke();
            if (session.NeedsSave)
            {
                Tile(transform, "저장 실패 · 다시 시도", 0, 0, 400, 100, Red, () => Apply(session.RetrySave));
                return;
            }
            var r = run.pending;
            if (r == null) { gameObject.SetActive(false); return; }
            if (warning)
            {
                var box = Box(transform, "Skip warning", 0, 0, 700, 300, Paper);
                Label(Box(box, "Question", 0, 70, 630, 90, Paper), "남은 보상을 건너뛸까요? 이미 선택한 장비는 유지됩니다.");
                Tile(box, "돌아가기", -145, -60, 240, 85, Card, () => { warning = false; Draw(); });
                Tile(box, "스킵", 145, -60, 240, 85, Red, () => Apply(session.SkipRemaining));
            }
            else if (skill != null) DrawEquipment(run);
            else DrawRewards(r);
        }

        // 보스에서는 기본 보상을 선택하면 고유 보상 카드가 활성화됩니다.
        private void DrawRewards(NodeReward r)
        {
            var panel = Box(transform, "Rewards", 0, 0, 920, 360, Paper);
            Label(Box(panel, "Title", 0, 133, 840, 64, Paper), "보상");
            var cards = new List<(string title, Action action)>();
            for (int i = r.nextGroup; i < r.groups.Count; i++)
            {
                var group = r.groups[i];
                bool enabled = i == r.nextGroup;
                foreach (var id in group.choices)
                    cards.Add((Name(id), enabled ? (Action)(() => { skill = id; Draw(); }) : null));
            }
            if (!r.goldTaken)
                cards.Add(($"골드 {r.gold:+#;-#;0}", () => Apply(session.TakeGold)));
            if (cards.Count == 0)
            {
                Tile(panel, "수령 완료", 0, 0, 184, 184, Card, () => Apply(session.Claim));
                return;
            }
            const int perPage = 4;
            int count = Math.Min(perPage, cards.Count - page * perPage);
            for (int j = 0; j < count; j++)
            {
                var card = cards[page * perPage + j];
                var button = Tile(panel, card.title, (j - (count - 1) / 2f) * 205, -12, 184, 184,
                    card.title.StartsWith("골드") ? Paper : Card, card.action ?? (() => {}));
                button.interactable = card.action != null;
            }
            if (cards.Count > perPage)
                Tile(panel, "다음 선택지", 0, -145, 180, 50, Card, () => { page = (page + 1) % ((cards.Count + 3) / 4); Draw(); });
            Tile(transform, "취소", 803, -408, 184, 184, Red, () => { warning = true; Draw(); });
        }

        private string Name(string id) => catalog.entries.FirstOrDefault(e => e.skill == id)?.displayName ?? id;

        private string Stats(string id)
        {
            if (string.IsNullOrEmpty(id)) return "빈 슬롯";
            var item = catalog.entries.FirstOrDefault(e => e.skill == id);
            return item == null ? id : $"{item.displayName}\n공격력 {item.attack} · 내구도 {item.durability}";
        }

        // 0~4는 메인, 5~24는 각 메인에 딸린 서브 네 칸입니다. 확정 전 선택도 미리보기에 반영합니다.
        private void DrawEquipment(RewardRun run)
        {
            var slots = new string[25];
            run.weapons.CopyTo(0, slots, 0, Math.Min(25, run.weapons.Count));
            int used = run.weapons.Count;
            foreach (var before in run.pending.groups.Take(run.pending.nextGroup))
                {
                int index = before.replaceSlot >= 0 ? before.replaceSlot : used;
                if (index < slots.Length) slots[index] = before.selected;
                used = Math.Max(used, index + 1);
            }
            var panel = Box(transform, "Equipment", 0, 0, 1650, 740, Paper);
            Label(Box(panel, "Title", 0, 300, 1000, 60, Paper), $"{Name(skill)} 장착 위치 선택");
            // 가는 선으로 어떤 메인 칸에 속한 서브 슬롯인지 표시합니다.
            var ink = new Color32(68, 70, 76, 255);
            if (subMain < 0)
            {
                for (int i = 0; i < 5; i++) Box(panel, "Slot link", (i - 2) * 302, 94, 2, 52, ink);
            }
            else
            {
                float x = (subMain - 2) * 302;
                Box(panel, "Main link", x, 104, 2, 32, ink);
                float left = Math.Min(x, -453f), right = Math.Max(x, 453f);
                Box(panel, "Sub links", (left + right) / 2, 88, right - left, 2, ink);
                for (int i = 0; i < 4; i++) Box(panel, "Sub link", (i - 1.5f) * 302, 80, 2, 21, ink);
            }
            for (int i = 0; i < 5; i++)
            {
                int main = i;
                float x = (i - 2) * 302;
                Tile(panel, $"메인 {i + 1}\n{Stats(slots[i])}", x, 183, 245, 130, Card, () => Inspect(main)).interactable = main < run.capacity;
                if (subMain < 0)
                    Tile(panel, $"서브 {i + 1}", x, 5, 245, 130, Card, () => { subMain = main; compare = -1; Draw(); });
            }
            if (subMain >= 0)
                for (int i = 0; i < 4; i++)
                {
                    int slot = 5 + subMain * 4 + i;
                    Tile(panel, $"{subMain + 1}_{i + 2}\n{Stats(slots[slot])}", (i - 1.5f) * 302, 5, 245, 130, Card, () => Inspect(slot)).interactable = slot < run.capacity;
                }
            if (compare >= 0)
            {
                Label(Box(panel, "Comparison", -120, -185, 660, 145, Card), $"{Stats(slots[compare])}     →     {Stats(skill)}");
                Tile(panel, "이 칸에 장착", 360, -185, 210, 100, Card, () => Apply(() => session.Select(skill, compare)));
            }
            Tile(transform, "취소", 803, -408, 184, 184, Red, () =>
            {
                if (compare >= 0) compare = -1;
                else if (subMain >= 0) subMain = -1;
                else skill = null;
                Draw();
            });
        }

        private void Inspect(int slot) { compare = slot; Draw(); }
    }
}
