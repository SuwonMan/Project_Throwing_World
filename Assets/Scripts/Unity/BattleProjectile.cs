using System.Collections.Generic;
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

        public BattleSessionInitializer Session { get; private set; }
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

        internal static BattleProjectile Prepare(BattleSessionInitializer session, CombatantView owner,
            CombatantView target, BoxCollider2D targetHitbox, SkillDefinition skill, ProjectileDefinition definition,
            Sprite sprite, float size, Vector2 start, Vector2 end, float height)
        {
            var root = new GameObject("BattleProjectile");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, session.gameObject.scene);

            var circle = root.AddComponent<CircleCollider2D>();
            circle.radius = Radius;
            circle.isTrigger = true;
            var projectile = root.AddComponent<BattleProjectile>();
            projectile.Session = session;
            projectile.Owner = owner;
            projectile.Target = target;
            projectile.Skill = skill;
            projectile.SkillId = skill.Id;
            projectile.ProjectileId = definition.Id;
            projectile.LaneId = skill.LaneId;
            projectile.AttackPower = skill.AttackPower;
            projectile.InitialDurability = skill.InitialDurability;
            projectile.CurrentDurability = skill.InitialDurability;
            projectile.ArrivalTime = definition.ProjectileArrivalTime;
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
            return projectile;
        }

        internal void Activate()
        {
            launchFrame = Time.frameCount;
            inFlight = true;
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!inFlight || Time.frameCount == launchFrame || !Session.CanAdvanceProjectile || Time.deltaTime <= 0f)
                return;

            var nextTime = Mathf.Min(ArrivalTime, ElapsedTime + Time.deltaTime);
            var from = Mathf.Clamp01(ElapsedTime / ArrivalTime);
            var to = Mathf.Clamp01(nextTime / ArrivalTime);
            var position = PositionAt(to);
            if (targetHitbox != null && targetHitbox.isActiveAndEnabled)
            {
                Physics2D.SyncTransforms();
                if (Sweep(from, to)) return;
            }

            ElapsedTime = nextTime;
            SetPosition(position);
            UpdateViewAngle();
            if (nextTime == ArrivalTime) Finish(null);
        }

        private bool Sweep(float from, float to)
        {
            // For this parabola, the maximum gap between a chord and the curve is H * deltaP².
            var idealSteps = (to - from) * Mathf.Sqrt(height / MaxChordError);
            var steps = Mathf.CeilToInt(Mathf.Clamp(idealSteps, 1f, 1024f));
            var start = PositionAt(from);
            var startProgress = from;
            targetFilter.SetLayerMask(1 << targetHitbox.gameObject.layer);
            for (var i = 1; i <= steps; i++)
            {
                var progress = Mathf.Lerp(from, to, (float)i / steps);
                var end = PositionAt(progress);
                var closest = targetHitbox.ClosestPoint(start);
                if ((closest - start).sqrMagnitude <= Radius * Radius)
                {
                    RegisterHit(startProgress, start, closest);
                    return true;
                }

                var delta = end - start;
                var distance = delta.magnitude;
                if (distance > 0f)
                {
                    physicsScene.CircleCast(start, Radius, delta / distance, distance, targetFilter, castHits);
                    foreach (var hit in castHits)
                    {
                        if (hit.collider != targetHitbox) continue;
                        RegisterHit(Mathf.Lerp(startProgress, progress, hit.fraction), hit.centroid, hit.point);
                        return true;
                    }
                }

                start = end;
                startProgress = progress;
            }

            var finalClosest = targetHitbox.ClosestPoint(start);
            if ((finalClosest - start).sqrMagnitude > Radius * Radius) return false;
            RegisterHit(to, start, finalClosest);
            return true;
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

        private void RegisterHit(float progress, Vector2 center, Vector2 contact)
        {
            HasHit = true;
            ElapsedTime = ArrivalTime * progress;
            SetPosition(center);
            Finish(contact);
        }

        private void Finish(Vector2? contact)
        {
            inFlight = false;
            gameObject.SetActive(false);
            Session.FinishProjectile(this, contact);
        }
    }
}
