using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class BattleSkillButton : MonoBehaviour
    {
        private const float CostHighlightSeconds = 0.2f;
        private const string TargetPrefix = "skill_slot_";
        private static readonly Color CostHighlight = new Color32(255, 115, 104, 255);

        private static readonly HashSet<Sprite> ReportedOversizedIcons = new();
        private static Sprite cooldownMask;

        [SerializeField] private Button button;
        [SerializeField] private Image skillIcon;
        [SerializeField] private Text skillNameFallback;
        [SerializeField] private Text lane;
        [SerializeField] private Text cost;
        [SerializeField] private Text slotNumber;
        [SerializeField] private Image cooldownCover;
        [SerializeField] private Text cooldownSeconds;

        private Action<int> clicked;
        private int slotId;
        private float maxCooldown;
        private bool requestPending;
        private int displayedSeconds = -1;
        private Color normalCostColor;
        private float costHighlightUntil;
        private string targetId;

        internal void Bind(int id, SkillDefinition skill, Sprite sprite, SkillSpriteSilhouette silhouette,
            BattlePresentation presentation, Action<int> onClick)
        {
            slotId = id;
            maxCooldown = skill.MaxCooldownSec;
            BindIcon(skill, sprite, silhouette, presentation);
            if (cooldownMask == null)
                cooldownMask = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.zero);
            // 쿨타임 덮개는 프레임 그림의 모양(둥근 모서리)을 따라 채웁니다. 프레임이 없으면 사각형 흰 칸을 씁니다.
            var frame = transform.Find("SkillFrame");
            var frameSprite = frame != null ? frame.GetComponent<Image>()?.sprite : null;
            cooldownCover.sprite = frameSprite != null ? frameSprite : cooldownMask;
            lane.text = skill.LaneId switch { 1 => "↑", 2 => "↗", 3 => "→", _ => "" };
            cost.text = Math.Round(skill.StaminaCost, MidpointRounding.AwayFromZero).ToString("0");
            slotNumber.text = id.ToString();
            normalCostColor = cost.color;
            clicked = onClick;
            button.onClick.AddListener(OnClick);
            // 튜토리얼이 이 버튼을 "skill_slot_N"으로 강조할 수 있게 등록합니다.
            targetId = TargetPrefix + id;
            TutorialTargets.Register(targetId, (RectTransform)transform);
        }

        private void BindIcon(SkillDefinition skill, Sprite sprite, SkillSpriteSilhouette silhouette,
            BattlePresentation presentation)
        {
            var size = Vector2.zero;
            var position = Vector2.zero;
            var showIcon = false;
            if (sprite != null && presentation.FitSkillIcons)
            {
                showIcon = silhouette == null || !silhouette.IsTransparent;
                // An unmeasured Sprite is fitted by its whole frame.
                if (showIcon)
                    presentation.FitSkillIcon(sprite.rect.size, silhouette?.Area ?? new Rect(0f, 0f, 1f, 1f),
                        out size, out position);
            }
            else if (sprite != null)
            {
                size = presentation.IconSize(sprite.rect.size);
                showIcon = presentation.FitsSkillButton(size);
                if (!showIcon && ReportedOversizedIcons.Add(sprite))
                    Debug.LogWarning($"Battle skill '{skill.Id}' icon '{sprite.name}' would measure {size.x}×{size.y} at " +
                        $"{presentation.SourcePixelScale}× and exceeds the {presentation.SkillButtonSize.x}×{presentation.SkillButtonSize.y} button.",
                        sprite);
            }

            skillIcon.sprite = showIcon ? sprite : null;
            skillIcon.enabled = showIcon;
            if (showIcon)
            {
                skillIcon.rectTransform.sizeDelta = size;
                skillIcon.rectTransform.anchoredPosition = position;
            }
            skillNameFallback.enabled = !showIcon;
            skillNameFallback.text = string.IsNullOrWhiteSpace(skill.DisplayName) ? skill.Id : skill.DisplayName;
        }

        internal bool TryLockRequest()
        {
            if (requestPending || !button.IsInteractable()) return false;
            requestPending = true;
            button.interactable = false;
            return true;
        }

        internal void ReceiveResult(SkillUseResult result)
        {
            requestPending = false;
            if (result != SkillUseResult.InsufficientStamina) return;

            cost.color = CostHighlight;
            costHighlightUntil = Time.unscaledTime + CostHighlightSeconds;
        }

        internal void Refresh(float remaining, bool inputReady)
        {
            button.interactable = inputReady && !requestPending;

            // A zero maximum starts ready and has no radial cover.
            var cooling = remaining > 0f;
            cooldownCover.fillAmount = cooling ? remaining / maxCooldown : 0f;
            var seconds = Mathf.CeilToInt(remaining);
            if (seconds != displayedSeconds)
            {
                displayedSeconds = seconds;
                cooldownCover.enabled = cooling;
                cooldownSeconds.enabled = cooling;
                if (cooling) cooldownSeconds.text = seconds.ToString();
            }

            if (costHighlightUntil > 0f && Time.unscaledTime >= costHighlightUntil)
            {
                cost.color = normalCostColor;
                costHighlightUntil = 0f;
            }
        }

        internal void Unbind()
        {
            button.onClick.RemoveListener(OnClick);
            button.interactable = false;
            requestPending = false;
            clicked = null;
            if (targetId == null) return;
            TutorialTargets.Unregister(targetId, (RectTransform)transform);
            targetId = null;
        }

        private void OnClick() => clicked?.Invoke(slotId);
    }
}
