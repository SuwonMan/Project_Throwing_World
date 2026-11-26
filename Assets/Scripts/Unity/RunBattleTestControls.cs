#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    internal sealed class RunBattleTestControls : RewardCanvasView
    {
        internal static GameObject Show(Scene scene, Action defeatMonster)
        {
            var root = new GameObject("Run Battle Test Controls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, scene);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var controls = root.AddComponent<RunBattleTestControls>();
            controls.PlaceButton(defeatMonster);
            return root;
        }

        private void PlaceButton(Action defeatMonster)
        {
            var button = Tile(transform, "몬스터 즉시 처치", 0, 0, 300, 68, Navy, defeatMonster);
            var rect = (RectTransform)button.transform;
            Rect safeArea = Screen.safeArea;
            var corner = safeArea.width > 0 && safeArea.height > 0
                ? new Vector2(safeArea.xMax / Screen.width, safeArea.yMax / Screen.height) : Vector2.one;
            rect.anchorMin = rect.anchorMax = corner;
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-32f, -32f);
        }
    }
}
#endif
