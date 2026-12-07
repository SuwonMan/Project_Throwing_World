using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 일시정지 버튼과 일시정지 창(제목 "일시 정지", BGM·SFX 막대, 계속하기)을 만드는 공용 UI입니다.
    /// 전투(BattlePauseControl)와 상점·이벤트 화면(ScreenPauseButton)이 함께 쓰며, 멈춤 상태는 다루지 않습니다.
    /// </summary>
    public static class PausePopupUI
    {
        // TEMP: 제목 문구는 기획 확정 전 임시입니다.
        public const string PauseTitle = "일시 정지";
        public const string ButtonName = "PauseButton";
        private const string IconPath = "StageMap/Pause_Icon";
        private const float ButtonSize = 88f;
        private static readonly Vector2 ButtonCenter = new Vector2(-76f, -60f); // 지도 설정 버튼과 같은 오른쪽 위 자리
        private const int ButtonSortingOrder = 130;
        // 버튼 Canvas(130)보다 위에 그려 어두운 배경이 버튼까지 덮도록 한 칸 높입니다.
        private const int PopupSortingOrder = 131;

        // 버튼을 담을 Canvas(sortingOrder 130)를 만듭니다. area(전투 영역 등)가 있으면 그 아래에, 없으면 화면 전체 Overlay의
        // Safe Area 안에 둡니다.
        internal static GameObject CreateButtonRoot(Scene scene, string name, RectTransform area, out RectTransform buttonParent)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, scene);
            var rootRect = (RectTransform)root.transform;
            buttonParent = rootRect;
            if (area != null) rootRect.SetParent(area, false);
            else
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                AddScaler(root);
            }
            Stretch(rootRect);
            var canvas = root.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = ButtonSortingOrder;
            if (area == null)
            {
                buttonParent = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
                buttonParent.SetParent(rootRect, false);
                Stretch(buttonParent);
                buttonParent.gameObject.AddComponent<SafeAreaFitter>();
            }
            return root;
        }

        // 오른쪽 위 기준 중심 (-76, -60)에 88×88 일시정지 버튼을 둡니다(지도 환경 설정 버튼과 같은 자리).
        internal static Button AddPauseButton(RectTransform parent, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(ButtonName, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            rect.anchoredPosition = ButtonCenter;
            var image = go.GetComponent<Image>();
            var sprites = Resources.LoadAll<Sprite>(IconPath);
            if (sprites.Length > 0)
            {
                image.sprite = sprites[0];
                image.preserveAspect = true;
            }
            else
            {
                Debug.LogWarning("일시정지 아이콘이 없어 글자 버튼으로 표시합니다: Resources/" + IconPath);
                image.color = new Color32(56, 43, 53, 220);
                AddFallbackLabel(rect);
            }
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            return button;
        }

        /// <summary>일시정지 볼륨 창(제목 "일시 정지", BGM·SFX 막대, 계속하기)을 엽니다.</summary>
        internal static bool OpenPausePopup(StageMapPopupHost popups) =>
            popups.Open(slot => MapSettingsView.Show(slot, popups.Close, PauseTitle, popups.Close));

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void AddFallbackLabel(RectTransform parent)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = GameFont.Current != null ? GameFont.Current : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "II";
            text.fontSize = 44;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
        }

        // 팝업은 지도와 같은 팝업 틀(어두운 배경 0.3 + Safe Area 슬롯)을 1920×1080 기준 Overlay Canvas(131)에 둡니다.
        internal static StageMapPopupHost CreatePopupHost(Scene scene, string name, out GameObject root)
        {
            root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, scene);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PopupSortingOrder;
            AddScaler(root);
            var fixedUi = new GameObject("PauseUI", typeof(RectTransform)).GetComponent<RectTransform>();
            fixedUi.SetParent(root.transform, false);
            Stretch(fixedUi);
            return StageMapPopupHost.Create(fixedUi);
        }

        private static void AddScaler(GameObject root)
        {
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }
    }
}
