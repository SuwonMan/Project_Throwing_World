using System.Collections;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 계층 클리어 씬(RunIntermission·BuildRunIntermission)의 연출입니다(2026-12-04 사용자 결정).
    /// 클리어한 계층의 그림이 검은 화면에서 서서히 나타났다가 사라지고, 다시 검은 화면이 되면 안내 문구와 버튼(RunPrototypePanel)이 뜹니다.
    /// 그림이 없는 계층(3계층 이후는 미정)·패배·포기는 연출 없이 검은 화면에 바로 패널을 보입니다.
    /// 연출 중 화면을 누르면 건너뜁니다. 패널은 이 연출 동안 보이지 않고 눌러지지 않습니다.
    /// </summary>
    public sealed class RunClearBackdrop : MonoBehaviour
    {
        public const string PlainsPath = "StageMap/Clear_Next_Plains";
        public const string CanyonPath = "StageMap/Clear_Next_Canyon";

        // 초 단위 연출 시간입니다. 그림이 나타나고(FadeIn), 머물고(Hold), 사라지고(FadeOut), 검은 화면(Black) 뒤에 패널이 나타납니다(PanelFade).
        public const float FadeIn = 1.2f, Hold = 2.5f, FadeOut = 1.2f, Black = 0.4f, PanelFade = 0.5f;
        public const float TotalSeconds = FadeIn + Hold + FadeOut + Black + PanelFade;

        [SerializeField] private Image image;
        [SerializeField] private AspectRatioFitter fitter;

        /// <summary>1계층 클리어 후는 평원 모닥불, 2계층 클리어 후는 협곡 화산 전망입니다. 나머지는 그림이 없습니다(미정).</summary>
        public static string ImagePath(int clearedFloor) => clearedFloor switch
        {
            1 => PlainsPath,
            2 => CanyonPath,
            _ => null
        };

        /// <summary>
        /// 이 씬에 보여 줄 "클리어한 계층"입니다. 다음 계층 이동 확인과 성공 종료(해금 안내·최종 클리어)에서만 현재 계층이며,
        /// 패배·포기 같은 종료나 그 밖의 단계는 0(그림 없음)입니다.
        /// </summary>
        public static int ClearedFloor(RunPhase phase, RunOutcome outcome, int floor) =>
            phase == RunPhase.NextFloor || (phase == RunPhase.Ended && outcome == RunOutcome.Success) ? floor : 0;

        /// <summary>연출 시작 후 t초에서 그림의 불투명도입니다(0→1→머묾→0).</summary>
        public static float ImageAlpha(float t)
        {
            if (t < FadeIn) return Mathf.Clamp01(t / FadeIn);
            if (t < FadeIn + Hold) return 1f;
            return 1f - Mathf.Clamp01((t - FadeIn - Hold) / FadeOut);
        }

        /// <summary>연출 시작 후 t초에서 패널의 불투명도입니다. 그림이 사라지고 검은 화면이 된 뒤에야 나타납니다.</summary>
        public static float PanelAlpha(float t) => Mathf.Clamp01((t - (FadeIn + Hold + FadeOut + Black)) / PanelFade);

        private Coroutine playing;
        private CanvasGroup panelGroup;

        private void OnEnable()
        {
            if (playing != null) StopCoroutine(playing);
            playing = StartCoroutine(Play());
        }

        private void OnDisable()
        {
            if (playing == null) return;
            StopCoroutine(playing);
            playing = null;
            // 중간에 꺼져도 패널이 영영 숨겨지지 않게 합니다.
            ShowPanel(1f);
        }

        private IEnumerator Play()
        {
            var sprite = FindSprite();
            if (sprite == null)
            {
                image.enabled = false;
                ShowPanel(1f);
                playing = null;
                yield break;
            }

            image.sprite = sprite;
            image.enabled = true;
            fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
            Apply(0f);
            for (float t = 0f; t < TotalSeconds; t += Time.unscaledDeltaTime)
            {
                // 화면을 누르면 연출을 건너뜁니다. 연출이 시작된 프레임의 입력은 무시합니다.
                if (t > 0f && Pointer.current != null && Pointer.current.press.wasPressedThisFrame) break;
                Apply(t);
                yield return null;
            }
            Apply(TotalSeconds);
            image.enabled = false;
            playing = null;
        }

        private void Apply(float t)
        {
            var color = image.color;
            color.a = ImageAlpha(t);
            image.color = color;
            ShowPanel(PanelAlpha(t));
        }

        // 패널의 투명도와 클릭 가능 여부를 맞춥니다. 숨긴 동안은 포인터 입력도, 선택된 버튼의 Submit(키보드·패드)도 받지 않습니다(2026-12-07 리뷰 반영).
        private void ShowPanel(float alpha)
        {
            if (panelGroup == null)
            {
                var panel = RunPrototypePanel.Find(gameObject.scene);
                if (panel == null) return;
                panelGroup = panel.GetComponent<CanvasGroup>();
                if (panelGroup == null) panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            }
            panelGroup.alpha = alpha;
            panelGroup.blocksRaycasts = alpha >= 1f;
            // 나타나는 동안에는 버튼이 비활성 색으로 보이지 않도록 조금이라도 보이면 켭니다.
            panelGroup.interactable = alpha > 0f;
        }

        private static Sprite FindSprite()
        {
            var run = GameManager.Instance != null ? GameManager.Instance.CurrentRun : null;
            if (run == null || ImagePath(ClearedFloor(run.Phase, run.Outcome, run.Floor)) is not { } path) return null;
            var sprites = Resources.LoadAll<Sprite>(path);
            if (sprites.Length > 0) return sprites[0];
            Debug.LogWarning("계층 클리어 그림이 없습니다: Resources/" + path);
            return null;
        }
    }
}
