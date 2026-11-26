using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public abstract class EquipmentSelectionView : RewardCanvasView
    {
        private static readonly Color Paper = Color.white;
        private static readonly Color Card = new Color32(244, 245, 248, 255);
        private int subMain = -1, compare = -1, compareMain;

        protected void ResetEquipmentSelection() => subMain = compare = -1;

        protected void DrawEquipment(Transform host, RewardCatalog catalog, RunSkillData loadout, string skill,
            string displayName, int capacity, Action redraw, Action<int> equip, Action cancel)
        {
            string Stats(string id)
            {
                if (string.IsNullOrEmpty(id)) return "빈 슬롯";
                return catalog.startingLoadout.Catalog.TryGetSkill(id, out var definition)
                    ? $"{definition.DisplayName}\n공격력 {definition.AttackPower} · 내구도 {definition.InitialDurability}" : id;
            }
            void Inspect(int slot, int main)
            {
                compare = slot;
                compareMain = main;
                redraw();
            }
            int mainCount = loadout.mainSlots > 0 ? loadout.mainSlots : 5;
            int subCount = loadout.subSlots > 0 ? loadout.subSlots : 4;
            float StartX(int index, int count) => (index - (count - 1) / 2f) * 302;
            bool CanEquip(int slot) => loadout.mainSlots > 0 ? loadout.CanEquip(slot) : slot < capacity;
            var panel = Box(host, "Equipment", 0, 0, 1650, 740, Paper);
            Label(Box(panel, "Title", 0, 300, 1000, 60, Paper), $"{displayName} 장착 위치 선택");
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
                SlotTile($"메인 {i + 1}\n{Stats(loadout.At(i))}", x, 183, main, main);
                if (subMain < 0)
                    Tile(panel, $"서브 {i + 1}", x, 5, 245, 130, Card, () => { subMain = main; compare = -1; redraw(); }).interactable = CanEquip(RunSkillData.SubIndex(main, 0));
            }
            if (subMain >= 0)
                for (int i = 0; i < subCount; i++)
                {
                    int slot = RunSkillData.SubIndex(subMain, i);
                    SlotTile($"{subMain + 1}_{i + 2}\n{Stats(loadout.At(slot))}", StartX(i, subCount), 5, slot, subMain);
                }
            if (compare >= 0)
            {
                var before = Stats(loadout.At(compare));
                var after = Stats(skill);
                if (loadout.mainSlots > 0)
                {
                    var skills = catalog.startingLoadout.Catalog;
                    before = string.IsNullOrEmpty(loadout.At(compareMain)) ? "빈 슬롯" :
                        SkillCombination.Describe(SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles));
                    after = SkillCombination.Describe(SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles, compare, skill));
                }
                Label(Box(panel, "Before", -395, -175, 720, 145, Card), $"현재\n{before}");
                Label(Box(panel, "After", 395, -175, 720, 145, Card), $"장착 후\n{after}");
                Tile(panel, "이 칸에 장착", 0, -310, 240, 80, Card, () => equip(compare));
            }
            DrawExitButton(host, catalog, "취소", () =>
            {
                if (compare >= 0) compare = -1;
                else if (subMain >= 0) subMain = -1;
                else { cancel(); return; }
                redraw();
            });

            void SlotTile(string title, float x, float y, int slot, int main)
            {
                var button = Tile(panel, title, x, y, 245, 130, Card, () => Inspect(slot, main));
                button.interactable = CanEquip(slot);
                var label = button.GetComponentInChildren<Text>();
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 19;
                label.resizeTextMaxSize = label.fontSize;
            }
        }

        protected void DrawExitButton(Transform host, RewardCatalog catalog, string title, Action click)
        {
            var button = Tile(host, title, 800, -380, 240, 240, Red, click);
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
    }
}
