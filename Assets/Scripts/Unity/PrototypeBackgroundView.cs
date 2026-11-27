using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    internal static class PrototypeBackgroundView
    {
        internal static void ShowInBattle(Scene scene, int floor)
        {
            Camera camera = null;
            SpriteRenderer oldGround = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.CompareTag("MainCamera")) root.TryGetComponent(out camera);
                if (root.name == "BattleGround") root.TryGetComponent(out oldGround);
            }
            if (camera == null || oldGround == null) return;

            var layers = PrototypeBackgroundCatalog.LoadForFloor(floor, out bool showFloor);
            if (layers == null) return;

            var rootCanvas = new GameObject("Battle Background", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(rootCanvas, scene);
            var canvas = rootCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.WorldToViewportPoint(oldGround.transform.position).z + 1f;
            canvas.sortingLayerID = oldGround.sortingLayerID;
            canvas.sortingOrder = oldGround.sortingOrder;
            AddLayers(canvas.transform, layers, showFloor);
            oldGround.enabled = false;
        }

        internal static void AddLayers(Transform parent, PrototypeBackgroundCatalog.Layers layers, bool showFloor)
        {
            AddLayer(parent, "Background Panel", layers.Panel);
            if (showFloor) AddLayer(parent, "Background Floor", layers.Floor);
        }

        private static void AddLayer(Transform parent, string name, Texture2D texture)
        {
            var layer = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
            var rect = (RectTransform)layer.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = layer.GetComponent<UnityEngine.UI.RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }
    }
}
