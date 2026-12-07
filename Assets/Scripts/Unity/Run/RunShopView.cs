using System;
using System.Globalization;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    [RequireComponent(typeof(Canvas))]
    public sealed class RunShopView : EquipmentSelectionView
    {
        private enum Page { Select, Weapons, Stats }
        private enum Modal { Closed, Confirm, Equip, LevelUp, Retry, TestGold }

        private static readonly Color Backdrop = new Color32(28, 24, 29, 255);
        private static readonly Color Frame = new Color32(56, 43, 43, 255);
        private static readonly Color Paper = new Color32(239, 223, 193, 255);
        private static readonly Color Card = new Color32(255, 242, 216, 255);
        private static readonly Color Inset = new Color32(244, 229, 200, 255);
        private static readonly Color Ink = new Color32(52, 38, 35, 255);
        private static readonly Color Accent = new Color32(119, 65, 39, 255);
        private static readonly Color Coin = new Color32(253, 221, 145, 255);
        private static readonly Color Disabled = new Color32(224, 214, 202, 255);
        private static readonly CharacterStat[] Stats = { CharacterStat.MaxHp, CharacterStat.MaxStamina, CharacterStat.StaminaRegen };
        private const string MissingWeaponStat = "—";
        private const float FrameHeight = 814f;
        private const float ExitButtonGap = 8f;
        private const int SelectIconScale = 5;
        private const int CardIconScale = 3;
        // 기준 해상도에서 나가기 버튼 자리 때문에 생기는 작은 축소(약 0.97)만 무기 아이콘에서 되돌립니다.
        private const float MinRestoredViewportScale = 0.95f;

        [SerializeField] private Button exitButtonPrefab;

        private GameManager manager;
        private RewardCatalog catalog;
        private RunContentTicket ticket;
        private RectTransform safeArea;
        private RectTransform viewport;
        private Page page;
        private Modal modal;
        private ShopWeaponOffer offer;
        private CharacterStat stat;
        private int price, previousLevel;
        private bool open;
        private Texture2D[] icons;
        private PrototypeBackgroundCatalog.Layers backgroundLayers;
        private bool showBackgroundFloor;

        // 튜토리얼 안내가 받는 상점 조작 알림입니다. 화면을 다시 그린 뒤에 보냅니다.
        internal event Action<TutorialSignalKind, string> Signaled;

        private void Signal(TutorialSignalKind kind, string arg = "") => Signaled?.Invoke(kind, arg);

        private void OnEnable()
        {
            manager = GameManager.Instance;
            if (manager == null) return;
            manager.ShopEntryRequested += Open;
            manager.ShopPurchaseCommitted += Purchased;
            manager.RunGoldChanged += RefreshGold;
        }

        private void OnDisable()
        {
            if (manager == null) return;
            manager.ShopEntryRequested -= Open;
            manager.ShopPurchaseCommitted -= Purchased;
            manager.RunGoldChanged -= RefreshGold;
        }

        private void Open(RunContentTicket current)
        {
            catalog = manager.ShopPresentation;
            if (manager.GetShopStock(current) == null)
                throw new InvalidOperationException("상점 재고를 불러오지 못했습니다.");

            backgroundLayers = PrototypeBackgroundCatalog.LoadForFloor(manager.CurrentRun.Floor, out showBackgroundFloor);
            icons = new[] { LoadIcon("Upgrade"), LoadIcon("Health"), LoadIcon("Stamina"), LoadIcon("Recovery") };
            ticket = current;
            page = Page.Select;
            modal = Modal.Closed;
            open = true;
            Draw();
            manager.ReportTutorialShop(this);
        }

        private static Texture2D LoadIcon(string name)
        {
            var icon = Resources.Load<Texture2D>("ShopUI/" + name);
            if (icon != null) icon.filterMode = FilterMode.Point;
            return icon;
        }

        private void Purchased(CharacterStat? purchasedStat)
        {
            if (!open) return;
            offer = null;
            if (purchasedStat.HasValue)
            {
                page = Page.Stats;
                stat = purchasedStat.Value;
                previousLevel = manager.CurrentRun.StatLevels.GetLevel(stat).Value - 1;
                modal = Modal.LevelUp;
            }
            else
            {
                page = Page.Weapons;
                modal = Modal.Closed;
            }
            Draw();
        }

        private void RefreshGold(RunData run)
        {
            if (!open || !run.Content.Equals(ticket)) return;
            if (modal == Modal.TestGold) Dismiss();
            else if (modal == Modal.Closed) Draw();
        }

        private void Draw()
        {
            ClearView();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (backgroundLayers != null)
                PrototypeBackgroundView.AddLayers(transform, backgroundLayers, showBackgroundFloor);
            else
                Stretch(Box(transform, "Shop backdrop", 0, 0, 0, 0, Backdrop), Vector2.zero, Vector2.one);

            var stock = manager.GetShopStock(ticket);
            if (stock == null) return;

            safeArea = new GameObject("Shop safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            safeArea.SetParent(transform, false);
            var exitButton = Instantiate(exitButtonPrefab, safeArea, false);
            exitButton.name = "상점 나가기";
            exitButton.interactable = modal == Modal.Closed;
            exitButton.targetGraphic.raycastTarget = exitButton.interactable;
            exitButton.onClick.AddListener(ExitShop);
            RegisterTarget("shop_exit", (RectTransform)exitButton.transform);

            // Keep the popup and its blocker above the shared exit button.
            viewport = new GameObject("Shop viewport", typeof(RectTransform)).GetComponent<RectTransform>();
            viewport.SetParent(safeArea, false);
            Stretch(viewport, Vector2.zero, Vector2.one);
            FitViewport();
            var board = Box(viewport, "Shop frame", 0, 0, 1416, FrameHeight, Frame);
            var panel = Box(board, "Shop panel", 0, 0, 1392, 790, Paper);
            var controls = board.gameObject.AddComponent<CanvasGroup>();
            controls.interactable = modal == Modal.Closed;
            controls.blocksRaycasts = modal == Modal.Closed;

            string title = page == Page.Select ? "상점" : page == Page.Weapons ? "무기 상점" : "능력치 상점";
            Caption(panel, title, 0, 335, 600, 58, 46, bold: true);
            var gold = Box(panel, "Shop gold", 480, 334, 264, 60, Coin);
            SpriteIcon(gold, catalog.coin, -99, 0, 38, 38);
            Caption(gold, $"보유 골드 {manager.CurrentRun.Gold:N0}", 17, 0, 215, 50, 29, bold: true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (manager.HasRunTestTools)
                Control(panel, "테스트 골드", -490, 335, 248, 62, () =>
                {
                    if (modal != Modal.Closed || !manager.CanUseShop(ticket, gameObject.scene)) return;
                    modal = Modal.TestGold;
                    Draw();
                });
#endif
            switch (page)
            {
                case Page.Select:
                    var armory = CardButton(panel, "무기 상점", -305, -10, 554, 546, true, () => Navigate(Page.Weapons));
                    WeaponIcon(armory, "SK_SWORD", 0, 55, 230, SelectIconScale);
                    Caption(armory, "무기 상점", 0, -164, 470, 75, 49, bold: true);
                    var upgrades = CardButton(panel, "능력치 상점", 305, -10, 554, 546, true, () => Navigate(Page.Stats));
                    TextureIcon(upgrades, icons[0], 0, 55, 210, 210);
                    Caption(upgrades, "능력치 상점", 0, -164, 470, 75, 49, bold: true);
                    RegisterTarget("shop_weapon_button", armory);
                    RegisterTarget("shop_stat_button", upgrades);
                    break;
                case Page.Weapons:
                    DrawWeapons(panel, stock);
                    break;
                case Page.Stats:
                    DrawStats(panel, stock);
                    break;
            }
            if (page != Page.Select)
                RegisterTarget("shop_back", Control(panel, "뒤로", 0, -336, 224, 66, () => Navigate(Page.Select)));

            if (modal != Modal.Closed) DrawModal();
            RestorePixelIcons();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (viewport == null) return;
            FitViewport();
            RestorePixelIcons();
        }

        private void RestorePixelIcons()
        {
            float scale = viewport.localScale.x;
            var restore = Vector3.one * (scale >= MinRestoredViewportScale ? 1f / scale : 1f);
            foreach (var rect in viewport.GetComponentsInChildren<RectTransform>())
                if (rect.name == PixelIconName) rect.localScale = restore;
        }

        private void FitViewport()
        {
            var area = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0 && area.width > 0 && area.height > 0)
                Stretch(safeArea, new Vector2(area.xMin / Screen.width, area.yMin / Screen.height),
                    new Vector2(area.xMax / Screen.width, area.yMax / Screen.height));
            else
                Stretch(safeArea, Vector2.zero, Vector2.one);

            var exitRect = (RectTransform)exitButtonPrefab.transform;
            float clearance = exitRect.anchoredPosition.y + exitRect.rect.height + ExitButtonGap;
            float availableFrameHeight = Mathf.Max(1f, viewport.rect.height - 2f * clearance);
            float scale = Mathf.Clamp01(Mathf.Min(viewport.rect.width / 1840f, viewport.rect.height / 980f,
                availableFrameHeight / FrameHeight));
            viewport.localScale = Vector3.one * (scale > 0f ? scale : 1f);
        }

        private void ExitShop()
        {
            if (!open || modal != Modal.Closed || !manager.CanUseShop(ticket, gameObject.scene)) return;
            manager.CompleteShop(ticket);
            Signal(TutorialSignalKind.ShopExited);
        }

        private void Navigate(Page next)
        {
            if (modal != Modal.Closed || !manager.CanUseShop(ticket, gameObject.scene)) return;
            page = next;
            Draw();
            Signal(TutorialSignalKind.ShopPage, next switch { Page.Weapons => "weapons", Page.Stats => "stats", _ => "select" });
        }

        private void DrawWeapons(RectTransform panel, ShopStock stock)
        {
            if (stock.weapons.Count == 0)
                Caption(panel, "판매 중인 무기가 없습니다.", 0, 0, 650, 90, 34);
            for (int i = 0; i < stock.weapons.Count; i++)
            {
                var item = stock.weapons[i];
                catalog.startingLoadout.Catalog.TryGetSkill(item.skillId, out var skill);
                bool affordable = manager.CurrentRun.Gold >= item.price;
                bool canBuy = skill != null && affordable && !item.sold;
                float x = (i - (stock.weapons.Count - 1) / 2f) * 424;
                var card = CardButton(panel, item.skillId, x, 10, 396, 536, canBuy, () => Confirm(item));
                if (i == 0) RegisterTarget("shop_item_1", card);
                var artBox = Box(card, "Weapon art", 0, 132, 202, 202, Inset);
                artBox.GetComponent<Image>().raycastTarget = false;
                RarityBackdrop(artBox, catalog, item.skillId, 0, 0, 190);
                WeaponIcon(artBox, item.skillId, 0, 0, 156, CardIconScale);

                var info = Box(card, "Weapon info", 0, -117, 322, 246, Inset);
                info.GetComponent<Image>().raycastTarget = false;
                const int nameSize = 33;
                var name = Caption(info, skill?.DisplayName ?? item.skillId, 0, 88, 306, 44, nameSize, bold: true);
                name.verticalOverflow = VerticalWrapMode.Truncate;
                name.resizeTextMinSize = 20;
                name.resizeTextMaxSize = nameSize;
                name.resizeTextForBestFit = true;
                string grade = item.rarity switch { ShopRarity.Normal => "노말", ShopRarity.Rare => "레어", _ => "레전더리" };
                Caption(info, grade, 0, 55, 306, 28, 22);
                DrawWeaponStats(info, skill);
                if (!canBuy)
                {
                    string status = item.sold ? "품절" : affordable ? "판매 불가" : "골드 부족";
                    Caption(info, status, 0, -76, 302, 22, 20, bold: true);
                }
                Caption(info, $"{item.price:N0} 골드", 0, -105, 302, 34, 28, bold: true);
            }
        }

        private void DrawWeaponStats(RectTransform info, SkillDefinition skill)
        {
            var art = catalog.equipmentArt;
            int lane = skill?.LaneId ?? 0;
            string laneName = lane switch { 1 => "상단", 2 => "중단", 3 => "하단", _ => MissingWeaponStat };
            float? arrival = skill != null && catalog.projectiles != null &&
                catalog.projectiles.TryGetProjectile(skill.ProjectileId, out var projectile)
                ? projectile.ProjectileArrivalTime : null;

            const float firstRow = 6, secondRow = -21, thirdRow = -48;
            DrawStat(LaneSprite(art, lane), "라인", laneName, firstRow);
            DrawStat(art?.attackIcon, "공격력", skill?.AttackPower.ToString() ?? MissingWeaponStat, secondRow);
            DrawStat(art?.durabilityIcon, "내구도", skill?.InitialDurability.ToString() ?? MissingWeaponStat, thirdRow);
            DrawStat(art?.cooldownIcon, "쿨타임", FormatWeaponStat(skill?.MaxCooldownSec, "초"), firstRow, right: true);
            DrawStat(art?.staminaIcon, "코스트", FormatWeaponStat(skill?.StaminaCost), secondRow, right: true);
            DrawStat(art?.speedIcon, "도착 시간", FormatWeaponStat(arrival, "초"), thirdRow, right: true);

            void DrawStat(Sprite icon, string label, string value, float y, bool right = false)
            {
                // 도착 시간에 맞춰 오른쪽 열의 텍스트 폭을 더 넓게 잡습니다.
                SpriteIcon(info, icon, right ? -2 : -140, y, 21, 21);
                var caption = Caption(info, $"{label} {value}", right ? 84 : -71, y, right ? 142 : 108, 26, 20);
                caption.alignment = TextAnchor.MiddleLeft;
            }
        }

        private static string FormatWeaponStat(float? value, string suffix = "") =>
            value.HasValue && float.IsFinite(value.Value)
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + suffix : MissingWeaponStat;

        private void DrawStats(RectTransform panel, ShopStock stock)
        {
            var caps = manager.MaxRunStatLevels;
            for (int i = 0; i < Stats.Length; i++)
            {
                var kind = Stats[i];
                int level = manager.CurrentRun.StatLevels.GetLevel(kind).Value;
                int cap = caps.GetLevel(kind).Value;
                int cost = stock.StatPrice(kind).Value;
                bool affordable = manager.CurrentRun.Gold >= cost;
                bool canBuy = stock.CanBuyStat && level < cap && affordable;
                canBuy &= !stock.StatSaleClosed; // 튜토리얼 상점의 1회 제한(일반 상점 조건과 별개)
                var card = CardButton(panel, StatName(kind), (i - 1) * 424, 10, 396, 536, canBuy, () => Confirm(kind, cost));
                if (kind == CharacterStat.MaxHp) RegisterTarget("shop_stat_max_hp", card);
                TextureIcon(card, icons[i + 1], 0, 102, 200, 200);
                Caption(card, StatName(kind), 0, -44, 360, 56, 36, bold: true);
                Caption(card, $"Lv. {level} / {cap}", 0, -108, 340, 54, 34);
                Caption(card, $"{cost:N0} 골드", 0, -172, 340, 56, 34, bold: true);
                string status = stock.StatSaleClosed ? (stock.purchasedStat == kind ? "구매 완료" : "상점당 1회 구매 완료") :
                    !stock.CanBuyStat ? $"상점당 {ShopStock.MaxStatPurchases}회 구매 완료" :
                    level >= cap ? "최대 레벨" :
                    !affordable ? "골드 부족" :
                    stock.oneStatPurchaseOnly ? "구매" : $"구매 ({ShopStock.MaxStatPurchases - stock.StatPurchaseCount}회 남음)";
                Caption(card, status, 0, -226, 360, 48, 26, bold: true);
            }
        }

        private void Confirm(ShopWeaponOffer item)
        {
            if (modal != Modal.Closed || !manager.CanUseShop(ticket, gameObject.scene)) return;
            offer = item;
            price = item.price;
            modal = Modal.Confirm;
            Draw();
            Signal(TutorialSignalKind.PurchaseRequested);
        }

        private void Confirm(CharacterStat kind, int cost)
        {
            if (modal != Modal.Closed || !manager.CanUseShop(ticket, gameObject.scene)) return;
            stat = kind;
            price = cost;
            modal = Modal.Confirm;
            Draw();
            Signal(TutorialSignalKind.StatPurchaseRequested);
        }

        private void DrawModal()
        {
            var dim = Box(viewport, "Shop modal blocker", 0, 0, 0, 0, new Color(0.055f, 0.04f, 0.042f, 0.84f));
            Stretch(dim, new Vector2(-1, -1), new Vector2(2, 2));
            if (modal == Modal.Equip)
            {
                DrawEquipment(viewport, catalog, manager.ShopLoadout, offer.skillId, SkillName(offer.skillId),
                    RunSkillData.StorageSlots, Draw, Equip, Dismiss);
                return;
            }

            var frame = Box(viewport, "Shop popup frame", 0, 0, 740, 406, Frame);
            var panel = Box(frame, "Shop popup", 0, 0, 716, 382, Paper);
            switch (modal)
            {
                case Modal.Confirm:
                    string item = offer == null ? StatName(stat) : SkillName(offer.skillId);
                    Caption(panel, $"{item} 구매", 0, 97, 645, 64, 42, bold: true);
                    Caption(panel, $"결제액 {price:N0} 골드", 0, 15, 620, 65, 35);
                    Control(panel, "취소", -128, -105, 220, 72, Dismiss);
                    RegisterTarget("shop_confirm", Control(panel, "확인", 128, -105, 220, 72, Approve));
                    CloseButton(viewport, "팝업 닫기", 789, -398, Dismiss);
                    break;
                case Modal.LevelUp:
                    Caption(panel, $"{StatName(stat)} 레벨 상승", 0, 82, 650, 70, 41, bold: true);
                    Caption(panel, $"Lv. {previousLevel} → {previousLevel + 1}", 0, 4, 550, 68, 39);
                    RegisterTarget("shop_confirm", Control(panel, "확인", 0, -108, 236, 72, Dismiss));
                    CloseButton(viewport, "팝업 닫기", 789, -398, Dismiss);
                    break;
                case Modal.Retry:
                    Caption(panel, "구매를 저장하지 못했습니다.", 0, 47, 650, 70, 38, bold: true);
                    Control(panel, "다시 저장", 0, -95, 270, 72, manager.Retry);
                    break;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                case Modal.TestGold:
                    DrawTestGoldEditor(panel);
                    break;
#endif
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void DrawTestGoldEditor(RectTransform panel)
        {
            Caption(panel, "보유 골드 설정", 0, 128, 620, 55, 42, bold: true);
            int maxGold = manager.MaxTestGold;
            Caption(panel, $"0–{maxGold:N0} 골드", 0, 75, 600, 44, 28);
            var field = Box(panel, "테스트 골드 입력", 0, 7, 336, 76, Card);
            var text = Label(field, null);
            text.fontSize = 38;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = field.GetComponent<Image>();
            input.textComponent = text;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 10;
            input.text = manager.CurrentRun.Gold.ToString(CultureInfo.InvariantCulture);
            var errorBox = Box(panel, "Gold input validation", 0, -50, 620, 45, Color.clear);
            errorBox.GetComponent<Image>().raycastTarget = false;
            var error = Label(errorBox, null);
            error.color = Accent;
            error.fontSize = 25;
            Control(panel, "취소", -128, -122, 220, 70, Dismiss);
            Control(panel, "적용", 128, -122, 220, 70, Apply);
            CloseButton(viewport, "팝업 닫기", 789, -398, Dismiss);

            void Apply()
            {
                if (modal != Modal.TestGold || !manager.CanUseShop(ticket, gameObject.scene)) return;
                if (!int.TryParse(input.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) ||
                    amount < 0 || amount > maxGold)
                {
                    error.text = $"0부터 {maxGold:N0} 사이의 정수를 입력하세요.";
                    return;
                }
                manager.TrySetTestShopGold(ticket, gameObject.scene, amount);
            }
        }
#endif

        private void Approve()
        {
            if (modal != Modal.Confirm || !manager.CanUseShop(ticket, gameObject.scene)) return;
            if (offer != null)
            {
                ResetEquipmentSelection();
                modal = Modal.Equip;
                Draw();
                Signal(TutorialSignalKind.PurchaseConfirmed);
            }
            else if (!manager.BuyShopStat(ticket, gameObject.scene, stat, price))
                HandleUncommittedPurchase();
            else
                Signal(TutorialSignalKind.PurchaseConfirmed);
        }

        private void Equip(int slot)
        {
            if (modal != Modal.Equip || offer == null || !manager.CanUseShop(ticket, gameObject.scene)) return;
            if (!manager.BuyShopWeapon(ticket, gameObject.scene, offer.skillId, price, slot))
                HandleUncommittedPurchase();
        }

        private void HandleUncommittedPurchase()
        {
            if (!manager.ShopPurchasePending) { Dismiss(); return; }
            modal = Modal.Retry;
            Draw();
        }

        private void Dismiss()
        {
            bool levelUpClosed = modal == Modal.LevelUp;
            offer = null;
            modal = Modal.Closed;
            Draw();
            if (levelUpClosed) Signal(TutorialSignalKind.PopupClosed);
        }

        private string SkillName(string id) =>
            catalog.startingLoadout.Catalog.TryGetSkill(id, out var skill) ? skill.DisplayName : id;

        private static string StatName(CharacterStat kind) => kind switch
        {
            CharacterStat.MaxHp => "최대 HP",
            CharacterStat.MaxStamina => "최대 스태미나",
            _ => "스태미나 회복"
        };

        private RectTransform CardButton(Transform parent, string name, float x, float y, float width, float height,
            bool enabled, Action click)
        {
            var box = Box(parent, name, x, y, width, height, enabled ? Card : Disabled);
            AddButton(box, enabled, click);
            return box;
        }

        private RectTransform Control(Transform parent, string text, float x, float y, float width, float height, Action click)
        {
            var box = Box(parent, text, x, y, width, height, Accent);
            var label = Label(box, text);
            label.fontSize = 36;
            label.fontStyle = FontStyle.Bold;
            AddButton(box, true, click);
            return box;
        }

        private void CloseButton(Transform parent, string name, float x, float y, Action close)
        {
            var box = Box(parent, name, x, y, 76, 76, Accent);
            if (catalog.exitButton != null)
            {
                var graphic = box.GetComponent<Image>();
                graphic.sprite = catalog.exitButton;
                graphic.color = Color.white;
                graphic.preserveAspect = true;
            }
            var label = Label(box, "×");
            label.fontSize = 58;
            label.fontStyle = FontStyle.Bold;
            label.color = Color.white;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            AddButton(box, true, close);
        }

        private static void AddButton(RectTransform box, bool enabled, Action click)
        {
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = box.GetComponent<Image>();
            button.interactable = enabled;
            if (enabled) button.onClick.AddListener(() => click());
        }

        private Text Caption(Transform parent, string text, float x, float y, float width, float height, int size, bool bold = false)
        {
            var box = Box(parent, "Caption", x, y, width, height, Color.clear);
            box.GetComponent<Image>().raycastTarget = false;
            var label = Label(box, text);
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = Ink;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        private void WeaponIcon(Transform parent, string skillId, float x, float y, float size, int scale)
        {
            var sprite = catalog.skillArt?.GetProjectileSpriteOrDefault(skillId);
            var icon = SpriteIcon(parent, sprite, x, y, size, size);
            if (icon != null) SnapWeaponIcon(icon, catalog, sprite, scale);
        }

        private RectTransform SpriteIcon(Transform parent, Sprite sprite, float x, float y, float width, float height)
        {
            if (sprite == null) return null;
            var icon = Box(parent, "Icon", x, y, width, height, Color.white).GetComponent<Image>();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon.rectTransform;
        }

        private static void TextureIcon(Transform parent, Texture texture, float x, float y, float width, float height)
        {
            if (texture == null) return;
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)icon.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            var image = icon.GetComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
