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
        private static readonly Color Card = new Color32(245, 227, 196, 255);
        private static readonly Color Parchment = new Color32(233, 205, 160, 255);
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

        // false면 보상 카드 화면에 넘기기 버튼을 그리지 않습니다.
        protected virtual bool AllowSkip => true;

        // 저장 성공 후에만 다음 화면을 그립니다. 실패하면 같은 결과로 다시 시도할 수 있습니다.
        // afterDraw는 변경이 저장된 경우에만 다시 그린 뒤 호출합니다.
        private void Apply(Action change, Action afterDraw = null)
        {
            if (!gameObject.activeInHierarchy) return;
            bool applied = false;
            try { change(); applied = true; }
            catch (System.IO.IOException e) { Debug.LogException(e); }
            catch (UnauthorizedAccessException e) { Debug.LogException(e); }
            ResetSelection();
            Draw();
            if (applied && !session.NeedsSave) afterDraw?.Invoke();
        }

        private void Draw()
        {
            ClearView();
            ReleaseTargets();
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
                var box = Box(transform, "Skip warning", 0, 0, 700, 300, Parchment);
                var boxEdge = box.gameObject.AddComponent<Outline>();
                boxEdge.effectColor = new Color32(96, 64, 40, 255);
                boxEdge.effectDistance = new Vector2(4, -4);
                Label(Box(box, "Question", 0, 70, 630, 90, Parchment), "남은 보상을 건너뛸까요? 이미 선택한 장비는 유지됩니다.");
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

        // 보상 화면 제목 배너(Reward_Banner.png). 두 화면이 함께 씁니다.
        // 그림 전체(2172:724)의 비율을 그대로 둔 크기입니다. 노란 띠 가운데가 y=208쯤 오도록 그림은 y=187에 둡니다.
        protected void DrawBanner(RewardCatalog tables, string text, int maxFontSize)
        {
            var banner = Box(transform, "Reward banner", -40, 257, 977, 376, Color.white);
            var image = banner.GetComponent<Image>();
            image.sprite = tables.rewardBanner;
            image.raycastTarget = false;
            if (tables.rewardBanner == null) image.color = Navy;
            var label = Label(banner, text);
            // 글자 크기: maxFontSize가 가장 큰 크기이고, 글자가 띠보다 길면 자동으로 줄어듭니다.
            label.fontSize = maxFontSize;
            label.fontStyle = FontStyle.Bold;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 32;
            label.resizeTextMaxSize = maxFontSize;
            // 글자 칸의 크기와 위치: 노란 띠 안쪽에 맞춘 값입니다. 띠 가운데가 그림 가운데보다 약 21 위에 있습니다.
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .54f);
            label.rectTransform.sizeDelta = new Vector2(700, 104);
            label.rectTransform.anchoredPosition = new Vector2(0, 21);
        }

        private void DrawRewards(RewardRun run)
        {
            var r = run.pending;
            DrawHeading(run, catalog);
            var cards = new List<(string title, Sprite icon, Action action)>();
            for (int i = r.nextGroup; i < r.groups.Count; i++)
            {
                bool enabled = i == r.nextGroup;
                foreach (var id in r.groups[i].choices)
                {
                    int number = cards.Count + 1;
                    cards.Add((Name(id), catalog.skillArt?.GetProjectileSpriteOrDefault(id),
                        enabled ? (Action)(() => { skill = id; Draw(); RaiseInteraction(RewardInteraction.CardChosen, number); }) : null));
                }
            }
            if (!r.goldTaken)
                cards.Add(($"골드 +{r.gold}", catalog.coin, () => Apply(session.TakeGold)));
            if (cards.Count == 0)
            {
                // 처음 색을 어두운 Navy로 주면 테두리선이 붙지 않습니다. 스프라이트를 입힌 뒤 흰색으로 바꿉니다.
                var claim = Tile(transform, "수령 완료", -40, -110, 240, 110, Navy,
                    () => Apply(session.Claim, () => RaiseInteraction(RewardInteraction.Claimed, 0)));
                RegisterTarget("reward_claim", (RectTransform)claim.transform);
                var art = catalog.equipmentArt ? catalog.equipmentArt : null;
                var claimImage = claim.GetComponent<Image>();
                if (art != null && art.confirmButton != null)
                {
                    claimImage.sprite = art.confirmButton;
                    claimImage.color = Color.white;
                    claimImage.type = Image.Type.Sliced;
                    claimImage.pixelsPerUnitMultiplier = Mathf.Max(art.confirmButton.rect.width / 240f,
                        art.confirmButton.rect.height / 110f);
                }
                else claimImage.color = Card;
                // 수령 완료 글자 크기와 위치
                var claimLabel = claim.GetComponentInChildren<Text>();
                claimLabel.color = Color.black;
                claimLabel.fontStyle = FontStyle.Bold;
                claimLabel.fontSize = 36;
                claimLabel.resizeTextForBestFit = true;
                claimLabel.resizeTextMinSize = 18;
                claimLabel.resizeTextMaxSize = 36;
                claimLabel.rectTransform.offsetMin = new Vector2(24, 12);
                claimLabel.rectTransform.offsetMax = new Vector2(-24, -4);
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
                RegisterTarget($"reward_card_{page * perPage + j + 1}", rect);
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
            if (AllowSkip) DrawExitButton(transform, catalog, "넘기기", () => { warning = true; Draw(); });
        }

        // 보상 후보 목록에 없으면 스킬 카탈로그의 표시 이름, 그것도 없으면 ID를 보입니다.
        private string Name(string id)
        {
            var listed = catalog.entries.FirstOrDefault(e => e.skill == id)?.displayName;
            if (listed != null) return listed;
            var skills = catalog.startingLoadout != null ? catalog.startingLoadout.Catalog : null;
            return skills != null && skills.TryGetSkill(id, out var definition) && !string.IsNullOrEmpty(definition.DisplayName)
                ? definition.DisplayName
                : id;
        }
    }
}
