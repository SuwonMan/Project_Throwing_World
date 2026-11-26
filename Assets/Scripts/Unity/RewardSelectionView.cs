using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 보상 세션은 지급과 저장을, 이 컴포넌트는 선택 화면과 장착 미리보기를 담당합니다.
    public abstract class RewardSelectionView : EquipmentSelectionView
    {
        // 기획서의 흰 패널과 테두리 버튼을 사용합니다.
        private static readonly Color Paper = Color.white;
        private static readonly Color Card = new Color32(244, 245, 248, 255);
        private RewardSession session;
        private RewardCatalog catalog;
        private Action updated;
        private string skill;
        private int page;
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
            ResetEquipmentSelection();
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
                DrawExitButton(transform, catalog, "취소", () => { warning = false; Draw(); });
                Tile(box, "넘기기 확인", 0, -60, 240, 85, Red, () => Apply(session.SkipRemaining));
            }
            else if (skill != null)
                DrawEquipment(transform, catalog, NodeRewardRules.PreviewLoadout(run), skill, Name(skill), run.capacity,
                    Draw, slot => Apply(() => session.Select(skill, slot)), () => { skill = null; Draw(); });
            else DrawRewards(run);
        }

        // 두 화면은 제목과 안내를 각각 그리고, 장착·수령·저장 처리를 공유합니다.
        protected abstract void DrawHeading(RewardRun run, RewardCatalog catalog);

        private void DrawRewards(RewardRun run)
        {
            var r = run.pending;
            DrawHeading(run, catalog);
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
            DrawExitButton(transform, catalog, "넘기기", () => { warning = true; Draw(); });
        }

        private string Name(string id) => catalog.entries.FirstOrDefault(e => e.skill == id)?.displayName ?? id;
    }
}
