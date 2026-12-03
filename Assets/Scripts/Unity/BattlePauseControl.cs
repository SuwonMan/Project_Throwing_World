using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 런 전투의 일시정지 상태(진행·멈춤·끝)를 관리합니다(전투 일시정지 설계 문서). 버튼·팝업 생성은 PausePopupUI가 맡습니다.
    /// 일시정지는 Time.timeScale = 0, BattleSessionInitializer.SetPaused(true), AudioListener.pause(BGM 제외)로 전투를 완전히 멈추고,
    /// 지도 환경 설정 창(BGM·SFX 막대)에 제목 "일시 정지"와 "계속하기"를 더해 띄웁니다. 계속하기·뒤로 가기로 재개합니다(X 없음).
    /// 전투 결과가 정해지면 버튼을 숨기고 더는 멈추지 않습니다. 앱이 백그라운드로 가면 진행 중일 때만 자동으로 멈춥니다.
    /// </summary>
    public sealed class BattlePauseControl : MonoBehaviour
    {
        public enum PauseState { Running, Paused, Ended }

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
            // 이미 나고 있던 효과음까지 멈춥니다. BGM 소스만 ignoreListenerPause로 계속 들립니다.
            AudioListener.pause = true;
            AudioVolume.Save(); // 앱이 이대로 종료돼도 볼륨이 남도록 일시정지에 들어갈 때 저장합니다.
            try
            {
                PausePopupUI.OpenPausePopup(popups);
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
            AudioListener.pause = false;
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
            if (State == PauseState.Paused)
            {
                Time.timeScale = previousTimeScale;
                AudioListener.pause = false;
            }
            if (popups != null) popups.Closed -= Resume;
            if (buttonRoot != null) Destroy(buttonRoot);
            if (popupRoot != null) Destroy(popupRoot);
        }

        private void Build()
        {
            var scene = session.gameObject.scene;
            buttonRoot = PausePopupUI.CreateButtonRoot(scene, "Battle Pause Button", session.BattleUI != null ? session.BattleUI.BattleArea : null,
                out var buttonParent);
            PausePopupUI.AddPauseButton(buttonParent, Pause);
            popups = PausePopupUI.CreatePopupHost(scene, "Battle Pause Popup", out popupRoot);
            popups.Closed += Resume;
        }
    }
}
