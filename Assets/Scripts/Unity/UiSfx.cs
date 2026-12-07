using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 버튼·타이틀·전투 보조 효과음입니다(2026-12-07 사용자 결정). 씬을 넘어 유지되는 재생기 하나가 SFX 볼륨으로 재생합니다.
    /// <list type="bullet">
    /// <item>SFX_Click: 모든 버튼 클릭(지도 노드·팝업·상점 등). 전투 스킬 버튼은 시전음이 따로 있어 제외합니다.
    /// 화면을 누르는 순간 그 아래 버튼에 ButtonClickSound를 한 번 붙여 onClick에 소리를 더하므로, Unity가 클릭으로 인정할 때만 납니다
    /// (드래그로 취소된 클릭·비활성 버튼은 무음).</item>
    /// <item>SFX_Title: 타이틀에서 런에 실제로 들어갈 때(새 게임 실행·초기화 확인·이어하기). 같은 프레임의 Click은 내지 않습니다.</item>
    /// <item>SFX_Error: 스킬 버튼을 눌렀는데 스태미나가 부족할 때(UIManager.SkillRequested).</item>
    /// <item>SFX_Hit1~3 중 무작위: 스킬이 몬스터·플레이어에게 맞을 때(BattleSessionInitializer.Events.ProjectileHit).</item>
    /// </list>
    /// 전투 코드는 고치지 않고, 씬이 로드될 때 그 씬의 전투에 공개 이벤트로 붙습니다(ScreenPauseButton과 같은 방식).
    /// </summary>
    [DefaultExecutionOrder(-1000)] // EventSystem보다 먼저 눌린 버튼에 표식을 붙여, 같은 프레임 안에 끝나는 탭도 놓치지 않습니다.
    public sealed class UiSfx : MonoBehaviour
    {
        public const string ClickId = "SFX_Click";
        public const string ErrorId = "SFX_Error";
        public const string TitleId = "SFX_Title";
        public static readonly string[] HitIds = { "SFX_Hit1", "SFX_Hit2", "SFX_Hit3" };
        private const string SoundFolder = "Audio/SFX/";
        // 이 크기(약 -40dB)를 처음 넘는 지점을 소리의 시작으로 봅니다. 피격음 파일 앞의 무음(약 150~340ms)을 건너뛰는 데 씁니다.
        private const float LeadSilenceThreshold = 0.01f;
        private const float LeadMargin = 0.01f;
        private const int MaxTrimmedVoices = 8;

        private static UiSfx instance;
        private static int suppressClickFrame = -1;

        private readonly Dictionary<string, AudioClip> clips = new();
        private readonly Dictionary<string, float> leadSeconds = new();
        private readonly List<AudioSource> trimmedVoices = new();
        private readonly List<RaycastResult> raycastResults = new();
        private float[] scanBuffer;
        private int stealIndex;
        private AudioSource source;

        public static void PlayClick()
        {
            if (Time.frameCount == suppressClickFrame) return;
            Get().Play(ClickId);
        }

        /// <summary>타이틀에서 런에 들어갈 때 부릅니다. 이 프레임의 버튼 Click은 내지 않습니다.</summary>
        public static void PlayTitle()
        {
            suppressClickFrame = Time.frameCount;
            Get().Play(TitleId);
        }

        public static void PlayError() => Get().Play(ErrorId);

        public static void PlayHit() => Get().PlayTrimmed(HitIds[Random.Range(0, HitIds.Length)]);

        // 도메인 리로드가 꺼져 있어도 구독이 겹치지 않도록 먼저 뺍니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            instance = null;
            suppressClickFrame = -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var player = Get();
            foreach (var root in scene.GetRootGameObjects())
            foreach (var battle in root.GetComponentsInChildren<BattleSessionInitializer>(true))
                player.Hook(battle);
        }

        private static UiSfx Get()
        {
            if (instance != null) return instance;
            var go = new GameObject("UI Sfx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UiSfx>();
            instance.source = go.AddComponent<AudioSource>();
            instance.source.playOnAwake = false;
            instance.source.spatialBlend = 0f;
            // 전투 일시정지(AudioListener.pause) 중에도 일시정지 창의 버튼 소리가 들리게 합니다.
            instance.source.ignoreListenerPause = true;
            instance.ApplyVolume();
            AudioVolume.Changed -= instance.ApplyVolume;
            AudioVolume.Changed += instance.ApplyVolume;
            instance.Preload(ClickId);
            instance.Preload(TitleId);
            return instance;
        }

        private void ApplyVolume()
        {
            if (source != null) source.volume = AudioVolume.Sfx;
            foreach (var voice in trimmedVoices)
                if (voice != null) voice.volume = AudioVolume.Sfx;
        }

        private void OnDestroy()
        {
            AudioVolume.Changed -= ApplyVolume;
            if (instance == this) instance = null;
        }

        // 전투가 끝나 씬이 사라지면 이벤트를 가진 쪽도 함께 사라지므로 따로 빼지 않습니다.
        private void Hook(BattleSessionInitializer battle)
        {
            // 효과음은 "Preload Audio Data"가 꺼진 채 들어와 처음 재생할 때 데이터를 읽느라 늦게 들립니다.
            // 전투 씬이 뜰 때 피격·오류음을 미리 읽어 첫 피격부터 맞은 순간에 들리게 합니다.
            foreach (var id in HitIds) Preload(id);
            Preload(ErrorId);
            // 피격 처리 중에 소스를 새로 만들지 않도록 전투가 시작될 때 풀을 미리 채웁니다.
            while (trimmedVoices.Count < MaxTrimmedVoices) AddTrimmedVoice();
            new BattleHitSound(battle).Subscribe();
            var ui = battle.BattleUI;
            if (ui == null) return;
            ui.SkillRequested -= OnSkillRequested;
            ui.SkillRequested += OnSkillRequested;
        }

        /// <summary>
        /// 한 전투의 피격음입니다. 전투가 끝난 뒤(승패가 정해진 뒤) 날아가던 투사체가 맞는 피격은 소리를 내지 않습니다.
        /// 결정타는 사망과 같은 프레임에 발행되므로 소리를 냅니다. 같은 씬에서 전투를 다시 시작하면(새 BattleManager) 다시 소리를 냅니다.
        /// </summary>
        private sealed class BattleHitSound
        {
            private readonly BattleSessionInitializer battle;
            private BattleManager endedManager;
            private int endedFrame = -1;

            public BattleHitSound(BattleSessionInitializer battle) => this.battle = battle;

            public void Subscribe()
            {
                battle.Events.ProjectileHit += OnProjectileHit;
                battle.Events.Died += OnEnded;
                battle.Events.BattleEnded += OnEnded;
            }

            private void OnEnded(string _) => OnEnded();

            private void OnEnded()
            {
                if (battle == null || endedManager == battle.Manager) return;
                endedManager = battle.Manager;
                endedFrame = Time.frameCount;
            }

            private void OnProjectileHit(BattleProjectile projectile, CombatantView owner, CombatantView target,
                SkillDefinition skill, int damage, Vector2 point)
            {
                if (battle != null && endedManager != null && endedManager == battle.Manager && Time.frameCount > endedFrame) return;
                PlayHit();
            }
        }

        private static void OnSkillRequested(int slotId, SkillUseResult result)
        {
            if (result == SkillUseResult.InsufficientStamina) PlayError();
        }

        private void Preload(string id)
        {
            var clip = GetClip(id);
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            if (clip == null || System.Array.IndexOf(HitIds, id) < 0 || leadSeconds.ContainsKey(id)) return;
            // 아직 로드 중이라 읽지 못했으면 저장하지 않습니다. 다음 재생 때 다시 재서, 한 번의 실패가 건너뛰기를 영영 끄지 않게 합니다.
            var lead = MeasureLead(clip);
            if (lead >= 0f) leadSeconds[id] = lead;
        }

        // 파일 앞 무음의 길이(초). 소리가 시작되는 지점보다 10ms 앞에서 시작해 여린 어택이 잘리지 않게 합니다. 읽지 못하면 -1입니다.
        private float MeasureLead(AudioClip clip)
        {
            if (clip.loadState != AudioDataLoadState.Loaded || clip.samples <= 0) return -1f;
            const int chunkFrames = 4096;
            var channels = clip.channels;
            if (scanBuffer == null || scanBuffer.Length < chunkFrames * channels) scanBuffer = new float[chunkFrames * channels];
            for (var frame = 0; frame < clip.samples; frame += chunkFrames)
            {
                if (!clip.GetData(scanBuffer, frame)) return -1f;
                var count = Mathf.Min(chunkFrames, clip.samples - frame) * channels;
                for (var i = 0; i < count; i++)
                    if (Mathf.Abs(scanBuffer[i]) > LeadSilenceThreshold)
                        return Mathf.Clamp((frame + i / channels) / (float)clip.frequency - LeadMargin, 0f, clip.length * 0.5f);
            }
            return 0f;
        }

        private AudioSource AddTrimmedVoice()
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.ignoreListenerPause = true;
            voice.volume = AudioVolume.Sfx;
            trimmedVoices.Add(voice);
            return voice;
        }

        // 앞 무음을 건너뛰고 재생합니다. PlayOneShot은 시작 위치를 줄 수 없어, 겹쳐 나는 피격음을 위해 소스 몇 개를 돌려 씁니다.
        private void PlayTrimmed(string id)
        {
            var clip = GetClip(id);
            if (clip == null) return;
            if (!leadSeconds.ContainsKey(id)) Preload(id);
            AudioSource voice = null;
            foreach (var candidate in trimmedVoices)
                if (candidate != null && !candidate.isPlaying) { voice = candidate; break; }
            if (voice == null)
            {
                if (trimmedVoices.Count < MaxTrimmedVoices) voice = AddTrimmedVoice();
                else
                {
                    // 모두 재생 중이면 돌아가며 하나를 끊고 다시 씁니다. 방금 시작한 소리를 또 끊지 않습니다.
                    stealIndex = (stealIndex + 1) % trimmedVoices.Count;
                    voice = trimmedVoices[stealIndex];
                }
            }
            voice.volume = AudioVolume.Sfx;
            voice.clip = clip;
            voice.time = Mathf.Min(leadSeconds.TryGetValue(id, out var lead) ? lead : 0f, clip.length * 0.5f);
            voice.Play();
        }

        private void Play(string id)
        {
            var clip = GetClip(id);
            if (clip != null && source != null) source.PlayOneShot(clip);
        }

        private AudioClip GetClip(string id)
        {
            if (clips.TryGetValue(id, out var cached)) return cached;
            var clip = Resources.Load<AudioClip>(SoundFolder + id);
            if (clip == null) Debug.LogWarning($"Sound '{id}' not found at Resources/{SoundFolder}{id}.");
            clips[id] = clip;
            return clip;
        }

        private void Update()
        {
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame) return;
            var eventSystem = EventSystem.current;
            if (eventSystem == null) return;
            var data = new PointerEventData(eventSystem) { position = pointer.position.ReadValue() };
            raycastResults.Clear();
            eventSystem.RaycastAll(data, raycastResults);
            if (raycastResults.Count == 0) return;
            var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(raycastResults[0].gameObject);
            if (handler != null && handler.TryGetComponent<Button>(out _) && !handler.TryGetComponent<ButtonClickSound>(out _))
                handler.AddComponent<ButtonClickSound>();
        }
    }

    /// <summary>버튼의 onClick에 SFX_Click을 더하는 표식입니다. 전투 스킬 버튼에는 소리를 더하지 않습니다(시전음이 따로 있음).</summary>
    [DisallowMultipleComponent]
    internal sealed class ButtonClickSound : MonoBehaviour
    {
        private Button button;

        private void Awake()
        {
            if (GetComponentInParent<BattleSkillButton>(true) != null) return;
            button = GetComponent<Button>();
            if (button != null) button.onClick.AddListener(UiSfx.PlayClick);
        }

        private void OnDestroy()
        {
            if (button != null) button.onClick.RemoveListener(UiSfx.PlayClick);
        }
    }
}
