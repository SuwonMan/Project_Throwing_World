using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>부모가 화면 전체인 RectTransform을 Safe Area에 맞춥니다. 중첩해서 붙이지 않습니다.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private Rect seenArea;
        private Vector2Int seenScreen;

        private void OnEnable() => Refresh();

        private void Update()
        {
            if (Screen.safeArea != seenArea || Screen.width != seenScreen.x || Screen.height != seenScreen.y)
                Refresh();
        }

        private void Refresh()
        {
            seenArea = Screen.safeArea;
            seenScreen = new Vector2Int(Screen.width, Screen.height);
            Apply(seenArea, seenScreen);
        }

        public void Apply(Rect safeArea, Vector2 screen)
        {
            if (screen.x <= 0 || screen.y <= 0) return;
            var rect = (RectTransform)transform;
            rect.anchorMin = new Vector2(safeArea.xMin / screen.x, safeArea.yMin / screen.y);
            rect.anchorMax = new Vector2(safeArea.xMax / screen.x, safeArea.yMax / screen.y);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
