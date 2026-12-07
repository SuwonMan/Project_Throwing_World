using System.Globalization;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    [RequireComponent(typeof(Text))]
    public sealed class MapGoldView : MonoBehaviour
    {
        // 상점 골드 상자와 같은 색의 배경판과 동전 아이콘을 런타임에 붙입니다. 씬의 라벨 설정은 그대로 둡니다.
        // HUD 골드 글씨는 밝은 크림색, 테두리는 검은색입니다(2026-12-04 사용자 결정: 이전과 서로 바꿈).
        private static readonly Color HudTextColor = new Color32(255, 242, 211, 255);
        private static readonly Color HudOutlineColor = Color.black;
        // 40pt 글씨에 1px 테두리는 얇아 배경에 묻히므로 3px로 둡니다.
        private static readonly Vector2 HudOutlineDistance = new Vector2(3f, -3f);
        private static readonly Color PlateColor = new Color32(253, 221, 145, 235);
        private static readonly Vector2 Margin = new Vector2(24, -24);
        private static readonly Vector2 PlateSize = new Vector2(300, 64);
        private const float CoinSize = 40f;
        private const float TextLeft = 64f;

        private Text label;
        private Canvas canvas;
        private GameManager manager;
        private RectTransform plate;
        private Image background;
        private Image coin;

        private void Awake()
        {
            label = GetComponent<Text>();
            canvas = GetComponentInParent<Canvas>().rootCanvas;
            CreatePlate();
        }

        private void OnEnable()
        {
            manager = GameManager.Instance;
            if (manager != null) manager.RunGoldChanged += Refresh;
            Refresh(manager != null ? manager.CurrentRun : null);
            ApplySafeArea();
        }

        // Scene activation runs OnEnable before GameManager receives sceneLoaded.
        private void Start() => Refresh(manager != null ? manager.CurrentRun : null);

        // 배경판은 라벨의 형제라 라벨과 함께 꺼지거나 파괴되지 않습니다. 직접 숨기고 정리합니다.
        // 씬을 내리는 도중에도 안전하도록 활성 상태 대신 그래픽만 끕니다.
        private void OnDisable()
        {
            Unsubscribe();
            ShowPlate(false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (plate != null) Destroy(plate.gameObject);
            if (hudGroup != null) Destroy(hudGroup.gameObject);
        }

        private void Unsubscribe()
        {
            if (manager != null) manager.RunGoldChanged -= Refresh;
            manager = null;
        }

        private void Refresh(RunData run)
        {
            label.enabled = run != null && manager != null && manager.IsRunMap(gameObject.scene);
            // HUD 안에서는 동전 아이콘 옆에 금액만, 그 밖(단독 경로 등)에서는 기존처럼 "골드 N"으로 표시합니다.
            if (label.enabled) label.text = hudGroup != null ? FormatGold(run.Gold) : $"골드 {FormatGold(run.Gold)}";
            if (coin.sprite == null && manager != null && manager.ShopPresentation != null)
                coin.sprite = manager.ShopPresentation.coin;
            ShowPlate(label.enabled);
            if (hudGroup != null) LayoutHudGroup();
        }

        // 기획서 7.2.4 확정 UI안: 골드 그룹의 오른쪽 끝은 상태창 버튼 왼쪽 끝(1672)보다 32 왼쪽(1640)입니다.
        public static readonly Vector2 HudGoldRight = new Vector2(-280f, -60f);
        private const float HudCoinSize = 52f, HudCoinGap = 16f, HudGroupHeight = 52f;
        private const int HudFontSize = 40;
        private RectTransform hudGroup;
        public RectTransform HudGroup => hudGroup;

        /// <summary>
        /// 지도 상단 HUD의 우측 버튼 그룹 왼쪽으로 골드를 옮깁니다. 금액 오른쪽 끝을 고정하고 자릿수가 늘면 왼쪽으로 넓어집니다.
        /// 데이터 갱신(RunGoldChanged 구독)은 그대로이며, HUD 배경을 쓰므로 기존 배경판은 숨깁니다.
        /// </summary>
        public void PlaceInHud(RectTransform hudRoot)
        {
            if (hudRoot == null) throw new System.ArgumentNullException(nameof(hudRoot));
            if (hudGroup != null) return;
            hudGroup = new GameObject("GoldGroup", typeof(RectTransform)).GetComponent<RectTransform>();
            hudGroup.SetParent(hudRoot, false);
            hudGroup.gameObject.layer = hudRoot.gameObject.layer;
            hudGroup.anchorMin = hudGroup.anchorMax = new Vector2(1f, 1f);
            hudGroup.pivot = new Vector2(1f, 0.5f);
            hudGroup.anchoredPosition = HudGoldRight;

            var rect = label.rectTransform;
            rect.SetParent(hudGroup, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, HudGroupHeight);
            label.fontSize = HudFontSize;
            label.color = HudTextColor;
            var outline = label.GetComponent<Outline>();
            if (outline == null) outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = HudOutlineColor;
            outline.effectDistance = HudOutlineDistance;
            label.alignment = TextAnchor.MiddleRight;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            var coinRect = coin.rectTransform;
            coinRect.SetParent(hudGroup, false);
            coinRect.anchorMin = coinRect.anchorMax = coinRect.pivot = new Vector2(1f, 0.5f);
            coinRect.sizeDelta = new Vector2(HudCoinSize, HudCoinSize);
            plate.gameObject.SetActive(false);
            Refresh(manager != null ? manager.CurrentRun : null);
        }

        private void LayoutHudGroup()
        {
            float width = label.preferredWidth;
            coin.rectTransform.anchoredPosition = new Vector2(-(width + HudCoinGap), 0f);
            hudGroup.sizeDelta = new Vector2(width + HudCoinGap + HudCoinSize, HudGroupHeight);
        }

        /// <summary>실제 소지 골드를 천 단위 쉼표로 표시합니다. K·M 축약은 쓰지 않습니다(기획서 7.2.4).</summary>
        public static string FormatGold(int gold) => gold.ToString("#,0", CultureInfo.InvariantCulture);

        private void ShowPlate(bool visible)
        {
            if (background != null) background.enabled = visible;
            if (coin != null) coin.enabled = visible && coin.sprite != null;
        }

        // 배경판은 라벨 바로 뒤 형제로 두어 라벨보다 먼저 그려지게 합니다.
        private void CreatePlate()
        {
            plate = new GameObject("Run Gold Plate", typeof(RectTransform)).GetComponent<RectTransform>();
            plate.SetParent(label.rectTransform.parent, false);
            plate.SetSiblingIndex(label.rectTransform.GetSiblingIndex());
            plate.gameObject.layer = gameObject.layer;
            plate.anchorMin = plate.anchorMax = plate.pivot = new Vector2(0, 1);
            plate.sizeDelta = PlateSize;
            background = plate.gameObject.AddComponent<Image>();
            background.color = PlateColor;
            background.raycastTarget = false;

            var coinRect = new GameObject("Coin", typeof(RectTransform)).GetComponent<RectTransform>();
            coinRect.SetParent(plate, false);
            coinRect.gameObject.layer = gameObject.layer;
            coinRect.anchorMin = coinRect.anchorMax = coinRect.pivot = new Vector2(0, 0.5f);
            coinRect.anchoredPosition = new Vector2(14, 0);
            coinRect.sizeDelta = new Vector2(CoinSize, CoinSize);
            coin = coinRect.gameObject.AddComponent<Image>();
            coin.preserveAspect = true;
            coin.raycastTarget = false;

            var rect = label.rectTransform;
            rect.sizeDelta = new Vector2(PlateSize.x - TextLeft - 12, PlateSize.y);
            label.fontSize = Mathf.Max(label.fontSize, 36);
            label.fontStyle = FontStyle.Bold;
        }

        private void OnRectTransformDimensionsChange() => ApplySafeArea();

        private void ApplySafeArea()
        {
            // HUD 안에서는 공용 Safe Area 루트가 위치를 맡습니다.
            if (hudGroup != null || plate == null || canvas == null || canvas.scaleFactor <= 0f) return;
            var safeArea = Screen.safeArea;
            var inset = new Vector2(safeArea.xMin, safeArea.yMax - Screen.height) / canvas.scaleFactor;
            plate.anchoredPosition = Margin + inset;
            label.rectTransform.anchoredPosition = plate.anchoredPosition + new Vector2(TextLeft, 0);
        }
    }
}
