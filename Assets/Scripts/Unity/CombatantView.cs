using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [DisallowMultipleComponent]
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
        private Transform scaleTarget;
        private Vector3 baseScale;
        // SPUM은 여러 부위를 함께 뒤집으므로 표시 배율의 X 부호로 방향을 유지합니다. Pixem은 flipX를 사용합니다.
        private float facingSign = 1f;
        private float attackBlend, deathBlend;
        private bool refreshVisualScale;

        public Combatant State { get; private set; }
        public string UnitId => State?.Id;
        public PixemCharacterData_SO Data { get; private set; }

        public string FindPrefabIssue()
        {
            if (!gameObject.activeSelf || !enabled)
                return "The prefab root and CombatantView must be active.";

            var hasPixem = TryGetComponent<PixemSaveCharacter>(out var pixem);
            if (TryGetComponent<SpumCombatantVisual>(out var spum))
                return hasPixem
                    ? "Use either PixemSaveCharacter or SpumCombatantVisual on the prefab root, not both."
                    : spum.FindIssue();
            if (!hasPixem || !pixem.enabled)
                return "Missing or disabled root PixemSaveCharacter (SPUM prefabs require a root SpumCombatantVisual).";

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

            var flip = faceRight != spriteFacesRight;
            if (TryGetComponent<SpumCombatantVisual>(out var spum))
            {
                // AppearanceData는 Pixem 전용입니다. 전달되어도 보관만 하고 SPUM 외형에는 주입하지 않습니다.
                var issue = spum.FindIssue();
                if (issue != null) throw new InvalidOperationException($"'{name}': {issue}");
                animator = spum.Animator;
                attackBlend = spum.AttackBlendSeconds;
                deathBlend = spum.DeathBlendSeconds;
                facingSign = flip ? -1f : 1f;
            }
            else
            {
                // 카탈로그에 외형 데이터가 없는 레거시 미리보기는 프리팹에 저장된 데이터를 사용합니다.
                var pixem = GetComponent<PixemSaveCharacter>();
                if (data == null) data = pixem.CharacterData;
                if (data == null) throw new ArgumentNullException(nameof(data));
                animator = pixem.CharacterAnimator;
                pixem.CharacterData = data;
                pixem.Body.flipX = flip;
            }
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
                Play(motion, attackBlend);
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
            Play(Death, deathBlend);
        }

        private bool CanPlay => State != null && !dead && isActiveAndEnabled && Application.isPlaying;
        // 겹쳐 넘어가는 동안에는 현재 상태가 아직 Idle이므로, 전환 중이면 Idle로 보지 않습니다.
        private bool IsIdle => !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == Idle;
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
                Play(pendingAttacks.Dequeue(), attackBlend);
        }

        private void ApplyVisualScale()
        {
            refreshVisualScale = false;
            if (scaleTarget == null)
            {
                // The parent Model already carries the authored 4x scale. The target origin is the foot pivot.
                var target = FindScaleTarget();
                if (target == null) return;
                scaleTarget = target;
                baseScale = target.localScale;
            }

            var scale = ValidVisualScale;
            scaleTarget.localScale = new Vector3(baseScale.x * scale * facingSign, baseScale.y * scale, baseScale.z);
        }

        private Transform FindScaleTarget()
        {
            if (TryGetComponent<SpumCombatantVisual>(out var spum)) return spum.ScaleRoot;
            return TryGetComponent<PixemSaveCharacter>(out var pixem) && pixem.Body != null ? pixem.Body.transform : null;
        }

        private void Play(int state, float blendSeconds = 0f)
        {
            if (blendSeconds > 0f) animator.CrossFadeInFixedTime(state, blendSeconds, 0, 0f);
            else animator.Play(state, 0, 0f);
            animator.Update(0f);
        }
    }
}
