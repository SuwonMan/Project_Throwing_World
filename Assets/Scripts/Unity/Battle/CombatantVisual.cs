using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // 애니메이션으로 그리는 전투원(SPUM, 파츠 조립 몬스터)의 외형 참조만 보관합니다.
    // 전투 상태와 재생 정책은 CombatantView가, 판정은 루트의 히트박스가 담당하며 외형은 판정에 영향을 주지 않습니다.
    [DisallowMultipleComponent]
    public sealed class CombatantVisual : MonoBehaviour
    {
        [SerializeField, Tooltip("외형을 움직이는 Animator입니다. 클립 경로는 이 Transform을 기준으로 합니다.")]
        private Animator animator;
        [SerializeField, Tooltip("CombatantView의 표시 배율과 좌우 반전을 적용합니다. 애니메이션이 수정하지 않는 Transform이어야 합니다.")]
        private Transform scaleRoot;

        [Header("Battle clips (the controller states must use these clips)")]
        [SerializeField] private AnimationClip idle;
        [SerializeField, Tooltip("라인 1 / BattleAttack.Magic")] private AnimationClip attackHigh;
        [SerializeField, Tooltip("라인 2 / BattleAttack.Slash")] private AnimationClip attackMiddle;
        [SerializeField, Tooltip("라인 3 / BattleAttack.Shoot")] private AnimationClip attackLow;
        [SerializeField] private AnimationClip hit;
        [SerializeField] private AnimationClip death;

        [Header("Blend into the clip (0 switches instantly)")]
        [SerializeField, Min(0f), Tooltip("현재 자세에서 발사 클립으로 겹쳐 넘어가는 시간(초)입니다.")]
        private float attackBlendSeconds;
        [SerializeField, Min(0f), Tooltip("현재 자세에서 사망 클립으로 겹쳐 넘어가는 시간(초)입니다.")]
        private float deathBlendSeconds;

        public Animator Animator => animator;
        public Transform ScaleRoot => scaleRoot;
        public float AttackBlendSeconds => attackBlendSeconds;
        public float DeathBlendSeconds => deathBlendSeconds;

        public AnimationClip ClipFor(string state) => state switch
        {
            "Idle" => idle,
            "AttackHigh" => attackHigh,
            "AttackMiddle" => attackMiddle,
            "AttackLow" => attackLow,
            "Hit" => hit,
            "Death" => death,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
        };

        internal string FindIssue()
        {
            if (!enabled) return "CombatantVisual must be enabled.";
            if (scaleRoot == null || scaleRoot == transform || !scaleRoot.IsChildOf(transform))
                return "CombatantVisual.scaleRoot must reference a child of the prefab root.";
            var scale = scaleRoot.localScale;
            if (scale.x == 0f || scale.y == 0f)
                return "CombatantVisual.scaleRoot must have a non-zero authored scale.";

            if (animator == null || !animator.enabled)
                return "CombatantVisual.animator is missing or disabled.";
            if (animator.transform == scaleRoot || !animator.transform.IsChildOf(scaleRoot))
                return "CombatantVisual.animator must be below scaleRoot so clips cannot overwrite the display scale.";
            for (var node = animator.transform; node != transform; node = node.parent)
                if (!node.gameObject.activeSelf)
                    return $"SPUM visual object '{node.name}' must be active.";
            if (GetComponentsInChildren<Animator>(true).Length != 1)
                return "A SPUM prefab must contain exactly one Animator.";

            var controller = animator.runtimeAnimatorController;
            if (controller == null) return "The SPUM Animator has no controller.";
            var clips = controller.animationClips;
            foreach (var state in new[] { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" })
            {
                var clip = ClipFor(state);
                if (clip == null) return $"CombatantVisual is missing the {state} clip.";
                if (Array.IndexOf(clips, clip) < 0)
                    return $"The SPUM Animator Controller does not contain the {state} clip '{clip.name}'.";
            }

            if (GetComponentsInChildren<SpriteRenderer>(true).Length == 0)
                return "The SPUM visual has no SpriteRenderer.";
            return null;
        }
    }
}
