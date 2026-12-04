using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class CombatantResourceUI : MonoBehaviour
    {
        [SerializeField] private Text nameText;
        [SerializeField] private Font nameFont;
        [SerializeField] private Image hpFill;
        [SerializeField] private Text hpText;
        [SerializeField] private Image staminaFill;
        [SerializeField] private Text staminaText;
        // 비어 있지 않으면 바인딩 중 스태미나 막대 영역을 이 ID로 튜토리얼 강조 대상에 등록합니다. (영웅 쪽: player_stamina)
        [SerializeField] private string targetId;

        private Combatant combatant;
        private string registeredTargetId;
        private Sprite fillSprite;

        private void Awake()
        {
            // uGUI Filled images need a sprite. The built-in white texture has no transparent padding.
            var texture = Texture2D.whiteTexture;
            fillSprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            hpFill.sprite = staminaFill.sprite = fillSprite;
        }

        public void Bind(Combatant state, string displayName)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            Unbind();
            combatant = state;
            // GameFont는 씬을 열 때 모든 Text의 글꼴을 바꾸므로 이름 전용 글꼴은 바인딩할 때 지정합니다.
            nameText.font = nameFont;
            nameText.text = displayName ?? string.Empty;
            if (isActiveAndEnabled) Subscribe();
            Refresh();
            RegisterTarget();
        }

        public void Unbind()
        {
            Unsubscribe();
            UnregisterTarget();
            combatant = null;
            if (nameText != null) nameText.text = string.Empty;
        }

        public string TargetId => targetId;

        /// <summary>튜토리얼 강조 ID를 바꿉니다. 바인딩 중이면 바로 다시 등록합니다.</summary>
        public void SetTargetId(string id)
        {
            targetId = id;
            if (combatant == null) return;
            UnregisterTarget();
            RegisterTarget();
        }

        private void RegisterTarget()
        {
            if (string.IsNullOrEmpty(targetId) || staminaFill == null) return;
            if (!(staminaFill.transform.parent is RectTransform area)) return;
            TutorialTargets.Register(targetId, area);
            registeredTargetId = targetId;
        }

        private void UnregisterTarget()
        {
            if (registeredTargetId == null) return;
            if (staminaFill != null && staminaFill.transform.parent is RectTransform area)
                TutorialTargets.Unregister(registeredTargetId, area);
            registeredTargetId = null;
        }

        private void OnEnable()
        {
            if (combatant == null) return;
            Subscribe();
            Refresh();
        }

        private void OnDisable() => Unsubscribe();

        private void OnDestroy()
        {
            if (fillSprite != null) Destroy(fillSprite);
        }

        private void Subscribe()
        {
            combatant.HpChanged += RefreshHp;
            combatant.StaminaChanged += RefreshStamina;
        }

        private void Unsubscribe()
        {
            if (combatant == null) return;
            combatant.HpChanged -= RefreshHp;
            combatant.StaminaChanged -= RefreshStamina;
        }

        private void Refresh()
        {
            RefreshHp(combatant);
            RefreshStamina(combatant);
        }

        private void RefreshHp(Combatant state)
        {
            if (state == combatant) RefreshBar(hpFill, hpText, state.CurrentHp, state.MaxHp);
        }

        private void RefreshStamina(Combatant state)
        {
            if (state == combatant) RefreshBar(staminaFill, staminaText, state.CurrentStamina, state.MaxStamina);
        }

        private static void RefreshBar(Image fill, Text label, float current, float maximum)
        {
            fill.fillAmount = maximum > 0f ? Mathf.Clamp01(current / maximum) : 0f;
            fill.enabled = fill.fillAmount > 0f;
            var roundedCurrent = Math.Round(current, MidpointRounding.AwayFromZero);
            var roundedMaximum = Math.Round(maximum, MidpointRounding.AwayFromZero);
            label.text = $"{roundedCurrent:0} / {roundedMaximum:0}";
        }
    }
}
