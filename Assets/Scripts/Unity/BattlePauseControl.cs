using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 런 전투의 일시정지 버튼과 팝업입니다(전투 일시정지 설계 문서).
    /// 일시정지는 Time.timeScale = 0과 BattleSessionInitializer.SetPaused(true)로 전투를 완전히 멈추고,
    /// 지도 환경 설정 창(BGM·SFX 막대)에 제목 "일시 정지"와 "계속하기"를 더해 띄웁니다. 계속하기·뒤로 가기로 재개합니다(X 없음).
    /// 전투 결과가 정해지면 버튼을 숨기고 더는 멈추지 않습니다. 앱이 백그라운드로 가면 진행 중일 때만 자동으로 멈춥니다.
    /// </summary>
    public sealed class BattlePauseControl : MonoBehaviour
    {
        public enum PauseState { Running, Paused, Ended }

        // TEMP: 제목 문구는 기획 확정 전 임시입니다.
        public const string PauseTitle = "일시 정지";
        public const string ButtonName = "PauseButton";
        private const string IconPath = "StageMap/Pause_Icon";
        private const float ButtonSize = 88f;
        private static readonly Vector2 ButtonCenter = new Vector2(-76f, -60f); // 지도 설정 버튼과 같은 오른쪽 위 자리
        private const int ButtonSortingOrder = 130;
        // 버튼 Canvas(130)보다 위에 그려 어두운 배경이 버튼까지 덮도록 한 칸 높입니다.
        private const int PopupSortingOrder = 131;

        private BattleSessionInitializer session;
        private GameObject buttonRoot;
        private GameObject popupRoot;
        private StageMapPopupHost popups;
        private float previousTimeScale = 1f;

        public PauseState State { get; private set; }

        /// <summary>초기화 오브젝트에 하나만 붙입니다. 다시 불리면 같은 것을 돌려주고, 멈춰 있었다면 풀고 진행 상태로 되돌립니다.</summary>
        internal static BattlePauseControl Attach(BattleSessionInitializer session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (session.TryGetComponent<BattlePauseControl>(out var existing))
            {
                existing.Restart();
                return existing;
            }
            var control = session.gameObject.AddComponent<BattlePauseControl>();
            control.session = session;
            control.Build();
            return control;
        }

        /// <summary>런 결과 콜백을 감싸, 결과가 받아들여지면(true) 일시정지를 끝냅니다.</summary>
        internal static Func<BattleResult, Action, bool> WrapResult(Func<BattleResult, Action, bool> accept,
            Func<BattlePauseControl> control)
        {
            if (accept == null) return null;
            return (result, retry) =>
            {
                bool accepted = accept(result, retry);
                if (accepted) control()?.MarkEnded();
                return accepted;
            };
        }

        public void Pause()
        {
            if (State != PauseState.Running) return;
            State = PauseState.Paused;
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            session.SetPaused(true);
            AudioVolume.Save(); // 앱이 이대로 종료돼도 볼륨이 남도록 일시정지에 들어갈 때 저장합니다.
            try
            {
                OpenPausePopup(popups);
            }
            catch
            {
                // 팝업을 못 만들면 닫을 방법이 없으므로 멈춘 채 두지 않고 바로 되돌립니다.
                Unfreeze();
                State = PauseState.Running;
                throw;
            }
        }

        // 계속하기·뒤로 가기는 팝업을 닫고, 닫힘(Closed)이 이 메서드를 부릅니다. 여러 번 불려도 한 번만 풉니다.
        public void Resume()
        {
            if (State != PauseState.Paused) return;
            Unfreeze();
            State = PauseState.Running;
            popups.Close();
        }

        public void MarkEnded()
        {
            if (State == PauseState.Ended) return;
            if (State == PauseState.Paused) Unfreeze();
            State = PauseState.Ended;
            popups.Close();
            if (buttonRoot != null) buttonRoot.SetActive(false);
        }

        private void Restart()
        {
            if (State == PauseState.Paused) Unfreeze();
            State = PauseState.Running;
            popups.Close();
            if (buttonRoot != null) buttonRoot.SetActive(true);
        }

        private void Unfreeze()
        {
            Time.timeScale = previousTimeScale;
            session.SetPaused(false);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            // 일시정지 창에서 막대를 움직인 뒤 홈으로 나가 앱이 종료돼도 볼륨이 남도록 상태와 관계없이 저장합니다.
            AudioVolume.Save();
            if (State == PauseState.Running) Pause();
        }

#if !UNITY_EDITOR
        // 일부 Android 기기는 홈 버튼에서 OnApplicationPause보다 포커스 해제가 먼저 옵니다.
        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            AudioVolume.Save();
            if (State == PauseState.Running) Pause();
        }
#endif

        private void OnDestroy()
        {
            // 멈춘 채 씬이 바뀌어도 다음 화면이 멈춰 있지 않게 합니다.
            if (State == PauseState.Paused) Time.timeScale = previousTimeScale;
            if (popups != null) popups.Closed -= Resume;
            if (buttonRoot != null) Destroy(buttonRoot);
            if (popupRoot != null) Destroy(popupRoot);
        }

        private void Build()
        {
            var scene = session.gameObject.scene;
            buttonRoot = CreateButtonRoot(scene, "Battle Pause Button", session.BattleUI != null ? session.BattleUI.BattleArea : null,
                out var buttonParent);
            AddPauseButton(buttonParent, Pause);
            popups = CreatePopupHost(scene, "Battle Pause Popup", out popupRoot);
            popups.Closed += Resume;
        }

        // 버튼을 담을 Canvas(sortingOrder 130)를 만듭니다. area(전투 영역 등)가 있으면 그 아래에, 없으면 화면 전체 Overlay의
        // Safe Area 안에 둡니다. 상점·이벤트 화면(ScreenPauseButton)도 같은 방식으로 씁니다.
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
