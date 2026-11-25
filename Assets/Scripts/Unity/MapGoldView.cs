using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    [RequireComponent(typeof(Text))]
    public sealed class MapGoldView : MonoBehaviour
    {
        private Text label;
        private Canvas canvas;
        private GameManager manager;

        private void Awake()
        {
            label = GetComponent<Text>();
            canvas = GetComponentInParent<Canvas>().rootCanvas;
        }

        private void OnEnable()
        {
            manager = GameManager.Instance;
            if (manager != null) manager.RunGoldChanged += Refresh;
            Refresh(manager != null ? manager.CurrentRun : null);
            ApplySafeArea();
        }

        // Scene activation runs OnEnable before GameManager receives sceneLoaded.
        private void Start() => Refresh(manager != null ? manager.CurrentRun : null);

        private void OnDisable() => Unsubscribe();
        private void OnDestroy() => Unsubscribe();

        private void Unsubscribe()
        {
            if (manager != null) manager.RunGoldChanged -= Refresh;
            manager = null;
        }

        private void Refresh(RunData run)
        {
            label.enabled = run != null && manager != null && manager.IsRunMap(gameObject.scene);
            if (label.enabled) label.text = $"골드 {run.Gold}";
        }

        private void OnRectTransformDimensionsChange() => ApplySafeArea();

        private void ApplySafeArea()
        {
            if (canvas == null || canvas.scaleFactor <= 0f) return;
            var safeArea = Screen.safeArea;
            var inset = new Vector2(safeArea.xMin, safeArea.yMax - Screen.height) / canvas.scaleFactor;
            label.rectTransform.anchoredPosition = new Vector2(24, -24) + inset;
        }
    }
}
