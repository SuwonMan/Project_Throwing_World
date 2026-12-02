using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 환경 설정 팝업입니다(2026-12-02 확정: 상태창처럼 지도 위 팝업으로 엽니다).
    /// 설정 항목 세부는 미정이라 지금은 제목과 닫기(X)만 그립니다. 항목이 정해지면 Body 아래에 추가합니다.
    /// 창 그림(바탕·제목판·X)은 상태창과 같은 보상 카탈로그 그림을 쓰고, 없으면 단색으로 그립니다.
    /// </summary>
    public sealed class MapSettingsView : RewardCanvasView
    {
        // TEMP(U1): 설정 항목과 제목 문구는 미정입니다. 창 크기 1000×600은 확정(2026-12-02)입니다.
        public const string TempTitle = "환경 설정";
        private static readonly Vector2 TempWindowSize = new Vector2(1000, 600);
        private static readonly Color TitleCard = new Color32(245, 227, 196, 255);
        // 상태창 바탕(1750×900) 모서리 장식 폭입니다. 9분할로 모서리는 상태창과 같은 크기로 두고 가운데만 줄입니다.
        private const float PanelCorner = 110f;
        private const string CatalogPath = "RewardCatalog";
        private Sprite slicedPanel;

        /// <summary>팝업 슬롯에 환경 설정 창을 그립니다. X는 한 번에 팝업을 닫습니다.</summary>
        public static MapSettingsView Show(RectTransform slot, Action onClose)
        {
            if (slot == null) throw new ArgumentNullException(nameof(slot));
            var go = new GameObject("Map Settings", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(slot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var view = go.AddComponent<MapSettingsView>();
            view.Draw(onClose, LoadCatalog());
            view.fitted = true;
            view.ApplyFit();
            return view;
        }

        // 창과 바깥으로 나온 부분이 Safe Area보다 크면 균일하게 줄입니다. 가로는 X가 양쪽 40씩,
        // 세로는 제목판(중심 h/2-10, 높이 133)이 위로 56.5 나오므로 위아래 대칭으로 +113입니다(1080×713).
        // 창은 슬롯을 가득 채우므로, 열린 뒤 Safe Area가 바뀌면 자기 크기 변경 알림으로 다시 맞춥니다.
        private static Vector2 InteractiveSize => TempWindowSize + new Vector2(80f, 113f);
        private bool fitted;

        private void OnRectTransformDimensionsChange()
        {
            if (fitted) ApplyFit();
        }

        private void ApplyFit() =>
            transform.localScale = Vector3.one * StageMapPopupHost.FitScale(InteractiveSize, ((RectTransform)transform).rect.size);

        // 상태창과 같은 카탈로그입니다. 런 중이면 GameManager가 쓰는 것을, 아니면 Resources의 기본 카탈로그를 읽습니다.
        private static RewardCatalog LoadCatalog()
        {
            var manager = GameManager.Instance;
            if (manager != null && manager.ShopPresentation != null) return manager.ShopPresentation;
            return Resources.Load<RewardCatalog>(CatalogPath);
        }

        private void OnDestroy()
        {
            if (slicedPanel == null) return;
            // 팝업 틀(StageMapPopupHost.Release)과 같이 Play 중에만 Destroy, 아니면 바로 지웁니다.
            if (Application.isPlaying) Destroy(slicedPanel);
            else DestroyImmediate(slicedPanel);
        }

        private void Draw(Action onClose, RewardCatalog catalog)
        {
            float w = TempWindowSize.x, h = TempWindowSize.y;
            var art = catalog != null ? catalog.equipmentArt : null;
            var panel = Box(transform, "Settings", 0, 0, w, h, Navy);
            if (art != null && art.windowPanel != null)
            {
                var source = art.windowPanel;
                slicedPanel = Sprite.Create(source.texture, source.rect, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0,
                    SpriteMeshType.FullRect, Vector4.one * PanelCorner);
                slicedPanel.name = source.name + " (Sliced)";
                var image = panel.GetComponent<UnityEngine.UI.Image>();
                image.sprite = slicedPanel;
                image.type = UnityEngine.UI.Image.Type.Sliced;
                image.color = Color.white;
            }
            else Debug.LogWarning("상태창 창 그림이 없어 단색 설정 창으로 표시합니다.");

            // 제목판은 상태창과 같은 크기(600×133)로 창 위쪽 가장자리에 겹칩니다.
            var title = Box(panel, "Title", 0, h / 2f - 10f, 600, 133, TitleCard);
            Skin(title, art != null ? art.windowTitle : null);
            var titleLabel = Label(title, TempTitle);
            titleLabel.fontSize = 34;
            titleLabel.resizeTextForBestFit = true;
            titleLabel.resizeTextMinSize = 18;
            titleLabel.resizeTextMaxSize = 34;
            titleLabel.rectTransform.offsetMin = new Vector2(70, 28);
            titleLabel.rectTransform.offsetMax = new Vector2(-70, -28);
            Box(panel, "Body", 0, -40, w - 120, h - 240, new Color(1f, 1f, 1f, 0f)).GetComponent<UnityEngine.UI.Image>().raycastTarget = false;

            // 상태창과 같은 오른쪽 위 X입니다. 조회 전용이라 한 번에 지도로 돌아갑니다.
            var close = Tile(panel, "닫기", w / 2f - 25f, h / 2f - 30f, 130, 130, Red, () => onClose?.Invoke());
            Skin((RectTransform)close.transform, catalog != null ? catalog.exitButton : null);
            var closeLabel = close.GetComponentInChildren<UnityEngine.UI.Text>();
            closeLabel.text = "X";
            closeLabel.color = Color.black;
            closeLabel.fontStyle = FontStyle.Bold;
            closeLabel.fontSize = 44;
            closeLabel.rectTransform.anchoredPosition = new Vector2(0f, 4f);
        }

        // 그림이 있으면 흰색으로 입히고, 없으면 만들 때의 단색을 그대로 둡니다(상태창과 같은 방식).
        private static void Skin(RectTransform rect, Sprite sprite)
        {
            if (sprite == null) return;
            var image = rect.GetComponent<UnityEngine.UI.Image>();
            image.sprite = sprite;
            image.color = Color.white;
        }
    }
}
