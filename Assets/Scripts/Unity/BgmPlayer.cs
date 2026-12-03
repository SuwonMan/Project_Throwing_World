using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 게임 전체에서 하나만 있는 BGM 재생기입니다(BGM 설계 문서 6.2).
    // 곡 전환은 아웃 0.3초 → 인 0.8초, 즉시 정지(Silence)는 페이드 없이 끕니다.
    // 일시정지 중에도 페이드가 끝나도록 unscaledDeltaTime을 씁니다.
    public sealed class BgmPlayer : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/BGM/";
        private const float BaseVolume = 0.6f;
        private const float FadeOutSeconds = 0.3f;
        private const float FadeInSeconds = 0.8f;
        private const float MaxFrameStep = 0.1f;

        private enum FadeState { Idle, FadingOut, FadingIn }

        public static BgmPlayer Instance { get; private set; }

        private AudioSource source;
        private AudioListener fallbackListener;
        private FadeState state;
        private float fadeGain;
        private string loadedTrackId;

        /// <summary>마지막으로 요청된 곡입니다. Silence 뒤에는 null입니다.</summary>
        public string TargetTrackId { get; private set; }
        /// <summary>지금 소스에 실려 재생 중인 곡입니다. 페이드 아웃 중에는 이전 곡입니다.</summary>
        public string PlayingTrackId => source != null && source.isPlaying ? loadedTrackId : null;
        public bool IsAudible => source != null && source.isPlaying && source.volume > 0f;
        public float Volume => source != null ? source.volume : 0f;
        public float PlaybackTime => source != null ? source.time : 0f;

        // 생성은 이곳 한 곳뿐입니다. 도메인 리로드가 꺼져 있어도 이전 Play의 파괴된 인스턴스는 Unity null로 걸러집니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateIfMissing()
        {
            if (Instance != null) return;
            new GameObject("BgmPlayer").AddComponent<BgmPlayer>();
        }

        public static void Request(BgmCue cue)
        {
            if (Instance != null) Instance.Apply(cue);
        }

        // 씬에 켜진 AudioListener가 없을 때만 재생기의 리스너를 켭니다.
        public static void SetListenerFallback(bool sceneHasListener)
        {
            if (Instance != null) Instance.fallbackListener.enabled = !sceneHasListener;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            source = gameObject.AddComponent<AudioSource>();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            // 전투 일시정지는 AudioListener.pause로 효과음을 모두 멈추지만 BGM은 계속 들리게 합니다.
            source.ignoreListenerPause = true;
            fallbackListener = gameObject.AddComponent<AudioListener>();
            fallbackListener.enabled = false;
            // 볼륨 막대를 움직이면 페이드 없이 바로 반영합니다. 도메인 리로드가 꺼져 있으니 OnDestroy에서 꼭 해제합니다.
            AudioVolume.Changed -= ApplyVolume;
            AudioVolume.Changed += ApplyVolume;
        }

        private void OnDestroy()
        {
            AudioVolume.Changed -= ApplyVolume;
            if (Instance == this) Instance = null;
        }

        private void Apply(BgmCue cue)
        {
            switch (cue.Kind)
            {
                case BgmCueKind.Silence:
                    StopNow();
                    break;
                case BgmCueKind.Play:
                    Play(cue.TrackId);
                    break;
            }
        }

        private void Play(string trackId)
        {
            if (trackId == TargetTrackId)
            {
                // 같은 곡은 이어서 재생합니다. 오디오 장치 변경 등으로 소스가 멈춘 경우에만 다시 시작합니다.
                if (!source.isPlaying && state != FadeState.FadingOut) StartTarget();
                return;
            }
            TargetTrackId = trackId;

            if (!source.isPlaying)
                StartTarget();
            else if (loadedTrackId == trackId)
                state = FadingInOrIdle();
            else
                state = FadeState.FadingOut; // 지금 볼륨에서 줄이므로 페이드 인 도중이어도 소리가 튀지 않습니다.
        }

        private FadeState FadingInOrIdle() => fadeGain >= 1f ? FadeState.Idle : FadeState.FadingIn;

        private void StopNow()
        {
            TargetTrackId = null;
            state = FadeState.Idle;
            fadeGain = 0f;
            source.Stop();
            ReleaseClip();
            ApplyVolume();
        }

        private void StartTarget()
        {
            source.Stop();
            ReleaseClip();
            var clip = Resources.Load<AudioClip>(ResourceFolder + TargetTrackId);
            if (clip == null)
            {
                Debug.LogWarning($"BGM clip not found: Resources/{ResourceFolder}{TargetTrackId}");
                StopNow();
                return;
            }

            loadedTrackId = TargetTrackId;
            source.clip = clip;
            fadeGain = 0f;
            state = FadeState.FadingIn;
            ApplyVolume();
            source.Play();
        }

        private void ReleaseClip()
        {
            var clip = source.clip;
            source.clip = null;
            loadedTrackId = null;
            if (clip != null) Resources.UnloadAsset(clip);
        }

        private void Update()
        {
            float step = Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);

            switch (state)
            {
                case FadeState.FadingOut:
                    fadeGain = Mathf.MoveTowards(fadeGain, 0f, step / FadeOutSeconds);
                    if (fadeGain <= 0f) StartTarget();
                    break;
                case FadeState.FadingIn:
                    fadeGain = Mathf.MoveTowards(fadeGain, 1f, step / FadeInSeconds);
                    if (fadeGain >= 1f) state = FadeState.Idle;
                    break;
            }

            ApplyVolume();
        }

        // 최종 볼륨 = 0.6 × 페이드 × BGM 볼륨 설정. 일시정지 볼륨 낮춤(duck)은 폐기했습니다(전투 일시정지 설계 결정 7).
        private void ApplyVolume() => source.volume = BaseVolume * fadeGain * AudioVolume.Bgm;
    }
}
