using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 전투 중 소리와 이펙트를 ID로 찾아 재생합니다. 파일은 아래 Resources 폴더에서 ID와 같은 이름으로 찾습니다.
    ///   소리: Resources/Audio/SFX/{id}.wav|mp3
    ///   이펙트: Resources/VFX/{id}.png (가로로 이어진 정사각형 프레임 시트)
    /// 파일이 없거나 ID가 비어 있으면 경고를 한 번만 남기고 그 연출만 건너뜁니다. 전투 진행에는 영향을 주지 않습니다.
    /// </summary>
    public sealed class BattleEffectPlayer : MonoBehaviour
    {
        internal const string NoEffectId = "VFX_CAST_NORMAL";
        private const string SoundFolder = "Audio/SFX/";
        private const string EffectFolder = "VFX/";
        private const float EffectFramesPerSecond = 15f;
        private const float EffectPixelsPerUnit = 100f;
        private const float CollisionEffectScale = 2f;

        private readonly Dictionary<string, AudioClip> clips = new();
        private readonly Dictionary<string, Sprite[]> effects = new();
        private BattleSessionInitializer session;
        private AudioSource oneShot;

        internal static BattleEffectPlayer Create(BattleSessionInitializer owner)
        {
            var go = new GameObject("BattleEffectPlayer");
            SceneManager.MoveGameObjectToScene(go, owner.gameObject.scene);
            var effectPlayer = go.AddComponent<BattleEffectPlayer>();
            effectPlayer.session = owner;
            effectPlayer.oneShot = go.AddComponent<AudioSource>();
            effectPlayer.oneShot.playOnAwake = false;
            effectPlayer.oneShot.spatialBlend = 0f;
            return effectPlayer;
        }

        internal AudioClip GetClip(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            if (clips.TryGetValue(id, out var cached)) return cached;
            var clip = Resources.Load<AudioClip>(SoundFolder + id);
            if (clip == null) Debug.LogWarning($"Battle sound '{id}' not found at Resources/{SoundFolder}{id}.");
            clips[id] = clip;
            return clip;
        }

        internal void PlaySound(string id)
        {
            var clip = GetClip(id);
            if (clip != null && oneShot != null) oneShot.PlayOneShot(clip);
        }

        internal void PlayEffect(string id, Vector3 position, BattleManager manager, float scale = 1f)
        {
            if (string.IsNullOrWhiteSpace(id) || id == NoEffectId) return;
            var frames = GetEffectFrames(id);
            if (frames == null || frames.Length == 0) return;

            var go = new GameObject(id);
            SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * scale;
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = 2;
            go.AddComponent<BattleEffect>().Play(renderer, frames, EffectFramesPerSecond, manager, session);
        }

        // 투사체가 지나간 자리에 남기는 트레일 이펙트입니다. 충돌 이펙트와 같은 시트 재생 방식이며,
        // 라인 색으로 물들이고(color) 월드 크기(worldSize)와 전체 재생 시간(lifetime)을 지정합니다.
        internal void PlayTrail(Vector3 position, BattleManager manager, Color color, float worldSize, float lifetime,
            int sortingLayerId, int sortingOrder)
        {
            var frames = GetEffectFrames(LaneTrailArt.EffectId);
            if (frames == null || frames.Length == 0) return;

            var go = new GameObject(LaneTrailArt.EffectId);
            SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * (worldSize / frames[0].bounds.size.x);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.color = color;
            renderer.sortingLayerID = sortingLayerId;
            renderer.sortingOrder = sortingOrder;
            go.AddComponent<BattleEffect>().Play(renderer, frames, frames.Length / Mathf.Max(0.05f, lifetime), manager, session);
        }

        // 1) 시전 소리 → 2) 시전 이펙트. 같은 순간에 시작합니다.
        internal void PlayCast(string skillId, Vector3 position, BattleManager manager)
        {
            var skillResources = session.SkillResources;
            if (skillResources == null || !skillResources.TryGetResource(skillId, out var entry)) return;
            PlaySound(entry.SkillCastSoundId);
            PlayEffect(entry.SkillCastEffectId, position, manager);
        }

        // 5) 충돌 소리 → 6) 충돌 이펙트. 내구도가 더 높은 쪽 투사체의 리소스를 사용합니다.
        internal void PlayCollision(string projectileId, Vector3 position, BattleManager manager)
        {
            var resources = session.ProjectileResources;
            if (resources == null || !resources.TryGetResource(projectileId, out var entry)) return;
            PlaySound(entry.CollisionSoundId);
            PlayEffect(entry.CollisionEffectId, position, manager, CollisionEffectScale);
        }

        internal AudioClip FlightClip(string projectileId)
        {
            var resources = session.ProjectileResources;
            return resources != null && resources.TryGetResource(projectileId, out var entry)
                ? GetClip(entry.FlightSoundId)
                : null;
        }

        private Sprite[] GetEffectFrames(string id)
        {
            if (effects.TryGetValue(id, out var cached)) return cached;
            Sprite[] frames = null;
            var texture = Resources.Load<Texture2D>(EffectFolder + id);
            if (texture == null || texture.height <= 0 || texture.width < texture.height)
            {
                Debug.LogWarning($"Battle effect '{id}' not found or not a horizontal frame sheet at Resources/{EffectFolder}{id}.");
            }
            else
            {
                // 프레임은 높이와 같은 정사각형으로 가정합니다. (480×96 → 96×96 프레임 5개)
                var size = texture.height;
                var count = texture.width / size;
                frames = new Sprite[count];
                for (var i = 0; i < count; i++)
                    frames[i] = Sprite.Create(texture, new Rect(i * size, 0, size, size), new Vector2(0.5f, 0.5f), EffectPixelsPerUnit);
            }
            effects[id] = frames;
            return frames;
        }

        private void OnDestroy()
        {
            foreach (var frames in effects.Values)
            {
                if (frames == null) continue;
                foreach (var frame in frames)
                    if (frame != null) Destroy(frame);
            }
        }
    }

    /// <summary>스프라이트 프레임을 한 번 재생하고 사라집니다. 전투 일시정지 중에는 멈춥니다.</summary>
    internal sealed class BattleEffect : MonoBehaviour
    {
        private SpriteRenderer renderer2D;
        private Sprite[] frames;
        private float framesPerSecond;
        private BattleManager manager;
        private BattleSessionInitializer session;
        private float elapsed;

        internal void Play(SpriteRenderer target, Sprite[] sheet, float fps, BattleManager owner, BattleSessionInitializer initializer)
        {
            renderer2D = target;
            frames = sheet;
            framesPerSecond = fps;
            manager = owner;
            session = initializer;
            renderer2D.sprite = frames[0];
        }

        private void Update()
        {
            // 전투 세션이 끝났으면 이펙트도 함께 정리합니다.
            if (session == null || session.Manager != manager) { Destroy(gameObject); return; }
            if (manager.EffectsPaused) return;
            elapsed += Time.deltaTime;
            var index = (int)(elapsed * framesPerSecond);
            if (index >= frames.Length) { Destroy(gameObject); return; }
            renderer2D.sprite = frames[index];
        }
    }
}
