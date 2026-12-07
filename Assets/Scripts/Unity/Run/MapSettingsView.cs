using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 환경 설정 팝업입니다(2026-12-02 확정: 상태창처럼 지도 위 팝업으로 엽니다).
    /// 본문에는 BGM·SFX 볼륨 막대가 있습니다(전투 일시정지 설계 문서). 전투 일시정지 창도 같은 창을 쓰며,
    /// 그때는 제목이 바뀌고 구분선과 "계속하기" 버튼이 더해지며 X는 없습니다. 다른 설정 항목이 정해지면 Body 아래에 추가합니다.
    /// 창 그림(바탕·제목판·X)은 상태창과 같은 보상 카탈로그 그림을 쓰고, 없으면 단색으로 그립니다.
    /// </summary>
    public sealed class MapSettingsView : RewardCanvasView
    {
        // TEMP(U1): 설정 항목과 제목 문구는 미정입니다. 창 크기 1000×600은 확정(2026-12-02)입니다.
        public const string TempTitle = "환경 설정";
        private static readonly Vector2 TempWindowSize = new Vector2(1000, 600);
        private static readonly Color TitleCard = new Color32(245, 227, 196, 255);
        // 정보 패널 그림이 없을 때의 밝은 양피지색(장착 창 Card와 같은 색)입니다.
        private static readonly Color VolumePanelFallback = new Color32(245, 227, 196, 255);
        // 상태창 바탕(1750×900) 모서리 장식 폭입니다. 9분할로 모서리는 상태창과 같은 크기로 두고 가운데만 줄입니다.
        private const float PanelCorner = 110f;
        private const string CatalogPath = "RewardCatalog";
        private Sprite slicedPanel;

        /// <summary>팝업 슬롯에 환경 설정 창을 그립니다. X는 한 번에 팝업을 닫습니다.
        /// onContinue가 있으면 구분선과 "계속하기" 버튼을 더합니다(전투 일시정지 창).
        /// onTutorial이 있으면 막대 아래에 금색 "튜토리얼" 버튼을 더합니다(메인 화면 설정 창).</summary>
        public static MapSettingsView Show(RectTransform slot, Action onClose, string title = TempTitle, Action onContinue = null,
            Action onTutorial = null)
        {
            if (slot == null) throw new ArgumentNullException(nameof(slot));
            var go = new GameObject("Map Settings", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(slot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var view = go.AddComponent<MapSettingsView>();
            view.Draw(onClose, LoadCatalog(), title, onContinue, onTutorial);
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
            AudioVolume.Save(); // 막대로 바꾼 볼륨은 창이 닫힐 때 기기에 저장합니다.
            if (slicedPanel == null) return;
            // 팝업 틀(StageMapPopupHost.Release)과 같이 Play 중에만 Destroy, 아니면 바로 지웁니다.
            if (Application.isPlaying) Destroy(slicedPanel);
            else DestroyImmediate(slicedPanel);
        }

        private void Draw(Action onClose, RewardCatalog catalog, string titleText, Action onContinue, Action onTutorial)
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
            var titleLabel = Label(title, titleText);
            titleLabel.fontSize = 34;
            titleLabel.resizeTextForBestFit = true;
            titleLabel.resizeTextMinSize = 18;
            titleLabel.resizeTextMaxSize = 34;
            titleLabel.rectTransform.offsetMin = new Vector2(70, 28);
            titleLabel.rectTransform.offsetMax = new Vector2(-70, -28);
            var body = Box(panel, "Body", 0, -40, w - 120, h - 240, new Color(1f, 1f, 1f, 0f));
            body.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            // 본문 880×360: 막대 두 줄을 장착 창 무기 스탯 패널 그림(infoPanel) 위에 올려 글씨·막대·숫자가 잘 보이게 합니다
            // (2026-12-03 사용자 결정). 패널 중심 y 50·높이 200, 계속하기가 있으면 구분선(y -70)과 버튼(y -130)을 둡니다.
            var volumePanel = Box(body, "VolumePanel", 0, 50, w - 120, 200, VolumePanelFallback);
            volumePanel.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            SkinSliced(volumePanel, art != null ? art.infoPanel : null);
            VolumeSettingsRows.Create(volumePanel);
            if (onContinue != null)
            {
                Box(body, "Divider", 0, -70, 760, 4, Navy).GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
                var continueButton = Tile(body, "계속하기", 0, -130, 320, 84, Gold, onContinue);
                SkinButtonPanel((RectTransform)continueButton.transform, GoldPanelPath);
            }

            // 튜토리얼 버튼은 "계속하기"와 같은 자리·크기의 금색 판입니다. 계속하기가 있는 창에서는 두지 않습니다.
            if (onTutorial != null && onContinue == null)
            {
                var tutorialButton = Tile(body, "튜토리얼", 0, -130, 320, 84, Gold, onTutorial);
                SkinButtonPanel((RectTransform)tutorialButton.transform, GoldPanelPath);
            }

            // 일시정지 창(계속하기가 있는 창)에는 X를 두지 않습니다(2026-12-03 사용자 결정). 뒤로 가기는 그대로 닫습니다.
            if (onContinue != null) return;

            // 상태창과 같은 오른쪽 위 X입니다. 조회 전용이라 한 번에 지도로 돌아갑니다.
            var close = Tile(panel, "닫기", w / 2f - 25f, h / 2f - 30f, 130, 130, Red, () => onClose?.Invoke());
            Skin((RectTransform)close.transform, catalog != null ? catalog.closeButton : null);
            var closeLabel = close.GetComponentInChildren<UnityEngine.UI.Text>();
            closeLabel.text = "X";
            closeLabel.color = Color.black;
            closeLabel.fontStyle = FontStyle.Bold;
            closeLabel.fontSize = 44;
            closeLabel.rectTransform.anchoredPosition = new Vector2(0f, 4f);
        }

        // 장착 창 정보 패널과 같은 방식으로 9분할하고, 원본 테두리가 칸보다 커 보이지 않게 비율을 맞춥니다.
        private static void SkinSliced(RectTransform rect, Sprite sprite)
        {
            if (sprite == null) return;
            Skin(rect, sprite);
            var image = rect.GetComponent<UnityEngine.UI.Image>();
            image.type = UnityEngine.UI.Image.Type.Sliced;
            var size = rect.sizeDelta;
            image.pixelsPerUnitMultiplier = Mathf.Max(sprite.rect.width / size.x, sprite.rect.height / size.y);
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
