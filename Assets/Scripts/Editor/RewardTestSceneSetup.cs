using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    public static class RewardTestSceneSetup
    {
        private const string Path = RunTestSceneSetup.TestFolder + "RewardTestRoom.unity";

        // 메뉴 한 번으로 표를 변환하고 독립 테스트 씬을 열어 Play 모드에 들어갑니다.
        [MenuItem("Tools/Throwing World/Run Reward UI Test")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RewardCatalogImporter.Import();
            RunTestSceneSetup.EnsureTestFolder();
            if (!File.Exists(Path))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(17, 24, 39, 255);
                camera.orthographic = true;
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                var root = new GameObject("Reward test canvas", typeof(RectTransform), typeof(Canvas),
                    typeof(CanvasScaler), typeof(GraphicRaycaster));
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                root.AddComponent<RewardTestRoom>().catalog =
                    AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Data/RewardCatalog.asset");
                if (!EditorSceneManager.SaveScene(scene, Path)) throw new IOException("테스트 씬을 저장하지 못했습니다.");
            }
            else EditorSceneManager.OpenScene(Path);
            EditorApplication.isPlaying = true;
        }
    }
}
