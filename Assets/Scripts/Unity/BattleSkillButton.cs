using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class BattleSkillButton : MonoBehaviour
    {
        private const float CostHighlightSeconds = 0.2f;
        private static readonly Color CostHighlight = new Color32(255, 115, 104, 255);

        [SerializeField] private Button button;
        [SerializeField] private Image skillIcon;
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

        internal void Bind(int id, SkillDefinition skill, Sprite sprite, Action<int> onClick)
        {
            slotId = id;
            maxCooldown = skill.MaxCooldownSec;
            skillIcon.sprite = sprite;
            skillIcon.enabled = sprite != null;
            lane.text = skill.LaneId switch { 1 => "↑", 2 => "↗", 3 => "→", _ => "" };
            cost.text = Math.Round(skill.StaminaCost, MidpointRounding.AwayFromZero).ToString("0");
            slotNumber.text = id.ToString();
            normalCostColor = cost.color;
            clicked = onClick;
            button.onClick.AddListener(OnClick);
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
        }

        private void OnClick() => clicked?.Invoke(slotId);
    }
}
