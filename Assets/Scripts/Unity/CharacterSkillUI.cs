using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class CharacterSkillUI : MonoBehaviour
    {
        [SerializeField] private BattleSkillButton buttonPrefab;
        [SerializeField] private SkillResourceCatalog skillResourceCatalog;

        internal SkillResourceCatalog SkillResources => skillResourceCatalog;

        private RectTransform group;
        private SkillManager skills;
        private BattleSkillButton[] buttons;
        private Func<int, SkillUseResult> requestSkill;

        internal void Bind(SkillManager manager, SkillDefinition[] definitions,
            Func<int, SkillUseResult> request, BattlePresentation presentation)
        {
            group = (RectTransform)transform;
            if (buttonPrefab == null) throw new InvalidOperationException("Character skill UI needs a button prefab.");

            skills = manager;
            requestSkill = request;
            buttons = new BattleSkillButton[definitions.Length];
            var buttonSize = presentation.SkillButtonSize;
            var groupWidth = presentation.SkillGroupWidth(buttons.Length);
            group.sizeDelta = new Vector2(groupWidth, buttonSize.y);
            for (var i = 0; i < buttons.Length; i++)
            {
                var view = Instantiate(buttonPrefab, group);
                GameFont.Apply(view.gameObject);
                buttons[i] = view;
                var rect = (RectTransform)view.transform;
                rect.sizeDelta = buttonSize;
                rect.anchoredPosition = new Vector2(
                    (buttonSize.x - groupWidth) / 2f + i * (buttonSize.x + presentation.SkillButtonGap), 0f);
                var skill = definitions[i];
                var sprite = skillResourceCatalog != null && skillResourceCatalog.TryGetResource(skill.Id, out var resource)
                    ? resource.ProjectileSprite : null;
                // The projectile fallback is a black block, never a button icon.
                if (sprite != null && sprite == skillResourceCatalog.DefaultProjectileSprite) sprite = null;
                SkillSpriteSilhouette silhouette = null;
                if (sprite != null) skillResourceCatalog.TryGetSilhouette(sprite, out silhouette);
                view.Bind(i + 1, skill, sprite, silhouette, presentation, HandleClick);
            }
        }

        internal void Refresh()
        {
            if (buttons == null) return;
            for (var i = 0; i < buttons.Length; i++)
                RefreshButton(i + 1);
        }

        internal void Unbind()
        {
            skills = null;
            requestSkill = null;
            if (buttons == null) return;

            foreach (var view in buttons)
            {
                if (view == null) continue;
                view.Unbind();
                view.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(view.gameObject);
                else DestroyImmediate(view.gameObject);
            }

            buttons = null;
        }

        private void HandleClick(int slotId)
        {
            if (skills == null || !skills.IsInputReady(slotId)) return;
            var view = buttons[slotId - 1];
            if (!view.TryLockRequest()) return;

            var manager = skills;
            var result = SkillUseResult.BattleInactive;
            try
            {
                result = requestSkill(slotId);
            }
            finally
            {
                if (skills == manager)
                {
                    view.ReceiveResult(result);
                    RefreshButton(slotId);
                }
            }
        }

        private void RefreshButton(int slotId) =>
            buttons[slotId - 1].Refresh(skills.GetRemainingCooldown(slotId), skills.IsInputReady(slotId));
    }
}
