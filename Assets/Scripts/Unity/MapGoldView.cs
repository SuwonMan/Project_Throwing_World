using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    [RequireComponent(typeof(Text))]
    public sealed class MapGoldView : MonoBehaviour
    {
        // 상점 골드 상자와 같은 색의 배경판과 동전 아이콘을 런타임에 붙입니다. 씬의 라벨 설정은 그대로 둡니다.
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
        }

        private void Unsubscribe()
        {
            if (manager != null) manager.RunGoldChanged -= Refresh;
            manager = null;
        }

        private void Refresh(RunData run)
        {
            label.enabled = run != null && manager != null && manager.IsRunMap(gameObject.scene);
            if (label.enabled) label.text = $"골드 {run.Gold}";
            if (coin.sprite == null && manager != null && manager.ShopPresentation != null)
                coin.sprite = manager.ShopPresentation.coin;
            ShowPlate(label.enabled);
        }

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
            if (plate == null || canvas == null || canvas.scaleFactor <= 0f) return;
            var safeArea = Screen.safeArea;
            var inset = new Vector2(safeArea.xMin, safeArea.yMax - Screen.height) / canvas.scaleFactor;
            plate.anchoredPosition = Margin + inset;
            label.rectTransform.anchoredPosition = plate.anchoredPosition + new Vector2(TextLeft, 0);
        }
    }
}
