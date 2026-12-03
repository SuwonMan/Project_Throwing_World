using System.Collections;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 씬을 넘어 유지되며 튜토리얼 런의 시작과 끝을 맡습니다. 메인 화면이 카탈로그를 설정할 때까지 기다렸다가 시작하고,
    /// 런이 끝나거나(완주) 일반 모드로 돌아가면 스스로 사라집니다. 구간별 안내는 TutorialGuide가 맡습니다.
    /// </summary>
    public sealed class TutorialDirector : MonoBehaviour
    {
        private const float StartTimeoutSec = 10f;

        private TutorialRunData data;
        private GameManager manager;
        private bool guided;

        public bool Started { get; private set; }
        /// <summary>안내 없이 시작했다면 null입니다.</summary>
        public TutorialGuide Guide { get; private set; }
        public static TutorialDirector Current { get; private set; }
        /// <summary>마지막으로 시작한 튜토리얼 런이 고정 지도를 끝까지 마쳤는지입니다.</summary>
        public static bool LastRunCompleted { get; private set; }

        /// <param name="guided">false면 안내 없이 고정 지도만 진행합니다(흐름 확인용).</param>
        public static TutorialDirector Launch(TutorialRunData data = null, bool guided = true)
        {
            if (Current != null) return Current;
            var director = new GameObject("TutorialDirector").AddComponent<TutorialDirector>();
            DontDestroyOnLoad(director.gameObject);
            director.data = data != null ? data : TutorialRunData.Load();
            director.guided = guided;
            LastRunCompleted = false;
            Current = director;
            director.StartCoroutine(director.Run());
            return director;
        }

        private IEnumerator Run()
        {
            if (data == null)
            {
                Fail("TutorialRunData is missing. Run Tools/Throwing World/Setup Tutorial Run.");
                yield break;
            }

            for (var waited = 0f; GameManager.Instance == null || !GameManager.Instance.CanStartTutorialRun;
                 waited += Time.unscaledDeltaTime)
            {
                if (waited > StartTimeoutSec)
                {
                    Fail("The main menu did not become ready for the tutorial run.");
                    yield break;
                }
                yield return null;
            }

            manager = GameManager.Instance;
            manager.TutorialRunCompleted += OnCompleted;
            if (!manager.StartTutorialRun(data))
            {
                Fail("The tutorial run could not start.");
                yield break;
            }
            if (guided)
            {
                Guide = TutorialGuide.Create(transform, manager, data);
                Guide.Begin();
            }
            Started = true;
            // 패배나 포기로 메인 화면에 돌아가면 GameManager가 일반 모드로 다시 설정됩니다.
            while (manager != null && manager.Mode == RunMode.Tutorial) yield return null;
            Destroy(gameObject);
        }

        private void OnCompleted()
        {
            LastRunCompleted = true;
            Debug.Log("Tutorial run completed.");
        }

        private void Fail(string reason)
        {
            Debug.LogError("Tutorial run failed: " + reason);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (manager != null) manager.TutorialRunCompleted -= OnCompleted;
            if (Current == this) Current = null;
        }
    }
}
