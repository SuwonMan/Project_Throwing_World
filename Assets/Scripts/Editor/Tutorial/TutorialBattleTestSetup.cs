using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    /// <summary>
    /// 메뉴 한 번으로 튜토리얼 CSV를 변환하고 Play 모드에서 Battle 씬을 열어 튜토리얼 전투를 시작합니다.
    /// Battle 씬 에셋은 수정하지 않습니다. 영웅 스태미나 영역의 강조 대상은 컨트롤러가 실행 중에만 등록합니다.
    /// </summary>
    public sealed class TutorialBattleTestSetup
    {
        private const string BattlePath = "Assets/Scenes/Battle.unity";
        private const string RewardCatalogPath = "Assets/Resources/RewardCatalog.asset";
        private const string PendingKey = "ThrowingWorld.TutorialBattleTest.Pending";

        private TutorialBattleTestSetup()
        {
        }

        [MenuItem("Tools/Throwing World/Run Tutorial Battle Test")]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                LaunchBattle();
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                TutorialDataImporter.Import();
            }
            catch (System.Exception e)
            {
                // 변환이 실패하면 기존 에셋은 그대로이며 튜토리얼을 시작하지 않습니다.
                Debug.LogException(e);
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<TutorialData>(TutorialDataImporter.AssetPath) == null)
            {
                Debug.LogError($"Tutorial battle test: {TutorialDataImporter.AssetPath} is missing. Check the import errors.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogPath) == null)
            {
                Debug.LogError($"Tutorial battle test: {RewardCatalogPath} is missing. Run the reward catalog import first.");
                return;
            }

            // Play 모드 진입 중 도메인을 다시 불러도 남도록 SessionState에 기록합니다.
            SessionState.SetBool(PendingKey, true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void RegisterBattleLauncher()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                // Play 모드 진입이 취소된 경우 다음 일반 실행에서 튜토리얼이 시작되지 않게 합니다.
                SessionState.EraseBool(PendingKey);
                // 씬 로드가 끝나기 전에 Play 모드를 나갔다면(도메인 재로드 꺼짐) 구독이 다음 실행으로 넘어가지 않게 합니다.
                SceneManager.sceneLoaded -= InitializeBattle;
                return;
            }
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            LaunchBattle();
        }

        // RewardTestSceneSetup과 같이 sceneLoaded에서(BattleSessionInitializer.Start 전) 전투를 시작합니다.
        private static void LaunchBattle()
        {
            SceneManager.sceneLoaded -= InitializeBattle;
            SceneManager.sceneLoaded += InitializeBattle;
            try
            {
                EditorSceneManager.LoadSceneAsyncInPlayMode(BattlePath, new LoadSceneParameters(LoadSceneMode.Single));
            }
            catch
            {
                SceneManager.sceneLoaded -= InitializeBattle;
                throw;
            }
        }

        private static void InitializeBattle(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != BattlePath) return;
            SceneManager.sceneLoaded -= InitializeBattle;
            var battle = scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<BattleSessionInitializer>(true))
                .FirstOrDefault(component => component != null);
            if (battle == null)
            {
                Debug.LogError("Tutorial battle test: Battle scene is missing BattleSessionInitializer.");
                return;
            }

            // 스태미나 강조 대상 등록, 실패·완료 로그는 컨트롤러가 합니다.
            TutorialBattleController.Begin(battle, TutorialData.Load(), Resources.Load<RewardCatalog>("RewardCatalog"));
        }
    }
}
