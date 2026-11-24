using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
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
            if (!gameObject.activeInHierarchy) return;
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
                ExitButton("취소", () => { warning = false; Draw(); });
                Tile(box, "넘기기 확인", 0, -60, 240, 85, Red, () => Apply(session.SkipRemaining));
            }
            else if (skill != null) DrawEquipment(run);
            else DrawRewards(r);
        }

        // 보스에서는 기본 보상을 선택하면 고유 보상 카드가 활성화됩니다.
        private void DrawRewards(NodeReward r)
        {
            // 명세의 좌상단 좌표를 1920×1080 Canvas 중앙 기준으로 환산합니다.
            var banner = Box(transform, "Reward banner", -40, 208, 920, 184, Paper);
            banner.GetComponent<Image>().sprite = catalog.rewardBanner;
            // Reward 글자 위치 조정
            var rewardTitle = Label(banner, "Reward");
            rewardTitle.rectTransform.anchoredPosition = new Vector2(0f, 20f);

            var cards = new List<(string title, Sprite icon, Action action)>();
            for (int i = r.nextGroup; i < r.groups.Count; i++)
            {
                bool enabled = i == r.nextGroup;
                foreach (var id in r.groups[i].choices)
                    cards.Add((Name(id), catalog.skillArt?.GetProjectileSpriteOrDefault(id),
                        enabled ? (Action)(() => { skill = id; Draw(); }) : null));
            }
            if (!r.goldTaken)
                cards.Add(($"골드 +{r.gold}", catalog.coin, () => Apply(session.TakeGold)));
            if (cards.Count == 0)
            {
                Tile(transform, "수령 완료", -40, -110, 240, 110, Card, () => Apply(session.Claim));
                return;
            }
            const int perPage = 4;
            int count = Math.Min(perPage, cards.Count - page * perPage);
            for (int j = 0; j < count; j++)
            {
                var card = cards[page * perPage + j];
                float x = -40 + (j - (count - 1) / 2f) * 300;
                var rect = Box(transform, card.title, x, -107.5f, 300, 375, Paper);
                var image = rect.GetComponent<Image>();
                image.sprite = catalog.rewardCard;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.interactable = card.action != null;
                if (card.action != null) button.onClick.AddListener(() => card.action());
                if (card.icon != null)
                {
                    // 스킬, 골드 스프라이트 크기 조정
                    float iconSize = card.icon == catalog.coin ? 112f : 200f;
                    var icon = Box(rect, "Icon", 0, 59.5f, iconSize, iconSize, Paper).GetComponent<Image>();
                    icon.sprite = card.icon;
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                }
                var label = Label(rect, card.title);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .5f);
                label.rectTransform.sizeDelta = new Vector2(255, 96);
                label.rectTransform.anchoredPosition = new Vector2(0, -71);
            }
            if (cards.Count > perPage)
                Tile(transform, "다음 선택지", -40, -362, 220, 66, Card, () => { page = (page + 1) % ((cards.Count + perPage - 1) / perPage); Draw(); });
            ExitButton("넘기기", () => { warning = true; Draw(); });
        }

        private void ExitButton(string title, Action click)
        {
            var button = Tile(transform, title, 800, -380, 240, 240, Red, click);
            var graphic = button.GetComponent<Image>();
            if (catalog.exitButton != null)
            {
                graphic.sprite = catalog.exitButton;
                graphic.color = Color.white;
            }
            // 넘기기 & 취소 버튼 글자 색, 크기 변경
            var label = button.GetComponentInChildren<Text>();
            label.color = Color.black;
            label.rectTransform.anchoredPosition = new Vector2(0f, 8f);
        }

        private string Name(string id) => catalog.entries.FirstOrDefault(e => e.skill == id)?.displayName ?? id;

        private string Stats(string id)
        {
            if (string.IsNullOrEmpty(id)) return "빈 슬롯";
            var item = catalog.entries.FirstOrDefault(e => e.skill == id);
            return item == null ? id : $"{item.displayName}\n공격력 {item.attack} · 내구도 {item.durability}";
        }

        private void DrawEquipment(RewardRun run)
        {
            var loadout = NodeRewardRules.PreviewLoadout(run);
            int mainCount = run.mainSlots > 0 ? run.mainSlots : 5;
            int subCount = run.subSlots > 0 ? run.subSlots : 4;
            float StartX(int index, int count) => (index - (count - 1) / 2f) * 302;
            bool CanEquip(int slot) => run.mainSlots > 0 ? loadout.CanEquip(slot) : slot < run.capacity;
            var panel = Box(transform, "Equipment", 0, 0, 1650, 740, Paper);
            Label(Box(panel, "Title", 0, 300, 1000, 60, Paper), $"{Name(skill)} 장착 위치 선택");
            // 가는 선으로 어떤 메인 칸에 속한 서브 슬롯인지 표시합니다.
            var ink = new Color32(68, 70, 76, 255);
            if (subMain < 0)
            {
                for (int i = 0; i < mainCount; i++) Box(panel, "Slot link", StartX(i, mainCount), 94, 2, 52, ink);
            }
            else
            {
                float x = StartX(subMain, mainCount);
                Box(panel, "Main link", x, 104, 2, 32, ink);
                float left = Math.Min(x, StartX(0, subCount)), right = Math.Max(x, StartX(subCount - 1, subCount));
                Box(panel, "Sub links", (left + right) / 2, 88, right - left, 2, ink);
                for (int i = 0; i < subCount; i++) Box(panel, "Sub link", StartX(i, subCount), 80, 2, 21, ink);
            }
            for (int i = 0; i < mainCount; i++)
            {
                int main = i;
                float x = StartX(i, mainCount);
                Tile(panel, $"메인 {i + 1}\n{Stats(loadout.At(i))}", x, 183, 245, 130, Card, () => Inspect(main, main)).interactable = CanEquip(main);
                if (subMain < 0)
                    Tile(panel, $"서브 {i + 1}", x, 5, 245, 130, Card, () => { subMain = main; compare = -1; Draw(); }).interactable = CanEquip(RunSkillData.SubIndex(main, 0));
            }
            if (subMain >= 0)
                for (int i = 0; i < subCount; i++)
                {
                    int slot = RunSkillData.SubIndex(subMain, i);
                    Tile(panel, $"{subMain + 1}_{i + 2}\n{Stats(loadout.At(slot))}", StartX(i, subCount), 5, 245, 130, Card, () => Inspect(slot, subMain)).interactable = CanEquip(slot);
                }
            if (compare >= 0)
            {
                var before = Stats(loadout.At(compare));
                var after = Stats(skill);
                if (run.mainSlots > 0)
                {
                    var skills = catalog.startingLoadout.Catalog;
                    before = string.IsNullOrEmpty(loadout.At(compareMain)) ? "빈 슬롯" :
                        SkillCombination.Describe(SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles));
                    after = SkillCombination.Describe(SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles, compare, skill));
                }
                Label(Box(panel, "Before", -395, -175, 720, 145, Card), $"현재\n{before}");
                Label(Box(panel, "After", 395, -175, 720, 145, Card), $"장착 후\n{after}");
                Tile(panel, "이 칸에 장착", 0, -310, 240, 80, Card, () => Apply(() => session.Select(skill, compare)));
            }
            ExitButton("취소", () =>
            {
                if (compare >= 0) compare = -1;
                else if (subMain >= 0) subMain = -1;
                else skill = null;
                Draw();
            });
        }

        private int compareMain;

        private void Inspect(int slot, int main)
        {
            compare = slot;
            compareMain = main;
            Draw();
        }
    }
}
