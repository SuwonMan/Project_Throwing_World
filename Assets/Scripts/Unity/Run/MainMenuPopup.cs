using System;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>메인 화면의 확인(버튼 2개)과 안내·오류(버튼 1개) 팝업입니다.</summary>
    public sealed class MainMenuPopup : MonoBehaviour
    {
        [SerializeField] private Text body;
        [SerializeField] private Button leftButton;
        [SerializeField] private Button rightButton;
        [SerializeField] private Text leftLabel;
        [SerializeField] private Text rightLabel;

        private Action leftAction;
        private Action rightAction;
        private Vector2 rightPosition;
        private bool initialized;

        public bool IsOpen => gameObject.activeSelf;
        public bool HasCancel { get; private set; }

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            rightPosition = ((RectTransform)rightButton.transform).anchoredPosition;
            leftButton.onClick.AddListener(() => Press(leftAction));
            rightButton.onClick.AddListener(() => Press(rightAction));
        }

        public void ShowConfirm(string message, Action onConfirm) =>
            Show(message, "취소", null, "확인", onConfirm, true);

        // 버튼이 하나인 팝업은 오른쪽 버튼판을 가운데에 놓고 씁니다.
        public void ShowNotice(string message, string label, Action onClick) =>
            Show(message, null, null, label, onClick, false);

        private void Show(string message, string left, Action onLeft, string right, Action onRight, bool twoButtons)
        {
            Initialize();
            body.text = message;
            HasCancel = twoButtons;
            leftButton.gameObject.SetActive(twoButtons);
            leftLabel.text = left;
            rightLabel.text = right;
            leftAction = onLeft;
            rightAction = onRight;
            ((RectTransform)rightButton.transform).anchoredPosition =
                twoButtons ? rightPosition : new Vector2(0f, rightPosition.y);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        // 뒤로가기용입니다. 취소가 없는 팝업은 닫지 않습니다.
        public void Cancel()
        {
            if (IsOpen && HasCancel) Press(leftAction);
        }

        public void Close()
        {
            leftAction = rightAction = null;
            HasCancel = false;
            gameObject.SetActive(false);
        }

        // 동작이 같은 팝업을 다시 열 수 있으므로 먼저 닫고 실행합니다.
        private void Press(Action action)
        {
            if (!IsOpen) return;
            Close();
            action?.Invoke();
        }
    }
}
