using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator), typeof(PixemSaveCharacter))]
    public sealed class CombatantView : MonoBehaviour
    {
        private const string BodyPath = "Model/Body";
        private const float DefaultVisualScale = 2f;
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Hit = Animator.StringToHash("Base Layer.Hit");
        private static readonly int Death = Animator.StringToHash("Base Layer.Death");
        private static readonly int AttackLow = Animator.StringToHash("Base Layer.AttackLow");
        private static readonly int AttackMiddle = Animator.StringToHash("Base Layer.AttackMiddle");
        private static readonly int AttackHigh = Animator.StringToHash("Base Layer.AttackHigh");

        [SerializeField] private bool spriteFacesRight = true;
        [SerializeField, Tooltip("기본 4배 표시에 곱하는 추가 배율입니다. 양수만 허용하며, 픽셀을 균일하게 표시하려면 정수 배율을 권장합니다.")]
        private float visualScale = DefaultVisualScale;

        private readonly Queue<int> pendingAttacks = new();
        private Animator animator;
        private bool dead;
        private Transform bodyTransform;
        private BoxCollider2D hitbox;
        private Vector3 baseBodyScale;
        private Vector2 baseHitboxSize;
        private Vector2 baseHitboxOffset;
        private bool refreshVisualScale;

        public Combatant State { get; private set; }
        public string UnitId => State?.Id;
        public PixemCharacterData_SO Data { get; private set; }

        public string FindPrefabIssue()
        {
            if (!gameObject.activeSelf || !enabled)
                return "The prefab root and CombatantView must be active.";

            var pixem = GetComponent<PixemSaveCharacter>();
            if (pixem == null || !pixem.enabled)
                return "Missing or disabled root PixemSaveCharacter.";

            var rootAnimator = GetComponent<Animator>();
            if (rootAnimator == null || !rootAnimator.enabled || pixem.CharacterAnimator != rootAnimator)
                return "PixemSaveCharacter.CharacterAnimator must reference the enabled root Animator.";
            if (rootAnimator.runtimeAnimatorController == null)
                return "The root Animator has no controller.";
            if (rootAnimator.runtimeAnimatorController is AnimatorOverrideController overrides &&
                overrides.runtimeAnimatorController == null)
                return "The Animator Override Controller has no base controller.";

            var body = transform.Find(BodyPath);
            if (body == null || !body.gameObject.activeSelf || !body.parent.gameObject.activeSelf ||
                pixem.Body == null || !pixem.Body.enabled || pixem.Body.transform != body)
                return $"PixemSaveCharacter.Body must reference an active SpriteRenderer at {BodyPath}.";

            return null;
        }

        public void Initialize(Combatant state, PixemCharacterData_SO data, bool faceRight)
        {
            if (State != null) throw new InvalidOperationException("CombatantView is already initialized.");
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (data == null) throw new ArgumentNullException(nameof(data));

            var pixem = GetComponent<PixemSaveCharacter>();
            animator = pixem.CharacterAnimator;
            pixem.CharacterData = data;
            pixem.Body.flipX = faceRight != spriteFacesRight;
            transform.localPosition = Vector3.zero;
            ApplyVisualScale();
            State = state;
            Data = data;

            if (Application.isPlaying)
                Play(Idle);
        }

        public void PlayAttack(BattleAttack attack) => PlayAttack(attack, false);

        internal void PlayAttack(BattleAttack attack, bool immediate)
        {
            if (!CanPlay) return;

            var motion = attack switch
            {
                BattleAttack.Shoot => AttackLow,
                BattleAttack.Slash => AttackMiddle,
                BattleAttack.Magic => AttackHigh,
                _ => throw new ArgumentOutOfRangeException(nameof(attack), attack, null)
            };

            if (immediate || (pendingAttacks.Count == 0 && IsIdle))
                Play(motion);
            else
                pendingAttacks.Enqueue(motion);
        }

        public void PlayHit()
        {
            if (CanPlay) Play(Hit);
        }

        public void PlayDeath()
        {
            if (!CanPlay) return;

            dead = true;
            pendingAttacks.Clear();
            Play(Death);
        }

        private bool CanPlay => State != null && !dead && isActiveAndEnabled && Application.isPlaying;
        private bool IsIdle => animator.GetCurrentAnimatorStateInfo(0).fullPathHash == Idle;
        private float ValidVisualScale => visualScale > 0f && float.IsFinite(visualScale) ? visualScale : DefaultVisualScale;

        private void OnEnable() => ApplyVisualScale();

        private void OnValidate()
        {
            visualScale = ValidVisualScale;
            refreshVisualScale = true;
        }

        private void LateUpdate()
        {
            if (refreshVisualScale) ApplyVisualScale();
            if (pendingAttacks.Count > 0 && IsIdle)
                Play(pendingAttacks.Dequeue());
        }

        private void ApplyVisualScale()
        {
            refreshVisualScale = false;
            if (bodyTransform == null)
            {
                var body = GetComponent<PixemSaveCharacter>().Body;
                if (body == null) return;

                // The parent Model already carries the authored 4x scale. The Body origin is the foot pivot.
                bodyTransform = body.transform;
                baseBodyScale = bodyTransform.localScale;
                if (TryGetComponent(out hitbox))
                {
                    baseHitboxSize = hitbox.size;
                    baseHitboxOffset = hitbox.offset;
                }
            }

            var scale = ValidVisualScale;
            bodyTransform.localScale = new Vector3(baseBodyScale.x * scale, baseBodyScale.y * scale, baseBodyScale.z);
            if (hitbox == null) return;

            // Scale the collider around the combatant root, which sits at the slot's ground point.
            hitbox.size = baseHitboxSize * scale;
            hitbox.offset = baseHitboxOffset * scale;
        }

        private void Play(int state)
        {
            animator.Play(state, 0, 0f);
            animator.Update(0f);
        }
    }
}
