using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 화면 팝업(상태창·환경 설정)의 공통 틀입니다(기획서 7.2.6).
    /// 전체 화면 반투명 검은 배경이 지도·HUD 입력을 막고, 팝업 내용은 Safe Area 안 슬롯에 그립니다.
    /// 한 번에 하나만 열리며, 바깥을 눌러도 닫히지 않고, Android 뒤로 가기(Escape)는 팝업 닫기를 우선합니다.
    /// 지도 상태는 바꾸지 않습니다. 지도 쪽은 Opened/Closed로 입력을 멈추고 임시 선택을 지웁니다.
    /// </summary>
    public sealed class StageMapPopupHost : MonoBehaviour
    {
        public const string RootName = "PopupRoot";
        // 배경 불투명도 30%(2026-12-02 확정).
        public const float DimAlpha = 0.3f;

        private RectTransform slot;
        public RectTransform Slot => slot;
        public bool IsOpen { get; private set; }
        /// <summary>지도가 지금 팝업을 열 수 있는지(이동 요청·콘텐츠 진행 중이 아닌지) 알려 줍니다.</summary>
        public Func<bool> CanOpen;
        public event Action Opened;
        public event Action Closed;

        /// <summary>고정 UI 루트 맨 위에 팝업 틀을 만듭니다. 이미 있으면 그대로 돌려줍니다.</summary>
        public static StageMapPopupHost Create(RectTransform fixedUi)
        {
            if (fixedUi == null) throw new ArgumentNullException(nameof(fixedUi));
            var existing = fixedUi.Find(RootName);
            if (existing != null && existing.TryGetComponent<StageMapPopupHost>(out var found))
            {
                found.transform.SetAsLastSibling();
                return found;
            }

            var root = Stretch(MakeRect(RootName, fixedUi));
            root.SetAsLastSibling();
            var dim = Stretch(MakeRect("Dim", root)).gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, DimAlpha);
            dim.raycastTarget = true;
            var safeArea = Stretch(MakeRect("PopupSafeArea", root));
            safeArea.gameObject.AddComponent<SafeAreaFitter>();
            var host = root.gameObject.AddComponent<StageMapPopupHost>();
            host.slot = Stretch(MakeRect("Popup", safeArea));
            root.gameObject.SetActive(false);
            return host;
        }

        /// <summary>팝업을 엽니다. 이미 열려 있거나 지도가 허락하지 않으면 열지 않고 false를 돌려줍니다.</summary>
        public bool Open(Action<RectTransform> build)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            if (IsOpen || (CanOpen != null && !CanOpen())) return false;
            IsOpen = true;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            try
            {
                build(slot);
            }
            catch
            {
                // 내용을 만들다 실패하면 배경·부분 UI·열린 상태를 남기지 않습니다(지도 입력이 잠긴 채 남지 않게).
                IsOpen = false;
                ClearSlot();
                gameObject.SetActive(false);
                throw;
            }
            Opened?.Invoke();
            return true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ClearSlot();
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void ClearSlot()
        {
            for (int i = slot.childCount - 1; i >= 0; i--) Release(slot.GetChild(i).gameObject);
        }

        /// <summary>뒤로 가기 처리입니다. 열린 팝업이 있으면 닫고 true를 돌려줍니다.</summary>
        public bool HandleBack()
        {
            if (!IsOpen) return false;
            Close();
            return true;
        }

        // Input System은 Android 뒤로 가기를 Escape 키로 전달합니다. 팝업이 열려 있을 때만 활성 상태라 이때만 확인합니다.
        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) HandleBack();
        }

        /// <summary>팝업 디자인 크기가 Safe Area를 넘을 때만 균일하게 줄이는 배율입니다(장착 창 1750×900 등).</summary>
        public static float FitScale(Vector2 design, Vector2 available)
        {
            if (design.x <= 0f || design.y <= 0f) return 1f;
            return Mathf.Min(1f, available.x / design.x, available.y / design.y);
        }

        // Play 중 Destroy는 프레임 끝에 일어나므로, 먼저 끄고 슬롯에서 떼어 같은 프레임에 다시 열어도 남지 않게 합니다.
        private static void Release(GameObject target)
        {
            target.SetActive(false);
            target.transform.SetParent(null, false);
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        private static RectTransform Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
