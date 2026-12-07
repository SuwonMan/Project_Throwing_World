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
        // 보상 카드의 무기 아이콘은 원본 1픽셀 = 화면 3픽셀입니다(48px 무기 → 144, 카드 그림 칸 안에 들어가는 크기).
        private const int CardIconScale = 3;
        // 등급별 카드 패널(507×842)을 높이 375에 맞춘 너비와, 카드 중심 기준 구역 위치(위 명판 / 그림 칸 / 아래 칸)입니다.
        private const float CardWidth = 226f;
        private const float CardPlateY = 145f, CardArtY = 47f, CardBoxY = -106f;
        private RewardSession session;
        private RewardCatalog catalog;
        private Action updated;
        private string skill;
        private int page;
        private bool warning;
        // 전부 수령에서 안내할 문구입니다. 다음 버튼 동작이 시작되면 지웁니다.
        private string notice;
        // 전부 수령으로 장착 창을 연 상태입니다. 장착을 마치면 다음 스킬의 장착 창을 이어서 엽니다.
        private bool takingAll;

        public void Open(RewardSession active, RewardCatalog tables, Action onChange)
        {
            session = active;
            catalog = tables;
            updated = onChange;
            notice = null;
            ResetSelection();
            gameObject.SetActive(true);
            Draw();
        }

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

        private void ResetSelection()
        {
            skill = null;
            takingAll = false;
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
            notice = null;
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
                    Draw, slot =>
                    {
                        bool chain = takingAll;
                        Apply(() => session.Select(skill, slot));
                        if (chain) TakeAll();
                    }, () => { skill = null; takingAll = false; Draw(); });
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
            // 안내 문구 위치: 카드와 버튼 아래입니다.
            if (!string.IsNullOrEmpty(notice))
                Label(Box(transform, "Notice", -40, -440, 600, 60, Navy), notice);
            var cards = new List<(string id, string title, Sprite icon, Action action)>();
            for (int i = r.nextGroup; i < r.groups.Count; i++)
            {
                bool enabled = i == r.nextGroup;
                foreach (var id in r.groups[i].choices)
                {
                    int number = cards.Count + 1;
                    cards.Add((id, Name(id), catalog.skillArt?.GetProjectileSpriteOrDefault(id),
                        enabled ? (Action)(() => { skill = id; Draw(); RaiseInteraction(RewardInteraction.CardChosen, number); }) : null));
                }
            }
            if (!r.goldTaken)
                cards.Add((null, $"골드 +{r.gold}", catalog.coin, () => Apply(session.TakeGold)));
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
                claimLabel.rectTransform.offsetMin = new Vector2(24, 4);
                claimLabel.rectTransform.offsetMax = new Vector2(-24, -4);
                return;
            }
            const int perPage = 4;
            int count = Math.Min(perPage, cards.Count - page * perPage);
            for (int j = 0; j < count; j++)
            {
                var card = cards[page * perPage + j];
                float x = -40 + (j - (count - 1) / 2f) * 300;
                // 등급별 카드 패널(Reward_Card_1~3)은 507×842 비율이라 높이 375에 맞춰 너비를 정합니다. 골드 카드는 노말 패널입니다.
                var skillInfo = card.id != null ? SkillOf(card.id) : null;
                var frame = catalog.equipmentArt != null ? catalog.equipmentArt.RewardCard(skillInfo?.Rarity ?? 1) : null;
                var rect = Box(transform, card.title, x, -107.5f, frame != null ? CardWidth : 300, 375, Paper);
                var image = rect.GetComponent<Image>();
                image.sprite = frame != null ? frame : catalog.rewardCard;
                if (frame != null) image.color = Color.white;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.interactable = card.action != null;
                if (card.action != null) button.onClick.AddListener(() => card.action());
                RegisterTarget($"reward_card_{page * perPage + j + 1}", rect);
                // 카드 구역: 위 명판(이름) / 가운데 그림 칸(아이콘) / 아래 칸(공격력·내구도, 골드는 금액).
                bool goldCard = card.id == null;
                if (card.icon != null)
                {
                    float iconSize = goldCard ? 96f : 150f;
                    var icon = Box(rect, "Icon", 0, CardArtY, iconSize, iconSize, Color.white).GetComponent<Image>();
                    icon.sprite = card.icon;
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    if (!goldCard) SnapWeaponIcon(icon.rectTransform, catalog, card.icon, CardIconScale);
                }
                var label = Label(rect, goldCard ? "골드" : card.title);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .5f);
                label.rectTransform.sizeDelta = new Vector2(166, 36);
                label.rectTransform.anchoredPosition = new Vector2(0, CardPlateY);
                label.fontStyle = FontStyle.Bold;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 14;
                label.resizeTextMaxSize = 24;
                if (goldCard) Caption(rect, $"+{r.gold}", 0, CardBoxY, 160, 48, 34).fontStyle = FontStyle.Bold;
                DrawCardStats(rect, card.id);
            }
            // 전부 수령: 남은 스킬을 빈 칸에 넣고 골드까지 한 번에 받습니다. 빈 칸이 없거나 고를 스킬이 둘 이상이면 거기서 멈춥니다.
            var takeAll = Tile(transform, "전부 수령", -40, -362, 300, 80, Gold,
                () => { TakeAll(); RaiseInteraction(RewardInteraction.TakeAll, 0); });
            RegisterTarget("reward_take_all", (RectTransform)takeAll.transform);
            // 튜토리얼의 "보상 UI" 강조 범위입니다. 카드 줄과 전부 수령 버튼을 감싸는 보이지 않는 영역입니다.
            RegisterTarget("reward_panel", Area(transform, "Reward area", -40, -157, Math.Max(1, count) * 300 + 20, 500));
            SkinButtonPanel((RectTransform)takeAll.transform, GoldPanelPath);
            takeAll.GetComponentInChildren<Text>().color = Color.white;
            if (cards.Count > perPage)
                Tile(transform, "다음 선택지", -330, -362, 220, 66, Card, () => { page = (page + 1) % ((cards.Count + perPage - 1) / perPage); Draw(); });
            if (AllowSkip) DrawExitButton(transform, catalog, "넘기기", () => { warning = true; Draw(); });
        }

        // 카드 좌상단에 라인, 하단에 공격력·내구도를 표시합니다. 스킬 자체의 값이며 골드 카드에는 표시하지 않습니다.
        // 서브 조합 값은 장착할 칸을 고른 뒤 장착 화면에서 확인합니다.
        private void DrawCardStats(RectTransform card, string id)
        {
            var skill = id != null ? SkillOf(id) : null;
            if (skill == null) return;
            var art = catalog.equipmentArt ? catalog.equipmentArt : null;
            Icon(card, LaneSprite(art, skill.LaneId), -76, 102, 34);
            Icon(card, art?.attackIcon, -62, CardBoxY, 38);
            Caption(card, skill.AttackPower.ToString(), -24, CardBoxY, 46, 40, 30);
            Icon(card, art?.durabilityIcon, 26, CardBoxY, 38);
            Caption(card, skill.InitialDurability.ToString(), 64, CardBoxY, 46, 40, 30);
        }

        private SkillDefinition SkillOf(string id)
        {
            var skills = catalog.startingLoadout?.Catalog;
            return skills != null && skills.TryGetSkill(id, out var skill) ? skill : null;
        }

        // 전부 수령: 골드를 먼저 받고, 받을 스킬이 있으면 장착 창을 엽니다. 장착을 마치면 다음 스킬의 장착 창이 이어서 뜨고,
        // 모두 끝나면 보상을 완료합니다. 장착할 수 있는 슬롯이 하나도 없으면 골드만 받고 안내 문구를 띄웁니다.
        // 한 묶음에 선택지가 둘 이상이면 카드에서 직접 고르도록 목록 화면으로 돌아갑니다.
        private void TakeAll()
        {
            if (!gameObject.activeInHierarchy) return;
            notice = null;
            try
            {
                session.TakeGold();
                var run = session.Snapshot;
                var reward = run.pending;
                if (reward != null && reward.nextGroup >= reward.groups.Count)
                {
                    session.Claim();
                }
                else if (reward != null)
                {
                    var loadout = NodeRewardRules.PreviewLoadout(run);
                    bool anySlot = false;
                    for (int i = 0; i < run.capacity && !anySlot; i++) anySlot = loadout.CanEquip(i);
                    var choices = reward.groups[reward.nextGroup].choices;
                    if (!anySlot) notice = "장착할 슬롯이 없습니다.";
                    else if (choices.Count == 1)
                    {
                        ResetSelection();
                        skill = choices[0];
                        takingAll = true;
                        Draw();
                        return;
                    }
                }
            }
            catch (System.IO.IOException e) { Debug.LogException(e); }
            catch (UnauthorizedAccessException e) { Debug.LogException(e); }
            string message = notice;
            ResetSelection();
            notice = message;
            Draw();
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
