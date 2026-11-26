using System.IO;
using System;
using System.Linq;
using FilePath = System.IO.Path;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    public static class RewardTestSceneSetup
    {
        private const string Path = RunTestSceneSetup.TestFolder + "RewardTestRoom.unity";

        [InitializeOnLoadMethod]
        private static void RegisterBattleLauncher()
        {
            RewardTestRoom.LaunchBattle = (run, catalog) =>
            {
                const string battlePath = "Assets/Scenes/Battle.unity";
                void InitializeBattle(Scene scene, LoadSceneMode mode)
                {
                    if (scene.path != battlePath) return;
                    SceneManager.sceneLoaded -= InitializeBattle;
                    var battle = scene.GetRootGameObjects()
                        .Select(root => root.GetComponentInChildren<BattleSessionInitializer>())
                        .FirstOrDefault(component => component != null);
                    if (battle == null) throw new InvalidOperationException("Battle scene is missing BattleSessionInitializer.");
                    battle.InitializePreview(run, catalog);
                }
                SceneManager.sceneLoaded += InitializeBattle;
                try
                {
                    EditorSceneManager.LoadSceneAsyncInPlayMode(battlePath, new LoadSceneParameters(LoadSceneMode.Single));
                }
                catch
                {
                    SceneManager.sceneLoaded -= InitializeBattle;
                    throw;
                }
            };
        }

        // 최초 실행 때 PNG 원본을 프로젝트에 복사합니다. 이후에는 프로젝트 안의 파일을 재사용합니다.
        private static bool ImportArtwork(RewardCatalog catalog)
        {
            const string directory = "Assets/Art/RewardUI";
            string[] names = { "Reward_Banner", "Reward_Panel_2", "coin", "Exit_Button" };
            string source = FilePath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "구현", "UI");
            bool Available(string name) => File.Exists($"{directory}/{name}.png") || File.Exists(FilePath.Combine(source, name + ".png"));
            if (!names.All(Available))
            {
                source = EditorUtility.OpenFolderPanel("보상 UI PNG 네 개가 있는 폴더 선택", source, "");
                if (string.IsNullOrEmpty(source)) return false;
                if (!names.All(Available))
                {
                    EditorUtility.DisplayDialog("보상 UI", "필요한 PNG: " + string.Join(", ", names), "확인");
                    return false;
                }
            }
            Directory.CreateDirectory(directory);
            Sprite Load(string name)
            {
                string asset = $"{directory}/{name}.png";
                if (!File.Exists(asset)) File.Copy(FilePath.Combine(source, name + ".png"), asset);
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(asset);
                if (importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Single || importer.filterMode != FilterMode.Point ||
                    importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.filterMode = FilterMode.Point;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Sprite>(asset);
            }
            catalog.rewardBanner = Load(names[0]);
            catalog.rewardCard = Load(names[1]);
            catalog.coin = Load(names[2]);
            catalog.exitButton = Load(names[3]);
            catalog.skillArt = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>("Assets/Data/Generated/SkillResourceCatalog.asset");
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return true;
        }

        // 메뉴 한 번으로 표를 변환하고 독립 테스트 씬을 열어 Play 모드에 들어갑니다.
        [MenuItem("Tools/Throwing World/Run Reward UI Test")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RewardCatalogImporter.Import();
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Resources/RewardCatalog.asset");
            ImportArtwork(catalog);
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
                    AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogImporter.AssetPath);
                if (!EditorSceneManager.SaveScene(scene, Path)) throw new IOException("테스트 씬을 저장하지 못했습니다.");
            }
            else
            {
                var scene = EditorSceneManager.OpenScene(Path);
                var room = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<RewardTestRoom>(true))
                    .FirstOrDefault(component => component != null);
                if (room != null && room.catalog != catalog)
                {
                    room.catalog = catalog;
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene)) throw new IOException("테스트 씬을 저장하지 못했습니다.");
                }
            }
            EditorApplication.isPlaying = true;
        }
    }
}
