using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 튜토리얼이 보상·장착 화면의 조작을 알 수 있도록 내는 신호입니다.
    public enum RewardInteraction { CardChosen, SlotChosen, EquipConfirmed, Claimed, TakeAll, SubOpened, SubChosen }

    // 보상 화면(RewardTestRoom)과 실제 런(RunTest → 전투 후 보상)이 함께 쓰는 장비 장착 화면입니다.
    // 스프라이트는 RewardCatalog.equipmentArt에서 읽고, 없으면 단색 칸으로 대신 표시합니다.
    public abstract class EquipmentSelectionView : RewardCanvasView
    {
        private static readonly Color Card = new Color32(245, 227, 196, 255);
        private static readonly Color WindowDark = new Color32(56, 43, 53, 255);
        private static readonly Color Light = new Color32(240, 225, 195, 255);
        private static readonly Color Ink = new Color32(214, 178, 122, 255);
        private static readonly Color Picked = new Color32(205, 235, 200, 255);
        private static readonly Color OpenTint = new Color32(240, 200, 195, 255);
        private static readonly Color OpenEdge = new Color32(200, 70, 70, 255);
        private static readonly Color Clear = new Color(1f, 1f, 1f, 0f);
        // 장착 후 수치 변화 색: 좋아지면 초록, 나빠지면 빨강. 밝은 양피지 바탕에서 읽히는 진한 색입니다.
        private static readonly Color Better = new Color32(30, 140, 60, 255);
        private static readonly Color Worse = new Color32(205, 45, 35, 255);
        // 정수 배율로 그린 무기 아이콘의 오브젝트 이름입니다. 상점이 화면 축소를 되돌릴 때 찾습니다.
        protected const string PixelIconName = "Pixel icon";
        // 무기 원본 1픽셀이 차지하는 기준 화면 픽셀 수입니다(48px 원본: 메인 96, 서브 48).
        private const int MainSlotIconScale = 2;
        private const int SubSlotIconScale = 1;
        private int subMain = -1, compare = -1, compareMain;
        // 장착 화면 정보 패널(중심 -243, 너비 975)의 왼쪽 끝 -730.5부터 장착하기 버튼(중심 569, 너비 322)의 오른쪽 끝 730까지입니다.
        private const float InspectInfoWidth = 1461f;
        private string compareTitle = "";
        // 메인 교체로 비게 되는 라인(1 상단 / 2 중단 / 3 하단)입니다. 비어 있지 않으면 장착 전에 경고 창을 띄웁니다.
        private List<int> laneWarning;
        private readonly List<(string id, RectTransform rect)> targets = new List<(string, RectTransform)>();

        // 화면을 다시 그린 뒤에 발생하므로 구독자는 TutorialTargets에서 새 대상을 바로 찾을 수 있습니다.
        public event Action<RewardInteraction, int> Interacted;

        protected void RaiseInteraction(RewardInteraction kind, int arg) => Interacted?.Invoke(kind, arg);

        // 튜토리얼 강조 대상으로 등록하고, 다음 재그리기에서 해제할 수 있게 기억합니다.
        protected void RegisterTarget(string id, RectTransform rect)
        {
            TutorialTargets.Register(id, rect);
            // ReleaseTargets를 부르지 않는 화면(상점)에서도 목록이 계속 늘지 않도록 파괴된 항목을 버립니다.
            targets.RemoveAll(target => target.rect == null);
            targets.Add((id, rect));
        }

        // 이 화면이 등록한 대상만 해제합니다. 다른 곳에서 같은 ID를 다시 등록했다면 그대로 둡니다.
        protected void ReleaseTargets()
        {
            foreach (var (id, rect) in targets) TutorialTargets.Unregister(id, rect);
            targets.Clear();
        }

        // 강조 범위만 나타내는 빈 RectTransform입니다. 좌표는 부모 중앙 기준입니다.
        protected static RectTransform Area(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        protected void ResetEquipmentSelection()
        {
            subMain = compare = -1;
            compareTitle = "";
            laneWarning = null;
        }

        public static string LaneName(int lane) => lane switch { 1 => "상단", 2 => "중단", 3 => "하단", _ => "?" };

        // 메인 칸(slot)을 skill로 바꾸면 하나도 남지 않게 되는 라인 목록입니다. 서브 칸은 라인을 바꾸지 않으므로 빈 목록입니다.
        public static List<int> LanesEmptiedByEquip(RunSkillData loadout, int slot, string skill,
            SkillCatalog skills)
        {
            var before = new List<int>();
            var after = new List<int>();
            if (loadout.mainSlots <= 0 || slot < 0 || slot >= loadout.mainSlots) return new List<int>();
            void Add(List<int> lanes, string id)
            {
                if (!string.IsNullOrEmpty(id) && skills.TryGetSkill(id, out var definition)) lanes.Add(definition.LaneId);
            }
            for (int main = 0; main < loadout.mainSlots; main++)
            {
                Add(before, loadout.At(main));
                Add(after, main == slot ? skill : loadout.At(main));
            }
            return RunSkillData.LanesEmptiedBySwap(before, after);
        }

        /// <param name="inspect">
        /// 정보 조회 모드(지도 상태창, 기획서 7.2.5)입니다. displayName을 제목으로 그대로 쓰고, 모든 칸을 고를 수 있으며,
        /// 고른 칸의 현재 정보만 보여 줍니다. 장착하기 버튼과 변경 전후 비교는 그리지 않고 equip은 부르지 않습니다.
        /// 기본값(false)이면 기존 장착 화면과 똑같이 동작합니다.
        /// </param>
        protected void DrawEquipment(Transform host, RewardCatalog catalog, RunSkillData loadout, string skill,
            string displayName, int capacity, Action redraw, Action<int> equip, Action cancel, bool inspect = false)
        {
            var art = catalog.equipmentArt ? catalog.equipmentArt : null;
            var skills = catalog.startingLoadout.Catalog;
            int mainCount = loadout.mainSlots > 0 ? loadout.mainSlots : 5;
            int subCount = loadout.subSlots > 0 ? loadout.subSlots : 4;
            // 서브 슬롯 칸 수는 선택한 메인 스킬의 등급(노말 3 / 레어 4 / 레전더리 5)을 따릅니다.
            if (subMain >= 0 && loadout.mainSlots > 0) subCount = loadout.SubSlotsFor(loadout.At(subMain));
            float ColumnX(int index, int count) => (index - (count - 1) / 2f) * 302;
            bool CanEquip(int slot) => inspect || (loadout.mainSlots > 0 ? loadout.CanEquip(slot) : slot < capacity);
            string NameOf(string id) => skills.TryGetSkill(id, out var definition) ? definition.DisplayName : id;

            // 창 밖(어두운 배경)과 창 바탕을 누르면 열려 있는 서브 슬롯이 닫힙니다.
            // 버튼·슬롯·정보 패널은 자기 클릭을 직접 처리하므로 이 동작이 실행되지 않습니다.
            Absorb(Box(host, "Outside", 0, 0, 4000, 3000, Clear), CloseSub);

            // 창 배경과 제목
            // 좌표는 화면 정중앙 기준(위쪽이 +Y)입니다. 기획 명세의 좌상단 좌표에서 환산한 값입니다.
            var panel = Box(host, "Equipment", 0, 0, 1750, 900, WindowDark);
            Skin(panel, art?.windowPanel, false);
            Absorb(panel, CloseSub);
            var title = Box(panel, "Title", 0, 440, 600, 133, Card);
            Skin(title, art?.windowTitle, false);
            var titleText = Label(title, inspect ? displayName : $"{displayName} 장착 위치 선택");
            titleText.fontSize = 34;
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 18;
            titleText.resizeTextMaxSize = 34;
            titleText.rectTransform.offsetMin = new Vector2(70, 28);
            titleText.rectTransform.offsetMax = new Vector2(-70, -28);

            // 가는 선으로 어떤 메인 칸에 속한 서브 슬롯인지 표시합니다.
            if (subMain < 0)
            {
                for (int i = 0; i < mainCount; i++) Box(panel, "Slot link", ColumnX(i, mainCount), 43, 4, 34, Ink);
            }
            else
            {
                float x = ColumnX(subMain, mainCount);
                float left = Math.Min(x, ColumnX(0, subCount)), right = Math.Max(x, ColumnX(subCount - 1, subCount));
                Box(panel, "Main link", x, 49, 4, 22, Ink);
                Box(panel, "Sub links", (left + right) / 2, 37, right - left + 4, 4, Ink);
                for (int i = 0; i < subCount; i++) Box(panel, "Sub link", ColumnX(i, subCount), 31, 4, 12, Ink);
            }

            // 메인 슬롯 줄: SLOT 번호 + 메인 칸 + (서브로 들어가는 Sub 버튼)
            for (int i = 0; i < mainCount; i++)
            {
                int main = i;
                float x = ColumnX(i, mainCount);
                Caption(panel, $"SLOT {i + 1}", x, 327, 250, 30, 26).color = Light;
                SlotTile($"메인 {i + 1}", main, main, x, 185, 250, 250, art?.mainSlot, true);
                if (subMain < 0)
                {
                    var sub = SpriteTile(panel, "Sub", x, -25, 250, 100, art?.subSlot, true,
                        () => { subMain = main; compare = -1; redraw(); RaiseInteraction(RewardInteraction.SubOpened, main + 1); });
                    sub.interactable = CanEquip(RunSkillData.SubIndex(main, 0));
                    RegisterTarget($"equip_sub_open_{main + 1}", (RectTransform)sub.transform);
                }
            }
            // 튜토리얼의 "서브 슬롯 영역" 강조 범위입니다.
            if (subMain < 0)
                RegisterTarget("equip_sub_row", Area(panel, "Sub row area", 0, -25, (mainCount - 1) * 302 + 270, 120));
            // 선택한 메인의 서브 슬롯 줄
            if (subMain >= 0)
                for (int i = 0; i < subCount; i++)
                {
                    int slot = RunSkillData.SubIndex(subMain, i);
                    SlotTile($"메인 {subMain + 1}의 서브 {i + 1}", slot, subMain, ColumnX(i, subCount), -25, 250, 100,
                        art?.subSlot, false, i + 1);
                }

            // 튜토리얼의 "스킬 슬롯 영역" 강조 범위입니다. 그림이 없는 빈 영역이라 화면에는 보이지 않습니다.
            RegisterTarget("equip_main_row", Area(panel, "Main row area", 0, 133.5f, (mainCount - 1) * 302 + 270, 430));

            // 아래 정보 패널: 현재 → 장착 후 비교
            // 조회 모드는 장착하기 버튼 자리를 비워 두지 않고, 기존 정보 패널 왼쪽 끝부터 버튼 오른쪽 끝까지 가운데로 채웁니다.
            var info = inspect ? Box(panel, "Info", 0, -258, InspectInfoWidth, 225, Card) : Box(panel, "Info", -243, -258, 975, 225, Card);
            Skin(info, art?.infoPanel, true);
            Absorb(info, null);
            if (!inspect) RegisterTarget("equip_preview", info);
            if (inspect)
            {
                if (compare >= 0) DrawDetail(info, art, catalog, loadout, skills);
            }
            else if (compare < 0) Caption(info, "장착할 칸을 선택하세요", 0, 0, 850, 56, 32);
            else DrawCompare(info, art, catalog, loadout, skills, skill);

            // 장착하기 버튼(조회 모드에는 없습니다)
            if (!inspect)
            {
                var confirm = Box(panel, "장착하기", 569, -258, 322, 152, Card);
                Skin(confirm, art?.confirmButton, true);

                var confirmLabel = Label(confirm, "장착하기");   // 글자를 변수에 담아 둠
                confirmLabel.fontSize = 44;
                confirmLabel.fontStyle = FontStyle.Bold;
                confirmLabel.rectTransform.anchoredPosition = new Vector2(0f, 6f);  // 글자만 위로 6 이동

                var confirmButton = confirm.gameObject.AddComponent<Button>();
                confirmButton.targetGraphic = confirm.GetComponent<Image>();
                confirmButton.interactable = compare >= 0;
                confirmButton.onClick.AddListener(() =>
                {
                    var emptied = LanesEmptiedByEquip(loadout, compare, skill, skills);
                    if (emptied.Count == 0) { ConfirmEquip(); return; }
                    laneWarning = emptied;
                    redraw();
                });
                RegisterTarget("equip_confirm", confirm);
            }

            // 오른쪽 위 X 버튼: 한 단계 뒤로(비교 → 서브 → 메인 → 보상 선택)
            var close = Box(panel, "닫기", 850, 420, 130, 130, Red);
            if (catalog.exitButton != null) Skin(close, catalog.exitButton, false);
            var closeLabel = Label(close, "X");
            closeLabel.color = Color.black;
            closeLabel.fontStyle = FontStyle.Bold;
            closeLabel.fontSize = 44;
            closeLabel.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            var closeButton = close.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = close.GetComponent<Image>();
            if (inspect) RegisterTarget("status_close", close);
            closeButton.onClick.AddListener(() =>
            {
                // 조회 모드는 장착 실수를 막을 필요가 없으므로 단계별로 되돌리지 않고 바로 나갑니다.
                if (inspect) { cancel(); return; }
                if (compare >= 0) compare = -1;
                else if (subMain >= 0) subMain = -1;
                else { cancel(); return; }
                redraw();
            });

            // 라인 경고 창: 메인 교체로 상단/중단/하단 중 한 라인의 스킬이 0개가 될 때 장착 전에 한 번 묻습니다.
            if (!inspect && laneWarning != null && laneWarning.Count > 0 && compare >= 0)
            {
                var names = string.Join("·", laneWarning.ConvertAll(LaneName));
                var shade = Box(host, "라인 경고 배경", 0, 0, 4000, 3000, new Color(0f, 0f, 0f, 0.55f));
                Absorb(shade, null);
                var dialog = Box(shade, "라인 경고", 0, 0, 980, 460, Card);
                Skin(dialog, art?.infoPanel, true);
                Absorb(dialog, null);
                var warningTitle = Caption(dialog, "경고", 0, 150, 600, 60, 44);
                warningTitle.fontStyle = FontStyle.Bold;
                warningTitle.color = Worse;
                Caption(dialog, $"이 무기로 교체하면 {names} 라인 스킬이 0개가 됩니다.\n그래도 장착할까요?", 0, 40, 880, 130, 32);
                WarningButton(dialog, "라인 경고 장착", "장착", -190, art?.confirmButton, () =>
                {
                    laneWarning = null;
                    ConfirmEquip();
                });
                // 취소는 장착과 헷갈리지 않도록 빨간 Exit_Button을 씁니다.
                WarningButton(dialog, "라인 경고 취소", "취소", 190, SlicedExitButton(catalog.exitButton), () =>
                {
                    laneWarning = null;
                    redraw();
                });
            }

            void ConfirmEquip()
            {
                // equip가 선택을 초기화하고 다시 그리므로 칸 번호를 먼저 기억합니다.
                int chosen = compare;
                equip(chosen);
                RaiseInteraction(RewardInteraction.EquipConfirmed, chosen + 1);
            }

            void WarningButton(RectTransform parent, string name, string text, float x, Sprite sprite, Action click)
            {
                var rect = Box(parent, name, x, -140, 300, 120, Card);
                Skin(rect, sprite, true);
                var label = Label(rect, text);
                label.fontSize = 40;
                label.fontStyle = FontStyle.Bold;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = rect.GetComponent<Image>();
                button.onClick.AddListener(() => click());
            }

            void CloseSub()
            {
                if (subMain < 0) return;
                subMain = compare = -1;
                redraw();
            }

            // 슬롯 칸 하나(아이콘 + 이름). 누르면 이 칸을 비교 대상으로 고릅니다.
            void SlotTile(string caption, int slot, int main, float x, float y, float w, float h, Sprite sprite, bool tall,
                int subNumber = 0)
            {
                string id = loadout.At(slot);
                var rect = Box(panel, caption, x, y, w, h, Card);
                Skin(rect, sprite, true);
                var image = rect.GetComponent<Image>();
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.interactable = CanEquip(slot);
                button.onClick.AddListener(() =>
                {
                    // 서브가 열린 상태에서 다른 메인을 누르면 그 메인의 서브를 엽니다.
                    if (tall && subMain >= 0 && main != subMain && CanEquip(RunSkillData.SubIndex(main, 0)))
                    {
                        subMain = main;
                        compare = -1;
                        // 조회 모드는 서브 줄을 바꾸면서 누른 메인 무기의 정보도 바로 보여 줍니다(장착 모드는 기존대로 단계별).
                        if (inspect)
                        {
                            compare = slot;
                            compareMain = main;
                            compareTitle = caption;
                        }
                        redraw();
                        return;
                    }
                    compare = slot;
                    compareMain = main;
                    compareTitle = caption;
                    redraw();
                    if (tall) RaiseInteraction(RewardInteraction.SlotChosen, main + 1);
                    else RaiseInteraction(RewardInteraction.SubChosen, subNumber);
                });
                RegisterTarget(tall ? $"equip_main_{main + 1}" : $"equip_sub_{subNumber}", rect);
                if (string.IsNullOrEmpty(id))
                {
                    Label(rect, tall ? "+\n빈 슬롯" : "+ 빈 슬롯").fontSize = 30;
                }
                else
                {
                    var icon = catalog.skillArt != null ? catalog.skillArt.GetProjectileSpriteOrDefault(id) : null;
                    if (tall)
                    {
                        // 메인 칸: 라인, 스킬 아이콘, 이름, 공격력·내구도. 수치는 서브를 합산한 값입니다.
                        var stats = MainStats(loadout, main, skills, catalog.projectiles, id);
                        Icon(rect, LaneSprite(art, stats != null ? stats.LaneId : 0), -80, 88, 34);
                        RarityPanelBackdrop(rect, catalog, id, new Vector2(10, 10));
                        SnapWeaponIcon(Icon(rect, icon, 0, 48, 96), catalog, icon, MainSlotIconScale);
                        Caption(rect, NameOf(id), 0, -32, 214, 34, 26);
                        Icon(rect, art?.attackIcon, -80, -82, 28);
                        Caption(rect, stats != null ? stats.AttackPower.ToString() : "-", -44, -82, 56, 34, 26);
                        Icon(rect, art?.durabilityIcon, 22, -82, 28);
                        Caption(rect, stats != null ? stats.InitialDurability.ToString() : "-", 64, -82, 56, 34, 26);
                    }
                    else
                    {
                        RarityBackdrop(rect, catalog, id, -80, 0, 76, RarityStyle.Round);
                        SnapWeaponIcon(Icon(rect, icon, -80, 0, 56), catalog, icon, SubSlotIconScale);
                        var nameText = Label(rect, NameOf(id));
                        nameText.resizeTextForBestFit = true;
                        nameText.resizeTextMinSize = 16;
                        nameText.resizeTextMaxSize = 24;
                        var rt = nameText.rectTransform;
                        rt.offsetMin = new Vector2(78, 6);
                        rt.offsetMax = new Vector2(-16, -6);
                    }
                }
                // 장착 대상으로 고른 칸(초록)이 우선이고, 서브가 열려 있는 메인 칸은 붉은색으로 표시합니다.
                if (compare == slot) Highlight(rect, image, Picked, new Color32(80, 150, 90, 255));
                else if (tall && subMain == main) Highlight(rect, image, OpenTint, OpenEdge);
            }
        }

        // 선택한 칸의 "현재 → 장착 후" 수치. 메인에 서브가 붙는 경우 메인 전체 합산값을 비교합니다.
        private void DrawCompare(RectTransform info, EquipmentUIArt art, RewardCatalog catalog, RunSkillData loadout,
            SkillCatalog skills, string skill)
        {
            string currentId = loadout.At(compare);
            string beforeName = "빈 슬롯";
            if (!string.IsNullOrEmpty(currentId))
                beforeName = skills.TryGetSkill(currentId, out var current) ? current.DisplayName : currentId;
            string afterName = skills.TryGetSkill(skill, out var incoming) ? incoming.DisplayName : skill;

            SkillDefinition now = null, next = null;
            if (loadout.mainSlots > 0)
            {
                if (!string.IsNullOrEmpty(loadout.At(compareMain)))
                    now = SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles);
                next = SkillCombination.Resolve(loadout, compareMain, skills, catalog.projectiles, compare, skill);
            }
            else
            {
                if (!string.IsNullOrEmpty(currentId)) skills.TryGetSkill(currentId, out now);
                skills.TryGetSkill(skill, out next);
            }

            Sprite LaneIcon(SkillDefinition definition) =>
                LaneSprite(art, definition != null ? definition.LaneId : 0);

            Caption(info, $"{compareTitle} : {beforeName} → {afterName}", 0, 62, 850, 38, 27);
            var rows = StatRows(art, catalog);
            for (int i = 0; i < rows.Length; i++)
            {
                float cx = (i - 2.5f) * 150f;
                float? was = now == null ? (float?)null : rows[i].read(now);
                float? will = next == null ? (float?)null : rows[i].read(next);
                string before = was.HasValue ? rows[i].show(was.Value) : "-";
                string after = will.HasValue ? rows[i].show(will.Value) : "-";
                Icon(info, rows[i].icon, cx - 40, 6, 40);
                Caption(info, rows[i].caption, cx + 22, 6, 76, 32, 22);
                var change = Caption(info, $"{before} → {after}", cx, -46, 146, 36, 24);
                // 비어 있던 칸에서 바뀌는 경우는 비교할 값이 없어 색을 바꾸지 않습니다.
                if (was.HasValue && will.HasValue && !Mathf.Approximately(was.Value, will.Value))
                    change.color = (will.Value > was.Value) == rows[i].higherIsBetter ? Better : Worse;
            }
            // 여섯 번째 칸: 라인(skill_lane). 1 = 상단, 2 = 중단, 3 = 하단
            float lx = 2.5f * 150f;
            Caption(info, "라인", lx, 6, 76, 32, 22);
            Icon(info, LaneIcon(now), lx - 46, -46, 34);
            Caption(info, "→", lx, -46, 40, 36, 24);
            Icon(info, LaneIcon(next), lx + 46, -46, 34);
        }

        // 장착 화면 정보 패널의 수치 행입니다. 비교(DrawCompare)와 조회(DrawDetail)가 같은 항목을 씁니다.
        // 쿨타임·도착은 3단계 글자로 보여 주므로 값 대신 단계 번호(0 빠름, 1 중간, 2 느림)를 씁니다.
        // higherIsBetter: 공격력·내구도는 오르면 좋고, 나머지는 내려가야 좋습니다.
        private static (Sprite icon, string caption, Func<SkillDefinition, float> read, Func<float, string> show, bool higherIsBetter)[]
            StatRows(EquipmentUIArt art, RewardCatalog catalog)
        {
            float Arrival(SkillDefinition definition) =>
                definition.ArrivalTimeOverride ??
                (catalog.projectiles != null && catalog.projectiles.TryGetProjectile(definition.ProjectileId, out var shot)
                    ? shot.ProjectileArrivalTime : 0f);
            static string Fmt(float value) => value.ToString("0.##");
            static string Tier(SkillTier tier) => SkillTiers.Label(tier);
            return new (Sprite, string, Func<SkillDefinition, float>, Func<float, string>, bool)[]
            {
                (art?.attackIcon, "공격력", d => d.AttackPower, Fmt, true),
                (art?.durabilityIcon, "내구도", d => d.InitialDurability, Fmt, true),
                (art?.cooldownIcon, "쿨타임", d => (float)SkillTiers.Cooldown(d.MaxCooldownSec), v => Tier((SkillTier)(int)v), false),
                (art?.staminaIcon, "코스트", d => d.StaminaCost, Fmt, false),
                (art?.speedIcon, "도착", d => (float)SkillTiers.Arrival(Arrival(d)), v => Tier((SkillTier)(int)v), false)
            };
        }

        // 조회 모드: 고른 칸 무기의 현재 수치만 보여 줍니다(비교 없음). 메인 칸은 서브가 합산된 값, 서브 칸은 그 무기 자체의 값입니다.
        private void DrawDetail(RectTransform info, EquipmentUIArt art, RewardCatalog catalog, RunSkillData loadout, SkillCatalog skills)
        {
            string id = loadout.At(compare);
            if (string.IsNullOrEmpty(id))
            {
                Caption(info, $"{compareTitle} : 빈 슬롯", 0, 0, info.sizeDelta.x - 125f, 56, 32);
                return;
            }
            string name = skills.TryGetSkill(id, out var own) ? own.DisplayName : id;
            var current = compare == compareMain ? MainStats(loadout, compareMain, skills, catalog.projectiles, id) : own;
            // 패널 너비에 맞춰 여섯 칸(수치 5개 + 라인)을 고르게 나눕니다. 장착 화면 너비 975에서는 기존 간격 150과 같습니다.
            float width = info.sizeDelta.x, step = width / 6.5f;
            Caption(info, $"{compareTitle} : {name}", 0, 62, width - 125f, 38, 27);
            var rows = StatRows(art, catalog);
            for (int i = 0; i < rows.Length; i++)
            {
                float cx = (i - 2.5f) * step;
                Icon(info, rows[i].icon, cx - 40, 6, 40);
                Caption(info, rows[i].caption, cx + 22, 6, 76, 32, 22);
                Caption(info, current != null ? rows[i].show(rows[i].read(current)) : "-", cx, -46, 146, 36, 24);
            }
            float lx = 2.5f * step;
            Caption(info, "라인", lx, 6, 76, 32, 22);
            Icon(info, LaneSprite(art, current != null ? current.LaneId : 0), lx, -46, 34);
        }

        protected static Sprite LaneSprite(EquipmentUIArt art, int lane)
        {
            if (art == null) return null;
            switch (lane)
            {
                case 1: return art.laneUp;
                case 2: return art.laneMid;
                case 3: return art.laneDown;
                default: return null;
            }
        }

        // 메인 칸에 표시할 수치. 서브에 장착한 무기가 합산된 값(SkillCombination)을 씁니다.
        private static SkillDefinition MainStats(RunSkillData loadout, int main, SkillCatalog skills,
            ProjectileCatalog projectiles, string id)
        {
            try
            {
                if (loadout.mainSlots > 0) return SkillCombination.Resolve(loadout, main, skills, projectiles);
            }
            catch (InvalidOperationException) { }
            return skills.TryGetSkill(id, out var definition) ? definition : null;
        }

        // 스프라이트가 있으면 입히고, 없으면 만들 때의 단색을 그대로 둡니다.
        // sliced가 true면 모서리를 유지한 채 늘립니다(스프라이트의 Border 설정 필요).
        private static Sprite slicedExitSource, slicedExit;

        // Exit_Button은 투명 여백이 있는 정사각형이라 가로로 긴 버튼에 그대로 늘리면 테두리가 찌그러집니다.
        // 보이는 틀만 잘라 9-slice 테두리를 준 스프라이트를 한 번만 만들어 재사용합니다(원본 에셋은 바꾸지 않습니다).
        private static Sprite SlicedExitButton(Sprite source)
        {
            if (source == null) return null;
            if (slicedExitSource == source && slicedExit != null) return slicedExit;
            const float Left = 132f, Bottom = 147f, Width = 991f, Height = 960f, Border = 45f;
            var r = source.rect;
            var crop = r.width >= Left + Width && r.height >= Bottom + Height
                ? new Rect(r.x + Left, r.y + Bottom, Width, Height)
                : r;
            slicedExit = Sprite.Create(source.texture, crop, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0,
                SpriteMeshType.FullRect, new Vector4(Border, Border, Border, Border));
            slicedExit.name = source.name + "_Sliced";
            slicedExitSource = source;
            return slicedExit;
        }

        // Exit_Button(2016×780)은 사방에 투명 여백이 있어 그대로 쓰면 버튼이 작고 글자 자리가 어긋나 보입니다.
        // 보이는 부분(1689×658, 왼쪽 163·아래 67 지점부터)만 잘라 한 번만 만들어 재사용합니다. 그림 크기가 다르면 자르지 않습니다(원본 에셋은 바꾸지 않습니다).
        private static Sprite trimmedExitSource, trimmedExit;

        private static Sprite TrimmedExitButton(Sprite source)
        {
            if (source == null) return null;
            if (trimmedExitSource == source && trimmedExit != null) return trimmedExit;
            const float Left = 163f, Bottom = 67f, Width = 1689f, Height = 658f;
            var r = source.rect;
            var crop = Mathf.Approximately(r.width, 2016f) && Mathf.Approximately(r.height, 780f)
                ? new Rect(r.x + Left, r.y + Bottom, Width, Height)
                : r;
            trimmedExit = Sprite.Create(source.texture, crop, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            trimmedExit.name = source.name + "_Trimmed";
            trimmedExitSource = source;
            return trimmedExit;
        }

        private static void Skin(RectTransform rect, Sprite sprite, bool sliced)
        {
            if (sprite == null) return;
            var image = rect.GetComponent<Image>();
            image.sprite = sprite;
            image.color = Color.white;
            if (!sliced) return;
            image.type = Image.Type.Sliced;
            var size = rect.sizeDelta;
            // 원본 테두리가 화면 칸보다 커 보이지 않도록 한 번에 축소 비율을 맞춥니다.
            image.pixelsPerUnitMultiplier = Mathf.Max(sprite.rect.width / size.x, sprite.rect.height / size.y);
        }

        private static void Highlight(RectTransform rect, Image image, Color tint, Color edgeColor)
        {
            image.color = tint;
            var edge = rect.gameObject.AddComponent<Outline>();
            edge.effectColor = edgeColor;
            edge.effectDistance = new Vector2(4, -4);
        }

        // 클릭을 받아 아래 칸으로 넘기지 않는 투명 버튼입니다. click이 null이면 클릭만 막습니다.
        private static void Absorb(RectTransform rect, Action click)
        {
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.transition = Selectable.Transition.None;
            if (click != null) button.onClick.AddListener(() => click());
        }

        protected RectTransform Icon(Transform parent, Sprite sprite, float x, float y, float size)
        {
            var rect = Box(parent, "Icon", x, y, size, size, Color.white);
            var image = rect.GetComponent<Image>();
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rect;
        }

        protected const string RarityBackdropName = "Rarity backdrop";
        private const float RarityBackdropAlpha = 1f;
        // 패널 전체를 채우는 배경의 투명도(가장자리까지 균일).
        private const float RarityPanelAlpha = 0.8f;

        // 스킬 등급(1 노말 / 2 레어 / 3 레전더리)에 맞는 배경을 무기 아이콘 뒤에 깝니다.
        // 아이콘보다 먼저 만들어야 뒤에 그려집니다. 칸 자체의 UI는 건드리지 않습니다.
        protected RectTransform RarityBackdrop(Transform parent, RewardCatalog catalog, string skillId, float x, float y, float size,
            RarityStyle style = RarityStyle.Square)
        {
            var sprite = RaritySprite(catalog, skillId, style);
            if (sprite == null) return null;
            var rect = Box(parent, RarityBackdropName, x, y, size, size, new Color(1f, 1f, 1f, RarityBackdropAlpha));
            var image = rect.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rect;
        }

        // 패널 안쪽(테두리 두께 inset만큼 뺀 영역)을 등급 배경으로 가득 채웁니다.
        // 패널의 첫 자식으로 넣어 라인 아이콘·이름·수치보다 뒤에 그려집니다.
        protected RectTransform RarityPanelBackdrop(RectTransform panel, RewardCatalog catalog, string skillId, Vector2 inset,
            RarityStyle style = RarityStyle.Square)
        {
            var sprite = RaritySprite(catalog, skillId, style);
            if (sprite == null) return null;
            var rect = Box(panel, RarityBackdropName, 0, 0, 0, 0, new Color(1f, 1f, 1f, RarityPanelAlpha));
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = inset;
            rect.offsetMax = -inset;
            rect.SetAsFirstSibling();
            var image = rect.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return rect;
        }

        private static Sprite RaritySprite(RewardCatalog catalog, string skillId, RarityStyle style)
        {
            if (string.IsNullOrEmpty(skillId) || catalog.equipmentArt == null || catalog.startingLoadout == null) return null;
            var skills = catalog.startingLoadout.Catalog;
            if (skills == null || !skills.TryGetSkill(skillId, out var skill)) return null;
            return catalog.equipmentArt.RarityBackground(skill.Rarity, style);
        }

        // 무기 픽셀 아트를 원본 크기의 정수배로 맞춥니다. 대체 이미지는 픽셀 아트가 아니므로 칸 크기를 그대로 둡니다.
        // 정수배 크기가 칸보다 큰 고해상도 그림(예: 1254px 레전더리 임시 그림)도 칸 크기 안에서 비율만 유지합니다.
        protected static void SnapWeaponIcon(RectTransform rect, RewardCatalog catalog, Sprite sprite, int scale)
        {
            if (sprite == null || catalog.skillArt == null || sprite == catalog.skillArt.DefaultProjectileSprite) return;
            var snapped = sprite.rect.size * scale;
            if (snapped.x > rect.sizeDelta.x || snapped.y > rect.sizeDelta.y) return;
            rect.name = PixelIconName;
            rect.sizeDelta = snapped;
        }

        protected Text Caption(Transform parent, string value, float x, float y, float w, float h, int size)
        {
            var rect = Box(parent, "Caption", x, y, w, h, Clear);
            rect.GetComponent<Image>().raycastTarget = false;
            var text = Label(rect, value);
            text.fontSize = size;
            // 글자가 칸보다 길면 줄여서 테두리에 닿지 않게 합니다.
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = size;
            return text;
        }

        private Button SpriteTile(Transform parent, string title, float x, float y, float w, float h, Sprite sprite,
            bool sliced, Action click)
        {
            var rect = Box(parent, title, x, y, w, h, Card);
            Skin(rect, sprite, sliced);
            Label(rect, title);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(() => click());
            return button;
        }

        // 보상 화면의 "남은 보상 넘기기" 같은 확인 팝업입니다. 라인 경고 창과 같은 장착 창 그림(정보 패널·확인 버튼)을 쓰고,
        // 뒤 화면을 어둡게 가려 클릭을 막습니다. 취소 버튼(DrawExitButton)은 이 뒤에 그려 어두운 막 위에 둡니다.
        protected void DrawConfirmDialog(Transform host, RewardCatalog catalog, string message, string confirmText, Action confirm)
        {
            var art = catalog.equipmentArt ? catalog.equipmentArt : null;
            var shade = Box(host, "Skip warning shade", 0, 0, 4000, 3000, new Color(0f, 0f, 0f, 0.55f));
            Absorb(shade, null);
            var dialog = Box(shade, "Skip warning", 0, 0, 900, 380, Card);
            Skin(dialog, art?.infoPanel, true);
            Absorb(dialog, null);
            Caption(dialog, message, 0, 60, 780, 150, 36);
            // 확인 버튼은 눈에 띄도록 장비 창의 초록 확인 버튼 대신 빨간 Exit_Button을 씁니다(2026-12-07 사용자 결정).
            // 그림이 가로로 긴 알약 모양이라 너비 340에 그림 비율대로 높이를 맞춥니다.
            var exitSprite = TrimmedExitButton(catalog.exitButton);
            float buttonHeight = exitSprite != null ? 340f * exitSprite.rect.height / exitSprite.rect.width : 110f;
            var rect = Box(dialog, confirmText, 0, -110, 340, buttonHeight, Card);
            Skin(rect, exitSprite != null ? exitSprite : art?.confirmButton, exitSprite == null);
            var label = Label(rect, confirmText);
            label.fontSize = 40;
            label.fontStyle = FontStyle.Bold;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(() => confirm());
        }

        // 보상 카드 화면의 넘기기 버튼과 경고창의 취소 버튼이 계속 사용합니다.
        protected void DrawExitButton(Transform host, RewardCatalog catalog, string title, Action click)
        {
            var button = Tile(host, title, 750, -380, 360, 240, Red, click);
            var graphic = button.GetComponent<Image>();
            if (catalog.exitButton != null)
            {
                graphic.sprite = catalog.exitButton;
                graphic.color = Color.white;
                // 그림이 가로로 긴 모양이라, 너비는 그대로 두고 높이를 그림 비율에 맞춰 눌려 보이지 않게 합니다.
                var rect = (RectTransform)button.transform;
                var spriteRect = catalog.exitButton.rect;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, rect.sizeDelta.x * spriteRect.height / spriteRect.width);
            }
            // 넘기기 & 취소 버튼 글자 색, 크기 변경
            var label = button.GetComponentInChildren<Text>();
            label.color = Color.black;
            label.fontStyle = FontStyle.Bold;
            label.resizeTextForBestFit = true;
            label.resizeTextMaxSize = 54;
            label.rectTransform.anchoredPosition = Vector2.zero;
        }
    }
}
