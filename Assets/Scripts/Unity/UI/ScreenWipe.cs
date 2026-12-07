using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 런 씬 전환 연출입니다(2026-12-07 사용자 결정). 씬을 넘어 유지되는 최상단 오버레이이며, 연출 동안 화면 입력을 막습니다.
    /// 시간은 timeScale과 무관한 비스케일 시간입니다. 속도와 곡선은 Play 중 DontDestroyOnLoad의 "Screen Wipe" Inspector에서
    /// 조절하고, 정해지면 아래 기본값에 옮깁니다.
    /// <list type="bullet">
    /// <item>와이프: 지도 ↔ 전투·상점·이벤트, 타이틀 ↔ 튜토리얼. 검은 화면이 왼쪽→오른쪽으로 덮고, 새 씬에서 왼쪽→오른쪽으로 사라집니다.</item>
    /// <item>원형: 타이틀의 새 게임·이어하기, 계층 확인 씬의 진입. 누른 버튼 중심으로 원이 줄며 검게 덮이고, 새 씬에서 화면 중앙부터 열립니다.</item>
    /// <item>이미 검게 덮인 채 다음 씬으로 넘어가면 덮인 상태를 유지합니다. 튜토리얼 직후 실제 런 시작은 화면 중앙 원형을 요청해 원형으로,
    /// 지도에서 연 튜토리얼에서 원래 런으로 돌아갈 때는 와이프 그대로 엽니다.</item>
    /// </list>
    /// 원형으로 계층 지도에 들어오면 지도가 OpeningCircle을 보고 보스 → 시작 노드 연출을 재생합니다(StageStartSelectionView).
    /// 원형은 셰이더 없이 구멍 그림 1장과 그 바깥을 채우는 검은 판 4장의 크기만 바꿔 그립니다.
    /// </summary>
    public sealed class ScreenWipe : MonoBehaviour
    {
        public enum Look { Wipe, Circle }

        public const int SortingOrder = 1000;
        // 씬 로드 직후 첫 프레임의 긴 프레임 시간 때문에 연출이 건너뛰지 않도록 한 프레임에 진행할 시간을 제한합니다.
        private const float MaxStep = 1f / 30f;
        private const int HoleTextureSize = 256;

        // TEMP: 수치는 직접 보고 정합니다(2026-12-07). 실시간 게임이라 빠르게 넘어가는 값에서 시작합니다.
        [Header("Wipe")]
        [SerializeField] private float coverSeconds = 0.25f;
        [SerializeField] private float revealSeconds = 0.25f;
        [SerializeField] private AnimationCurve coverCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private AnimationCurve revealCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [Header("Circle")]
        [SerializeField] private float circleCloseSeconds = 0.45f;
        [SerializeField] private float circleOpenSeconds = 0.45f;
        [SerializeField] private AnimationCurve circleCloseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private AnimationCurve circleOpenCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private static ScreenWipe instance;
        private static bool hasCircleRequest;
        private static Vector2 circleRequestPoint;
        private static int circleRequestFrame;

        private RectTransform root;
        private Image blocker;
        private RectTransform wipeGroup;
        private RectTransform wipeBlack;
        private RectTransform circleGroup;
        private RectTransform hole;
        private RectTransform left, right, bottom, top;
        private Texture2D holeTexture;
        private Sprite holeSprite;
        private Coroutine playing;
        private bool covered;
        private Look revealLook;

        /// <summary>덮여 있거나 연출 중이면 true입니다.</summary>
        public static bool Active => instance != null && instance.blocker.enabled;

        /// <summary>
        /// 지금 검게 덮여 있고 원형으로 열릴 예정이면 true입니다. 계층 진입(새 게임·이어하기·계층 간 진입)으로 지도가 뜬 경우이며,
        /// 콘텐츠·튜토리얼에서 지도로 돌아온 경우(와이프)는 false입니다. 지도의 계층 진입 연출 판단에 씁니다.
        /// </summary>
        public static bool OpeningCircle => instance != null && instance.covered && instance.revealLook == Look.Circle;

        /// <summary>
        /// 이 이동에 와이프를 쓰는지입니다. 지도에서 전투·상점·이벤트로(또는 그 반대로) 갈 때와, 전투 결과를 고른 이벤트에서
        /// 같은 노드의 전투로 이어질 때, 튜토리얼 런에 들어가거나 나올 때(튜토리얼 씬 세트의 로비 = 빌드 메인 화면과의 이동)만 씁니다.
        /// </summary>
        public static bool Uses(RunScenes scenes, string from, string to)
        {
            if (scenes == null || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return false;
            bool content(string scene) => scene == scenes.Battle || scene == scenes.Shop || scene == scenes.Event;
            if ((from == scenes.Map && content(to)) || (content(from) && to == scenes.Map)) return true;
            // 이벤트 선택지가 전투로 이어질 때(RunProgress.StartEventBattle): 지도를 거치지 않고 이벤트 씬에서 전투 씬으로 바로 갑니다.
            if (from == scenes.Event && to == scenes.Battle) return true;
            if (scenes != RunScenes.Tutorial || from == to) return false;
            // 튜토리얼에 들어갈 때(메인 화면 또는 실제 런의 지도 등 튜토리얼 밖에서)와 메인 화면으로 나갈 때입니다.
            return from == scenes.Lobby || to == scenes.Lobby || !Contains(scenes, from);
        }

        private static bool Contains(RunScenes scenes, string scene) =>
            scene == scenes.Lobby || scene == scenes.Map || scene == scenes.Battle || scene == scenes.Shop ||
            scene == scenes.Event || scene == scenes.Intermission || scene == scenes.Main;

        /// <summary>
        /// 다음 씬 전환을 버튼 중심의 원형 페이드로 하도록 요청합니다. 같은 프레임 안의 전환에만 쓰이며,
        /// 저장 실패 등으로 전환이 늦어지면 그 전환은 연출 없이 바뀝니다.
        /// </summary>
        public static void RequestCircle(RectTransform button)
        {
            if (button == null) RequestCircle(ScreenCenter);
            else RequestCircle(ScreenPoint(button));
        }

        /// <summary>누른 버튼 없이 이어지는 계층 진입(튜토리얼 직후 실제 런 시작)에 화면 중앙 원형을 요청합니다.</summary>
        public static void RequestCircleAtCenter() => RequestCircle(ScreenCenter);

        public static void RequestCircle(Vector2 screenPoint)
        {
            hasCircleRequest = true;
            circleRequestPoint = screenPoint;
            circleRequestFrame = Time.frameCount;
        }

        /// <summary>방금 누른 버튼(EventSystem 선택) 중심으로 원형을 요청합니다. 선택이 없으면 터치 위치, 그것도 없으면 화면 중앙입니다.</summary>
        public static void RequestCircleAtSelected()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.transform is RectTransform rect) RequestCircle(rect);
            else if (Pointer.current != null) RequestCircle(Pointer.current.position.ReadValue());
            else RequestCircle(ScreenCenter);
        }

        /// <summary>
        /// 씬 전환 하나를 연출과 함께 실행합니다. 덮는 연출이 있으면 다 덮인 뒤 load를 부르고, 없으면 바로 부릅니다.
        /// 다음 Single 씬이 뜨면 덮인 화면은 스스로 걷힙니다.
        /// </summary>
        public static void Run(bool wipe, Action load)
        {
            bool circle = TakeCircleRequest(out var point);
            if (wipe) Get().Cover(Look.Wipe, point, load);
            else if (circle) Get().Cover(Look.Circle, point, load);
            // 이미 덮인 채 다음 전환이 이어지면(튜토리얼 종료 → 메인 → 원래 런 지도) 덮인 모양 그대로 엽니다.
            else if (instance != null && instance.covered) instance.Cover(instance.revealLook, ScreenCenter, load);
            else load?.Invoke();
        }

        /// <summary>덮인 화면을 바로 걷기 시작합니다(씬 전환 실패로 오류 창을 보여야 할 때). 덮여 있지 않으면 아무것도 하지 않습니다.</summary>
        public static void Reveal()
        {
            if (instance == null || !instance.blocker.enabled) return;
            instance.Restart(instance.PlayReveal(false));
        }

        private static bool TakeCircleRequest(out Vector2 point)
        {
            point = circleRequestPoint;
            bool valid = hasCircleRequest && circleRequestFrame == Time.frameCount;
            hasCircleRequest = false;
            return valid;
        }

        private static Vector2 ScreenCenter => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        private static Vector2 ScreenPoint(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>();
            var rootCanvas = canvas != null ? canvas.rootCanvas : null;
            var camera = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        }

        /// <summary>원의 중심에서 가장 먼 화면 모서리까지의 거리입니다. 이 반경이면 화면이 모두 보입니다.</summary>
        public static float OpenRadius(Vector2 center, Vector2 size)
        {
            float dx = Mathf.Max(center.x, size.x - center.x);
            float dy = Mathf.Max(center.y, size.y - center.y);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // 도메인 리로드가 꺼져 있어도 Play마다 새로 만듭니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            instance = null;
            hasCircleRequest = false;
        }

        private static ScreenWipe Get()
        {
            if (instance != null) return instance;
            var go = new GameObject("Screen Wipe", typeof(RectTransform));
            DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            go.AddComponent<GraphicRaycaster>();
            instance = go.AddComponent<ScreenWipe>();
            instance.Build();
            return instance;
        }

        private void Build()
        {
            root = (RectTransform)transform;
            // 연출 동안 화면 전체의 입력을 막는 투명 판입니다. 검은 판이 아직 덮지 않은 곳도 막습니다.
            blocker = Stretch("Input Blocker", transform).gameObject.AddComponent<Image>();
            blocker.color = Color.clear;
            blocker.enabled = false;

            wipeGroup = Stretch("Wipe", transform);
            wipeBlack = Stretch("Black", wipeGroup);
            BlackImage(wipeBlack);

            circleGroup = Stretch("Circle", transform);
            hole = Corner("Hole", circleGroup);
            var holeImage = hole.gameObject.AddComponent<Image>();
            holeImage.sprite = holeSprite = CreateHoleSprite(out holeTexture);
            holeImage.color = Color.black;
            holeImage.raycastTarget = false;
            left = BlackImage(Corner("Left", circleGroup));
            right = BlackImage(Corner("Right", circleGroup));
            bottom = BlackImage(Corner("Bottom", circleGroup));
            top = BlackImage(Corner("Top", circleGroup));
            Clear();
        }

        // 가운데가 투명한 원, 바깥이 불투명한 흰 정사각형입니다(색은 Image에서 검게 칠합니다). 가장자리는 2텍셀로 부드럽게 합니다.
        private static Sprite CreateHoleSprite(out Texture2D texture)
        {
            const int size = HoleTextureSize;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Screen Wipe Hole",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float radius = size * 0.5f, center = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((distance - (radius - 2f)) / 2f));
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        // 부모 왼쪽 아래를 원점으로 위치·크기를 화면 단위로 두는 판입니다.
        private static RectTransform Corner(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            return rect;
        }

        private static RectTransform BlackImage(RectTransform rect)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            return rect;
        }

        private void Clear()
        {
            wipeGroup.gameObject.SetActive(false);
            circleGroup.gameObject.SetActive(false);
        }

        // 검은 판의 왼쪽·오른쪽 끝을 화면 너비 비율(0~1)로 둡니다.
        private void ShowWipe(float from, float to)
        {
            circleGroup.gameObject.SetActive(false);
            wipeGroup.gameObject.SetActive(true);
            wipeBlack.anchorMin = new Vector2(from, 0f);
            wipeBlack.anchorMax = new Vector2(to, 1f);
            wipeBlack.gameObject.SetActive(to > from);
        }

        // 화면 좌표(픽셀) center를 중심으로 반경 radius(픽셀) 바깥을 검게 칠합니다.
        private void ShowCircle(Vector2 center, float radius)
        {
            wipeGroup.gameObject.SetActive(false);
            circleGroup.gameObject.SetActive(true);
            var size = root.rect.size;
            // 오버레이 Canvas 단위와 화면 픽셀이 다를 수 있어(배율) 비율로 바꿉니다.
            float scale = Screen.width > 0 ? size.x / Screen.width : 1f;
            var c = center * scale;
            float r = Mathf.Max(0f, radius * scale);
            hole.gameObject.SetActive(r > 0f);
            Place(hole, c.x - r, c.y - r, c.x + r, c.y + r);
            // 이음매가 비치지 않게 바깥 판을 1단위씩 겹칩니다.
            const float overlap = 1f;
            Place(left, 0f, 0f, c.x - r + overlap, size.y);
            Place(right, c.x + r - overlap, 0f, size.x, size.y);
            Place(bottom, c.x - r, 0f, c.x + r, c.y - r + overlap);
            Place(top, c.x - r, c.y + r - overlap, c.x + r, size.y);
        }

        private static void Place(RectTransform rect, float xMin, float yMin, float xMax, float yMax)
        {
            rect.anchoredPosition = new Vector2(xMin, yMin);
            rect.sizeDelta = new Vector2(Mathf.Max(0f, xMax - xMin), Mathf.Max(0f, yMax - yMin));
        }

        private void OnEnable() => SceneManager.sceneLoaded += SceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= SceneLoaded;

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (holeSprite != null) Destroy(holeSprite);
            if (holeTexture != null) Destroy(holeTexture);
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || !covered) return;
            Restart(PlayReveal(true));
        }

        private void Restart(IEnumerator routine)
        {
            if (playing != null) StopCoroutine(playing);
            playing = StartCoroutine(routine);
        }

        private void Cover(Look look, Vector2 center, Action onCovered)
        {
            // 걷히는 모양: 와이프는 와이프로, 그 밖에는 화면 중앙에서 원형으로 엽니다.
            revealLook = look;
            Restart(PlayCover(look, center, onCovered));
        }

        private IEnumerator PlayCover(Look look, Vector2 center, Action onCovered)
        {
            blocker.enabled = true;
            // 이미 검게 덮여 있으면(이전 전환이 아직 걷히기 전) 다시 덮지 않고 바로 다음 씬으로 넘어갑니다.
            if (!covered)
            {
                if (look == Look.Wipe)
                {
                    for (float t = 0f; t < coverSeconds; t += Step())
                    {
                        ShowWipe(0f, coverCurve.Evaluate(t / coverSeconds));
                        yield return null;
                    }
                    ShowWipe(0f, 1f);
                }
                else
                {
                    float open = OpenRadius(center, new Vector2(Screen.width, Screen.height));
                    for (float t = 0f; t < circleCloseSeconds; t += Step())
                    {
                        ShowCircle(center, open * (1f - circleCloseCurve.Evaluate(t / circleCloseSeconds)));
                        yield return null;
                    }
                    ShowCircle(center, 0f);
                }
                covered = true;
            }
            playing = null;
            onCovered?.Invoke();
        }

        private IEnumerator PlayReveal(bool waitForScene)
        {
            // 새 씬의 Start(지도 스크롤 위치 복원 등)가 끝난 화면을 보여 주도록 한 프레임 기다립니다.
            // 그 사이에 다음 전환이 시작되면(튜토리얼 종료 직후 실제 런 시작) 덮인 채로 넘어갑니다.
            if (waitForScene) yield return null;
            covered = false;
            var look = revealLook;
            if (look == Look.Wipe)
            {
                for (float t = 0f; t < revealSeconds; t += Step())
                {
                    ShowWipe(revealCurve.Evaluate(t / revealSeconds), 1f);
                    yield return null;
                }
            }
            else
            {
                var center = ScreenCenter;
                float open = OpenRadius(center, new Vector2(Screen.width, Screen.height));
                for (float t = 0f; t < circleOpenSeconds; t += Step())
                {
                    ShowCircle(center, open * circleOpenCurve.Evaluate(t / circleOpenSeconds));
                    yield return null;
                }
            }
            Clear();
            blocker.enabled = false;
            playing = null;
        }

        private static float Step() => Mathf.Min(Time.unscaledDeltaTime, MaxStep);
    }
}
