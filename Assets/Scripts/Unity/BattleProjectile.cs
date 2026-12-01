using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    public sealed class BattleProjectile : MonoBehaviour
    {
        private const float Radius = 0.5f;
        private const float MaxChordError = 0.001f;

        private readonly List<RaycastHit2D> castHits = new();
        private BoxCollider2D targetHitbox;
        private PhysicsScene2D physicsScene;
        private ContactFilter2D targetFilter;
        private Transform view;
        private Vector2 viewCenterOffset;
        private float initialAngle;
        private float rotationSpeed;
        private float height;
        private float worldZ;
        private int launchFrame;
        private bool inFlight;
        [SerializeField, Min(0f)] private float destroyTime = 0.5f;
        private BattleFeedback durabilityBar;
        internal long Sequence { get; private set; }
        internal bool Ready => inFlight && launchFrame != Time.frameCount && isActiveAndEnabled;
        internal float Remaining => ArrivalTime - ElapsedTime;
        private SpriteRenderer visual;
        private AudioSource flightSound;
        private LaneTrailArt trailArt;
        private Color trailColor;
        private Vector2 trailFrom;
        private float trailCarry;

        public BattleSessionInitializer Session => manager?.Initializer;
        private BattleManager manager;
        public CombatantView Owner { get; private set; }
        public CombatantView Target { get; private set; }
        public SkillDefinition Skill { get; private set; }
        public string SkillId { get; private set; }
        public string ProjectileId { get; private set; }
        public int LaneId { get; private set; }
        public int AttackPower { get; private set; }
        public int InitialDurability { get; private set; }
        public int CurrentDurability { get; private set; }
        public float ArrivalTime { get; private set; }
        public float ElapsedTime { get; private set; }
        public Vector2 StartPoint { get; private set; }
        public Vector2 EndPoint { get; private set; }
        public bool HasHit { get; private set; }
        // 충돌로 깎인 내구도 비율만큼 줄어든 명중 피해입니다.
        public float Damage => ProjectileDamage.Calculate(AttackPower, InitialDurability, CurrentDurability);

        internal static BattleProjectile Prepare(BattleManager session, CombatantView owner,
            CombatantView target, BoxCollider2D targetHitbox, SkillDefinition skill, ProjectileDefinition definition,
            Sprite sprite, float size, Vector2 start, Vector2 end, float height)
        {
            var projectile = Instantiate(session.Initializer.ProjectilePrefab);
            var root = projectile.gameObject;
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, session.Initializer.gameObject.scene);

            var circle = root.GetComponent<CircleCollider2D>();
            circle.radius = Radius;
            circle.isTrigger = true;
            projectile.Sequence = session.NextSequence();
            projectile.manager = session;
            projectile.Owner = owner;
            projectile.Target = target;
            projectile.Skill = skill;
            projectile.SkillId = skill.Id;
            projectile.ProjectileId = definition.Id;
            projectile.LaneId = skill.LaneId;
            projectile.AttackPower = skill.AttackPower;
            projectile.InitialDurability = skill.InitialDurability;
            projectile.CurrentDurability = skill.InitialDurability;
            projectile.ArrivalTime = skill.ArrivalTimeOverride ?? definition.ProjectileArrivalTime;
            projectile.StartPoint = start;
            projectile.EndPoint = end;
            projectile.height = height;
            projectile.rotationSpeed = definition.ProjectileRotationSpeed;
            projectile.targetHitbox = targetHitbox;
            projectile.physicsScene = root.scene.GetPhysicsScene2D();
            projectile.targetFilter = new ContactFilter2D { useTriggers = true };
            projectile.worldZ = owner.transform.position.z;
            projectile.SetPosition(start);

            var renderer = new GameObject("ProjectileView").AddComponent<SpriteRenderer>();
            projectile.visual = renderer;
            projectile.view = renderer.transform;
            projectile.view.SetParent(root.transform, worldPositionStays: false);
            renderer.sprite = sprite;
            renderer.sortingOrder = 1;
            var pixels = sprite.rect.size;
            var scale = size * (sprite.pixelsPerUnit / Mathf.Max(pixels.x, pixels.y));
            projectile.view.localScale = Vector3.one * scale;
            projectile.viewCenterOffset = (sprite.pivot - pixels * 0.5f) / sprite.pixelsPerUnit * scale;

            var startTangent = end - start + Vector2.up * (4f * height);
            projectile.initialAngle = Mathf.Atan2(startTangent.y, startTangent.x) * Mathf.Rad2Deg;
            projectile.UpdateViewAngle();
            projectile.AddTrail(skill.LaneId);
            return projectile;
        }

        // 라인별 트레일: 투사체가 일정 거리(LaneTrailArt.Spacing)를 지날 때마다 그 자리에 라인 색의 반짝임 이펙트를 하나씩 남깁니다.
        // 남긴 이펙트는 투사체와 따로 재생되고 스스로 사라지므로, 투사체가 명중하거나 사라져도 끊기지 않습니다.
        // 투사체 경로를 그대로 따르므로 상단·중단은 곡선, 하단은 직선으로 이어집니다.
        // LaneTrailArt 에셋이나 VFX_TRAIL_SPARKLE 시트가 없으면 트레일 없이 그대로 동작합니다.
        private void AddTrail(int lane)
        {
            var art = LaneTrailArt.Load();
            if (art == null) return;
            trailArt = art;
            trailColor = art.ColorFor(lane);
            trailFrom = StartPoint;
            trailCarry = 0f;
        }

        private void LeaveTrail(Vector2 to)
        {
            if (trailArt == null) return;
            var from = trailFrom;
            trailFrom = to;
            var distance = Vector2.Distance(from, to);
            if (distance <= 0f) return;
            trailCarry += distance;
            while (trailCarry >= trailArt.Spacing)
            {
                var over = trailCarry - trailArt.Spacing;
                trailCarry = over;
                var point = Vector2.Lerp(from, to, 1f - over / distance);
                manager.Initializer.EffectPlayer.PlayTrail(new Vector3(point.x, point.y, worldZ), manager, trailColor,
                    trailArt.Size, trailArt.Lifetime, visual.sortingLayerID, visual.sortingOrder - 1);
            }
        }

        internal void Activate()
        {
            launchFrame = Time.frameCount;
            inFlight = true;
            gameObject.SetActive(true);
            StartFlightSound();
        }

        // 비행 소리는 투사체가 날아가는 동안 반복합니다. 클립이 없으면 소리만 건너뜁니다.
        private void StartFlightSound()
        {
            var clip = manager.Initializer.EffectPlayer.FlightClip(ProjectileId);
            if (clip == null) return;
            if (flightSound == null)
            {
                flightSound = gameObject.AddComponent<AudioSource>();
                flightSound.playOnAwake = false;
                flightSound.spatialBlend = 0f;
                flightSound.loop = true;
            }
            flightSound.clip = clip;
            flightSound.Play();
            if (manager.EffectsPaused) flightSound.Pause();
        }

        internal void SetFlightSoundPaused(bool paused)
        {
            if (flightSound == null || !inFlight) return;
            if (paused) flightSound.Pause();
            else flightSound.UnPause();
        }

        internal void Advance(float dt)
        {
            ElapsedTime = Mathf.Min(ArrivalTime, ElapsedTime + dt);
            var position = PositionAt(ElapsedTime / ArrivalTime);
            SetPosition(position);
            UpdateViewAngle();
            LeaveTrail(position);
        }

        internal void CompleteStep(float dt)
        {
            Advance(dt);
            if (ElapsedTime >= ArrivalTime) Finish(null);
        }

        internal void Hit(float dt, Vector2 point)
        {
            Advance(dt);
            HasHit = true;
            Finish(point);
        }

        internal void Clash(int opposingDurability, float dt)
        {
            CurrentDurability = System.Math.Max(0, CurrentDurability - opposingDurability);
            if (CurrentDurability > 0)
            {
                if (durabilityBar == null) durabilityBar = Session.NewFeedback(transform);
                durabilityBar.ShowBar((float)CurrentDurability / InitialDurability);
                return;
            }
            Advance(dt);
            inFlight = false;
            if (flightSound != null) flightSound.Stop();
            GetComponent<CircleCollider2D>().enabled = false;
            if (durabilityBar != null) durabilityBar.gameObject.SetActive(false);
            StartCoroutine(Fade());
        }

        private System.Collections.IEnumerator Fade()
        {
            float elapsed = 0f;
            while (elapsed < destroyTime)
            {
                yield return null;
                if (manager.EffectsPaused) continue;
                elapsed += Time.deltaTime;
                var color = visual.color;
                color.a = Mathf.Clamp01(1f - elapsed / destroyTime);
                visual.color = color;
            }
            Finish(null);
        }

        internal Vector2 After(float dt) => PositionAt((ElapsedTime + dt) / ArrivalTime);
        internal int Segments(float dt) => Mathf.CeilToInt(Mathf.Clamp(dt / ArrivalTime * Mathf.Sqrt(height / MaxChordError), 1, 1024));

        internal bool BodyContact(float dt, out float time, out Vector2 point)
        {
            time = 0;
            point = default;
            if (targetHitbox == null || !targetHitbox.isActiveAndEnabled) return false;
            int steps = Segments(dt);
            var start = After(0);
            targetFilter.SetLayerMask(1 << targetHitbox.gameObject.layer);
            for (int i = 0; i < steps; i++)
            {
                var end = After(dt * (i + 1) / steps);
                point = targetHitbox.ClosestPoint(start);
                if ((point - start).sqrMagnitude <= Radius * Radius)
                {
                    time = dt * i / steps;
                    return true;
                }
                var delta = end - start;
                physicsScene.CircleCast(start, Radius, delta.normalized, delta.magnitude, targetFilter, castHits);
                foreach (var hit in castHits)
                {
                    if (hit.collider != targetHitbox) continue;
                    time = dt * (i + hit.fraction) / steps;
                    point = hit.point;
                    return true;
                }
                start = end;
            }
            return false;
        }

        private Vector2 PositionAt(float progress) => Vector2.Lerp(StartPoint, EndPoint, progress) +
            Vector2.up * (4f * height * progress * (1f - progress));

        private void SetPosition(Vector2 position) => transform.position = new Vector3(position.x, position.y, worldZ);

        private void UpdateViewAngle()
        {
            var revolutions = (double)rotationSpeed * ElapsedTime;
            var angle = initialAngle - (float)(revolutions % 1d) * 360f;
            view.localRotation = Quaternion.Euler(0f, 0f, angle);
            view.localPosition = view.localRotation * viewCenterOffset;
        }

        private void Finish(Vector2? contact)
        {
            inFlight = false;
            gameObject.SetActive(false);
            manager.FinishProjectile(this, contact);
        }
    }
}
