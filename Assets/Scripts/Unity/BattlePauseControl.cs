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
    /// 지도 환경 설정 창(BGM·SFX 막대)에 제목 "일시 정지"와 "계속하기"를 더해 띄웁니다. X·계속하기·뒤로 가기 모두 재개합니다.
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
                popups.Open(slot => MapSettingsView.Show(slot, popups.Close, PauseTitle, popups.Close));
            }
            catch
            {
                // 팝업을 못 만들면 닫을 방법이 없으므로 멈춘 채 두지 않고 바로 되돌립니다.
                Unfreeze();
                State = PauseState.Running;
                throw;
            }
        }

        // X·계속하기·뒤로 가기는 모두 팝업을 닫고, 닫힘(Closed)이 이 메서드를 부릅니다. 여러 번 불려도 한 번만 풉니다.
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
            BuildButton(scene);
            BuildPopupHost(scene);
        }

        // 전투 영역(Safe Area 안 전투 화면) 오른쪽 위에 88×88 버튼을 둡니다.
        private void BuildButton(Scene scene)
        {
            var area = session.BattleUI != null ? session.BattleUI.BattleArea : null;
            buttonRoot = new GameObject("Battle Pause Button", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(buttonRoot, scene);
            var rootRect = (RectTransform)buttonRoot.transform;
            if (area != null) rootRect.SetParent(area, false);
            else
            {
                // 전투 UI가 없는 구성(테스트용 씬 등)에서는 화면 전체 Overlay로 그립니다.
                buttonRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                AddScaler(buttonRoot);
            }
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            var canvas = buttonRoot.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = ButtonSortingOrder;

            var go = new GameObject(ButtonName, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(rootRect, false);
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
            button.onClick.AddListener(Pause);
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

        // 팝업은 지도와 같은 팝업 틀(어두운 배경 0.3 + Safe Area 슬롯)을 1920×1080 기준 Overlay Canvas에 둡니다.
        private void BuildPopupHost(Scene scene)
        {
            popupRoot = new GameObject("Battle Pause Popup", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(popupRoot, scene);
            var canvas = popupRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PopupSortingOrder;
            AddScaler(popupRoot);
            var fixedUi = new GameObject("PauseUI", typeof(RectTransform)).GetComponent<RectTransform>();
            fixedUi.SetParent(popupRoot.transform, false);
            fixedUi.anchorMin = Vector2.zero;
            fixedUi.anchorMax = Vector2.one;
            fixedUi.offsetMin = fixedUi.offsetMax = Vector2.zero;
            popups = StageMapPopupHost.Create(fixedUi);
            popups.Closed += Resume;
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
