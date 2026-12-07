#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    internal sealed class RunBattleTestControls : RewardCanvasView
    {
        internal static GameObject Show(Scene scene, RectTransform battleArea, Action defeatMonster)
        {
            var root = new GameObject("Run Battle Test Controls", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetParent(battleArea, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var canvas = root.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 120;
            var controls = root.AddComponent<RunBattleTestControls>();
            controls.PlaceButton(defeatMonster);
            return root;
        }

        private void PlaceButton(Action defeatMonster)
        {
            var button = Tile(transform, "몬스터 즉시 처치", 0, 0, 300, 68, Navy, defeatMonster);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-144f, -32f); // 오른쪽 위 일시정지 버튼(88, 중심 x -76) 왼쪽에 둡니다.
        }
    }
}
#endif
