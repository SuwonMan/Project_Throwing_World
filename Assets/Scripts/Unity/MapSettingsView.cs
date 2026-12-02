using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 환경 설정 팝업입니다(2026-12-02 확정: 상태창처럼 지도 위 팝업으로 엽니다).
    /// 설정 항목 세부는 미정이라 지금은 제목과 닫기(X)만 그립니다. 항목이 정해지면 Body 아래에 추가합니다.
    /// </summary>
    public sealed class MapSettingsView : RewardCanvasView
    {
        // TEMP(U1): 설정 UI 세부(제목 문구·창 크기·항목)는 미정입니다. 상태창 창 모양(어두운 바탕·제목판·빨간 X)을 따릅니다.
        public const string TempTitle = "환경 설정";
        private static readonly Vector2 TempWindowSize = new Vector2(1000, 600);
        private static readonly Color TitleCard = new Color32(245, 227, 196, 255);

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
            view.Draw(onClose);
            view.fitted = true;
            view.ApplyFit();
            return view;
        }

        // 창과 바깥으로 나온 X(가로 +40, 세로 +45씩)가 Safe Area보다 크면 균일하게 줄입니다.
        // 창은 슬롯을 가득 채우므로, 열린 뒤 Safe Area가 바뀌면 자기 크기 변경 알림으로 다시 맞춥니다.
        private static Vector2 InteractiveSize => TempWindowSize + new Vector2(80f, 90f);
        private bool fitted;

        private void OnRectTransformDimensionsChange()
        {
            if (fitted) ApplyFit();
        }

        private void ApplyFit() =>
            transform.localScale = Vector3.one * StageMapPopupHost.FitScale(InteractiveSize, ((RectTransform)transform).rect.size);

        private void Draw(Action onClose)
        {
            float w = TempWindowSize.x, h = TempWindowSize.y;
            var panel = Box(transform, "Settings", 0, 0, w, h, Navy);
            var title = Box(panel, "Title", 0, h / 2f - 20f, 500, 110, TitleCard);
            var titleLabel = Label(title, TempTitle);
            titleLabel.fontSize = 44;
            titleLabel.fontStyle = FontStyle.Bold;
            Box(panel, "Body", 0, -40, w - 120, h - 240, new Color(1f, 1f, 1f, 0f)).GetComponent<UnityEngine.UI.Image>().raycastTarget = false;

            // 상태창과 같은 오른쪽 위 X입니다. 조회 전용이라 한 번에 지도로 돌아갑니다.
            var close = Tile(panel, "닫기", w / 2f - 25f, h / 2f - 20f, 130, 130, Red, () => onClose?.Invoke());
            var closeLabel = close.GetComponentInChildren<UnityEngine.UI.Text>();
            closeLabel.text = "X";
            closeLabel.color = Color.black;
            closeLabel.fontStyle = FontStyle.Bold;
            closeLabel.fontSize = 44;
        }
    }
}
